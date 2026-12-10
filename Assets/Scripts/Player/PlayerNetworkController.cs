using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Ghost;
using ColorFun.Maps;
using ColorFun.Networking;

namespace ColorFun.Player
{
    /// <summary>
    /// Controlador autoritativo del jugador en Photon Fusion 2 (Host Mode).
    /// Unifica movimiento, empujones, deslizamiento en bioma Hielo, ralentización por Slime
    /// y combate con Lag Compensation directamente sobre NetworkCharacterController.Velocity.
    /// </summary>
    [RequireComponent(typeof(NetworkCharacterController))]
    [RequireComponent(typeof(HitboxRoot))]
    public class PlayerNetworkController : NetworkBehaviour
    {
        [Header("Movement & Biome Tuning")]
        [SerializeField] private float baseMoveSpeed = 8.0f;
        [SerializeField] private float slimeSpeedMultiplier = 0.2f; // -80% de velocidad sobre Slime

        [Header("Melee Tackle (Cooldown 3s + Lag Compensation)")]
        [SerializeField] private float tackleCooldown = 3.0f;
        [SerializeField] private float tackleRange = 2.2f;
        [SerializeField] private float tackleHorizontalForce = 15.0f;
        [SerializeField] private float tackleUpwardForce = 4.5f;
        [SerializeField] private float tackleHitstunDuration = 0.25f;
        [SerializeField] private LayerMask playerHitboxLayer = ~0;

        [Header("Power-Up Settings (MVP)")]
        [SerializeField] private float blowerRange = 5.5f;
        [SerializeField] private float blowerConeMinDot = 0.45f;
        [SerializeField] private float blowerPushForce = 18.0f;
        [SerializeField] private float hammerRadius = 4.5f;
        [SerializeField] private float hammerHorizontalForce = 15.0f;
        [SerializeField] private float hammerUpwardForce = 9.5f;
        [SerializeField] private float slimeThrowDistance = 2.2f;
        [SerializeField] private float slimeZoneDuration = 6.0f;

        [Header("Hazard & Ghost Prefab")]
        [SerializeField] private float fallDeathY = -3.2f;
        [SerializeField] private NetworkPrefabRef ghostPrefab;

        [Header("Modular Visual & Collider References")]
        [SerializeField] private GameObject liveVisualsRoot;
        [SerializeField] private Collider hitboxCollider;
        [SerializeField] private Animator characterAnimator;

        private static readonly int SpeedAnimHash = Animator.StringToHash("Speed");

        // --- Estado Sincronizado en Red ---
        [Networked] public NetworkBool IsAlive { get; set; } = true;
        [Networked] public NetworkBool IsInLobby { get; set; }
        [Networked] public PowerUpType EquippedPowerUp { get; set; } = PowerUpType.None;
        [Networked] public int PowerUpCharges { get; set; }
        [Networked] public TickTimer TackleCooldownTimer { get; set; }
        [Networked] public TickTimer KnockbackHitstunTimer { get; set; }
        [Networked] private TickTimer CyberSweeperHitCooldownTimer { get; set; }
        [Networked] public int TackleSwingCounter { get; set; }
        [Networked] public int PowerUpUseCounter { get; set; }
        [Networked] public int PowerUpPickupCounter { get; set; }
        [Networked] private int AcidStepCounter { get; set; }
        [Networked] private int TrackedAcidTileIndex { get; set; } = -1;
        [Networked] private int ElectricShockCounter { get; set; }
        [Networked] private int LastElectricShockCycle { get; set; } = -1;
        [Networked] private int TrackedTrampolineTileIndex { get; set; } = -1;
        [Networked] private int TrampolineBounceCounter { get; set; }
        [Networked] private int IceJumpCounter { get; set; }
        [Networked] private int FloatingIslandsJumpCounter { get; set; }
        [Networked] private int OverheatTileIndex { get; set; } = -1;
        [Networked] private TickTimer OverheatExposureTimer { get; set; }
        [Networked] private NetworkBool HasBurnedOnOverheatTile { get; set; }
        [Networked] private int LavaBurnCounter { get; set; }
        [Networked] private float NetworkedSpeed { get; set; }

