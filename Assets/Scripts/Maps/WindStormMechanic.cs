using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Networking;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class WindStormMechanic : NetworkBehaviour
    {
        private const float GustInterval = 7f;
        private const float GustDuration = 3f;

        [Header("Wind Storm")]
        [SerializeField] private ParticleSystem windParticles;
        [SerializeField, Min(0f)] private float windAcceleration = 5.5f;
        [SerializeField] private AudioClip windGustClip;

        [Networked] public NetworkBool IsWindStormActive { get; set; }
        [Networked] public NetworkBool IsWindGustActive { get; set; }
        [Networked] public byte WindDirectionIndex { get; set; }
        [Networked] private NetworkBool HasScheduledGust { get; set; }
        [Networked] private TickTimer GustCycleTimer { get; set; }
        [Networked] private TickTimer GustDurationTimer { get; set; }

        public static WindStormMechanic Instance { get; private set; }

        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private AudioManager _audioManager;
        private bool _presentationInitialized;
        private bool _lastPresentedGustActive;
        private bool _warnedMissingParticles;
        private bool _warnedMissingAudioManager;

        public override void Spawned()
        {
            Instance = this;
            ResolveReferences();

            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            if (Object.HasStateAuthority)
            {
                IsWindStormActive = IsWindStormThemeActive();
                ResetGustSchedule();
            }

            UpdateWindPresentation();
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

            if (!IsWindStormActive || !IsMatchInProgress())
            {
                IsWindGustActive = false;
                ResetGustSchedule();
                return;
            }

            if (!HasScheduledGust)
            {
                HasScheduledGust = true;
                GustCycleTimer = TickTimer.CreateFromSeconds(Runner, GustInterval);
                return;
            }

            if (IsWindGustActive)
            {
                if (GustDurationTimer.Expired(Runner))
                {
                    IsWindGustActive = false;
                    GustDurationTimer = TickTimer.None;
                }
                return;
            }

            if (!GustCycleTimer.Expired(Runner))
                return;

            WindDirectionIndex = (byte)Random.Range(0, 4);
            IsWindGustActive = true;
            GustDurationTimer = TickTimer.CreateFromSeconds(Runner, GustDuration);
            GustCycleTimer = TickTimer.CreateFromSeconds(Runner, GustInterval);
        }

        public override void Render()
        {
            ResolveReferences();
            UpdateWindPresentation();
        }

        public Vector3 GetWindAcceleration()
        {
            if (!IsWindStormActive || !IsWindGustActive || !IsMatchInProgress())
                return Vector3.zero;

            return GetDirection(WindDirectionIndex) * windAcceleration;
        }

        private void UpdateWindPresentation()
        {
            bool gustActive = IsWindStormActive && IsWindGustActive;

            if (windParticles != null)
            {
                windParticles.transform.rotation = Quaternion.LookRotation(
                    GetDirection(WindDirectionIndex), Vector3.up);

                if (!_presentationInitialized || gustActive != _lastPresentedGustActive)
                {
                    if (gustActive)
                        windParticles.Play(true);
                    else
                        windParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            else if (IsWindStormActive && !_warnedMissingParticles)
            {
                Debug.LogError("[WindStormMechanic] Asigna Wind_Gust_Lines al campo Wind Particles usando el generador del Mapa 08.", this);
                _warnedMissingParticles = true;
            }

            if (gustActive && !_lastPresentedGustActive)
            {
                ResolveAudioManager();
                if (_audioManager != null)
                    _audioManager.PlayWindGust(windGustClip);
                else if (!_warnedMissingAudioManager)
                {
                    Debug.LogError("[WindStormMechanic] Se necesita AudioManager para reproducir el vendaval.", this);
                    _warnedMissingAudioManager = true;
                }
            }

            _lastPresentedGustActive = gustActive;
            _presentationInitialized = true;
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority)
                return;

            IsWindStormActive = theme != null &&
                                theme.specialMechanic == MapMechanicType.WindStorm;
            IsWindGustActive = false;
            ResetGustSchedule();
        }

        private void ResetGustSchedule()
        {
            HasScheduledGust = false;
            GustCycleTimer = TickTimer.None;
            GustDurationTimer = TickTimer.None;
        }

        private static Vector3 GetDirection(byte directionIndex)
        {
            return directionIndex switch
            {
                0 => Vector3.forward,
                1 => Vector3.back,
                2 => Vector3.right,
                3 => Vector3.left,
                _ => Vector3.forward
            };
        }

        private bool IsWindStormThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ??
                                   FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.WindStorm;
        }

        private bool IsMatchInProgress()
        {
            return _gameManager == null ||
                   (_gameManager.CurrentState != MatchState.WaitingForPlayers &&
                    _gameManager.CurrentState != MatchState.GameOver);
        }

        private void ResolveReferences()
        {
            if (_gameManager == null)
                _gameManager = GameManagerNetworked.Instance ??
                               FindAnyObjectByType<GameManagerNetworked>();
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
