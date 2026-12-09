using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Networking;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class AcidMapMechanic : NetworkBehaviour
    {
        [SerializeField] private ParticleSystem acidPuddlePrefab;

        [Networked] public NetworkBool IsAcidMapActive { get; set; }

#if FUSION_WEAVER || PHOTON_FUSION
        [Networked, Capacity(TileGridNetworked.MaxTiles)]
        public NetworkArray<NetworkBool> AcidTileStates => default;
#else
        private readonly NetworkArray<NetworkBool> _acidTileStates =
            new NetworkArray<NetworkBool>(TileGridNetworked.MaxTiles);

        [Networked, Capacity(TileGridNetworked.MaxTiles)]
        public NetworkArray<NetworkBool> AcidTileStates => _acidTileStates;
#endif

        public const float MovementSpeedMultiplier = 0.55f;
        public static AcidMapMechanic Instance { get; private set; }

        private readonly List<int> _tileShuffle = new List<int>(TileGridNetworked.MaxTiles);
        private readonly GameObject[] _puddleInstances = new GameObject[TileGridNetworked.MaxTiles];
        private TileGridNetworked _tileGrid;
        private TileGridNetworked _subscribedTileGrid;
        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private ChangeDetector _changeDetector;
        private int _lastSyncedTileCount = -1;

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
                IsAcidMapActive = IsAcidThemeActive();
                ClearAcidTiles();
            }

            SyncPuddleVisuals();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_gameManager != null)
                _gameManager.OnMatchStateChanged -= HandleMatchStateChanged;
            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;

            UnsubscribeFromTileGrid();
            DestroyPuddleInstances();
            if (Instance == this) Instance = null;
        }

        public override void Render()
        {
            bool refreshVisuals = false;
            if (_changeDetector != null)
            {
                foreach (string change in _changeDetector.DetectChanges(this))
                {
                    if (change == nameof(AcidTileStates) ||
                        change == nameof(IsAcidMapActive))
                    {
                        refreshVisuals = true;
                        break;
                    }
                }
            }

            ResolveReferences();
            if (_tileGrid != null && _tileGrid.Tiles.Count != _lastSyncedTileCount)
                refreshVisuals = true;

            if (refreshVisuals)
                SyncPuddleVisuals();
        }

        public void BeginRound()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;

            ResolveReferences();
            if (!IsAcidThemeActive())
            {
                IsAcidMapActive = false;
                ClearAcidTiles();
                return;
            }

            if (acidPuddlePrefab == null)
                Debug.LogError("[AcidMapMechanic] Asigna acidPuddlePrefab con el menú ColorFun/Maps/Build Map 03 - Acid.", this);

            if (_tileGrid == null || _tileGrid.Tiles.Count < TileGridNetworked.MaxTiles)
            {
                Debug.LogError("[AcidMapMechanic] No se encontraron las 64 baldosas del tablero.", this);
                IsAcidMapActive = true;
                ClearAcidTiles();
                return;
            }

            IsAcidMapActive = true;
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
                AcidTileStates.Set(i, false);

            _tileShuffle.Clear();
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
                _tileShuffle.Add(i);

            for (int i = _tileShuffle.Count - 1; i > 0; i--)
            {
                int swapIndex = UnityEngine.Random.Range(0, i + 1);
                (_tileShuffle[i], _tileShuffle[swapIndex]) =
                    (_tileShuffle[swapIndex], _tileShuffle[i]);
            }

            int acidTileCount = Mathf.CeilToInt(TileGridNetworked.MaxTiles * 0.25f);
            for (int i = 0; i < acidTileCount; i++)
                AcidTileStates.Set(_tileShuffle[i], true);

            SyncPuddleVisuals();
        }

        public bool IsTileAcid(int tileIndex)
        {
            return IsAcidMapActive && tileIndex >= 0 &&
                   tileIndex < TileGridNetworked.MaxTiles && AcidTileStates[tileIndex];
        }

        public bool TryGetAcidTileIndex(Vector3 worldPosition, out int tileIndex)
        {
            tileIndex = -1;
            if (!IsAcidMapActive || _tileGrid == null) return false;

            TileController tile = _tileGrid.GetTileAtPosition(worldPosition);
            if (tile == null || !IsTileAcid(tile.TileIndex)) return false;

            tileIndex = tile.TileIndex;
            return true;
        }

        public void PlayEntryFeedback()
        {
            if (!IsAcidMapActive) return;

            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager != null)
                audioManager.PlayAcidBubble();
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority) return;

            bool acidActive = theme != null && theme.specialMechanic == MapMechanicType.Acid;
            IsAcidMapActive = acidActive;
            ClearAcidTiles();

            if (acidActive && _gameManager != null &&
                (_gameManager.CurrentState == MatchState.Telegraphing ||
                 _gameManager.CurrentState == MatchState.Scramble))
            {
                BeginRound();
            }
        }

        private void HandleMatchStateChanged(MatchState state)
        {
            if (state != MatchState.WaitingForPlayers && state != MatchState.GameOver)
                return;
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;

            IsAcidMapActive = IsAcidThemeActive();
            ClearAcidTiles();
        }

        private void HandleGridCollapsed()
        {
            if (Object.HasStateAuthority)
                ClearAcidTiles();
            else
                SyncPuddleVisuals();
        }

        private void HandleGridVisualsChanged(TileColorType color)
        {
            SyncPuddleVisuals();
        }

        private void HandleGridRestored()
        {
            SyncPuddleVisuals();
        }

        private bool IsAcidThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ?? FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.Acid;
        }

        private void ClearAcidTiles()
        {
            for (int i = 0; i < TileGridNetworked.MaxTiles; i++)
                AcidTileStates.Set(i, false);
            SyncPuddleVisuals();
        }

        private void SyncPuddleVisuals()
        {
            ResolveReferences();
            if (_tileGrid == null) return;

            var tiles = _tileGrid.Tiles;
            _lastSyncedTileCount = tiles.Count;
            for (int i = 0; i < _puddleInstances.Length; i++)
            {
                bool shouldShow = IsAcidMapActive && i < tiles.Count &&
                                  tiles[i] != null && tiles[i].IsPhysicallyActive &&
                                  AcidTileStates[i];

                if (shouldShow && _puddleInstances[i] == null && acidPuddlePrefab != null)
                {
                    TileController tile = tiles[i];
                    ParticleSystem puddle = Instantiate(
                        acidPuddlePrefab,
                        tile.transform.position + Vector3.up * 0.32f,
                        tile.transform.rotation,
                        tile.transform);
                    puddle.name = $"AcidPuddle_{i}";
                    puddle.Play(true);
                    _puddleInstances[i] = puddle.gameObject;
                }
                else if (!shouldShow && _puddleInstances[i] != null)
                {
                    Destroy(_puddleInstances[i]);
                    _puddleInstances[i] = null;
                }
            }
        }

        private void DestroyPuddleInstances()
        {
            for (int i = 0; i < _puddleInstances.Length; i++)
            {
                if (_puddleInstances[i] == null) continue;
                Destroy(_puddleInstances[i]);
                _puddleInstances[i] = null;
            }
        }

        private void ResolveReferences()
        {
            if (_tileGrid == null)
                _tileGrid = FindAnyObjectByType<TileGridNetworked>();

            if (_tileGrid != null && _subscribedTileGrid != _tileGrid)
            {
                UnsubscribeFromTileGrid();
                _subscribedTileGrid = _tileGrid;
                _subscribedTileGrid.OnSafeColorAnnounced += HandleGridVisualsChanged;
                _subscribedTileGrid.OnGridCollapsed += HandleGridCollapsed;
                _subscribedTileGrid.OnGridRestored += HandleGridRestored;
            }

            if (_gameManager == null)
                _gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            if (_mapManager == null)
                _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
        }

        private void UnsubscribeFromTileGrid()
        {
            if (_subscribedTileGrid == null) return;

            _subscribedTileGrid.OnSafeColorAnnounced -= HandleGridVisualsChanged;
            _subscribedTileGrid.OnGridCollapsed -= HandleGridCollapsed;
            _subscribedTileGrid.OnGridRestored -= HandleGridRestored;
            _subscribedTileGrid = null;
        }
    }
}
