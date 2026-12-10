using Fusion;
using UnityEngine;
using ColorFun.Player;

namespace ColorFun.Networking
{
    public class ColorFunProjectile : NetworkBehaviour
    {
        [SerializeField, Min(0.1f)] private float speed = 16f;
        [SerializeField, Min(0.01f)] private float sphereCastRadius = 0.16f;
        [SerializeField, Min(0.1f)] private float lifetimeSeconds = 2.5f;
        [SerializeField, Min(0f)] private float horizontalKnockback = 9f;
        [SerializeField, Min(0f)] private float upwardKnockback = 3.5f;
        [SerializeField, Min(0f)] private float hitstunSeconds = 0.3f;
        [SerializeField] private LayerMask collisionMask = ~0;
        [SerializeField] private Color projectileColor = new Color(1f, 0.18f, 0.72f);

        [Networked] private PlayerRef Owner { get; set; }
        [Networked] private Vector3 FlightDirection { get; set; }
        [Networked] private TickTimer LifetimeTimer { get; set; }

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];
        private Collider _projectileCollider;
        private Renderer[] _renderers;

        private void Awake()
        {
            _projectileCollider = GetComponent<Collider>();
            _renderers = GetComponentsInChildren<Renderer>(true);
        }

        public override void Spawned()
        {
            ApplyProjectileColor();
        }

        public void Initialize(PlayerRef owner, Vector3 direction)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority || Runner == null)
            {
                Debug.LogError($"[{nameof(ColorFunProjectile)}] Initialization requires a spawned State Authority object.", this);
                return;
            }

            if (direction.sqrMagnitude < 0.001f)
            {
                Debug.LogError($"[{nameof(ColorFunProjectile)}] Cannot initialize with a zero direction.", this);
                Runner.Despawn(Object);
                return;
            }

            Owner = owner;
            FlightDirection = direction.normalized;
            LifetimeTimer = TickTimer.CreateFromSeconds(Runner, lifetimeSeconds);
        }

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority)
                return;

            if (FlightDirection.sqrMagnitude < 0.001f || LifetimeTimer.Expired(Runner))
            {
                Runner.Despawn(Object);
                return;
            }

            float travelDistance = speed * Runner.DeltaTime;
            int hitCount = Physics.SphereCastNonAlloc(
                transform.position,
                sphereCastRadius,
                FlightDirection,
                _hitBuffer,
                travelDistance,
                collisionMask,
                QueryTriggerInteraction.Collide);

            RaycastHit nearestHit = default;
            bool foundHit = false;
            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = _hitBuffer[i].collider;
                if (hitCollider == null || hitCollider == _projectileCollider)
                    continue;

                PlayerNetworkController hitPlayer = hitCollider.GetComponentInParent<PlayerNetworkController>();
                if (hitPlayer != null && hitPlayer.Object != null
                    && hitPlayer.Object.InputAuthority == Owner)
                    continue;

                if (!foundHit || _hitBuffer[i].distance < nearestHit.distance)
                {
                    nearestHit = _hitBuffer[i];
                    foundHit = true;
                }
            }

            if (foundHit)
            {
                PlayerNetworkController hitPlayer =
                    nearestHit.collider.GetComponentInParent<PlayerNetworkController>();
                if (hitPlayer != null && hitPlayer.IsAlive && !hitPlayer.IsInLobby)
                {
                    hitPlayer.ApplyNetworkKnockback(
                        FlightDirection * horizontalKnockback + Vector3.up * upwardKnockback,
                        hitstunSeconds);
                }

                Runner.Despawn(Object);
                return;
            }

            transform.position += FlightDirection * travelDistance;
        }

        private void ApplyProjectileColor()
        {
            if (_renderers == null)
                _renderers = GetComponentsInChildren<Renderer>(true);

            var propertyBlock = new MaterialPropertyBlock();
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer targetRenderer = _renderers[i];
                if (targetRenderer == null)
                    continue;

                targetRenderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor("_BaseColor", projectileColor);
                propertyBlock.SetColor("_Color", projectileColor);
                targetRenderer.SetPropertyBlock(propertyBlock);
            }
        }
    }
}
