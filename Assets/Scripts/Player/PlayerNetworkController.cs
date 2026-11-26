using System;
using System.Collections;
using Fusion;
using UnityEngine;
using ColorFun.Networking;
using ColorFun.Ghost;
using ColorFun.PowerUps;
using ColorFun.Grid;
using ColorFun.Utils;
using ColorFun.Biomes;

namespace ColorFun.Player
{
    /// <summary>
    /// Controlador principal del jugador con predicción de cliente, autoridad en Host Mode,
    /// soporte de Inteligencia Artificial autónoma (Dummies) y compatibilidad total con pruebas fluidas en solitario.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerNetworkController : NetworkBehaviour
    {
        [Header("Control Mode")]
        [SerializeField] public bool isAI = false;

        private Vector2 _aiMovement;
        private bool _aiJump;
        private bool _aiTackle;
        private bool _aiPowerUp;

        public void SetAIInputs(Vector2 movement, bool jump, bool tackle, bool powerUp)
        {
            _aiMovement = movement;
            if (jump) _aiJump = true;
            if (tackle) _aiTackle = true;
            if (powerUp) _aiPowerUp = true;
        }
        [Header("Movement Tuning (Game Design Balance)")]
        [SerializeField] private float baseSpeed = 7.5f;
        [SerializeField] private float acceleration = 28f;
        [SerializeField] private float groundFriction = 20f;
        [SerializeField] private float iceFriction = 3.5f;
        [SerializeField] private float jumpHeight = 1.8f;
        [SerializeField] private float gravity = -22f;
        [SerializeField] private float coyoteTimeDuration = 0.15f;
        [SerializeField] private float jumpBufferDuration = 0.12f;

        [Header("Tackle / Push Attack")]
        [SerializeField] private float tackleImpulseForce = 11f;
        [SerializeField] private float tackleCooldown = 3f;
        [SerializeField] private float tackleRadius = 2.0f;
        [SerializeField] private LayerMask playerLayer;

        [Header("Visuals & Ghost Transition")]
        [SerializeField] private GameObject liveVisualsRoot;
        [SerializeField] private PlayerAppearance appearance;
        [SerializeField] private GhostNetworkController ghostController;

        // Propiedades Sincronizadas en Red
        [Networked] public NetworkBool IsAlive { get; set; } = true;
        [Networked] public NetworkBool IsGhost { get; set; } = false;
        [Networked] public int PlayerIndex { get; set; } = 0;
        [Networked] public float TackleCooldownTimer { get; set; }
        [Networked] public byte ActivePowerUpType { get; set; } = (byte)PowerUpType.None;
        [Networked] public int PowerUpCharges { get; set; } = 0;
        [Networked] public Vector3 ExternalVelocity { get; set; }

        // Simulación Local
        private CharacterController _cc;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private bool _canDoubleJump;
        private bool _isOnIce;
        private bool _isOnSlime;
        private float _speedBuffTimer;
        private float _slowDebuffTimer;
        private float _repulsorTimer;

        public PowerUpType CurrentPowerUp => (PowerUpType)ActivePowerUpType;

        public event Action<string> OnEliminated;
        public event Action OnTackled;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (appearance == null) appearance = GetComponentInChildren<PlayerAppearance>();
            if (ghostController == null) ghostController = GetComponentInChildren<GhostNetworkController>();
        }

        public override void Spawned()
        {
            if (appearance != null)
            {
                appearance.ApplyProfile(PlayerIndex);
            }

            if (ghostController != null)
            {
                ghostController.gameObject.SetActive(false);
            }
        }

        private float DeltaTime => (Runner != null) ? Runner.DeltaTime : Time.deltaTime;

