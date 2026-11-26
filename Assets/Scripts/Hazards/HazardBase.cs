using UnityEngine;
using ColorFun.Player;

namespace ColorFun.Hazards
{
    /// <summary>
    /// Base para zonas de muerte en el abismo, lava y ácido.
    /// Ejecutado autoritativamente por el Host / Servidor.
    /// </summary>
    public abstract class HazardBase : MonoBehaviour
    {
        [Header("Hazard Settings")]
        [SerializeField] protected string hazardName = "Hazard";
        [SerializeField] protected GameObject deathVfxPrefab;
        [SerializeField] protected AudioClip deathSfx;

        protected virtual void OnTriggerEnter(Collider other)
        {
            var player = other.GetComponentInParent<PlayerNetworkController>();
            if (player != null && player.IsAlive)
            {
                OnPlayerKilled(player, other.ClosestPoint(transform.position));
            }
        }

        protected virtual void OnPlayerKilled(PlayerNetworkController player, Vector3 hitPoint)
        {
            if (deathVfxPrefab != null)
            {
                Instantiate(deathVfxPrefab, hitPoint, Quaternion.identity);
            }

            player.EliminateByHazard(hazardName);
        }
    }
}
