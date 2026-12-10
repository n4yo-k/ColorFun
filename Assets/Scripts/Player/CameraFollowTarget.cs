using UnityEngine;

namespace ColorFun.Player
{
    /// <summary>
    /// Seguimiento suave de cámara isométrica en tercera persona centrado en el jugador.
    /// </summary>
    public class CameraFollowTarget : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 3.5f, -5.0f);
        [SerializeField, Range(15f, 60f)] private float cameraPitch = 32f;
        [SerializeField] private float smoothSpeed = 6f;
        [SerializeField] private float fieldOfView = 60f;

        private void Awake()
        {
            if (TryGetComponent<Camera>(out var cam))
            {
                cam.fieldOfView = fieldOfView;
            }
        }

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
        }

        private void LateUpdate()
        {
            if (target == null || !target.gameObject.activeInHierarchy)
{
    target = null;
    var players = FindObjectsByType<PlayerNetworkController>(FindObjectsSortMode.None);
    foreach (var p in players)
    {
        if (p.Object != null && p.Object.HasInputAuthority)
        {
            target = p.transform;
            break;
        }
    }
    if (target == null) return;
}

            Vector3 desiredPosition = target.position + offset;
            transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
            transform.LookAt(target.position + Vector3.up * 1.2f);
        }
    }
}
