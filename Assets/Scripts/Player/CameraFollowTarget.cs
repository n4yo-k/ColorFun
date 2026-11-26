using UnityEngine;

namespace ColorFun.Player
{
    /// <summary>
    /// Seguimiento suave de cámara isométrica en tercera persona centrado en el jugador.
    /// </summary>
    public class CameraFollowTarget : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0, 28f, -30f);
        [SerializeField] private float smoothSpeed = 6f;

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                var player = FindAnyObjectByType<PlayerNetworkController>();
                if (player != null) target = player.transform;
                else return;
            }

            Vector3 desiredPosition = target.position + offset;
            transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(42f, 0f, 0f);
        }
    }
}
