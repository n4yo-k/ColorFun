using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Networking;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class NeonDiscoMechanic : NetworkBehaviour
    {
        [SerializeField] private Transform spotlightRig;
        [SerializeField, Min(0.1f)] private float colorPulseInterval = 1.5f;
        [SerializeField, Min(0f)] private float stableColorWindow = 2.5f;
        [SerializeField, Min(0f)] private float spotlightRotationDegreesPerSecond = 14f;

        [Networked] public NetworkBool IsNeonDiscoActive { get; set; }
        [Networked] public NetworkBool IsColorShuffleActive { get; set; }
        [Networked] public int PulseCounter { get; set; }
        [Networked] public float SpotlightAngle { get; set; }
        [Networked] private TickTimer ColorPulseTimer { get; set; }

        public static NeonDiscoMechanic Instance { get; private set; }

        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private TileGridNetworked _tileGrid;
        private AudioManager _audioManager;
        private int _lastPlayedPulseCounter;
        private bool _warnedMissingRig;
        private bool _warnedMissingTileGrid;
        private bool _warnedMissingAudioManager;

        public override void Spawned()
        {
            Instance = this;
            ResolveReferences();
            _lastPlayedPulseCounter = PulseCounter;

            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            if (Object.HasStateAuthority)
            {
                IsNeonDiscoActive = IsNeonThemeActive();
                IsColorShuffleActive = false;
                ColorPulseTimer = TickTimer.None;
                SpotlightAngle = Mathf.Repeat(
                    (float)Runner.SimulationTime * spotlightRotationDegreesPerSecond, 360f);
            }

            ApplySpotlightRotation();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;
            if (Instance == this)
                Instance = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority)
                return;

            ResolveReferences();
            if (IsNeonDiscoActive)
            {
                SpotlightAngle = Mathf.Repeat(
                    (float)Runner.SimulationTime * spotlightRotationDegreesPerSecond, 360f);
            }

            if (!IsNeonDiscoActive || _gameManager == null ||
                _gameManager.CurrentState != MatchState.Scramble)
            {
                StopColorShuffle();
                return;
            }

            if (_gameManager.GetRemainingStateTime() <= stableColorWindow)
            {
                if (IsColorShuffleActive)
                    ShuffleRoundPalette();
                StopColorShuffle();
                return;
            }

            if (!IsColorShuffleActive)
            {
                StartColorShuffle();
                return;
            }

            if (!ColorPulseTimer.Expired(Runner))
                return;

            ShuffleRoundPalette();
            ColorPulseTimer = TickTimer.CreateFromSeconds(Runner, colorPulseInterval);
        }

        public override void Render()
        {
            ResolveReferences();
            ApplySpotlightRotation();
            PlayPulseIfChanged();
        }

        public void BeginRound()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;

            ResolveReferences();
            IsNeonDiscoActive = IsNeonThemeActive();
            StopColorShuffle();

            if (IsNeonDiscoActive && _gameManager != null &&
                _gameManager.CurrentState == MatchState.Scramble &&
                _gameManager.GetRemainingStateTime() > stableColorWindow)
            {
                StartColorShuffle();
            }
        }

        private void StartColorShuffle()
        {
            if (_tileGrid == null)
            {
                if (!_warnedMissingTileGrid)
                {
                    Debug.LogError("[NeonDiscoMechanic] No se encontró TileGridNetworked para cambiar la paleta.", this);
                    _warnedMissingTileGrid = true;
                }
                StopColorShuffle();
                return;
            }

            IsColorShuffleActive = true;
            ShuffleRoundPalette();
            ColorPulseTimer = TickTimer.CreateFromSeconds(Runner, colorPulseInterval);
        }

        private void ShuffleRoundPalette()
        {
            if (_tileGrid == null)
                ResolveReferences();
            if (_tileGrid == null)
            {
                if (!_warnedMissingTileGrid)
                {
                    Debug.LogError("[NeonDiscoMechanic] Se necesita TileGridNetworked para sincronizar los colores.", this);
                    _warnedMissingTileGrid = true;
                }
                StopColorShuffle();
                return;
            }

            // Evitar re-aleatorizar el tablero en bucle durante la ronda (efecto ruleta)
            StopColorShuffle();
        }

        private void StopColorShuffle()
        {
            IsColorShuffleActive = false;
            ColorPulseTimer = TickTimer.None;
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority)
                return;

            IsNeonDiscoActive = theme != null &&
                                theme.specialMechanic == MapMechanicType.NeonDisco;
            StopColorShuffle();
            if (IsNeonDiscoActive)
            {
                SpotlightAngle = Mathf.Repeat(
                    (float)Runner.SimulationTime * spotlightRotationDegreesPerSecond, 360f);
            }
        }

        private void ApplySpotlightRotation()
        {
            if (spotlightRig == null)
            {
                if (IsNeonDiscoActive && !_warnedMissingRig)
                {
                    Debug.LogError("[NeonDiscoMechanic] Asigna Neon_Disco_Light_Rig en el Inspector.", this);
                    _warnedMissingRig = true;
                }
                return;
            }

            spotlightRig.localRotation = Quaternion.Euler(0f, SpotlightAngle, 0f);
        }

        private void PlayPulseIfChanged()
        {
            if (PulseCounter <= _lastPlayedPulseCounter)
                return;

            _lastPlayedPulseCounter = PulseCounter;
            if (_audioManager == null)
                _audioManager = FindAnyObjectByType<AudioManager>();

            if (_audioManager != null)
                _audioManager.PlayNeonDiscoPulse();
            else if (!_warnedMissingAudioManager)
            {
                Debug.LogError("[NeonDiscoMechanic] Se necesita AudioManager para reproducir los pulsos de sintetizador.", this);
                _warnedMissingAudioManager = true;
            }
        }

        private bool IsNeonThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ??
                                   FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.NeonDisco;
        }

        private void ResolveReferences()
        {
            if (_gameManager == null)
                _gameManager = GameManagerNetworked.Instance ??
                               FindAnyObjectByType<GameManagerNetworked>();
            if (_mapManager == null)
                _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
            if (_tileGrid == null)
                _tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (_audioManager == null)
                _audioManager = FindAnyObjectByType<AudioManager>();
        }
    }
}