        protected override void Update()
        {
            base.Update();

            // Detección estricta de caída al foso de peligro (Y <= -3.2f)
            if (IsAlive && transform.position.y <= -3.2f)
            {
                EliminateByHazard("Foso de Peligro");
                return;
            }

            if (!IsAlive) return;

            if (_cc == null) _cc = GetComponent<CharacterController>();

            // Temporizadores
            if (TackleCooldownTimer > 0f) TackleCooldownTimer -= Time.deltaTime;
            if (_speedBuffTimer > 0f) _speedBuffTimer -= Time.deltaTime;
            if (_slowDebuffTimer > 0f) _slowDebuffTimer -= Time.deltaTime;
            if (_repulsorTimer > 0f)
            {
                _repulsorTimer -= Time.deltaTime;
                ApplyRepulsorMagnetRadius();
            }

            // Lectura de entrada: si es IA toma las decisiones del DummyAIBrain, si no lee el teclado local
            Vector2 moveInput;
            bool jumpPressed;
            bool tacklePressed;
            bool powerUpPressed;

            if (isAI)
            {
                moveInput = _aiMovement;
                jumpPressed = _aiJump;
                tacklePressed = _aiTackle;
                powerUpPressed = _aiPowerUp;

                // Consumir disparadores únicos
                _aiJump = false;
                _aiTackle = false;
                _aiPowerUp = false;
            }
            else
            {
                moveInput = UnifiedInput.GetMovementVector();
                jumpPressed = UnifiedInput.GetKeyDown(KeyCode.Space);
                tacklePressed = UnifiedInput.GetKeyDown(KeyCode.F);
                powerUpPressed = UnifiedInput.GetKeyDown(KeyCode.E);
            }

            // 1. Manejo de Acciones
            if (tacklePressed && TackleCooldownTimer <= 0f)
            {
                ExecuteTackle();
            }

            if (powerUpPressed && ActivePowerUpType != (byte)PowerUpType.None)
            {
                ExecutePowerUp();
            }

            // 2. Manejo de Movimiento y Físicas
            ProcessDirectMovement(moveInput, jumpPressed);

            // 3. Desvanecer velocidad de impacto externo
            if (ExternalVelocity.sqrMagnitude > 0.01f)
            {
                _cc.Move(ExternalVelocity * Time.deltaTime);
                ExternalVelocity = Vector3.Lerp(ExternalVelocity, Vector3.zero, Time.deltaTime * 6f);
            }
        }

        public override void FixedUpdateNetwork()
        {
            // Si hay inputs de red autoritativos desde cliente remoto
            if (GetInput(out NetworkInputData input))
            {
                ProcessMovementInternal(input.Movement, input.IsJumpPressed, Runner != null ? Runner.DeltaTime : Time.fixedDeltaTime);
                if (input.IsTacklePressed && TackleCooldownTimer <= 0f) ExecuteTackle();
                if (input.IsUsePowerUpPressed && ActivePowerUpType != (byte)PowerUpType.None) ExecutePowerUp();
            }
        }

        private void ProcessDirectMovement(Vector2 moveInput, bool jumpPressed)
        {
            ProcessMovementInternal(moveInput, jumpPressed, Time.deltaTime);
        }