        // Eventos locales para Audio / VFX / HUD
        public event Action OnTacklePerformed;
        public event Action<PowerUpType> OnPowerUpUsed;
        public event Action<PowerUpType> OnPowerUpPickedUp;
        public event Action OnPlayerEliminated;

        private NetworkCharacterController _ncc;
        private TileGridNetworked _tileGrid;
        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private ChangeDetector _changeDetector;
        private GhostNetworkController _activeGhost;
        private readonly List<LagCompensatedHit> _lagHits = new List<LagCompensatedHit>(16);
        private float _baseGravity;
        private int _lastPlayedLavaBurnCounter;
        private int _lastPlayedIceJumpCounter;
        private int _lastPlayedAcidStepCounter;
        private int _lastPlayedElectricShockCounter;
        private int _lastPlayedTrampolineBounceCounter;
        private int _lastPlayedFloatingIslandsJumpCounter;
        private float _nextIceFrostTime;

        private void Awake()
        {
            _ncc = GetComponent<NetworkCharacterController>();
            _baseGravity = _ncc.gravity;
            if (characterAnimator == null)
            {
                characterAnimator = GetComponentInChildren<Animator>();
            }
        }

        public override void Spawned()
        {
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            _lastPlayedLavaBurnCounter = LavaBurnCounter;
            _lastPlayedIceJumpCounter = IceJumpCounter;
            _lastPlayedAcidStepCounter = AcidStepCounter;
            _lastPlayedElectricShockCounter = ElectricShockCounter;
            _lastPlayedTrampolineBounceCounter = TrampolineBounceCounter;
            _lastPlayedFloatingIslandsJumpCounter = FloatingIslandsJumpCounter;
            _tileGrid = FindAnyObjectByType<TileGridNetworked>();
            _gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();

            if (Object.HasInputAuthority)
            {
                Runner.SetPlayerObject(Object.InputAuthority, Object);
                CameraFollowTarget cameraFollow = FindAnyObjectByType<CameraFollowTarget>();
                if (cameraFollow != null) cameraFollow.SetTarget(transform);
            }

            if (_gameManager != null)
            {
                _gameManager.OnCleanMatchResetRequested += HandleCleanMatchReset;
            }

            if (Object.HasStateAuthority && _gameManager != null)
            {
                _gameManager.RegisterPlayer(Object.InputAuthority);
                ResetLavaExposure();
                ResetAcidTracking();
            }

            if (Object.HasStateAuthority && _gameManager != null
                && _gameManager.CurrentState == MatchState.WaitingForPlayers)
            {
                LobbyAndRespawnManager lobbyManager = FindAnyObjectByType<LobbyAndRespawnManager>();
                if (lobbyManager != null) lobbyManager.PlacePlayerInLobby(this, false);
            }

            ApplyAliveVisualState(IsAlive);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_gameManager != null)
            {
                _gameManager.OnCleanMatchResetRequested -= HandleCleanMatchReset;
            }
        }

        #region FixedUpdateNetwork (Simulación Autoritativa y Predicción)

