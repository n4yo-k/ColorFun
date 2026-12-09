using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Player;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class ElectricMapMechanic : NetworkBehaviour
    {
        private const int BeamCount = 4;
        private const int PointCount = 7;
        private const byte IdlePhase = 0;
        private const byte WarningPhase = 1;
        private const byte ActivePhase = 2;
        private const float CycleInterval = 5f;
        private const float WarningDuration = 1.2f;
        private const float ActiveDuration = 2f;
        private const float RestDuration = CycleInterval - WarningDuration - ActiveDuration;

        [Header("Electric Arcs")]
        [SerializeField] private Material electricArcMaterial;
        [SerializeField] private ParticleSystem shockSparkPrefab;
        [SerializeField, Min(0.1f)] private float arcHeight = 1.05f;
        [SerializeField, Min(0.05f)] private float arcWidth = 0.17f;
        [SerializeField, Min(0.05f)] private float shockRadius = 0.32f;
        [SerializeField, Min(0.1f)] private float shockStunDuration = 1f;
        [SerializeField, ColorUsage(false, true)] private Color arcColor =
            new Color(0.12f, 0.72f, 1f, 1f) * 2.5f;

        [Networked] public NetworkBool IsElectricMapActive { get; set; }
        [Networked] private byte CurrentPhase { get; set; }
        [Networked] private int CycleCounter { get; set; }
        [Networked] private TickTimer PhaseTimer { get; set; }

#if FUSION_WEAVER || PHOTON_FUSION
        [Networked, Capacity(BeamCount * 2)]
        public NetworkArray<int> BeamTileIndices => default;
#else
        private readonly NetworkArray<int> _beamTileIndices = new NetworkArray<int>(BeamCount * 2);

        [Networked, Capacity(BeamCount * 2)]
        public NetworkArray<int> BeamTileIndices => _beamTileIndices;
#endif

        public static ElectricMapMechanic Instance { get; private set; }

        private readonly List<int> _availableTiles = new List<int>(TileGridNetworked.MaxTiles);
        private readonly List<int> _nearbyTiles = new List<int>(TileGridNetworked.MaxTiles);
        private readonly Vector3[,] _baseBeamPoints = new Vector3[BeamCount, PointCount];
        private readonly LineRenderer[] _lineRenderers = new LineRenderer[BeamCount];
        private readonly Light[] _beamLights = new Light[BeamCount];
        private TileGridNetworked _tileGrid;
        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private ChangeDetector _changeDetector;
        private Material _runtimeArcMaterial;
        private int _lastVisualCycle = int.MinValue;
        private byte _lastVisualPhase = byte.MaxValue;
        private bool _warnedMissingShockPrefab;

        public override void Spawned()
        {
            Instance = this;
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            ResolveReferences();

            if (_gameManager != null)
                _gameManager.OnMatchStateChanged += HandleMatchStateChanged;
            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            if (Object.HasStateAuthority)
            {
                IsElectricMapActive = IsElectricThemeActive();
                ResetCycleState();
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_gameManager != null)
                _gameManager.OnMatchStateChanged -= HandleMatchStateChanged;
            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;

            DestroyBeamVisuals();
            if (_runtimeArcMaterial != null)
            {
                Destroy(_runtimeArcMaterial);
                _runtimeArcMaterial = null;
            }
            if (Instance == this) Instance = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority) return;

            ResolveReferences();
            if (!IsElectricMapActive || !IsMatchInProgress())
            {
                if (CurrentPhase != IdlePhase || PhaseTimer.IsRunning)
                    ResetCycleState();
                return;
            }

            if (CurrentPhase == IdlePhase && !PhaseTimer.IsRunning)
            {
                PhaseTimer = TickTimer.CreateFromSeconds(Runner, CycleInterval);
                return;
            }

            if (CurrentPhase == ActivePhase)
                CheckPlayersAgainstArcs();

            if (!PhaseTimer.Expired(Runner)) return;

            switch (CurrentPhase)
            {
                case IdlePhase:
                    StartElectricCycle();
                    break;
                case WarningPhase:
                    CurrentPhase = ActivePhase;
                    PhaseTimer = TickTimer.CreateFromSeconds(Runner, ActiveDuration);
                    break;
                case ActivePhase:
                    CurrentPhase = IdlePhase;
                    PhaseTimer = TickTimer.CreateFromSeconds(Runner, RestDuration);
                    break;
            }
        }

        public override void Render()
        {
            if (_changeDetector != null)
            {
                foreach (string change in _changeDetector.DetectChanges(this))
                {
                    if (change == nameof(BeamTileIndices) ||
                        change == nameof(CurrentPhase) ||
                        change == nameof(CycleCounter) ||
                        change == nameof(IsElectricMapActive))
                    {
                        _lastVisualCycle = int.MinValue;
                        break;
                    }
                }
            }

            ResolveReferences();
            SyncBeamVisuals();
        }

        public void BeginRound()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;

            ResolveReferences();
            IsElectricMapActive = IsElectricThemeActive();
            if (!IsElectricMapActive)
            {
                ResetCycleState();
                return;
            }

            if (IsMatchInProgress() && CurrentPhase == IdlePhase && !PhaseTimer.IsRunning)
                PhaseTimer = TickTimer.CreateFromSeconds(Runner, CycleInterval);
        }

        public void PlayShockFeedback(Vector3 position)
        {
            if (shockSparkPrefab != null)
            {
                ParticleSystem sparks = Instantiate(shockSparkPrefab, position, Quaternion.identity);
                sparks.Play(true);
                Destroy(sparks.gameObject, 1.5f);
            }
            else if (!_warnedMissingShockPrefab)
            {
                Debug.LogError("[ElectricMapMechanic] Asigna shockSparkPrefab con ColorFun/Maps/Build Map 04 - Electric.", this);
                _warnedMissingShockPrefab = true;
            }

            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager != null)
                audioManager.PlayMapCue(MapMechanicType.ElectricMesh);
            else
                Debug.LogError("[ElectricMapMechanic] No se encontró AudioManager para reproducir la descarga.", this);
        }

        private void StartElectricCycle()
        {
            if (_tileGrid == null || _tileGrid.Tiles.Count < TileGridNetworked.MaxTiles)
            {
                Debug.LogError("[ElectricMapMechanic] No se encontraron las 64 baldosas del tablero.", this);
                PhaseTimer = TickTimer.CreateFromSeconds(Runner, CycleInterval);
                return;
            }

            if (!SelectFourNearbyPairs())
            {
                Debug.LogWarning("[ElectricMapMechanic] No hay suficientes baldosas activas para crear cuatro arcos.", this);
                PhaseTimer = TickTimer.CreateFromSeconds(Runner, CycleInterval);
                return;
            }

            CycleCounter++;
            CacheBaseBeamPoints();
            CurrentPhase = WarningPhase;
            PhaseTimer = TickTimer.CreateFromSeconds(Runner, WarningDuration);
        }

        private bool SelectFourNearbyPairs()
        {
            _availableTiles.Clear();
            for (int i = 0; i < _tileGrid.Tiles.Count && i < TileGridNetworked.MaxTiles; i++)
            {
                TileController tile = _tileGrid.Tiles[i];
                if (tile != null && tile.IsPhysicallyActive)
                    _availableTiles.Add(i);
            }

            if (_availableTiles.Count < BeamCount * 2)
                return false;

            float maxPairDistance = _tileGrid.TileSize * 1.35f;
            float maxPairDistanceSqr = maxPairDistance * maxPairDistance;

            for (int beam = 0; beam < BeamCount; beam++)
            {
                int firstPosition = UnityEngine.Random.Range(0, _availableTiles.Count);
                int firstIndex = _availableTiles[firstPosition];
                _availableTiles.RemoveAt(firstPosition);

                _nearbyTiles.Clear();
                int nearestIndex = -1;
                float nearestDistanceSqr = float.MaxValue;
                Vector3 firstPositionWorld = _tileGrid.Tiles[firstIndex].transform.position;

                for (int i = 0; i < _availableTiles.Count; i++)
                {
                    int candidateIndex = _availableTiles[i];
                    Vector3 delta = _tileGrid.Tiles[candidateIndex].transform.position - firstPositionWorld;
                    delta.y = 0f;
                    float distanceSqr = delta.sqrMagnitude;
                    if (distanceSqr < nearestDistanceSqr)
                    {
                        nearestDistanceSqr = distanceSqr;
                        nearestIndex = candidateIndex;
                    }
                    if (distanceSqr <= maxPairDistanceSqr)
                        _nearbyTiles.Add(candidateIndex);
                }

                if (_nearbyTiles.Count == 0)
                {
                    if (nearestIndex < 0) return false;
                    _nearbyTiles.Add(nearestIndex);
                }

                int secondPosition = UnityEngine.Random.Range(0, _nearbyTiles.Count);
                int secondIndex = _nearbyTiles[secondPosition];
                _availableTiles.Remove(secondIndex);

                BeamTileIndices.Set(beam * 2, firstIndex);
                BeamTileIndices.Set(beam * 2 + 1, secondIndex);
            }

            return true;
        }

        private void CheckPlayersAgainstArcs()
        {
            if (_gameManager == null || _tileGrid == null) return;

            for (int playerIndex = 0; playerIndex < GameManagerNetworked.MaxPlayers; playerIndex++)
            {
                PlayerRef playerRef = _gameManager.ConnectedPlayers[playerIndex];
                if (!playerRef.IsValid) continue;

                if (!Runner.TryGetPlayerObject(playerRef, out NetworkObject playerObject) ||
                    playerObject == null)
                    continue;

                PlayerNetworkController player = playerObject.GetComponent<PlayerNetworkController>();
                if (player == null || !player.IsAlive || player.IsInLobby) continue;
                if (!IsPlayerTouchingArc(player)) continue;

                player.ApplyElectricShock(CycleCounter, shockStunDuration);
            }
        }

        private bool IsPlayerTouchingArc(PlayerNetworkController player)
        {
            CharacterController characterController = player.GetComponent<CharacterController>();
            Vector3 playerCenter = characterController != null
                ? characterController.bounds.center
                : player.transform.position + Vector3.up * 0.9f;
            float contactDistance = shockRadius +
                                    (characterController != null ? characterController.radius : 0.4f);
            float contactDistanceSqr = contactDistance * contactDistance;

            for (int beam = 0; beam < BeamCount; beam++)
            {
                for (int point = 0; point < PointCount - 1; point++)
                {
                    Vector3 start = _baseBeamPoints[beam, point];
                    Vector3 end = _baseBeamPoints[beam, point + 1];
                    if (DistanceToSegmentSqr(playerCenter, start, end) <= contactDistanceSqr)
                        return true;
                }
            }

            return false;
        }

        private static float DistanceToSegmentSqr(Vector3 point, Vector3 start, Vector3 end)
        {
            Vector3 segment = end - start;
            float segmentLengthSqr = segment.sqrMagnitude;
            if (segmentLengthSqr <= 0.0001f)
                return (point - start).sqrMagnitude;

            float t = Mathf.Clamp01(Vector3.Dot(point - start, segment) / segmentLengthSqr);
            Vector3 closest = start + segment * t;
            return (point - closest).sqrMagnitude;
        }

        private void CacheBaseBeamPoints()
        {
            if (_tileGrid == null) return;

            for (int beam = 0; beam < BeamCount; beam++)
            {
                int firstIndex = BeamTileIndices[beam * 2];
                int secondIndex = BeamTileIndices[beam * 2 + 1];
                if (firstIndex < 0 || secondIndex < 0 ||
                    firstIndex >= _tileGrid.Tiles.Count || secondIndex >= _tileGrid.Tiles.Count)
                    continue;

                TileController firstTile = _tileGrid.Tiles[firstIndex];
                TileController secondTile = _tileGrid.Tiles[secondIndex];
                if (firstTile == null || secondTile == null) continue;

                Vector3 start = firstTile.transform.position + Vector3.up * arcHeight;
                Vector3 end = secondTile.transform.position + Vector3.up * arcHeight;
                Vector3 lateral = Vector3.Cross((end - start).normalized, Vector3.up).normalized;
                if (lateral.sqrMagnitude < 0.01f) lateral = Vector3.right;
                var random = new System.Random(unchecked(CycleCounter * 486187739 + beam * 16777619));

                for (int point = 0; point < PointCount; point++)
                {
                    float t = point / (float)(PointCount - 1);
                    Vector3 position = Vector3.Lerp(start, end, t);
                    if (point > 0 && point < PointCount - 1)
                    {
                        float envelope = Mathf.Sin(t * Mathf.PI);
                        float lateralOffset = ((float)random.NextDouble() * 2f - 1f) * 0.58f;
                        float verticalOffset = ((float)random.NextDouble() * 2f - 1f) * 0.34f;
                        position += lateral * (lateralOffset * envelope);
                        position += Vector3.up * (0.32f * envelope + verticalOffset * envelope);
                    }
                    _baseBeamPoints[beam, point] = position;
                }
            }
        }

        private void SyncBeamVisuals()
        {
            EnsureBeamVisuals();
            if (_lineRenderers[0] == null) return;

            bool visible = IsElectricMapActive &&
                           (CurrentPhase == WarningPhase || CurrentPhase == ActivePhase);
            if (!visible || _tileGrid == null)
            {
                SetBeamVisualsActive(false);
                _lastVisualPhase = CurrentPhase;
                return;
            }

            if (_lastVisualCycle != CycleCounter || _lastVisualPhase == byte.MaxValue)
            {
                CacheBaseBeamPoints();
                _lastVisualCycle = CycleCounter;
            }

            bool active = CurrentPhase == ActivePhase;
            float elapsed = Time.time;
            for (int beam = 0; beam < BeamCount; beam++)
            {
                LineRenderer line = _lineRenderers[beam];
                if (line == null) continue;

                line.enabled = true;
                line.startWidth = active ? arcWidth : 0.045f;
                line.endWidth = active ? arcWidth : 0.045f;
                Color color = active ? arcColor : new Color(0.42f, 0.78f, 1f, 0.62f);
                line.startColor = color;
                line.endColor = color;

                for (int point = 0; point < PointCount; point++)
                {
                    Vector3 position = _baseBeamPoints[beam, point];
                    if (active && point > 0 && point < PointCount - 1)
                    {
                        float jitter = elapsed * 31f + beam * 4.7f + point * 2.9f;
                        position += Vector3.up * (Mathf.Sin(jitter) * 0.055f);
                        position += Vector3.right * (Mathf.Cos(jitter * 1.31f) * 0.045f);
                    }
                    line.SetPosition(point, position);
                }

                Light beamLight = _beamLights[beam];
                if (beamLight != null)
                {
                    beamLight.enabled = active;
                    if (active)
                    {
                        beamLight.transform.position = _baseBeamPoints[beam, PointCount / 2];
                        beamLight.intensity = 2.8f + Mathf.Abs(Mathf.Sin(elapsed * 37f + beam)) * 1.8f;
                    }
                }
            }

            _lastVisualPhase = CurrentPhase;
        }

        private void EnsureBeamVisuals()
        {
            if (electricArcMaterial == null && _runtimeArcMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                if (shader == null)
                {
                    Debug.LogError("[ElectricMapMechanic] No se encontró un shader Unlit para los arcos eléctricos.", this);
                    return;
                }

                _runtimeArcMaterial = new Material(shader) { name = "Runtime Electric Arc" };
                SetMaterialColor(_runtimeArcMaterial, arcColor);
            }

            Material lineMaterial = electricArcMaterial != null ? electricArcMaterial : _runtimeArcMaterial;
            for (int beam = 0; beam < BeamCount; beam++)
            {
                if (_lineRenderers[beam] != null) continue;

                GameObject beamObject = new GameObject($"Electric_Arc_{beam + 1}");
                beamObject.transform.SetParent(transform, false);
                LineRenderer line = beamObject.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = PointCount;
                line.startWidth = 0.045f;
                line.endWidth = 0.045f;
                line.numCapVertices = 2;
                line.numCornerVertices = 2;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.sharedMaterial = lineMaterial;
                line.enabled = false;
                _lineRenderers[beam] = line;

                GameObject lightObject = new GameObject($"Electric_Arc_Light_{beam + 1}");
                lightObject.transform.SetParent(beamObject.transform, false);
                Light pointLight = lightObject.AddComponent<Light>();
                pointLight.type = LightType.Point;
                pointLight.color = new Color(0.08f, 0.48f, 1f);
                pointLight.range = 4.2f;
                pointLight.intensity = 0f;
                pointLight.enabled = false;
                _beamLights[beam] = pointLight;
            }
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", color);
                material.EnableKeyword("_EMISSION");
            }
        }

        private void SetBeamVisualsActive(bool active)
        {
            for (int i = 0; i < BeamCount; i++)
            {
                if (_lineRenderers[i] != null) _lineRenderers[i].enabled = active;
                if (_beamLights[i] != null) _beamLights[i].enabled = active;
            }
        }

        private void DestroyBeamVisuals()
        {
            for (int i = 0; i < BeamCount; i++)
            {
                if (_lineRenderers[i] != null)
                {
                    Destroy(_lineRenderers[i].gameObject);
                    _lineRenderers[i] = null;
                    _beamLights[i] = null;
                }
            }
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority) return;

            IsElectricMapActive = theme != null &&
                                  theme.specialMechanic == MapMechanicType.ElectricMesh;
            ResetCycleState();
        }

        private void HandleMatchStateChanged(MatchState state)
        {
            if (!Object.HasStateAuthority) return;

            if (state == MatchState.WaitingForPlayers || state == MatchState.GameOver)
                ResetCycleState();
            else if (IsElectricMapActive && CurrentPhase == IdlePhase && !PhaseTimer.IsRunning)
                PhaseTimer = TickTimer.CreateFromSeconds(Runner, CycleInterval);
        }

        private void ResetCycleState()
        {
            CurrentPhase = IdlePhase;
            PhaseTimer = TickTimer.None;
            for (int i = 0; i < BeamCount * 2; i++)
                BeamTileIndices.Set(i, -1);
            _lastVisualCycle = int.MinValue;
        }

        private bool IsElectricThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ?? FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.ElectricMesh;
        }

        private bool IsMatchInProgress()
        {
            if (_gameManager == null) return false;
            return _gameManager.CurrentState != MatchState.WaitingForPlayers &&
                   _gameManager.CurrentState != MatchState.GameOver;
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