        private void ProcessMovementInternal(Vector2 moveInput, bool jumpPressed, float dt)
        {
            if (_cc == null || !_cc.enabled) return;

            bool isGrounded = _cc.isGrounded;

            if (isGrounded)
            {
                _coyoteTimer = coyoteTimeDuration;
                _canDoubleJump = true;
                _verticalVelocity = -2.5f; // Pegado al suelo
            }
            else
            {
                _coyoteTimer -= dt;
                _verticalVelocity += gravity * dt;
            }

            if (jumpPressed)
            {
                _jumpBufferTimer = jumpBufferDuration;
            }
            else
            {
                _jumpBufferTimer -= dt;
            }

            // Salto con Coyote Time y Doble Salto
            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
            }
            else if (jumpPressed && _canDoubleJump && !isGrounded)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -1.8f * gravity);
                _canDoubleJump = false;
            }

            // Velocidad y modificadores
            float currentSpeed = baseSpeed;
            if (_speedBuffTimer > 0f) currentSpeed *= 1.5f;
            if (_slowDebuffTimer > 0f) currentSpeed *= 0.4f;
            if (_isOnSlime) currentSpeed *= 0.25f;

            Vector3 targetDir = new Vector3(moveInput.x, 0, moveInput.y).normalized;
            Vector3 desiredVelocity = targetDir * currentSpeed;

            // Inercia (Hielo vs Suelo normal)
            float currentFriction = _isOnIce ? iceFriction : groundFriction;
            if (targetDir.sqrMagnitude < 0.01f)
            {
                _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, Vector3.zero, currentFriction * dt);
            }
            else
            {
                _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, desiredVelocity, acceleration * dt);
            }

            Vector3 finalMove = _horizontalVelocity + Vector3.up * _verticalVelocity;
            _cc.Move(finalMove * dt);

            if (targetDir.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(targetDir), dt * 16f);
            }
        }

        public void ExecuteTackle()
        {
            TackleCooldownTimer = tackleCooldown;

            Vector3 tackleCenter = transform.position + transform.forward * 1.4f + Vector3.up * 0.5f;
            Collider[] hits = Physics.OverlapSphere(tackleCenter, tackleRadius);

            foreach (var hit in hits)
            {
                var targetPlayer = hit.GetComponentInParent<PlayerNetworkController>();
                if (targetPlayer != null && targetPlayer != this && targetPlayer.IsAlive)
                {
                    Vector3 impulseDir = (transform.forward + Vector3.up * 0.3f).normalized;
                    targetPlayer.ApplyExternalImpulse(impulseDir * tackleImpulseForce);
                }
            }

            OnTackled?.Invoke();
        }

        public void ApplyExternalImpulse(Vector3 impulse)
        {
            ExternalVelocity += impulse;
            OnTackled?.Invoke();
        }

        public void ApplyVerticalImpulse(float upwardForce)
        {
            _verticalVelocity = upwardForce;
            _coyoteTimer = 0f;
        }

        public void TriggerWeaponFromUI()
        {
            if (ActivePowerUpType != (byte)PowerUpType.None)
            {
                ExecutePowerUp();
            }
            else
            {
                ExecuteTackle();
            }
        }

        private void ExecutePowerUp()
        {
            var pType = (PowerUpType)ActivePowerUpType;
            switch (pType)
            {
                case PowerUpType.SpeedFruit:
                    _speedBuffTimer = 3.5f;
                    ConsumePowerUpCharge();
                    break;

                case PowerUpType.RepulsorMagnet:
                    _repulsorTimer = 4.0f;
                    ConsumePowerUpCharge();
                    break;

                case PowerUpType.IndustrialBlower:
                    ExecuteBlowerCone();
                    ConsumePowerUpCharge();
                    break;

                case PowerUpType.GiantBounceHammer:
                    ExecuteBounceHammer();
                    ConsumePowerUpCharge();
                    break;

                case PowerUpType.DisplacementLaser:
                    StartCoroutine(DisplacementLaserRoutine());
                    ConsumePowerUpCharge();
                    break;

                case PowerUpType.SlowdownCannon:
                    ExecuteSlowdownCannon();
                    ConsumePowerUpCharge();
                    break;

                case PowerUpType.TileOverrideHack:
                    ExecuteTileOverrideHack();
                    ConsumePowerUpCharge();
                    break;

                case PowerUpType.SlimeBomb:
                    ExecuteSlimeBomb();
                    ConsumePowerUpCharge();
                    break;
            }
        }

        private void ExecuteBlowerCone()
        {
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            Collider[] hits = Physics.OverlapSphere(origin, 4.0f);
            foreach (var hit in hits)
            {
                var target = hit.GetComponentInParent<PlayerNetworkController>();
                if (target != null && target != this && target.IsAlive)
                {
                    Vector3 toTarget = (target.transform.position - transform.position).normalized;
                    if (Vector3.Angle(transform.forward, toTarget) < 22.5f)
                    {
                        float dist = Vector3.Distance(transform.position, target.transform.position);
                        float force = Mathf.Lerp(14f, 0f, dist / 4.0f);
                        target.ApplyExternalImpulse((toTarget + Vector3.up * 0.25f).normalized * force);
                    }
                }
            }

            // Visual de ráfaga de aire cónica
            StartCoroutine(BlowerVisualRoutine());
        }

        private IEnumerator BlowerVisualRoutine()
        {
            GameObject blast = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            blast.transform.position = transform.position + transform.forward * 1.5f + Vector3.up * 0.5f;
            blast.transform.localScale = new Vector3(2.5f, 1.2f, 2.5f);
            blast.GetComponent<Collider>().enabled = false;
            var rend = blast.GetComponent<MeshRenderer>();
            rend.material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            {
                color = new Color(0.8f, 0.95f, 1.0f, 0.45f)
            };

            float t = 0f;
            while (t < 0.25f)
            {
                t += Time.deltaTime;
                blast.transform.position += transform.forward * 16f * Time.deltaTime;
                blast.transform.localScale += Vector3.one * 5f * Time.deltaTime;
                yield return null;
            }
            Destroy(blast);
        }

        private void ExecuteBounceHammer()
        {
            StartCoroutine(GiantHammerSmashRoutine());
        }

        private IEnumerator GiantHammerSmashRoutine()
        {
            GameObject hammerRoot = new GameObject("GiantHammer_Visual");
            hammerRoot.transform.position = transform.position + transform.forward * 1.2f + Vector3.up * 1.6f;
            hammerRoot.transform.rotation = transform.rotation * Quaternion.Euler(-85f, 0, 0);

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // Mango del martillo
            GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            handle.transform.SetParent(hammerRoot.transform, false);
            handle.transform.localPosition = new Vector3(0, 0.6f, 0);
            handle.transform.localScale = new Vector3(0.18f, 0.8f, 0.18f);
            handle.GetComponent<Collider>().enabled = false;
            handle.GetComponent<MeshRenderer>().material = new Material(litShader) { color = new Color(0.45f, 0.25f, 0.10f) };

            // Cabeza del martillo gigante
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.transform.SetParent(hammerRoot.transform, false);
            head.transform.localPosition = new Vector3(0, 1.4f, 0);
            head.transform.localScale = new Vector3(1.8f, 1.1f, 1.2f);
            head.GetComponent<Collider>().enabled = false;
            var headMat = new Material(litShader) { color = new Color(1.0f, 0.35f, 0.05f) };
            headMat.EnableKeyword("_EMISSION");
            headMat.SetColor("_EmissionColor", new Color(1.0f, 0.4f, 0.1f) * 1.8f);
            head.GetComponent<MeshRenderer>().material = headMat;

            yield return new WaitForSeconds(0.25f);

            Vector3 impactPoint = transform.position + transform.forward * 2f;
            Collider[] hits = Physics.OverlapSphere(impactPoint, 3.0f);
            foreach (var hit in hits)
            {
                var target = hit.GetComponentInParent<PlayerNetworkController>();
                if (target != null && target != this && target.IsAlive)
                {
                    Vector3 pushDir = (target.transform.position - transform.position).normalized;
                    target.ApplyExternalImpulse((pushDir + Vector3.up * 0.45f).normalized * 16f);
                }
            }

            // Animación de impacto hacia adelante
            float t = 0f;
            Quaternion startRot = hammerRoot.transform.rotation;
            Quaternion hitRot = transform.rotation * Quaternion.Euler(75f, 0, 0);

            while (t < 0.14f)
            {
                t += Time.deltaTime;
                hammerRoot.transform.rotation = Quaternion.Slerp(startRot, hitRot, t / 0.14f);
                yield return null;
            }

            // Anillo de choque expansivo en el suelo
            GameObject shockRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shockRing.transform.position = impactPoint + Vector3.up * 0.05f;
            shockRing.transform.localScale = new Vector3(0.5f, 0.02f, 0.5f);
            shockRing.GetComponent<Collider>().enabled = false;
            var ringMat = new Material(litShader) { color = Color.yellow };
            ringMat.EnableKeyword("_EMISSION");
            ringMat.SetColor("_EmissionColor", Color.yellow * 2.5f);
            shockRing.GetComponent<MeshRenderer>().material = ringMat;

            float ringT = 0f;
            while (ringT < 0.25f)
            {
                ringT += Time.deltaTime;
                float s = Mathf.Lerp(0.5f, 6.5f, ringT / 0.25f);
                shockRing.transform.localScale = new Vector3(s, 0.02f, s);
                yield return null;
            }

            Destroy(shockRing);
            Destroy(hammerRoot, 0.1f);
        }

        private IEnumerator DisplacementLaserRoutine()
        {
            float elapsed = 0f;
            float duration = 1.5f;

            GameObject laserGo = new GameObject("LaserBeam_Active");
            LineRenderer line = laserGo.AddComponent<LineRenderer>();
            line.startWidth = 0.25f;
            line.endWidth = 0.12f;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            {
                color = Color.cyan
            };
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.cyan * 4.0f);
            line.material = mat;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                Vector3 origin = transform.position + Vector3.up * 0.7f + transform.forward * 0.5f;
                Vector3 direction = transform.forward;
                Vector3 endPos = origin + direction * 8.0f;

                if (Physics.Raycast(origin, direction, out RaycastHit hit, 8.0f))
                {
                    endPos = hit.point;
                    var target = hit.collider.GetComponentInParent<PlayerNetworkController>();
                    if (target != null && target != this && target.IsAlive)
                    {
                        target.ApplyExternalImpulse(direction * 8.0f * Time.deltaTime);
                    }
                }

                line.SetPosition(0, origin);
                line.SetPosition(1, endPos);
                yield return null;
            }

            Destroy(laserGo);
        }

        private void ExecuteSlowdownCannon()
        {
            Vector3 origin = transform.position + Vector3.up * 0.5f;
            if (Physics.Raycast(origin, transform.forward, out RaycastHit hit, 15f))
            {
                var target = hit.collider.GetComponentInParent<PlayerNetworkController>();
                if (target != null && target != this && target.IsAlive)
                {
                    target.ApplySlowDebuff(3f);
                }
            }
        }

        private void ExecuteTileOverrideHack()
        {
            if (Physics.Raycast(transform.position + Vector3.up, Vector3.down, out RaycastHit hit, 4.0f))
            {
                var tile = hit.collider.GetComponentInParent<TileController>();
                if (tile != null)
                {
                    tile.ApplyTileOverrideHack(2.2f);
                }
            }
        }

        private void ExecuteSlimeBomb()
        {
            if (Physics.Raycast(transform.position + Vector3.up, Vector3.down, out RaycastHit hit, 4.0f))
            {
                var tile = hit.collider.GetComponentInParent<TileController>();
                if (tile != null)
                {
                    tile.SetSlimePuddle(true);
                }
            }
        }

        private void ApplyRepulsorMagnetRadius()
        {
            Collider[] hits = Physics.OverlapSphere(transform.position, 1.5f);
            foreach (var hit in hits)
            {
                var target = hit.GetComponentInParent<PlayerNetworkController>();
                if (target != null && target != this && target.IsAlive)
                {
                    Vector3 repulseDir = (target.transform.position - transform.position).normalized;
                    target.ApplyExternalImpulse(repulseDir * 18.0f * Time.deltaTime);
                }
            }
        }

        public void AssignPowerUp(PowerUpType type, int charges)
        {
            ActivePowerUpType = (byte)type;
            PowerUpCharges = charges;
        }

        public void ConsumePowerUpCharge()
        {
            PowerUpCharges--;
            if (PowerUpCharges <= 0)
            {
                ActivePowerUpType = (byte)PowerUpType.None;
                PowerUpCharges = 0;
            }
        }

        public void ApplySlowDebuff(float duration)
        {
            _slowDebuffTimer = duration;
        }

        public void SetSurfaceModifiers(bool onIce, bool onSlime)
        {
            _isOnIce = onIce;
            _isOnSlime = onSlime;
        }

        public void EliminateByHazard(string hazardName)
        {
            if (!IsAlive) return;

            IsAlive = false;
            IsGhost = true;

            if (_cc != null) _cc.enabled = false;
            if (liveVisualsRoot != null) liveVisualsRoot.SetActive(false);

            // Efecto visual de muerte / poof
            CreateDeathPoofVfx(transform.position);

            if (ghostController != null)
            {
                ghostController.gameObject.SetActive(true);
                ghostController.ActivateGhost(transform.position + Vector3.up * 2f);
            }

            OnEliminated?.Invoke(hazardName);

        }

        private void CreateDeathPoofVfx(Vector3 pos)
        {
            GameObject poof = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            poof.name = "DeathPoof_VFX";
            poof.transform.position = pos;
            poof.transform.localScale = Vector3.one * 1.5f;
            Destroy(poof.GetComponent<Collider>());

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(litShader) { color = new Color(1.0f, 0.3f, 0.1f, 0.8f) };
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(1.0f, 0.5f, 0.1f) * 2.5f);
            poof.GetComponent<MeshRenderer>().material = mat;

            Destroy(poof, 0.5f);
        }

        public void RespawnAt(Vector3 spawnPosition)
        {
            IsAlive = true;
            IsGhost = false;

            if (ghostController != null)
            {
                ghostController.gameObject.SetActive(false);
            }

            if (liveVisualsRoot != null)
            {
                liveVisualsRoot.SetActive(true);
            }

            transform.position = spawnPosition;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            ExternalVelocity = Vector3.zero;
            _isOnIce = false;
            _isOnSlime = false;
            if (_cc != null) _cc.enabled = true;
            if (GameManagerNetworked.Instance != null &&
                GameManagerNetworked.Instance.Object != null &&
                GameManagerNetworked.Instance.Object.HasStateAuthority)
            {
                GameManagerNetworked.Instance.RefreshLivingPlayerCount();
            }
        }

        public void ResetMatchState(Vector3 spawnPosition)
        {
            RespawnAt(spawnPosition);
            AssignPowerUp(PowerUpType.None, 0);
            TackleCooldownTimer = 0f;
            _speedBuffTimer = 0f;
            _slowDebuffTimer = 0f;
            _repulsorTimer = 0f;
        }
    }
}
