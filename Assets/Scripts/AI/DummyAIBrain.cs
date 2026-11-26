using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Player;
using ColorFun.PowerUps;

namespace ColorFun.AI
{
    /// <summary>
    /// Inteligencia Artificial para los Rivales Dummy de prueba.
    /// Toma decisiones autónomas en tiempo real:
    /// 1. Busca y corre hacia la baldosa segura más cercana cuando se anuncia el color.
    /// 2. Empuja con Tackle a jugadores rivales cercanos si están en su camino o al borde.
    /// 3. Utiliza armas equipadas si tiene contrincantes en rango.
    /// 4. Salta y huye de mallas electrificadas y peligros de suelo.
    /// 5. Reaparece automáticamente si cae al foso tras 3 segundos.
    /// </summary>
    [RequireComponent(typeof(PlayerNetworkController))]
    public class DummyAIBrain : MonoBehaviour
    {
        [Header("AI Personality & Reaction")]
        [SerializeField] private float reactionDelay = 0.35f;
        [SerializeField] private float tackleAggressiveness = 0.65f;
        [SerializeField] private float roamSpeed = 0.5f;

        private PlayerNetworkController _pnc;
        private TileGridNetworked _grid;
        private GameManagerNetworked _gm;

        private TileController _targetSafeTile;
        private Vector3 _wanderDirection;
        private float _wanderTimer;
        private float _reactionTimer;
        private float _tackleCheckTimer;
        private float _respawnTimer = 0f;

        private void Awake()
        {
            _pnc = GetComponent<PlayerNetworkController>();
            _pnc.isAI = true; // Activa modo autónomo
        }

        private void Start()
        {
            _grid = FindAnyObjectByType<TileGridNetworked>();
            _gm = FindAnyObjectByType<GameManagerNetworked>();
            PickNewWanderDirection();
        }

        private void Update()
        {
            if (_pnc == null) return;
            if (_gm == null) _gm = FindAnyObjectByType<GameManagerNetworked>();

            // Manejo de Muerte y Respawn automático
            if (!_pnc.IsAlive)
            {
                if (_gm == null || !_gm.IsPracticeMode) return;

                _respawnTimer += Time.deltaTime;
                if (_respawnTimer >= 3.0f)
                {
                    _respawnTimer = 0f;
                    RespawnOnRandomTile();
                }
                return;
            }

            if (_grid == null) _grid = FindAnyObjectByType<TileGridNetworked>();

            Vector2 desiredMove = Vector2.zero;
            bool shouldJump = false;
            bool shouldTackle = false;
            bool shouldPowerUp = false;

            var loopState = _gm != null ? _gm.CurrentRoundState : RoundMicroLoopState.Scramble;

            // 1. TOMA DE DECISIONES DE NAVEGACIÓN Y SUPERVIVENCIA
            if (loopState == RoundMicroLoopState.Scramble || 
                loopState == RoundMicroLoopState.WarningFlicker || 
                loopState == RoundMicroLoopState.Collapse)
            {
                // Buscar la baldosa segura más cercana
                _reactionTimer += Time.deltaTime;
                if (_reactionTimer >= reactionDelay || _targetSafeTile == null || !_targetSafeTile.IsPhysicallyActive)
                {
                    _targetSafeTile = _grid != null ? _grid.GetNearestSafeTile(transform.position) : null;
                }

                if (_targetSafeTile != null)
                {
                    Vector3 toTile = _targetSafeTile.transform.position - transform.position;
                    toTile.y = 0;
                    float distToCenter = toTile.magnitude;

                    if (distToCenter > 0.8f)
                    {
                        // Correr con urgencia hacia la baldosa segura
                        Vector3 dir = toTile.normalized;
                        desiredMove = new Vector2(dir.x, dir.z);
                    }
                    else
                    {
                        // Ya está en el centro de la baldosa segura: micro-ajustes
                        desiredMove = Vector2.zero;
                    }
                }
            }
            else
            {
                // Deambular casual (Idle / Respiro / Telegraphing)
                _reactionTimer = 0f;
                _targetSafeTile = null;

                _wanderTimer -= Time.deltaTime;
                if (_wanderTimer <= 0f)
                {
                    PickNewWanderDirection();
                }

                // Evitar salirse de la arena mientras deambula
                if (transform.position.magnitude > 14f)
                {
                    Vector3 toCenter = (-transform.position).normalized;
                    _wanderDirection = toCenter;
                }

                desiredMove = new Vector2(_wanderDirection.x, _wanderDirection.z) * roamSpeed;
            }

            // 2. EVASIÓN DE PELIGROS DE PISO (Malla electrificada)
            RaycastHit groundHit;
            if (Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out groundHit, 1.8f))
            {
                var tile = groundHit.collider.GetComponentInParent<TileController>();
                if (tile != null && tile.SurfaceType == TileSurfaceType.ElectricGrid && tile.IsElectricActive)
                {
                    // Saltar para evitar electrocución
                    shouldJump = true;
                    desiredMove = -desiredMove; // Salir de la baldosa
                }
            }

            // 3. COMBATE Y TACKLE OPORTUNISTA
            _tackleCheckTimer -= Time.deltaTime;
            if (_tackleCheckTimer <= 0f)
            {
                _tackleCheckTimer = Random.Range(0.4f, 0.9f);

                Collider[] nearby = Physics.OverlapSphere(transform.position + transform.forward * 1.2f, 2.0f);
                foreach (var col in nearby)
                {
                    var otherPlayer = col.GetComponentInParent<PlayerNetworkController>();
                    if (otherPlayer != null && otherPlayer != _pnc && otherPlayer.IsAlive)
                    {
                        // Si tiene arma disponible, ¡la usa!
                        if (_pnc.ActivePowerUpType != (byte)PowerUpType.None)
                        {
                            shouldPowerUp = true;
                        }
                        // O lanza empujón (Tackle)
                        else if (_pnc.TackleCooldownTimer <= 0f && Random.value < tackleAggressiveness)
                        {
                            shouldTackle = true;
                        }
                        break;
                    }
                }
            }

            // Aplicar los inputs autónomos calculados
            _pnc.SetAIInputs(desiredMove, shouldJump, shouldTackle, shouldPowerUp);
        }

        private void PickNewWanderDirection()
        {
            _wanderTimer = Random.Range(1.8f, 3.5f);
            float angle = Random.Range(0f, 360f) * Mathf.Deg2Rad;
            _wanderDirection = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)).normalized;
        }

        private void RespawnOnRandomTile()
        {
            if (_grid != null && _grid.Tiles.Count > 0)
            {
                var safeTile = _grid.GetRandomSafeTile();
                if (safeTile != null && safeTile.IsPhysicallyActive)
                {
                    _pnc.RespawnAt(safeTile.transform.position + Vector3.up * 1.2f);
                    return;
                }

                // Si no hay baldosa segura activa en este momento, buscar cualquier baldosa física activa
                foreach (var tile in _grid.Tiles)
                {
                    if (tile != null && tile.IsPhysicallyActive)
                    {
                        _pnc.RespawnAt(tile.transform.position + Vector3.up * 1.2f);
                        return;
                    }
                }
            }
            _pnc.RespawnAt(new Vector3(0, 1.5f, 0));
        }
    }
}
