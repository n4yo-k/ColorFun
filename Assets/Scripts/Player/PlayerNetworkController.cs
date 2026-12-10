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

        [Header("Jump & Dash")]
        [SerializeField, Min(0f)] private float coyoteTime = 0.12f;
        [SerializeField, Min(0f)] private float jumpBufferTime = 0.12f;
        [SerializeField, Min(0f)] private float dashCooldown = 1.1f;
        [SerializeField, Min(0.01f)] private float dashDuration = 0.16f;
        [SerializeField, Min(1f)] private float dashSpeedMultiplier = 1.6f;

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

        [Header("Projectile")]
        [SerializeField] private NetworkPrefabRef projectilePrefab;
        [SerializeField, Min(0f)] private float projectileCooldown = 0.45f;
        [SerializeField, Min(0.1f)] private float projectileSpawnForward = 1.2f;
        [SerializeField, Min(0.1f)] private float projectileSpawnHeight = 0.9f;
        [SerializeField] private Transform blasterMuzzle;

        [Header("Hazard & Ghost Prefab")]
        [SerializeField] private float fallDeathY = -3.5f;
        [SerializeField] private NetworkPrefabRef ghostPrefab;

        [Header("Modular Visual & Collider References")]
        [SerializeField] private GameObject liveVisualsRoot;
        [SerializeField] private Collider hitboxCollider;
        [SerializeField] private Animator characterAnimator;

        private static readonly int SpeedAnimHash = Animator.StringToHash("Speed");
        private static readonly int GroundedAnimHash = Animator.StringToHash("Grounded");
        private static readonly int VerticalSpeedAnimHash = Animator.StringToHash("VerticalSpeed");

        // --- Estado Sincronizado en Red ---
        [Networked] public NetworkBool IsAlive { get; set; } = true;
        [Networked] public NetworkBool IsInLobby { get; set; }
        [Networked] public PowerUpType EquippedPowerUp { get; set; } = PowerUpType.None;
        [Networked] public int PowerUpCharges { get; set; }
        [Networked] public TickTimer TackleCooldownTimer { get; set; }
        [Networked] private TickTimer ProjectileCooldownTimer { get; set; }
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
        [Networked] private TickTimer CoyoteTimer { get; set; }
        [Networked] private TickTimer JumpBufferTimer { get; set; }
        [Networked] public TickTimer DashCooldownTimer { get; set; }
        [Networked] private TickTimer DashDurationTimer { get; set; }
        [Networked] private Vector3 DashDirection { get; set; }
        [Networked] private NetworkBool JumpInputWasHeld { get; set; }
        [Networked] private NetworkBool DashInputWasHeld { get; set; }
        [Networked] private NetworkBool ProjectileInputWasHeld { get; set; }

        // Eventos locales para Audio / VFX / HUD
        public event Action OnTacklePerformed;
        public event Action<PowerUpType> OnPowerUpUsed;
        public event Action<PowerUpType> OnPowerUpPickedUp;
        public event Action OnPlayerEliminated;

        private NetworkCharacterController _ncc;
        private Renderer[] _visualRenderers;
        private TileGridNetworked _tileGrid;
        private GameManagerNetworked _gameManager;
        private MapManager _mapManager;
        private ChangeDetector _changeDetector;
        private GhostNetworkController _activeGhost;
        private readonly List<LagCompensatedHit> _lagHits = new List<LagCompensatedHit>(16);
        private float _baseGravity;
        private bool _hasSpeedParameter;
        private bool _hasGroundedParameter;
        private bool _hasVerticalSpeedParameter;
        private int _lastAnimatorStateHash;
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
            _visualRenderers = GetComponentsInChildren<Renderer>(true);
            NormalizeVisualScale();

            if (characterAnimator == null)
            {
                characterAnimator = GetComponent<Animator>();
                if (characterAnimator == null)
                    characterAnimator = GetComponentInChildren<Animator>(true);
            }
            if (characterAnimator != null)
            {
                characterAnimator.enabled = true;
                characterAnimator.applyRootMotion = false;
                characterAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            CacheAnimatorParameters();
        }

        private void NormalizeVisualScale()
        {
            if (_visualRenderers == null || _visualRenderers.Length == 0) return;

            Bounds bounds = _visualRenderers[0].bounds;
            for (int i = 1; i < _visualRenderers.Length; i++)
            {
                if (_visualRenderers[i] != null)
                    bounds.Encapsulate(_visualRenderers[i].bounds);
            }

            if (bounds.size.y >= 0.5f || bounds.size.y <= 0.001f) return;
            if (transform.childCount == 0)
            {
                Debug.LogError($"[{nameof(PlayerNetworkController)}] {name} has a tiny model but no visual child hierarchy to scale.", this);
                return;
            }

            float scaleFactor = 1.8f / bounds.size.y;
            CharacterController characterController = GetComponent<CharacterController>();
            float targetBottom = characterController != null
                ? transform.TransformPoint(
                    characterController.center - Vector3.up * (characterController.height * 0.5f)).y
                : transform.position.y;
            float scaledBottom = transform.position.y
                + (bounds.min.y - transform.position.y) * scaleFactor;
            float verticalOffset = targetBottom - scaledBottom;

            for (int i = 0; i < transform.childCount; i++)
            {
                Transform visualRoot = transform.GetChild(i);
                visualRoot.localPosition *= scaleFactor;
                visualRoot.localScale *= scaleFactor;
                visualRoot.position += Vector3.up * verticalOffset;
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

            // 4. Leer input de red y mantener ventanas de salto/dash en estado sincronizado.
            bool hasInput = GetInput(out NetworkInputData input);
            bool jumpHeld = hasInput && input.IsJumpHeld;
            bool dashHeld = hasInput && input.IsDashHeld;
            bool projectileHeld = hasInput && input.IsProjectileHeld;
            bool jumpPressed = jumpHeld && !JumpInputWasHeld;
            bool dashPressed = dashHeld && !DashInputWasHeld;
            bool projectilePressed = projectileHeld && !ProjectileInputWasHeld;
            JumpInputWasHeld = jumpHeld;
            DashInputWasHeld = dashHeld;
            ProjectileInputWasHeld = projectileHeld;

            if (_ncc.Grounded)
                CoyoteTimer = TickTimer.CreateFromSeconds(Runner, coyoteTime);
            if (jumpPressed)
                JumpBufferTimer = TickTimer.CreateFromSeconds(Runner, jumpBufferTime);

            bool inHitstun = !KnockbackHitstunTimer.ExpiredOrNotRunning(Runner);
            Vector3 moveDir = hasInput && !inHitstun
                ? new Vector3(input.Movement.x, 0f, input.Movement.y)
                : Vector3.zero;

            if (dashPressed && canUseCombat && !inHitstun &&
                DashCooldownTimer.ExpiredOrNotRunning(Runner))
            {
                DashDirection = moveDir.sqrMagnitude > 0.001f
                    ? moveDir.normalized
                    : transform.forward;
                DashCooldownTimer = TickTimer.CreateFromSeconds(Runner, dashCooldown);
                DashDurationTimer = TickTimer.CreateFromSeconds(Runner, dashDuration);
            }

            bool canJump = _ncc.Grounded || !CoyoteTimer.ExpiredOrNotRunning(Runner);
            if (!inHitstun && canJump && !JumpBufferTimer.ExpiredOrNotRunning(Runner))
            {
                bool wasGrounded = _ncc.Grounded;
                _ncc.Jump(ignoreGrounded: true);
                JumpBufferTimer = TickTimer.None;
                CoyoteTimer = TickTimer.None;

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

            bool dashActive = !inHitstun && !DashDurationTimer.ExpiredOrNotRunning(Runner);
            float originalMaxSpeed = _ncc.maxSpeed;
            if (dashActive)
            {
                moveDir = DashDirection;
                _ncc.maxSpeed = originalMaxSpeed * dashSpeedMultiplier;
            }

            _ncc.Move(moveDir);
            _ncc.maxSpeed = originalMaxSpeed;

            if (hasInput && canUseCombat && Object.HasStateAuthority)
            {
                if (input.IsTackleHeld && TackleCooldownTimer.ExpiredOrNotRunning(Runner))
                    ExecuteMeleeTackle();

                if (input.IsUsePowerUpHeld && EquippedPowerUp != PowerUpType.None && PowerUpCharges > 0)
                    ExecuteEquippedPowerUp();

                if (projectilePressed && ProjectileCooldownTimer.ExpiredOrNotRunning(Runner))
                    FireProjectile();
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

        private void FireProjectile()
        {
            if (!projectilePrefab.IsValid)
            {
                Debug.LogError($"[{nameof(PlayerNetworkController)}] Projectile prefab is not configured on {name}.", this);
                return;
            }

            Vector3 direction = blasterMuzzle != null
                ? blasterMuzzle.forward
                : transform.forward;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f)
                direction = Vector3.forward;
            direction.Normalize();

            Vector3 spawnPosition = blasterMuzzle != null
                ? blasterMuzzle.position
                : transform.position
                    + transform.forward * projectileSpawnForward
                    + Vector3.up * projectileSpawnHeight;
            Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
            NetworkObject spawnedObject = Runner.Spawn(projectilePrefab, spawnPosition, rotation);
            if (spawnedObject == null)
            {
                Debug.LogError($"[{nameof(PlayerNetworkController)}] Fusion failed to spawn the projectile for {name}.", this);
                return;
            }

            ColorFunProjectile projectile = spawnedObject.GetComponent<ColorFunProjectile>();
            if (projectile == null)
            {
                Runner.Despawn(spawnedObject);
                Debug.LogError($"[{nameof(PlayerNetworkController)}] Spawned projectile prefab has no {nameof(ColorFunProjectile)}.", this);
                return;
            }

            projectile.Initialize(Object.InputAuthority, direction);
            ProjectileCooldownTimer = TickTimer.CreateFromSeconds(Runner, projectileCooldown);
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
            ResetJumpAndDashState();
            IsAlive = false;
            EquippedPowerUp = PowerUpType.None;
            PowerUpCharges = 0;

            if (_gameManager == null)
                _gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            _gameManager?.ReportPlayerEliminated(Object.InputAuthority);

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

        private void OnTriggerEnter(Collider other)
        {
            if (Object != null && Object.IsValid && Object.HasStateAuthority &&
                IsAlive && IsHazardPit(other))
            {
                EliminateByHazard("HazardPit");
            }
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (Object != null && Object.IsValid && Object.HasStateAuthority &&
                IsAlive && hit != null && IsHazardPit(hit.collider))
            {
                EliminateByHazard("HazardPit");
            }
        }

        private static bool IsHazardPit(Collider collider)
        {
            if (collider == null) return false;

            Transform current = collider.transform;
            while (current != null)
            {
                if (string.Equals(current.name, "HazardPit", StringComparison.OrdinalIgnoreCase))
                    return true;
                current = current.parent;
            }

            return false;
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
            ResetJumpAndDashState();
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
                ResetJumpAndDashState();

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

            float horizontalSpeed = 0f;
            if (IsAlive || IsInLobby)
            {
                if (Object != null && Object.HasInputAuthority && _ncc != null)
                {
                    horizontalSpeed = new Vector2(_ncc.Velocity.x, _ncc.Velocity.z).magnitude;
                }
                else
                {
                    horizontalSpeed = NetworkedSpeed;
                }
            }

            if (_hasSpeedParameter)
                characterAnimator.SetFloat(SpeedAnimHash, horizontalSpeed, 0.08f, Time.deltaTime);

            bool grounded = _ncc != null && _ncc.Grounded;
            float verticalSpeed = _ncc != null ? _ncc.Velocity.y : 0f;
            if (_hasGroundedParameter)
                characterAnimator.SetBool(GroundedAnimHash, grounded);
            if (_hasVerticalSpeedParameter)
                characterAnimator.SetFloat(VerticalSpeedAnimHash, verticalSpeed);

            string stateName = ResolveAnimatorState(grounded, verticalSpeed, horizontalSpeed);
            if (string.IsNullOrEmpty(stateName)) return;

            int stateHash = Animator.StringToHash(stateName);
            if (stateHash == _lastAnimatorStateHash) return;
            characterAnimator.CrossFadeInFixedTime(stateHash, 0.12f, 0);
            _lastAnimatorStateHash = stateHash;
        }

        private void CacheAnimatorParameters()
        {
            if (characterAnimator == null) return;

            AnimatorControllerParameter[] parameters = characterAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == SpeedAnimHash)
                    _hasSpeedParameter = parameters[i].type == AnimatorControllerParameterType.Float;
                else if (parameters[i].nameHash == GroundedAnimHash)
                    _hasGroundedParameter = parameters[i].type == AnimatorControllerParameterType.Bool;
                else if (parameters[i].nameHash == VerticalSpeedAnimHash)
                    _hasVerticalSpeedParameter = parameters[i].type == AnimatorControllerParameterType.Float;
            }
        }

        private string ResolveAnimatorState(bool grounded, float verticalSpeed, float horizontalSpeed)
        {
            if (!grounded)
            {
                string airborneState = verticalSpeed > 0.1f ? "Jump" : "Fall";
                if (characterAnimator.HasState(0, Animator.StringToHash(airborneState)))
                    return airborneState;

                airborneState = verticalSpeed > 0.1f ? "Jumping" : "Falling";
                if (characterAnimator.HasState(0, Animator.StringToHash(airborneState)))
                    return airborneState;
            }

            string locomotionState = horizontalSpeed > 0.1f ? "Run" : "Idle";
            return characterAnimator.HasState(0, Animator.StringToHash(locomotionState))
                ? locomotionState
                : null;
        }

        private void ResetJumpAndDashState()
        {
            CoyoteTimer = TickTimer.None;
            JumpBufferTimer = TickTimer.None;
            DashCooldownTimer = TickTimer.None;
            DashDurationTimer = TickTimer.None;
            DashDirection = Vector3.zero;
            JumpInputWasHeld = false;
            DashInputWasHeld = false;
        }

        private void ApplyAliveVisualState(bool alive)
        {
            bool visible = alive || IsInLobby;
            if (liveVisualsRoot != null)
            {
                liveVisualsRoot.SetActive(visible);
            }
            else if (_visualRenderers != null)
            {
                for (int i = 0; i < _visualRenderers.Length; i++)
                {
                    if (_visualRenderers[i] != null)
                        _visualRenderers[i].enabled = visible;
                }
            }

            if (hitboxCollider != null) hitboxCollider.enabled = alive;

            CharacterController cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = alive;
        }

        public float GetTackleCooldownRemaining()
        {
            if (Runner == null || !TackleCooldownTimer.IsRunning) return 0f;
            return TackleCooldownTimer.RemainingTime(Runner) ?? 0f;
        }

        public float GetDashCooldownRemaining()
        {
            if (Runner == null || !DashCooldownTimer.IsRunning) return 0f;
            return DashCooldownTimer.RemainingTime(Runner) ?? 0f;
        }

        #endregion
    }
}