        public override void FixedUpdateNetwork()
        {
            if (_gameManager == null) _gameManager = GameManagerNetworked.Instance;
            if (_tileGrid == null) _tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (_mapManager == null) _mapManager = MapManager.Instance ?? FindAnyObjectByType<MapManager>();

            if (!IsAlive) return;

            // 1. Detección autoritativa de caída mortal bajo la arena
            if (Object.HasStateAuthority && transform.position.y <= fallDeathY)
            {
                EliminateByHazard("Abismo");
                return;
            }

            // Bloqueo suave durante WaitingForPlayers / GameOver si se desea, o permitir movimiento libre en Lobby
            bool canUseCombat = _gameManager == null ||
                                (_gameManager.CurrentState != MatchState.WaitingForPlayers &&
                                 _gameManager.CurrentState != MatchState.GameOver);

            // 2. Configurar fricción / aceleración según Bioma activo (Lava vs Hielo)
            ApplyBiomeMovementProperties();

            // 3. Aplicar penalización del 80% si pisa baldosa con Slime
            bool onSlime = _tileGrid != null && _tileGrid.IsPositionOnSlimedTile(transform.position);
            AcidMapMechanic acidMechanic = AcidMapMechanic.Instance;
            int acidTileIndex = -1;
            bool onAcid = _ncc.Grounded && acidMechanic != null &&
                          acidMechanic.TryGetAcidTileIndex(transform.position, out acidTileIndex);
            _ncc.maxSpeed = onSlime
                ? baseMoveSpeed * slimeSpeedMultiplier
                : onAcid
                    ? baseMoveSpeed * AcidMapMechanic.MovementSpeedMultiplier
                    : baseMoveSpeed;

            // 4. Leer input de red
            if (GetInput(out NetworkInputData input))
            {
                bool inHitstun = !KnockbackHitstunTimer.ExpiredOrNotRunning(Runner);
                Vector3 moveDir = inHitstun ? Vector3.zero : new Vector3(input.Movement.x, 0f, input.Movement.y);

                if (input.IsJumpHeld && !inHitstun)
                {
                    bool wasGrounded = _ncc.Grounded;
                    _ncc.Jump();
                    if (Object.HasStateAuthority && wasGrounded &&
                        IceMapMechanic.Instance != null &&
                        IceMapMechanic.Instance.IsIceMapActive)
                    {
                        IceJumpCounter++;
                    }
                    if (Object.HasStateAuthority && wasGrounded &&
                        FloatingIslandsMechanic.Instance != null &&
                        FloatingIslandsMechanic.Instance.IsFloatingIslandsActive)
                    {
                        FloatingIslandsJumpCounter++;
                    }
                }

                _ncc.Move(moveDir);

                if (canUseCombat && Object.HasStateAuthority)
                {
                    if (input.IsTackleHeld && TackleCooldownTimer.ExpiredOrNotRunning(Runner))
                    {
                        ExecuteMeleeTackle();
                    }

                    if (input.IsUsePowerUpHeld && EquippedPowerUp != PowerUpType.None && PowerUpCharges > 0)
                    {
                        ExecuteEquippedPowerUp();
                    }
                }
            }
            else
            {
                _ncc.Move(Vector3.zero);
            }

            ApplyWindStormForce();
            ApplyAbyssAttraction();
            UpdateAcidStepTracking();
            UpdateTrampolineContact();
            UpdateLavaExposure();
            NetworkedSpeed = new Vector2(_ncc.Velocity.x, _ncc.Velocity.z).magnitude;
        }

        private void ApplyBiomeMovementProperties()
        {
            if (_gameManager == null) return;
            _gameManager.GetActiveBiomeMovementTuning(out float accel, out float decel);
            float gravityMultiplier = 1f;
            float frictionMultiplier = 1f;
            if (_mapManager != null)
                _mapManager.GetGameplayMultipliers(out gravityMultiplier, out frictionMultiplier);

            TrampolineMapMechanic trampolineMechanic = TrampolineMapMechanic.Instance;
            if (trampolineMechanic != null && trampolineMechanic.IsTrampolineMapActive)
                gravityMultiplier = trampolineMechanic.GravityMultiplier;

            IceMapMechanic iceMechanic = IceMapMechanic.Instance;
            if (iceMechanic != null && iceMechanic.IsIceMapActive)
            {
                iceMechanic.GetMovementMultipliers(out float accelerationMultiplier, out float decelerationMultiplier);
                _ncc.acceleration = accel * accelerationMultiplier;
                _ncc.braking = decel * decelerationMultiplier;
            }
            else
            {
                _ncc.acceleration = accel;
                _ncc.braking = decel * frictionMultiplier;
            }
            _ncc.gravity = _baseGravity * gravityMultiplier;
        }

