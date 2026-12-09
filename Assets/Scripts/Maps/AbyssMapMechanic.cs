using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Networking;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class AbyssMapMechanic : NetworkBehaviour
    {
        [Header("Gravitational Core")]
        [SerializeField] private Transform attractionCenter;
        [SerializeField, Min(0f)] private float baseAttractionAcceleration = 1.8f;
        [SerializeField, Min(0f)] private float closeRangeBonus = 1.2f;
        [SerializeField, Min(0.1f)] private float closeRangeRadius = 8f;

        [Networked] public NetworkBool IsAbyssMapActive { get; set; }

        public static AbyssMapMechanic Instance { get; private set; }

        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private bool _lastAmbientActive;
        private bool _ambientStateInitialized;
        private bool _warnedMissingCenter;
        private bool _warnedMissingAudioManager;

        public override void Spawned()
        {
            Instance = this;
            ResolveReferences();

            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            if (Object.HasStateAuthority)
                IsAbyssMapActive = IsAbyssThemeActive();

            UpdateAmbientAudio();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;

            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager != null)
                audioManager.SetAbyssAmbient(false);

            if (Instance == this) Instance = null;
        }

        public override void Render()
        {
            ResolveReferences();
            UpdateAmbientAudio();
        }

        public Vector3 GetAttractionAcceleration(Vector3 playerPosition)
        {
            if (!IsAbyssMapActive || !IsMatchInProgress())
                return Vector3.zero;

            if (attractionCenter == null)
            {
                if (!_warnedMissingCenter)
                {
                    Debug.LogError("[AbyssMapMechanic] Asigna Abyss_Gravity_Core al campo Attraction Center.", this);
                    _warnedMissingCenter = true;
                }
                return Vector3.zero;
            }

            Vector3 direction = attractionCenter.position - playerPosition;
            direction.y = 0f;
            float distance = direction.magnitude;
            if (distance <= 0.001f)
                return Vector3.zero;

            float proximity = Mathf.Clamp01(1f - distance / closeRangeRadius);
            float acceleration = baseAttractionAcceleration + closeRangeBonus * proximity;
            return direction / distance * acceleration;
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority) return;

            IsAbyssMapActive = theme != null &&
                               theme.specialMechanic == MapMechanicType.AbyssGravity;
        }

        private void UpdateAmbientAudio()
        {
            bool shouldPlay = IsAbyssMapActive;
            if (_ambientStateInitialized && shouldPlay == _lastAmbientActive)
                return;

            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager == null)
            {
                if (shouldPlay && !_warnedMissingAudioManager)
                {
                    Debug.LogError("[AbyssMapMechanic] Se necesita AudioManager para el ambiente del abismo.", this);
                    _warnedMissingAudioManager = true;
                }
                return;
            }

            audioManager.SetAbyssAmbient(shouldPlay);
            _lastAmbientActive = shouldPlay;
            _ambientStateInitialized = true;
        }

        private bool IsAbyssThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ?? FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.AbyssGravity;
        }

        private bool IsMatchInProgress()
        {
            if (_gameManager == null)
                return true;

            return _gameManager.CurrentState != MatchState.WaitingForPlayers &&
                   _gameManager.CurrentState != MatchState.GameOver;
        }

        private void ResolveReferences()
        {
            if (_gameManager == null)
                _gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            if (_mapManager == null)
                _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
        }
    }
}
