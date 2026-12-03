using UnityEngine;
using ColorFun.Player;

namespace ColorFun.Hazards
{
    /// <summary>
    /// Base para zonas de muerte (Lava / Ácido) ejecutadas autoritativamente en el Host.
    /// </summary>
    public abstract class HazardBase : MonoBehaviour
    {
        [Header("Hazard Settings")]
        [SerializeField] protected string hazardName = "Hazard";
        [SerializeField] protected GameObject deathVfxPrefab;

        protected virtual void OnTriggerEnter(Collider other)
        {
            PlayerNetworkController player = other.GetComponentInParent<PlayerNetworkController>();
            if (player != null && player.IsAlive && player.HasStateAuthority)
            {
                if (deathVfxPrefab != null)
                {
                    Instantiate(deathVfxPrefab, other.ClosestPoint(transform.position), Quaternion.identity);
                }

                player.EliminateByHazard(hazardName);
            }
        }
    }
}