        private void ApplyAbyssAttraction()
        {
            if (IsInLobby || (!Object.HasStateAuthority && !Object.HasInputAuthority))
                return;

            AbyssMapMechanic abyssMechanic = AbyssMapMechanic.Instance;
            if (abyssMechanic == null)
                return;

            Vector3 acceleration = abyssMechanic.GetAttractionAcceleration(transform.position);
            if (acceleration.sqrMagnitude <= 0f)
                return;

            Vector3 velocity = _ncc.Velocity;
            velocity += acceleration * Runner.DeltaTime;
            _ncc.Velocity = velocity;
        }

        private void ApplyWindStormForce()
        {
            if (IsInLobby || (!Object.HasStateAuthority && !Object.HasInputAuthority))
                return;

            WindStormMechanic windMechanic = WindStormMechanic.Instance;
            if (windMechanic == null)
                return;

            Vector3 acceleration = windMechanic.GetWindAcceleration();
            if (acceleration.sqrMagnitude > 0f)
                _ncc.Velocity += acceleration * Runner.DeltaTime;
        }

        private void ExecuteMeleeTackle()
        {
            TackleCooldownTimer = TickTimer.CreateFromSeconds(Runner, tackleCooldown);
            TackleSwingCounter++;

            Vector3 origin = transform.position + transform.forward * 1.1f + Vector3.up * 0.8f;
            int hitCount = Runner.LagCompensation.OverlapSphere(
                origin,
                tackleRange,
                Object.InputAuthority,
                _lagHits,
                playerHitboxLayer,
                HitOptions.IncludePhysX);

            HashSet<PlayerNetworkController> hitTargets = new HashSet<PlayerNetworkController>();
            for (int i = 0; i < hitCount; i++)
            {
                PlayerNetworkController target = ResolvePlayerFromHit(_lagHits[i]);
                if (target == null || target == this || !target.IsAlive) continue;
                if (!hitTargets.Add(target)) continue;

                Vector3 pushDir = (target.transform.position - transform.position);
                pushDir.y = 0f;
                if (pushDir.sqrMagnitude < 0.001f) pushDir = transform.forward;
                pushDir.Normalize();

                Vector3 velocityImpulse = pushDir * tackleHorizontalForce + Vector3.up * tackleUpwardForce;
                target.ApplyNetworkKnockback(velocityImpulse, tackleHitstunDuration);
            }
        }

        private void ExecuteEquippedPowerUp()
        {
            PowerUpType usedType = EquippedPowerUp;
            PowerUpCharges--;
            if (PowerUpCharges <= 0)
            {
                PowerUpCharges = 0;
                EquippedPowerUp = PowerUpType.None;
            }
            PowerUpUseCounter++;

            switch (usedType)
            {
                case PowerUpType.IndustrialBlower:
                    ExecuteIndustrialBlower();
                    break;

                case PowerUpType.BounceHammer:
                    ExecuteBounceHammer();
                    break;

                case PowerUpType.SlimeBomb:
                    ExecuteSlimeBomb();
                    break;
            }
        }

