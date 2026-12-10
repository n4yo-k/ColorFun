using UnityEngine;
using Fusion;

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

        private bool _hasSnappedToTarget;

        private void Awake()
        {
            if (TryGetComponent<Camera>(out var cam))
            {
                cam.fieldOfView = fieldOfView;
            }
        }

        public void SetTarget(Transform newTarget)
        {
            if (newTarget == null) return;
            target = newTarget;
            SnapToTarget();
        }

        private void LateUpdate()
        {
            if (target == null || !target.gameObject.activeInHierarchy)
            {
                target = FindLocalPlayerTarget();
                if (target == null) return;
                SnapToTarget();
            }

            Vector3 desiredPosition = target.position + offset;
            if (_hasSnappedToTarget)
                transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
            else
                transform.position = desiredPosition;

            ApplyCameraPitch();
        }

        private Transform FindLocalPlayerTarget()
        {
            foreach (NetworkRunner runner in NetworkRunner.Instances)
            {
                if (runner == null || !runner.IsRunning || !runner.LocalPlayer.IsValid) continue;

                NetworkObject playerObject = runner.GetPlayerObject(runner.LocalPlayer);
                if (playerObject != null && playerObject.IsValid)
                {
                    PlayerNetworkController controller = playerObject.GetComponent<PlayerNetworkController>();
                    if (controller != null) return controller.transform;
                }
            }

            PlayerNetworkController[] players =
                FindObjectsByType<PlayerNetworkController>(FindObjectsInactive.Exclude);
            foreach (PlayerNetworkController player in players)
            {
                if (player.Object != null && player.Object.HasInputAuthority)
                    return player.transform;
            }

            return null;
        }

        private void SnapToTarget()
        {
            if (target == null) return;
            transform.position = target.position + offset;
            ApplyCameraPitch();
            _hasSnappedToTarget = true;
        }

        private void ApplyCameraPitch()
        {
            transform.LookAt(target.position + Vector3.up * 1.2f);
            Vector3 angles = transform.eulerAngles;
            angles.x = cameraPitch;
            transform.rotation = Quaternion.Euler(angles);
        }
    }
}
