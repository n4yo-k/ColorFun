using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Player;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class LavaMapMechanic : NetworkBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Overheated Tiles")]
        [SerializeField, Range(0.01f, 1f)] private float overheatedTileFraction = 0.2f;
        [SerializeField, Min(0.1f)] private float warningDuration = 1.5f;
        [SerializeField, Min(0.1f)] private float exposureDuration = 1.5f;
        [SerializeField, Min(0f)] private float burnJumpImpulse = 9f;
        [SerializeField, ColorUsage(false, true)] private Color overheatEmissionColor =
            new Color(3.5f, 0.12f, 0.015f, 1f);

        [Header("Lava Feedback")]
        [SerializeField] private Renderer magmaFloorRenderer;
        [SerializeField] private ParticleSystem burnSmokePrefab;
        [SerializeField] private AudioClip burnSizzleClip;
        [SerializeField] private Color magmaEmissionColor = new Color(3.5f, 0.22f, 0.025f, 1f);
        [SerializeField, Min(0f)] private float magmaPulseAmount = 0.45f;
        [SerializeField, Min(0f)] private float magmaPulseSpeed = 1.8f;

        [Networked] public NetworkBool IsLavaMapActive { get; set; }
        [Networked] public NetworkBool IsOverheatWarningActive { get; set; }
        [Networked] public TickTimer WarningTimer { get; set; }

#if FUSION_WEAVER || PHOTON_FUSION
        [Networked, Capacity(TileGridNetworked.MaxTiles)]
        public NetworkArray<NetworkBool> OverheatedTileStates => default;
#else
        private readonly NetworkArray<NetworkBool> _overheatedTileStates =
            new NetworkArray<NetworkBool>(TileGridNetworked.MaxTiles);

        [Networked, Capacity(TileGridNetworked.MaxTiles)]
        public NetworkArray<NetworkBool> OverheatedTileStates => _overheatedTileStates;
