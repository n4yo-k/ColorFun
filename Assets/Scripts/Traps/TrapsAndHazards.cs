using System.Collections;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Player;

namespace ColorFun.Traps
{
    /// <summary>
    /// Proyector de Hologramas Falsos (Fake Tile Projector).
    /// Muestra un color seguro engañoso en una baldosa incorrecta durante 5s o hasta ser pisada.
    /// </summary>
    public class FakeTileProjector : MonoBehaviour
    {
        [SerializeField] private float duration = 5.0f;
        private TileController _targetTile;

        public void Deploy(TileController tile, TileColorType safeColor)
        {
            _targetTile = tile;
            if (_targetTile != null)
            {
                _targetTile.ApplyFakeHologram(safeColor, duration);
            }
            Destroy(gameObject, duration);
        }

        private void OnTriggerEnter(Collider other)
        {
            var player = other.GetComponentInParent<PlayerNetworkController>();
            if (player != null && player.IsAlive)
            {
                // Al ser pisada se disipa el holograma antes de tiempo
                if (_targetTile != null)
                {
                    _targetTile.SetColor(_targetTile.CurrentColor);
                }
                Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// Mina de Humo Cegador.
    /// Explota al pisarla creando una nube de gas por 4s que bloquea la UI y nombres.
    /// </summary>
    public class BlindingSmokeMine : MonoBehaviour
    {
        [SerializeField] private float smokeDuration = 4.0f;
        [SerializeField] private GameObject smokeCloudVfx;
        private bool _isTriggered = false;

        private void OnTriggerEnter(Collider other)
        {
            if (_isTriggered) return;

            var player = other.GetComponentInParent<PlayerNetworkController>();
            if (player != null && player.IsAlive)
            {
                _isTriggered = true;
                if (smokeCloudVfx != null)
                {
                    Instantiate(smokeCloudVfx, transform.position, Quaternion.identity);
                }
                player.ApplySlowDebuff(1.5f);
                Destroy(gameObject, smokeDuration);
            }
        }
    }

    /// <summary>
    /// Visor de Baldosa Segura.
    /// Activa un parpadeo de 2s revelando la baldosa correcta.
    /// </summary>
    public class SafeTileRevealer : MonoBehaviour
    {
        public static void RevealSafeTile(TileGridNetworked grid, float duration = 2.0f)
        {
            if (grid == null) return;
            var safeTile = grid.GetRandomSafeTile();
            if (safeTile != null)
            {
                safeTile.SetFlickering(true);
                // Detiene el parpadeo tras la duración
                safeTile.StartCoroutine(StopFlickerAfter(safeTile, duration));
            }
        }

        private static IEnumerator StopFlickerAfter(TileController tile, float duration)
        {
            yield return new WaitForSeconds(duration);
            if (tile != null) tile.SetFlickering(false);
        }
    }
}
