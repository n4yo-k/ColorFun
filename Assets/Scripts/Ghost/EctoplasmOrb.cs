using Fusion;
using UnityEngine;

namespace ColorFun.Ghost
{
    /// <summary>
    /// Orbe de ectoplasma en red recolectable por jugadores en Modo Fantasma.
    /// </summary>
    public class EctoplasmOrb : NetworkBehaviour
    {
        [Header("Animation & VFX")]
        [SerializeField] private float bobbingSpeed = 3.0f;
        [SerializeField] private float bobbingHeight = 0.35f;
        [SerializeField] private float rotationSpeed = 120f;
        [SerializeField] private GameObject collectVfxPrefab;

        [Networked] public NetworkBool IsCollected { get; set; }

        private Vector3 _basePosition;

        public override void Spawned()
        {
            _basePosition = transform.position;
        }

        public override void Render()
        {
            if (IsCollected) return;

            float yOffset = Mathf.Sin(Time.time * bobbingSpeed) * bobbingHeight;
            transform.position = _basePosition + Vector3.up * yOffset;
            transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.World);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!Object.HasStateAuthority || IsCollected) return;

            GhostNetworkController ghost = other.GetComponentInParent<GhostNetworkController>();
            if (ghost == null || ghost.HasTrollingMist) return;

            IsCollected = true;
            ghost.CollectEctoplasmOrb();

            if (collectVfxPrefab != null)
            {
                Instantiate(collectVfxPrefab, transform.position, Quaternion.identity);
            }

            Runner.Despawn(Object);
        }
    }
}
