using System;
using Fusion;
using UnityEngine;
using ColorFun.Networking;
using ColorFun.Player;
using ColorFun.UI;

namespace ColorFun.Ghost
{
    /// <summary>
    /// Controlador del Modo Fantasma Simplificado (MVP).
    /// Vuelo libre acotado a la arena, visibilidad tenue (alpha 0.1) o invisible para vivos,
    /// recolección de 3 orbes de ectoplasma y activación de Niebla Trolling (1.2s) por RPC dirigido.
    /// </summary>
    public class GhostNetworkController : NetworkBehaviour
    {
        public const int EctoplasmRequired = 3;

        [Header("Flight & Bounds")]
        [SerializeField] private float flySpeed = 7.5f;
        [SerializeField] private Vector3 arenaMinBounds = new Vector3(-16f, 1.0f, -16f);
        [SerializeField] private Vector3 arenaMaxBounds = new Vector3(16f, 9.0f, 16f);

        [Header("Trolling Mist Sabotage")]
        [SerializeField] private float trollingMistDuration = 1.2f;
        [SerializeField] private float sabotageMaxRange = 18f;

        [Header("Conditional Visibility")]
        [SerializeField] private Renderer[] ghostRenderers;
        [SerializeField] private bool hideCompletelyFromLiving = false;
        [SerializeField, Range(0f, 1f)] private float livingObserverAlpha = 0.1f;
        [SerializeField, Range(0f, 1f)] private float ghostObserverAlpha = 0.75f;

        [Networked] public int EctoplasmCount { get; set; }
        [Networked] public NetworkBool HasTrollingMist { get; set; }

        public event Action<int> OnEctoplasmChanged;
        public event Action<bool> OnSabotageReadyChanged;

        private ChangeDetector _changeDetector;
        private MaterialPropertyBlock _propBlock;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public override void Spawned()
        {
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            _propBlock = new MaterialPropertyBlock();

            if (ghostRenderers == null || ghostRenderers.Length == 0)
            {
                ghostRenderers = GetComponentsInChildren<Renderer>(true);
            }

            UpdateConditionalVisibility();
        }

        public override void FixedUpdateNetwork()
        {
            if (GetInput(out NetworkInputData input))
            {
                float vertical = 0f;
                if (input.IsVerticalUpHeld) vertical += 1f;
                if (input.IsVerticalDownHeld) vertical -= 1f;

                Vector3 move = new Vector3(input.Movement.x, vertical, input.Movement.y);
                if (move.sqrMagnitude > 1f) move.Normalize();

                Vector3 nextPos = transform.position + move * (flySpeed * Runner.DeltaTime);
                nextPos.x = Mathf.Clamp(nextPos.x, arenaMinBounds.x, arenaMaxBounds.x);
                nextPos.y = Mathf.Clamp(nextPos.y, arenaMinBounds.y, arenaMaxBounds.y);
                nextPos.z = Mathf.Clamp(nextPos.z, arenaMinBounds.z, arenaMaxBounds.z);
                transform.position = nextPos;

                if (move.sqrMagnitude > 0.01f)
                {
                    Vector3 look = new Vector3(move.x, 0f, move.z);
                    if (look.sqrMagnitude > 0.001f)
                        transform.rotation = Quaternion.LookRotation(look, Vector3.up);
                }

                if (Object.HasStateAuthority && input.IsUsePowerUpHeld && HasTrollingMist)
                {
                    TryTriggerTrollingMist();
                }
            }
        }

        public void CollectEctoplasmOrb()
        {
            if (!Object.HasStateAuthority || HasTrollingMist) return;

            EctoplasmCount++;
            if (EctoplasmCount >= EctoplasmRequired)
            {
                EctoplasmCount = 0;
                HasTrollingMist = true;
            }
        }

        private void TryTriggerTrollingMist()
        {
            PlayerNetworkController target = FindNearestLivingPlayer();
            if (target == null) return;

            HasTrollingMist = false;
            RPC_TriggerTrollingMist(target.Object.InputAuthority, trollingMistDuration);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_TriggerTrollingMist([RpcTarget] PlayerRef targetPlayer, float duration)
        {
            if (Runner != null && targetPlayer != Runner.LocalPlayer) return;

            if (GameHUD.Instance != null)
            {
                GameHUD.Instance.ActivateTrollingMistOverlay(duration);
            }
        }

        private PlayerNetworkController FindNearestLivingPlayer()
        {
            PlayerNetworkController best = null;
            float bestDistSqr = sabotageMaxRange * sabotageMaxRange;

            PlayerNetworkController[] players = FindObjectsByType<PlayerNetworkController>();
            for (int i = 0; i < players.Length; i++)
            {
                PlayerNetworkController p = players[i];
                if (p == null || !p.IsAlive) continue;

                float distSqr = (p.transform.position - transform.position).sqrMagnitude;
                if (distSqr <= bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    best = p;
                }
            }

            return best;
        }

        public override void Render()
        {
            if (_changeDetector != null)
            {
                foreach (var change in _changeDetector.DetectChanges(this))
                {
                    if (change == nameof(EctoplasmCount))
                        OnEctoplasmChanged?.Invoke(EctoplasmCount);
                    else if (change == nameof(HasTrollingMist))
                        OnSabotageReadyChanged?.Invoke(HasTrollingMist);
                }
            }

            UpdateConditionalVisibility();
        }

        private void UpdateConditionalVisibility()
        {
            if (ghostRenderers == null || ghostRenderers.Length == 0) return;

            bool localViewerIsLiving = IsLocalViewerLiving();
            bool shouldHide = localViewerIsLiving && hideCompletelyFromLiving && !Object.HasInputAuthority;
            float targetAlpha = (localViewerIsLiving && !Object.HasInputAuthority) ? livingObserverAlpha : ghostObserverAlpha;

            for (int i = 0; i < ghostRenderers.Length; i++)
            {
                Renderer rend = ghostRenderers[i];
                if (rend == null) continue;

                rend.enabled = !shouldHide;
                if (shouldHide) continue;

                if (_propBlock == null) _propBlock = new MaterialPropertyBlock();
                rend.GetPropertyBlock(_propBlock);
                Color c = new Color(0.55f, 0.92f, 1.0f, targetAlpha);
                _propBlock.SetColor(BaseColorId, c);
                rend.SetPropertyBlock(_propBlock);
            }
        }

        private bool IsLocalViewerLiving()
        {
            if (Runner == null) return false;
            if (Runner.TryGetPlayerObject(Runner.LocalPlayer, out NetworkObject localPlayerObj) &&
                localPlayerObj != null &&
                localPlayerObj.TryGetComponent(out PlayerNetworkController pnc))
            {
                return pnc.IsAlive;
            }
            return false;
        }
    }
}
