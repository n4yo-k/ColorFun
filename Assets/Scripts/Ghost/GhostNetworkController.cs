using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Player;

namespace ColorFun.Ghost
{
    public enum GhostSabotageType : byte
    {
        None = 0,
        BananaPeel = 1,     // Cáscara de plátano (ragdoll 1s)
        TrollingMist = 2,   // Niebla troll que oscurece pantalla 1.2s
        LightNudge = 3      // Empujón espectral leve
    }

    /// <summary>
    /// Controlador del jugador eliminado en Modo Fantasma.
    /// Vuelo noclip acotado a la arena, recolección de ectoplasma y sabotajes en red.
    /// </summary>
    public class GhostNetworkController : NetworkBehaviour
    {
        [Header("Movement Settings")]
        [SerializeField] private float flySpeed = 6.0f;
        [SerializeField] private Vector3 arenaMinBounds = new Vector3(-14, 0.5f, -14);
        [SerializeField] private Vector3 arenaMaxBounds = new Vector3(14, 8f, 14);

        [Header("Ectoplasm & Sabotages")]
        [SerializeField] private int ectoChargesRequired = 3;
        [SerializeField] private GameObject bananaPeelPrefab;

        [Header("Visuals (Conditional Visibility)")]
        [SerializeField] private MeshRenderer ghostRenderer;
        [SerializeField] private Color ghostLivingViewColor = new Color(0.8f, 0.9f, 1.0f, 0.1f);
        [SerializeField] private Color ghostSpectatorViewColor = new Color(0.6f, 0.95f, 1.0f, 0.75f);

        [Networked] public int EctoCharges { get; set; } = 0;
        [Networked] public byte ReadySabotage { get; set; } = (byte)GhostSabotageType.None;

        public event Action<int> OnEctoCollected;
        public event Action<GhostSabotageType> OnSabotageReady;

        private CharacterController _cc;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
        }

        public void ActivateGhost(Vector3 spawnPosition)
        {
            transform.position = spawnPosition;
            if (_cc != null) _cc.enabled = false; // Sin colisión física con vivos

            UpdateVisibility(false);
        }

        public void UpdateVisibility(bool isViewerGhost)
        {
            if (ghostRenderer == null) return;
            // Si el observador es vivo, es casi invisible (alpha 0.1)
            // Si el observador es fantasma, es claramente visible
            Color c = isViewerGhost ? ghostSpectatorViewColor : ghostLivingViewColor;
            ghostRenderer.material.color = c;
        }

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasInputAuthority && !Application.isEditor) return;

            // Movimiento de vuelo 3D (WASD + Espacio/Ctrl para altura)
            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            float up = 0f;
            if (Input.GetKey(KeyCode.Space)) up += 1f;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.C)) up -= 1f;

            Vector3 move = (new Vector3(h, up, v)).normalized * flySpeed * Runner.DeltaTime;
            transform.position += move;

            // Acotar a la arena
            Vector3 p = transform.position;
            p.x = Mathf.Clamp(p.x, arenaMinBounds.x, arenaMaxBounds.x);
            p.y = Mathf.Clamp(p.y, arenaMinBounds.y, arenaMaxBounds.y);
            p.z = Mathf.Clamp(p.z, arenaMinBounds.z, arenaMaxBounds.z);
            transform.position = p;

            // Uso de sabotaje
            if (Input.GetKeyDown(KeyCode.E) && ReadySabotage != (byte)GhostSabotageType.None)
            {
                TriggerSabotage();
            }
        }

        public void AddEctoOrb()
        {
            EctoCharges++;
            OnEctoCollected?.Invoke(EctoCharges);

            if (EctoCharges >= ectoChargesRequired)
            {
                EctoCharges = 0;
                ReadySabotage = (byte)UnityEngine.Random.Range(1, 4);
                OnSabotageReady?.Invoke((GhostSabotageType)ReadySabotage);
            }
        }

        private void TriggerSabotage()
        {
            var sabotage = (GhostSabotageType)ReadySabotage;
            ReadySabotage = (byte)GhostSabotageType.None;

            switch (sabotage)
            {
                case GhostSabotageType.BananaPeel:
                    SpawnBananaPeel();
                    break;
                case GhostSabotageType.TrollingMist:
                    ApplyTrollingMistToNearestPlayer();
                    break;
                case GhostSabotageType.LightNudge:
                    ApplyNudgeToNearestPlayer();
                    break;
            }
        }

        private void SpawnBananaPeel()
        {
            Vector3 floorPos = new Vector3(transform.position.x, 0.2f, transform.position.z);
            if (bananaPeelPrefab != null)
            {
                Instantiate(bananaPeelPrefab, floorPos, Quaternion.identity);
            }
            else
            {
                GameObject banana = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                banana.name = "SpectralBananaPeel";
                banana.transform.position = floorPos;
                banana.transform.localScale = new Vector3(0.5f, 0.05f, 0.5f);
                banana.GetComponent<Collider>().isTrigger = true;
                banana.AddComponent<SpectralBananaTrap>();
            }
        }

        private void ApplyTrollingMistToNearestPlayer()
        {
            var nearest = FindNearestLivingPlayer();
            if (nearest != null)
            {
                nearest.ApplySlowDebuff(1.2f);
            }
        }

        private void ApplyNudgeToNearestPlayer()
        {
            var nearest = FindNearestLivingPlayer();
            if (nearest != null)
            {
                Vector3 pushDir = (nearest.transform.position - transform.position).normalized;
                nearest.ApplyExternalImpulse((pushDir + Vector3.up * 0.1f).normalized * 4.0f);
            }
        }

        private PlayerNetworkController FindNearestLivingPlayer()
        {
            PlayerNetworkController closest = null;
            float minDist = float.MaxValue;
            var allPlayers = FindObjectsByType<PlayerNetworkController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var p in allPlayers)
            {
                if (p.IsAlive)
                {
                    float d = Vector3.Distance(transform.position, p.transform.position);
                    if (d < minDist)
                    {
                        minDist = d;
                        closest = p;
                    }
                }
            }
            return closest;
        }
    }

    /// <summary>
    /// Cáscara de plátano espectral: resbala al jugador vivo que la pisa durante 1 segundo.
    /// </summary>
    public class SpectralBananaTrap : MonoBehaviour
    {
        private void OnTriggerEnter(Collider other)
        {
            var player = other.GetComponentInParent<PlayerNetworkController>();
            if (player != null && player.IsAlive)
            {
                Vector3 slipDir = player.transform.forward * 8f;
                player.ApplyExternalImpulse(slipDir);
                player.ApplySlowDebuff(1.0f);
                Destroy(gameObject);
            }
        }
    }
}
