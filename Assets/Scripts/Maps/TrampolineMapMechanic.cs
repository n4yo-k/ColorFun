using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Networking;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class TrampolineMapMechanic : NetworkBehaviour
    {
        private const float TileFraction = 0.15f;
        private const float RingPulseSpeed = 4.2f;
        private const int RingSegments = 32;

        [Header("Trampoline Tiles")]
        [SerializeField] private Material trampolineRingMaterial;
        [SerializeField] private ParticleSystem spiralParticlesPrefab;
        [SerializeField] private ParticleSystem bounceParticlesPrefab;
        [SerializeField, Min(0f)] private float bounceImpulse = 13f;
        [SerializeField, Range(0.1f, 1f)] private float gravityMultiplier = 0.7f;
        [SerializeField, ColorUsage(false, true)] private Color ringColor =
            new Color(1f, 0.08f, 0.85f, 1f) * 2f;

        [Networked] public NetworkBool IsTrampolineMapActive { get; set; }
#if FUSION_WEAVER || PHOTON_FUSION
        [Networked, Capacity(TileGridNetworked.MaxTiles)]
        public NetworkArray<NetworkBool> TrampolineTileStates => default;
#else
        private readonly NetworkArray<NetworkBool> _trampolineTileStates =
            new NetworkArray<NetworkBool>(TileGridNetworked.MaxTiles);

        [Networked, Capacity(TileGridNetworked.MaxTiles)]
        public NetworkArray<NetworkBool> TrampolineTileStates => _trampolineTileStates;
#endif

        public static TrampolineMapMechanic Instance { get; private set; }
        public float GravityMultiplier => gravityMultiplier;
        public float BounceImpulse => bounceImpulse;

        private readonly List<int> _tileShuffle = new List<int>(TileGridNetworked.MaxTiles);
        private readonly LineRenderer[] _tileRings = new LineRenderer[TileGridNetworked.MaxTiles];
        private readonly ParticleSystem[] _tileSpirals = new ParticleSystem[TileGridNetworked.MaxTiles];
        private TileGridNetworked _tileGrid;
        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private Material _runtimeRingMaterial;
        private bool _warnedMissingSpiralPrefab;
        private bool _warnedMissingBouncePrefab;

        public override void Spawned()
        {
            Instance = this;
            ResolveReferences();

            if (_gameManager != null)
                _gameManager.OnMatchStateChanged += HandleMatchStateChanged;
            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            if (Object.HasStateAuthority)
            {
                IsTrampolineMapActive = IsTrampolineThemeActive();
                ClearTrampolineTiles();
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_gameManager != null)
                _gameManager.OnMatchStateChanged -= HandleMatchStateChanged;
            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;

            DestroyTileVisuals();
            if (_runtimeRingMaterial != null)
            {
                Destroy(_runtimeRingMaterial);
                _runtimeRingMaterial = null;
            }
            if (Instance == this) Instance = null;
        }

        public override void Render()
        {
            ResolveReferences();
            SyncTileVisuals();
        }

        public void BeginRound()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;

            ResolveReferences();
            if (!IsTrampolineThemeActive())
            {
                IsTrampolineMapActive = false;
                ClearTrampolineTiles();
                return;
            }

            if (_tileGrid == null || _tileGrid.Tiles.Count < TileGridNetworked.MaxTiles)
            {
                Debug.LogError("[TrampolineMapMechanic] No se encontraron las 64 baldosas del tablero.", this);
                IsTrampolineMapActive = true;
                ClearTrampolineTiles();
                return;
            }

            IsTrampolineMapActive = true;
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
                TrampolineTileStates.Set(i, false);

            _tileShuffle.Clear();
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
            {
                if (_tileGrid.Tiles[i] != null && _tileGrid.Tiles[i].IsPhysicallyActive)
                    _tileShuffle.Add(i);
            }

            for (int i = _tileShuffle.Count - 1; i > 0; i--)
            {
                int swapIndex = UnityEngine.Random.Range(0, i + 1);
                (_tileShuffle[i], _tileShuffle[swapIndex]) =
                    (_tileShuffle[swapIndex], _tileShuffle[i]);
            }

            int trampolineCount = Mathf.CeilToInt(TileGridNetworked.MaxTiles * TileFraction);
            trampolineCount = Mathf.Min(trampolineCount, _tileShuffle.Count);
            for (int i = 0; i < trampolineCount; i++)
                TrampolineTileStates.Set(_tileShuffle[i], true);

            SyncTileVisuals();
        }

        public bool IsTrampolineTile(int tileIndex)
        {
            return IsTrampolineMapActive && tileIndex >= 0 &&
                   tileIndex < TileGridNetworked.MaxTiles && TrampolineTileStates[tileIndex];
        }

        public bool TryGetTrampolineTileIndex(Vector3 worldPosition, out int tileIndex)
        {
            tileIndex = -1;
            if (!IsTrampolineMapActive || _tileGrid == null)
                return false;

            TileController tile = _tileGrid.GetTileAtPosition(worldPosition);
            if (tile == null || !IsTrampolineTile(tile.TileIndex))
                return false;

            tileIndex = tile.TileIndex;
            return true;
        }

        public void PlayBounceFeedback(Vector3 position)
        {
            if (bounceParticlesPrefab != null)
            {
                ParticleSystem particles = Instantiate(
                    bounceParticlesPrefab, position, Quaternion.identity);
                particles.Play(true);
                Destroy(particles.gameObject, 1.5f);
            }
            else if (!_warnedMissingBouncePrefab)
            {
                Debug.LogError("[TrampolineMapMechanic] Asigna bounceParticlesPrefab usando el generador del Mapa 05.", this);
                _warnedMissingBouncePrefab = true;
            }

            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager != null)
                audioManager.PlayTrampolineBounce();
            else
                Debug.LogError("[TrampolineMapMechanic] No se encontró AudioManager para reproducir el rebote.", this);
        }

        private void SyncTileVisuals()
        {
            if (_tileGrid == null) return;

            EnsureRingMaterial();
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
            {
                bool shouldShow = IsTrampolineMapActive &&
                                  i < _tileGrid.Tiles.Count &&
                                  _tileGrid.Tiles[i] != null &&
                                  _tileGrid.Tiles[i].IsPhysicallyActive &&
                                  TrampolineTileStates[i];

                if (!shouldShow)
                {
                    DestroyTileVisual(i);
                    continue;
                }

                EnsureTileVisual(i);
                UpdateRingVisual(i);
            }
        }

        private void EnsureRingMaterial()
        {
            if (trampolineRingMaterial != null || _runtimeRingMaterial != null)
                return;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null)
            {
                Debug.LogError("[TrampolineMapMechanic] No se encontró un shader Unlit para los anillos.", this);
                return;
            }

            _runtimeRingMaterial = new Material(shader) { name = "Runtime Trampoline Ring" };
            if (_runtimeRingMaterial.HasProperty("_BaseColor"))
                _runtimeRingMaterial.SetColor("_BaseColor", ringColor);
            else if (_runtimeRingMaterial.HasProperty("_Color"))
                _runtimeRingMaterial.SetColor("_Color", ringColor);
            if (_runtimeRingMaterial.HasProperty("_EmissionColor"))
            {
                _runtimeRingMaterial.SetColor("_EmissionColor", ringColor);
                _runtimeRingMaterial.EnableKeyword("_EMISSION");
            }
        }

        private void EnsureTileVisual(int tileIndex)
        {
            TileController tile = _tileGrid.Tiles[tileIndex];
            if (_tileRings[tileIndex] == null)
            {
                GameObject ringObject = new GameObject("Trampoline_Pulse_Ring");
                ringObject.transform.SetParent(tile.transform, false);
                ringObject.transform.localPosition = Vector3.up * 0.2f;

                LineRenderer ring = ringObject.AddComponent<LineRenderer>();
                ring.useWorldSpace = false;
                ring.loop = true;
                ring.positionCount = RingSegments;
                ring.startWidth = 0.075f;
                ring.endWidth = 0.075f;
                ring.numCapVertices = 2;
                ring.numCornerVertices = 2;
                ring.shadowCastingMode = ShadowCastingMode.Off;
                ring.receiveShadows = false;
                ring.sharedMaterial = trampolineRingMaterial != null
                    ? trampolineRingMaterial
                    : _runtimeRingMaterial;
                _tileRings[tileIndex] = ring;
            }

            if (_tileSpirals[tileIndex] == null && spiralParticlesPrefab != null)
            {
                ParticleSystem spiral = Instantiate(
                    spiralParticlesPrefab,
                    tile.transform.position + Vector3.up * 0.22f,
                    Quaternion.identity,
                    tile.transform);
                spiral.name = $"Trampoline_Spiral_{tileIndex}";
                spiral.Play(true);
                _tileSpirals[tileIndex] = spiral;
            }
            else if (_tileSpirals[tileIndex] == null && !_warnedMissingSpiralPrefab)
            {
                Debug.LogError("[TrampolineMapMechanic] Asigna spiralParticlesPrefab usando el generador del Mapa 05.", this);
                _warnedMissingSpiralPrefab = true;
            }
        }

        private void UpdateRingVisual(int tileIndex)
        {
            LineRenderer ring = _tileRings[tileIndex];
            if (ring == null) return;

            float pulse = 1f + Mathf.Sin(Time.time * RingPulseSpeed + tileIndex * 0.37f) * 0.1f;
            float radius = _tileGrid.TileSize * 0.34f * pulse;
            for (int point = 0; point < RingSegments; point++)
            {
                float angle = point * Mathf.PI * 2f / RingSegments;
                ring.SetPosition(point, new Vector3(
                    Mathf.Cos(angle) * radius,
                    0f,
                    Mathf.Sin(angle) * radius));
            }
            Color color = ringColor * (1f + 0.35f * Mathf.Sin(Time.time * RingPulseSpeed * 1.5f));
            ring.startColor = color;
            ring.endColor = color;
        }

        private void DestroyTileVisual(int tileIndex)
        {
            if (_tileRings[tileIndex] != null)
            {
                Destroy(_tileRings[tileIndex].gameObject);
                _tileRings[tileIndex] = null;
            }
            if (_tileSpirals[tileIndex] != null)
            {
                Destroy(_tileSpirals[tileIndex].gameObject);
                _tileSpirals[tileIndex] = null;
            }
        }

        private void DestroyTileVisuals()
        {
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
                DestroyTileVisual(i);
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority) return;

            IsTrampolineMapActive = theme != null &&
                                    theme.specialMechanic == MapMechanicType.Trampoline;
            ClearTrampolineTiles();

            if (IsTrampolineMapActive && _gameManager != null &&
                _gameManager.CurrentState != MatchState.WaitingForPlayers &&
                _gameManager.CurrentState != MatchState.GameOver)
                BeginRound();
        }

        private void HandleMatchStateChanged(MatchState state)
        {
            if (!Object.HasStateAuthority) return;

            if (state == MatchState.WaitingForPlayers || state == MatchState.GameOver)
            {
                IsTrampolineMapActive = IsTrampolineThemeActive();
                ClearTrampolineTiles();
            }
        }

        private void ClearTrampolineTiles()
        {
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
                TrampolineTileStates.Set(i, false);
            SyncTileVisuals();
        }

        private bool IsTrampolineThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ?? FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.Trampoline;
        }

        private void ResolveReferences()
        {
            if (_tileGrid == null)
                _tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (_gameManager == null)
                _gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            if (_mapManager == null)
                _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
        }
    }
}
