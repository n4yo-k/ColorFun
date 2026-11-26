using UnityEngine;

namespace ColorFun.Ghost
{
    /// <summary>
    /// Orbe de ectoplasma flotante en el aire para jugadores en Modo Fantasma.
    /// </summary>
    public class EctoplasmOrb : MonoBehaviour
    {
        [SerializeField] private float bobbingSpeed = 3f;
        [SerializeField] private float bobbingHeight = 0.35f;
        [SerializeField] private float rotationSpeed = 120f;
        [SerializeField] private GameObject collectVfx;

        private Vector3 _basePos;

        private void Start()
        {
            _basePos = transform.position;
        }

        private void Update()
        {
            float yOffset = Mathf.Sin(Time.time * bobbingSpeed) * bobbingHeight;
            transform.position = _basePos + Vector3.up * yOffset;
            transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.World);
        }

        private void OnTriggerEnter(Collider other)
        {
            var ghost = other.GetComponentInParent<GhostNetworkController>();
            if (ghost != null)
            {
                ghost.AddEctoOrb();
                if (collectVfx != null)
                {
                    Instantiate(collectVfx, transform.position, Quaternion.identity);
                }
                Destroy(gameObject);
            }
        }
    }
}