        private void ExecuteIndustrialBlower()
        {
            Vector3 origin = transform.position + Vector3.up * 0.8f;
            int hitCount = Runner.LagCompensation.OverlapSphere(
                origin,
                blowerRange,
                Object.InputAuthority,
                _lagHits,
                playerHitboxLayer,
                HitOptions.IncludePhysX);

            HashSet<PlayerNetworkController> hitTargets = new HashSet<PlayerNetworkController>();
            for (int i = 0; i < hitCount; i++)
            {
                PlayerNetworkController target = ResolvePlayerFromHit(_lagHits[i]);
                if (target == null || target == this || !target.IsAlive) continue;
                if (!hitTargets.Add(target)) continue;

                Vector3 toTarget = target.transform.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude < 0.001f) continue;

                Vector3 dir = toTarget.normalized;
                if (Vector3.Dot(transform.forward, dir) >= blowerConeMinDot)
                {
                    target.ApplyNetworkKnockback(dir * blowerPushForce + Vector3.up * 3.5f, 0.30f);
                }
            }
        }

        private void ExecuteBounceHammer()
        {
            Vector3 origin = transform.position + Vector3.up * 0.5f;
            int hitCount = Runner.LagCompensation.OverlapSphere(
                origin,
                hammerRadius,
                Object.InputAuthority,
                _lagHits,
                playerHitboxLayer,
                HitOptions.IncludePhysX);

            HashSet<PlayerNetworkController> hitTargets = new HashSet<PlayerNetworkController>();
            for (int i = 0; i < hitCount; i++)
            {
                PlayerNetworkController target = ResolvePlayerFromHit(_lagHits[i]);
                if (target == null || target == this || !target.IsAlive) continue;
                if (!hitTargets.Add(target)) continue;

                Vector3 radial = target.transform.position - transform.position;
                radial.y = 0f;
                if (radial.sqrMagnitude < 0.001f) radial = transform.forward;
                radial.Normalize();

                target.ApplyNetworkKnockback(radial * hammerHorizontalForce + Vector3.up * hammerUpwardForce, 0.35f);
            }
        }

        private void ExecuteSlimeBomb()
        {
            if (_tileGrid == null) return;

            Vector3 targetPos = transform.position + transform.forward * slimeThrowDistance;
            if (_tileGrid.GetTileAtPosition(targetPos) == null)
            {
                targetPos = transform.position;
            }

            _tileGrid.ApplySlimeToTileAtPosition(targetPos, slimeZoneDuration);
        }

        private PlayerNetworkController ResolvePlayerFromHit(LagCompensatedHit hit)
        {
            if (hit.Hitbox != null)
            {
                return hit.Hitbox.GetComponentInParent<PlayerNetworkController>();
            }
            if (hit.Collider != null)
            {
                return hit.Collider.GetComponentInParent<PlayerNetworkController>();
            }
            return null;
        }

        #endregion

        #region Authority State Mutations

        public void ApplyNetworkKnockback(Vector3 velocityImpulse, float hitstunSeconds)
        {
            if (!Object.HasStateAuthority || !IsAlive) return;

            _ncc.Velocity += velocityImpulse;
            KnockbackHitstunTimer = TickTimer.CreateFromSeconds(Runner, hitstunSeconds);
        }

        public bool ApplyCyberSweeperHit(Vector3 velocityImpulse, float cooldownSeconds,
            float hitstunSeconds)
        {
            if (!Object.HasStateAuthority || !IsAlive || IsInLobby ||
                !CyberSweeperHitCooldownTimer.ExpiredOrNotRunning(Runner))
                return false;

            CyberSweeperHitCooldownTimer = TickTimer.CreateFromSeconds(Runner, cooldownSeconds);
            _ncc.Velocity += velocityImpulse;

            float remainingStun = KnockbackHitstunTimer.RemainingTime(Runner) ?? 0f;
            if (remainingStun < hitstunSeconds)
                KnockbackHitstunTimer = TickTimer.CreateFromSeconds(Runner, hitstunSeconds);

            return true;
        }

        public void ApplyElectricShock(int cycle, float stunSeconds)
        {
            if (!Object.HasStateAuthority || !IsAlive || LastElectricShockCycle == cycle)
                return;

            LastElectricShockCycle = cycle;
            float remainingStun = KnockbackHitstunTimer.RemainingTime(Runner) ?? 0f;
            if (remainingStun < stunSeconds)
                KnockbackHitstunTimer = TickTimer.CreateFromSeconds(Runner, stunSeconds);
            ElectricShockCounter++;
        }

        public void AssignPowerUp(PowerUpType type, int charges)
        {
            if (!Object.HasStateAuthority || !IsAlive) return;

            EquippedPowerUp = type;
            PowerUpCharges = charges;
            PowerUpPickupCounter++;
        }

        public void EliminateByHazard(string hazardName)
        {
            if (!Object.HasStateAuthority || !IsAlive) return;

            ResetLavaExposure();
            ResetAcidTracking();
            ResetTrampolineTracking();
            IsAlive = false;
            EquippedPowerUp = PowerUpType.None;
            PowerUpCharges = 0;

            if (_gameManager != null)
            {
                _gameManager.ReportPlayerEliminated(Object.InputAuthority);
            }

            SpawnGhostForEliminatedPlayer();

            LobbyAndRespawnManager lobbyManager = FindAnyObjectByType<LobbyAndRespawnManager>();
            if (lobbyManager != null)
            {
                lobbyManager.PlacePlayerInLobby(this, true);
            }
            else
            {
                IsInLobby = false;
                ApplyAliveVisualState(false);
            }
        }

        private void SpawnGhostForEliminatedPlayer()
        {
            if (!Object.HasStateAuthority || _activeGhost != null) return;
            if (!ghostPrefab.IsValid) return;

            Vector3 spawnPos = new Vector3(
                Mathf.Clamp(transform.position.x, -12f, 12f),
                3.5f,
                Mathf.Clamp(transform.position.z, -12f, 12f)
            );

            NetworkObject ghostObj = Runner.Spawn(ghostPrefab, spawnPos, Quaternion.identity, Object.InputAuthority);
            if (ghostObj != null)
            {
                _activeGhost = ghostObj.GetComponent<GhostNetworkController>();
            }
        }

        public void TeleportToLobby(Vector3 position, bool eliminated)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;

            IsAlive = !eliminated;
            IsInLobby = true;
            EquippedPowerUp = PowerUpType.None;
            PowerUpCharges = 0;
            ResetAcidTracking();
            ResetTrampolineTracking();
            ResetLavaExposure();
            TackleCooldownTimer = TickTimer.None;
            KnockbackHitstunTimer = TickTimer.None;
            CyberSweeperHitCooldownTimer = TickTimer.None;
            _ncc.Velocity = Vector3.zero;
            _ncc.Teleport(position, Quaternion.identity);
            ApplyAliveVisualState(IsAlive);
        }

        private void HandleCleanMatchReset(bool returnToLobby)
        {
            if (Object.HasStateAuthority)
            {
                if (_activeGhost != null && _activeGhost.Object != null)
                {
                    Runner.Despawn(_activeGhost.Object);
                    _activeGhost = null;
                }

                IsAlive = true;
                IsInLobby = returnToLobby;
                EquippedPowerUp = PowerUpType.None;
                PowerUpCharges = 0;
                ResetAcidTracking();
                ResetTrampolineTracking();
                ResetLavaExposure();
                TackleCooldownTimer = TickTimer.None;
                KnockbackHitstunTimer = TickTimer.None;
                CyberSweeperHitCooldownTimer = TickTimer.None;

                LobbyAndRespawnManager lobbyManager = FindAnyObjectByType<LobbyAndRespawnManager>();
                Vector3 spawnPos = returnToLobby && lobbyManager != null
                    ? lobbyManager.GetLobbySpawnPosition(Object.InputAuthority)
                    : _gameManager != null
                        ? _gameManager.GetSpawnPosition(Object.InputAuthority)
                        : new Vector3(0f, 1.5f, 0f);

                _ncc.Teleport(spawnPos, Quaternion.identity);
            }

            ApplyAliveVisualState(IsAlive);
        }

        #endregion

        #region Render & Visual Sync

        public override void Render()
        {
            UpdateAnimatorSpeed();
            UpdateIceRunningVisuals();

            if (_changeDetector == null) return;

            foreach (var change in _changeDetector.DetectChanges(this))
            {
                switch (change)
                {
                    case nameof(IsAlive):
                        ApplyAliveVisualState(IsAlive);
                        if (!IsAlive) OnPlayerEliminated?.Invoke();
                        break;

                    case nameof(IsInLobby):
                        ApplyAliveVisualState(IsAlive);
                        break;

                    case nameof(TackleSwingCounter):
                        OnTacklePerformed?.Invoke();
                        break;

                    case nameof(PowerUpUseCounter):
                        OnPowerUpUsed?.Invoke(EquippedPowerUp);
                        break;

                    case nameof(PowerUpPickupCounter):
                        OnPowerUpPickedUp?.Invoke(EquippedPowerUp);
                        break;

                    case nameof(IceJumpCounter):
                        if (IceJumpCounter > _lastPlayedIceJumpCounter)
                            IceMapMechanic.Instance?.PlayJumpFeedback();
                        _lastPlayedIceJumpCounter = IceJumpCounter;
                        break;

                    case nameof(AcidStepCounter):
                        if (AcidStepCounter > _lastPlayedAcidStepCounter)
                            AcidMapMechanic.Instance?.PlayEntryFeedback();
                        _lastPlayedAcidStepCounter = AcidStepCounter;
                        break;

                    case nameof(ElectricShockCounter):
                        if (ElectricShockCounter > _lastPlayedElectricShockCounter)
                        {
                            ElectricMapMechanic.Instance?.PlayShockFeedback(
                                transform.position + Vector3.up * 0.9f);
                        }
                        _lastPlayedElectricShockCounter = ElectricShockCounter;
                        break;

                    case nameof(TrampolineBounceCounter):
                        if (TrampolineBounceCounter > _lastPlayedTrampolineBounceCounter)
                        {
                            CharacterController characterController = GetComponent<CharacterController>();
                            Vector3 feetPosition = characterController != null
                                ? characterController.bounds.min + Vector3.up * 0.06f
                                : transform.position + Vector3.up * 0.06f;
                            TrampolineMapMechanic.Instance?.PlayBounceFeedback(feetPosition);
                        }
                        _lastPlayedTrampolineBounceCounter = TrampolineBounceCounter;
                        break;

                    case nameof(FloatingIslandsJumpCounter):
                        if (FloatingIslandsJumpCounter > _lastPlayedFloatingIslandsJumpCounter)
                        {
                            CharacterController characterController = GetComponent<CharacterController>();
                            Vector3 feetPosition = characterController != null
                                ? characterController.bounds.min + Vector3.up * 0.08f
                                : transform.position + Vector3.up * 0.08f;
                            FloatingIslandsMechanic.Instance?.PlayJumpFeedback(feetPosition);
                        }
                        _lastPlayedFloatingIslandsJumpCounter = FloatingIslandsJumpCounter;
                        break;

                    case nameof(LavaBurnCounter):
                        if (LavaBurnCounter > _lastPlayedLavaBurnCounter)
                            PlayLavaBurnFeedback();
                        _lastPlayedLavaBurnCounter = LavaBurnCounter;
                        break;
                }
            }
        }

        private void UpdateIceRunningVisuals()
        {
            IceMapMechanic iceMechanic = IceMapMechanic.Instance;
            if (!IsAlive || IsInLobby || iceMechanic == null ||
                !iceMechanic.IsIceMapActive || NetworkedSpeed < 2.4f ||
                Time.time < _nextIceFrostTime)
            {
                return;
            }

            _nextIceFrostTime = Time.time + 0.28f;
            CharacterController characterController = GetComponent<CharacterController>();
            Vector3 feetPosition = characterController != null
                ? characterController.bounds.min + Vector3.up * 0.04f
                : transform.position + Vector3.up * 0.04f;
            iceMechanic.PlayRunningFrost(feetPosition);
        }

        private void UpdateLavaExposure()
        {
            if (!Object.HasStateAuthority) return;

            LavaMapMechanic lavaMechanic = LavaMapMechanic.Instance;
            if (lavaMechanic == null ||
                !lavaMechanic.TryGetOverheatedTileIndex(transform.position, out int tileIndex))
            {
                ResetLavaExposure();
                return;
            }

            if (OverheatTileIndex != tileIndex)
            {
                OverheatTileIndex = tileIndex;
                OverheatExposureTimer = TickTimer.CreateFromSeconds(Runner, lavaMechanic.ExposureDuration);
                HasBurnedOnOverheatTile = false;
                return;
            }

            if (HasBurnedOnOverheatTile || !OverheatExposureTimer.Expired(Runner))
                return;

            HasBurnedOnOverheatTile = true;
            Vector3 velocity = _ncc.Velocity;
            velocity.y = Mathf.Max(velocity.y, lavaMechanic.BurnJumpImpulse);
            _ncc.Velocity = velocity;
            LavaBurnCounter++;
        }

        private void UpdateAcidStepTracking()
        {
            if (!Object.HasStateAuthority) return;

            AcidMapMechanic acidMechanic = AcidMapMechanic.Instance;
            int acidTileIndex = -1;
            bool onAcid = _ncc.Grounded && acidMechanic != null &&
                          acidMechanic.TryGetAcidTileIndex(transform.position, out acidTileIndex);
            if (onAcid && TrackedAcidTileIndex != acidTileIndex)
                AcidStepCounter++;

            TrackedAcidTileIndex = onAcid ? acidTileIndex : -1;
        }

        private void ResetAcidTracking()
        {
            TrackedAcidTileIndex = -1;
        }

        private void UpdateTrampolineContact()
        {
            if (!Object.HasStateAuthority || !_ncc.Grounded)
            {
                if (Object.HasStateAuthority)
                    ResetTrampolineTracking();
                return;
            }

            TrampolineMapMechanic trampolineMechanic = TrampolineMapMechanic.Instance;
            if (trampolineMechanic == null ||
                !trampolineMechanic.TryGetTrampolineTileIndex(transform.position, out int tileIndex))
            {
                ResetTrampolineTracking();
                return;
            }

            if (TrackedTrampolineTileIndex == tileIndex)
                return;

            TrackedTrampolineTileIndex = tileIndex;
            Vector3 velocity = _ncc.Velocity;
            velocity.y = Mathf.Max(velocity.y, trampolineMechanic.BounceImpulse);
            _ncc.Velocity = velocity;
            TrampolineBounceCounter++;
        }

        private void ResetTrampolineTracking()
        {
            TrackedTrampolineTileIndex = -1;
        }

        private void ResetLavaExposure()
        {
            OverheatTileIndex = -1;
            OverheatExposureTimer = TickTimer.None;
            HasBurnedOnOverheatTile = false;
        }

        private void PlayLavaBurnFeedback()
        {
            LavaMapMechanic lavaMechanic = LavaMapMechanic.Instance;
            if (lavaMechanic == null) return;

            CharacterController characterController = GetComponent<CharacterController>();
            Vector3 feetPosition = characterController != null
                ? characterController.bounds.min + Vector3.up * 0.08f
                : transform.position + Vector3.up * 0.08f;
            lavaMechanic.PlayBurnFeedback(feetPosition);
        }

        private void UpdateAnimatorSpeed()
        {
            if (characterAnimator == null) return;

            float horizontalSpeed = (IsAlive || IsInLobby) ? NetworkedSpeed : 0f;
            characterAnimator.SetFloat(SpeedAnimHash, horizontalSpeed);
        }

        private void ApplyAliveVisualState(bool alive)
        {
            if (liveVisualsRoot != null) liveVisualsRoot.SetActive(alive || IsInLobby);
            if (hitboxCollider != null) hitboxCollider.enabled = alive;

            CharacterController cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = alive;
        }

        public float GetTackleCooldownRemaining()
        {
            if (Runner == null || !TackleCooldownTimer.IsRunning) return 0f;
            return TackleCooldownTimer.RemainingTime(Runner) ?? 0f;
        }

        #endregion
    }
}
