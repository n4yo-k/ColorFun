using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Grid;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class IceMapMechanic : NetworkBehaviour
    {
        [Header("Movimiento sobre hielo")]
        [SerializeField, Range(0.1f, 1f)] private float accelerationMultiplier = 0.7f;
        [SerializeField, Range(0.01f, 1f)] private float decelerationMultiplier = 0.18f;

        [Header("Efectos")]
        [SerializeField] private ParticleSystem runningFrostPrefab;
        [SerializeField] private AudioClip jumpChimeClip;

        [Networked] public NetworkBool IsIceMapActive { get; set; }

        public static IceMapMechanic Instance { get; private set; }

        private MapManager _mapManager;
        private TileGridNetworked _tileGrid;
        private TileGridNetworked _subscribedTileGrid;
        private ChangeDetector _changeDetector;
        private int _lastSyncedTileCount = -1;

        public override void Spawned()
        {
            Instance = this;
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            ResolveReferences();

            _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            bool iceActive = IsIceThemeActive();
            if (Object.HasStateAuthority)
                IsIceMapActive = iceActive;
            ApplyIceVisuals(iceActive);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;

            UnsubscribeFromTileGrid();
            if (Instance == this) Instance = null;
        }

        public override void Render()
        {
            bool refreshVisuals = false;
            if (_changeDetector != null)
            {
                foreach (string change in _changeDetector.DetectChanges(this))
                {
                    if (change == nameof(IsIceMapActive))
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
                ApplyIceVisuals(IsIceMapActive);
        }

        public void GetMovementMultipliers(out float acceleration, out float deceleration)
        {
            if (!IsIceMapActive)
            {
                acceleration = 1f;
                deceleration = 1f;
                return;
            }

            acceleration = accelerationMultiplier;
            deceleration = decelerationMultiplier;
        }

        public void PlayJumpFeedback()
        {
            if (!IsIceMapActive) return;

            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager != null)
                audioManager.PlayIceJump(jumpChimeClip);
        }

        public void PlayRunningFrost(Vector3 feetPosition)
        {
            if (!IsIceMapActive || runningFrostPrefab == null) return;

            ParticleSystem frost = Instantiate(runningFrostPrefab, feetPosition, Quaternion.identity);
            ParticleSystem.MainModule main = frost.main;
            main.playOnAwake = false;
            main.loop = false;
            main.stopAction = ParticleSystemStopAction.Destroy;
            frost.Play(true);
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            bool iceActive = theme != null && theme.specialMechanic == MapMechanicType.Ice;
            if (Object.HasStateAuthority)
                IsIceMapActive = iceActive;

            ApplyIceVisuals(iceActive);
        }

        private void HandleGridVisualsChanged(TileColorType color)
        {
            ApplyIceVisuals(IsIceMapActive);
        }

        private void HandleGridRestored()
        {
            ApplyIceVisuals(IsIceMapActive);
        }

        private bool IsIceThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ?? FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.Ice;
        }

        private void ApplyIceVisuals(bool iceActive)
        {
            ResolveReferences();
            if (_tileGrid == null) return;

            var tiles = _tileGrid.Tiles;
            _lastSyncedTileCount = tiles.Count;
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i] != null)
                    tiles[i].SetIceSurface(iceActive);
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
                _subscribedTileGrid.OnGridRestored += HandleGridRestored;
            }

            if (_mapManager == null)
                _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
        }

        private void UnsubscribeFromTileGrid()
        {
            if (_subscribedTileGrid == null) return;

            _subscribedTileGrid.OnSafeColorAnnounced -= HandleGridVisualsChanged;
            _subscribedTileGrid.OnGridRestored -= HandleGridRestored;
            _subscribedTileGrid = null;
        }
    }
}
