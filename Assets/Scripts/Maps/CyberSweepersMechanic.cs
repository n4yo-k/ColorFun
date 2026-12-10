using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Networking;
using ColorFun.Player;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class CyberSweepersMechanic : NetworkBehaviour
    {
        [Header("Synchronized Sweepers")]
        [SerializeField] private Transform sweeperRotor;
        [SerializeField] private ParticleSystem impactSparkPrefab;
        [SerializeField, Min(0.1f)] private float armReach = 17f;
        [SerializeField, Min(0.05f)] private float armThickness = 0.34f;
        [SerializeField, Min(0f)] private float playerHitRadius = 0.42f;
        [SerializeField, Min(0f)] private float rotationDegreesPerSecond = 62f;
        [SerializeField, Min(0f)] private float impactVelocity = 10.5f;
        [SerializeField, Min(0f)] private float upwardImpactVelocity = 1.8f;
        [SerializeField, Min(0f)] private float hitStunDuration = 0.3f;
        [SerializeField, Min(0.1f)] private float playerHitCooldown = 0.85f;

        [Networked] public NetworkBool IsCyberSweepersActive { get; set; }
        [Networked] public float SynchronizedAngle { get; set; }

        public static CyberSweepersMechanic Instance { get; private set; }

        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private bool _warnedMissingRotor;
        private bool _warnedMissingSparkPrefab;

        public override void Spawned()
        {
            Instance = this;
            ResolveReferences();

            if (_mapManager != null)
                _mapManager.OnMapChanged += HandleMapChanged;

            if (Object.HasStateAuthority)
            {
                IsCyberSweepersActive = IsCyberSweepersThemeActive();
                SynchronizedAngle = Mathf.Repeat(
                    (float)Runner.SimulationTime * rotationDegreesPerSecond, 360f);
            }

            ApplyRotorAngle();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_mapManager != null)
                _mapManager.OnMapChanged -= HandleMapChanged;
            if (Instance == this) Instance = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority || !IsCyberSweepersActive)
                return;

            SynchronizedAngle = Mathf.Repeat(
                (float)Runner.SimulationTime * rotationDegreesPerSecond, 360f);

            if (!IsMatchInProgress())
                return;

            CheckPlayerCollisions();
        }

        public override void Render()
        {
            ResolveReferences();
            ApplyRotorAngle();
        }

        public void PlayImpactFeedback(Vector3 position)
        {
            if (impactSparkPrefab != null)
            {
                ParticleSystem sparks = Instantiate(
                    impactSparkPrefab, position, Quaternion.identity);
                sparks.Play(true);
                Destroy(sparks.gameObject, 1.2f);
            }
            else if (!_warnedMissingSparkPrefab)
            {
                Debug.LogError("[CyberSweepersMechanic] Asigna impactSparkPrefab con ColorFun/Maps/Build Map 07 - CyberSweepers.", this);
                _warnedMissingSparkPrefab = true;
            }

            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager != null)
                audioManager.PlayCyberSweeperImpact();
            else
                Debug.LogError("[CyberSweepersMechanic] No se encontró AudioManager para reproducir el impacto.", this);
        }

        private void CheckPlayerCollisions()
        {
            if (_gameManager == null || sweeperRotor == null)
                return;

            Vector3 pivot = sweeperRotor.position;
            float angleRadians = SynchronizedAngle * Mathf.Deg2Rad;
            Vector3 armDirection = new Vector3(Mathf.Cos(angleRadians), 0f, -Mathf.Sin(angleRadians));
            float barRadius = armThickness * 0.5f;

            for (int i = 0; i < GameManagerNetworked.MaxPlayers; i++)
            {
                PlayerRef playerRef = _gameManager.ConnectedPlayers[i];
                if (!playerRef.IsValid ||
                    !Runner.TryGetPlayerObject(playerRef, out NetworkObject playerObject) ||
                    playerObject == null)
                    continue;

                PlayerNetworkController player = playerObject.GetComponent<PlayerNetworkController>();
                if (player == null || !player.IsAlive || player.IsInLobby)
                    continue;

                CharacterController characterController = player.GetComponent<CharacterController>();
                Vector3 playerPosition = characterController != null
                    ? characterController.bounds.center
                    : player.transform.position + Vector3.up * 0.9f;

                float lowerLegTop = characterController != null
                    ? characterController.bounds.min.y + Mathf.Min(characterController.bounds.size.y * 0.42f, 0.9f)
                    : player.transform.position.y + 0.8f;
                float lowerLegBottom = characterController != null
                    ? characterController.bounds.min.y - 0.05f
                    : player.transform.position.y - 0.05f;
                if (pivot.y < lowerLegBottom || pivot.y > lowerLegTop)
                    continue;

                Vector3 offset = playerPosition - pivot;
                offset.y = 0f;
                float alongArm = Vector3.Dot(offset, armDirection);
                if (Mathf.Abs(alongArm) > armReach + playerHitRadius)
                    continue;

                Vector3 closestPoint = armDirection * Mathf.Clamp(alongArm, -armReach, armReach);
                Vector3 lateralOffset = offset - closestPoint;
                lateralOffset.y = 0f;
                float hitDistance = barRadius + playerHitRadius;
                if (lateralOffset.sqrMagnitude > hitDistance * hitDistance)
                    continue;

                Vector3 radialDirection = offset.sqrMagnitude > 0.001f
                    ? offset.normalized
                    : Vector3.forward;
                Vector3 tangentialDirection = Vector3.Cross(Vector3.up, radialDirection);
                if (rotationDegreesPerSecond < 0f)
                    tangentialDirection = -tangentialDirection;

                Vector3 impulse = tangentialDirection * impactVelocity +
                                  Vector3.up * upwardImpactVelocity;
                if (!player.ApplyCyberSweeperHit(
                        impulse, playerHitCooldown, hitStunDuration))
                    continue;

                Vector3 impactPoint = characterController != null
                    ? new Vector3(playerPosition.x, pivot.y, playerPosition.z)
                    : player.transform.position + Vector3.up * 0.55f;
                RPC_PlayImpactFeedback(impactPoint);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_PlayImpactFeedback(Vector3 position)
        {
            PlayImpactFeedback(position);
        }

        private void ApplyRotorAngle()
        {
            if (sweeperRotor == null)
            {
                if (IsCyberSweepersActive && !_warnedMissingRotor)
                {
                    Debug.LogError("[CyberSweepersMechanic] Asigna el objeto Sweeper_Rotor en el Inspector.", this);
                    _warnedMissingRotor = true;
                }
                return;
            }

            sweeperRotor.localRotation = Quaternion.Euler(0f, SynchronizedAngle, 0f);
        }

        private void HandleMapChanged(MapThemeData theme)
        {
            if (!Object.HasStateAuthority) return;

            IsCyberSweepersActive = theme != null &&
                                    theme.specialMechanic == MapMechanicType.CyberSweepers;
            if (IsCyberSweepersActive)
            {
                SynchronizedAngle = Mathf.Repeat(
                    (float)Runner.SimulationTime * rotationDegreesPerSecond, 360f);
            }
        }

        private bool IsCyberSweepersThemeActive()
        {
            MapManager mapManager = MapManager.Instance ?? _mapManager ?? FindAnyObjectByType<MapManager>();
            return mapManager != null && mapManager.CurrentTheme != null &&
                   mapManager.CurrentTheme.specialMechanic == MapMechanicType.CyberSweepers;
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
                _gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            if (_mapManager == null)
                _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();
        }
    }
}
