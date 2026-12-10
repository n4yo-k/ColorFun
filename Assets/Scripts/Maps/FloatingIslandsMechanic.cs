using Fusion;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Networking;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class FloatingIslandsMechanic : NetworkBehaviour
    {
        [Header("Permanent Island Gaps")]
        [SerializeField, Range(0, TileGridNetworked.GridHeight - 1)] private int firstGapRow = 2;
        [SerializeField, Range(0, TileGridNetworked.GridHeight - 1)] private int secondGapRow = 5;

        [Header("Jump Wind Feedback")]
        [SerializeField] private ParticleSystem jumpWindParticlesPrefab;
        [SerializeField] private AudioClip jumpWindClip;
        [SerializeField] private AudioClip ambientClip;

        [Networked] public NetworkBool IsFloatingIslandsActive { get; set; }

        public static FloatingIslandsMechanic Instance { get; private set; }

        private TileGridNetworked _tileGrid;
        private MapManager _mapManager;
        private AudioManager _audioManager;
        private bool _ambientStateInitialized;
        private bool _lastAmbientActive;
        private bool _warnedMissingTileGrid;
        private bool _warnedMissingJumpParticles;
        private bool _warnedMissingAudioManager;

        public override void Spawned()
        {
            Instance = this;
            ResolveReferences();

            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            if (Object.HasStateAuthority)
            {
                IsFloatingIslandsActive = IsFloatingThemeActive();
                if (IsFloatingIslandsActive)
                    ApplyIslandGaps();
            }

            UpdateAmbientAudio();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;

            ResolveAudioManager();
            if (_audioManager != null)
                _audioManager.SetFloatingIslandsAmbient(false);

            if (Instance == this)
                Instance = null;
        }

        public override void Render()
        {
            ResolveReferences();
            UpdateAmbientAudio();
        }

        public void BeginRound()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;

            ResolveReferences();
            IsFloatingIslandsActive = IsFloatingThemeActive();
            if (IsFloatingIslandsActive)
                ApplyIslandGaps();
            else
                ClearIslandGaps();
        }

        public void PlayJumpFeedback(Vector3 position)
        {
            if (jumpWindParticlesPrefab != null)
            {
                ParticleSystem wind = Instantiate(
                    jumpWindParticlesPrefab, position, Quaternion.identity);
                wind.Play(true);
                Destroy(wind.gameObject, 1.5f);
            }
            else if (!_warnedMissingJumpParticles)
            {
                Debug.LogError("[FloatingIslandsMechanic] Asigna el prefab Floating_Islands_Jump_Wind desde el generador del Mapa 10.", this);
                _warnedMissingJumpParticles = true;
            }

            ResolveAudioManager();
            if (_audioManager != null)
                _audioManager.PlayFloatingIslandsJumpWind(jumpWindClip);
            else if (!_warnedMissingAudioManager)
            {
                Debug.LogError("[FloatingIslandsMechanic] Se necesita AudioManager para reproducir el viento del salto.", this);
                _warnedMissingAudioManager = true;
            }
        }

        private void ApplyIslandGaps()
        {
            if (_tileGrid == null)
                ResolveReferences();
            if (_tileGrid == null)
            {
                if (!_warnedMissingTileGrid)
                {
                    Debug.LogError("[FloatingIslandsMechanic] Se necesita TileGridNetworked para crear las islas.", this);
                    _warnedMissingTileGrid = true;
                }
                return;
            }

            if (firstGapRow == secondGapRow)
            {
                Debug.LogError("[FloatingIslandsMechanic] Las dos franjas deben estar en filas distintas.", this);
                return;
            }

            _tileGrid.SetTileRowPermanentlyUnavailable(firstGapRow, true);
            _tileGrid.SetTileRowPermanentlyUnavailable(secondGapRow, true);
        }

        private void ClearIslandGaps()
        {
            if (_tileGrid == null)
                ResolveReferences();
            if (_tileGrid != null)
                _tileGrid.ClearPermanentUnavailableTiles();
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority)
                return;

            IsFloatingIslandsActive = theme != null &&
                                      theme.specialMechanic == MapMechanicType.FloatingIslands;
            if (IsFloatingIslandsActive)
                ApplyIslandGaps();
            else
                ClearIslandGaps();
        }

        private void UpdateAmbientAudio()
        {
            bool shouldPlay = IsFloatingIslandsActive;
            if (_ambientStateInitialized && shouldPlay == _lastAmbientActive)
                return;

            ResolveAudioManager();
            if (_audioManager == null)
            {
                if (shouldPlay && !_warnedMissingAudioManager)
                {
                    Debug.LogError("[FloatingIslandsMechanic] Se necesita AudioManager para el ambiente místico.", this);
                    _warnedMissingAudioManager = true;
                }
                return;
            }

            _audioManager.SetFloatingIslandsAmbient(shouldPlay, ambientClip);
            _lastAmbientActive = shouldPlay;
            _ambientStateInitialized = true;
        }

        private bool IsFloatingThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ??
                                   FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.FloatingIslands;
        }

        private void ResolveReferences()
        {
            if (_tileGrid == null)
                _tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (_mapManager == null)
                _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
            ResolveAudioManager();
        }

        private void ResolveAudioManager()
        {
            if (_audioManager == null)
                _audioManager = FindAnyObjectByType<AudioManager>();
        }
    }
}