#endif

        public static LavaMapMechanic Instance { get; private set; }
        public float ExposureDuration => exposureDuration;
        public float BurnJumpImpulse => burnJumpImpulse;

        private readonly List<int> _tileShuffle = new List<int>(TileGridNetworked.MaxTiles);
        private TileGridNetworked _tileGrid;
        private TileGridNetworked _subscribedTileGrid;
        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private ChangeDetector _changeDetector;
        private MaterialPropertyBlock _magmaPropertyBlock;
        private int _lastSyncedTileCount = -1;

        public override void Spawned()
        {
            Instance = this;
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            _magmaPropertyBlock = new MaterialPropertyBlock();
            ResolveReferences();

            if (_gameManager != null)
                _gameManager.OnMatchStateChanged += HandleMatchStateChanged;

            _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            if (Object.HasStateAuthority && !IsLavaThemeActive())
                ClearHeatState(false);

            SyncWarningVisuals();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_gameManager != null)
                _gameManager.OnMatchStateChanged -= HandleMatchStateChanged;

            if (_subscribedTileGrid != null)
            {
                _subscribedTileGrid.OnSafeColorAnnounced -= HandleGridVisualsChanged;
                _subscribedTileGrid.OnGridRestored -= HandleGridRestored;
            }

            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;

            if (Instance == this) Instance = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority || !IsLavaMapActive || !IsOverheatWarningActive)
                return;

            if (WarningTimer.Expired(Runner))
            {
                IsOverheatWarningActive = false;
                WarningTimer = TickTimer.None;
                SyncWarningVisuals();
            }
        }

        public override void Render()
        {
            if (_changeDetector == null) return;

            bool refreshWarningVisuals = false;
            foreach (string change in _changeDetector.DetectChanges(this))
            {
                if (change == nameof(OverheatedTileStates) ||
                    change == nameof(IsOverheatWarningActive) ||
                    change == nameof(IsLavaMapActive))
                {
                    refreshWarningVisuals = true;
                }
            }

            ResolveReferences();
            if (_tileGrid != null && _tileGrid.Tiles.Count != _lastSyncedTileCount)
                refreshWarningVisuals = true;

            if (refreshWarningVisuals)
                SyncWarningVisuals();
        }

        protected override void Update()
        {
            base.Update();

            MapThemeData theme = (MapManager.Instance ?? FindAnyObjectByType<MapManager>())?.CurrentTheme;
            if (magmaFloorRenderer == null || theme == null ||
                theme.specialMechanic != MapMechanicType.Lava)
            {
                return;
            }

            if (_magmaPropertyBlock == null)
                _magmaPropertyBlock = new MaterialPropertyBlock();

            float pulse = 1f + Mathf.Sin(Time.time * magmaPulseSpeed) * magmaPulseAmount;
            magmaFloorRenderer.GetPropertyBlock(_magmaPropertyBlock);
            _magmaPropertyBlock.SetColor(EmissionColorId, magmaEmissionColor * pulse);
            magmaFloorRenderer.SetPropertyBlock(_magmaPropertyBlock);
        }

        public void BeginRound()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;

            ResolveReferences();
            if (!IsLavaThemeActive())
            {
                ClearHeatState(false);
                return;
            }

            if (_tileGrid == null || _tileGrid.Tiles.Count < TileGridNetworked.MaxTiles)
            {
                Debug.LogError("[LavaMapMechanic] No se encontraron las 64 baldosas del tablero.", this);
                ClearHeatState(true);
                return;
            }

            IsLavaMapActive = true;
            IsOverheatWarningActive = true;
            WarningTimer = TickTimer.CreateFromSeconds(Runner, warningDuration);

            _tileShuffle.Clear();
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
            {
                OverheatedTileStates.Set(i, false);
                _tileShuffle.Add(i);
            }

            for (int i = _tileShuffle.Count - 1; i > 0; i--)
            {
                int swapIndex = UnityEngine.Random.Range(0, i + 1);
                (_tileShuffle[i], _tileShuffle[swapIndex]) =
                    (_tileShuffle[swapIndex], _tileShuffle[i]);
            }

            int overheatedCount = Mathf.Clamp(
                Mathf.RoundToInt(TileGridNetworked.MaxTiles * overheatedTileFraction),
                1,
                TileGridNetworked.MaxTiles);

            for (int i = 0; i < overheatedCount; i++)
                OverheatedTileStates.Set(_tileShuffle[i], true);

            SyncWarningVisuals();
        }

        public bool IsTileOverheated(int tileIndex)
        {
            return IsLavaMapActive && tileIndex >= 0 &&
                   tileIndex < TileGridNetworked.MaxTiles && OverheatedTileStates[tileIndex];
        }

        public bool TryGetOverheatedTileIndex(Vector3 worldPosition, out int tileIndex)
        {
            tileIndex = -1;
            if (!IsLavaMapActive || _tileGrid == null) return false;

            TileController tile = _tileGrid.GetTileAtPosition(worldPosition);
            if (tile == null || !IsTileOverheated(tile.TileIndex)) return false;

            tileIndex = tile.TileIndex;
            return true;
        }

        public void PlayBurnFeedback(Vector3 feetPosition)
        {
            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager != null)
                audioManager.PlayLavaSizzle(burnSizzleClip);

            if (burnSmokePrefab == null)
            {
                Debug.LogWarning("[LavaMapMechanic] Asigna el prefab ParticleSystem burnSmokePrefab para el humo de quemadura.", this);
                return;
            }

            ParticleSystem smoke = Instantiate(burnSmokePrefab, feetPosition, Quaternion.identity);
            ParticleSystem.MainModule main = smoke.main;
            main.playOnAwake = false;
            main.loop = false;
            main.stopAction = ParticleSystemStopAction.Destroy;
            smoke.Play(true);
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority) return;

            if (theme == null || theme.specialMechanic != MapMechanicType.Lava)
            {
                ClearHeatState(false);
                return;
            }

            IsLavaMapActive = true;
            ClearOverheatedTiles();
            if (_gameManager != null &&
                (_gameManager.CurrentState == MatchState.Telegraphing ||
                 _gameManager.CurrentState == MatchState.Scramble))
            {
                BeginRound();
            }
        }

        private void HandleMatchStateChanged(MatchState state)
        {
            if (state == MatchState.WaitingForPlayers || state == MatchState.GameOver)
            {
                if (Object != null && Object.IsValid && Object.HasStateAuthority)
                    ClearHeatState(IsLavaThemeActive());
            }
        }

        private bool IsLavaThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ?? FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.Lava;
        }

        private void ClearHeatState(bool keepMapActive)
        {
            IsLavaMapActive = keepMapActive;
            IsOverheatWarningActive = false;
            WarningTimer = TickTimer.None;
            ClearOverheatedTiles();
        }

        private void ClearOverheatedTiles()
        {
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
                OverheatedTileStates.Set(i, false);
            SyncWarningVisuals();
        }

        private void SyncWarningVisuals()
        {
            ResolveReferences();
            if (_tileGrid == null) return;

            IReadOnlyList<TileController> tiles = _tileGrid.Tiles;
            _lastSyncedTileCount = tiles.Count;
            for (int i = 0; i < tiles.Count && i < TileGridNetworked.MaxTiles; i++)
            {
                TileController tile = tiles[i];
                if (tile == null) continue;

                bool showWarning = IsLavaMapActive && IsOverheatWarningActive &&
                                   OverheatedTileStates[i];
                tile.SetLavaOverheatWarning(showWarning, overheatEmissionColor);
            }
        }

        private void ResolveReferences()
        {
            if (_tileGrid == null)
                _tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (_tileGrid != null && _subscribedTileGrid != _tileGrid)
            {
                if (_subscribedTileGrid != null)
                {
                    _subscribedTileGrid.OnSafeColorAnnounced -= HandleGridVisualsChanged;
                    _subscribedTileGrid.OnGridRestored -= HandleGridRestored;
                }

                _subscribedTileGrid = _tileGrid;
                _subscribedTileGrid.OnSafeColorAnnounced += HandleGridVisualsChanged;
                _subscribedTileGrid.OnGridRestored += HandleGridRestored;
            }
            if (_gameManager == null)
                _gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            if (_mapManager == null)
                _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
        }

        private void HandleGridVisualsChanged(TileColorType color)
        {
            SyncWarningVisuals();
        }

        private void HandleGridRestored()
        {
            SyncWarningVisuals();
        }
    }
}
