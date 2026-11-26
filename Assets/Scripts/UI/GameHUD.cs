using UnityEngine;
using UnityEngine.UI;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Player;

namespace ColorFun.UI
{
    /// <summary>
    /// HUD principal de la partida: Anuncio gigante del color seguro, temporizador de ronda,
    /// contador de sobrevivientes y estado del torneo.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        [Header("Announcement Banner")]
        [SerializeField] private GameObject announcementRoot;
        [SerializeField] private Text safeColorText;
        [SerializeField] private Image safeColorPreviewImage;

        [Header("Round & Timer Info")]
        [SerializeField] private Text phaseTitleText;
        [SerializeField] private Text timerText;
        [SerializeField] private Slider timerBar;
        [SerializeField] private Text livingPlayersText;

        [Header("Player Status")]
        [SerializeField] private GameObject ghostPromptBanner;
        [SerializeField] private Text powerUpText;

        [Header("Managers")]
        [SerializeField] private GameManagerNetworked gameManager;
        [SerializeField] private TileGridNetworked grid;

        private void Start()
        {
            if (gameManager == null) gameManager = GameManagerNetworked.Instance;
            if (grid == null) grid = FindAnyObjectByType<TileGridNetworked>();

            if (grid != null)
            {
                grid.OnSafeColorAnnounced += HandleSafeColorAnnounced;
            }

            if (ghostPromptBanner != null) ghostPromptBanner.SetActive(false);
        }

        private void Update()
        {
            if (gameManager == null) return;

            // Actualizar tiempo de ronda
            if (timerText != null)
            {
                timerText.text = $"{gameManager.RoundTimer:0.0}s";
            }

            // Actualizar fase
            if (phaseTitleText != null)
            {
                phaseTitleText.text = gameManager.CurrentPhase switch
                {
                    GamePhase.Phase1_Qualification => "FASE 1: CLASIFICACIÓN (8 > 4)",
                    GamePhase.Phase2_SemiFinal => "FASE 2: SEMIFINAL (4 > 2)",
                    GamePhase.Phase3_FinalDuel => "FASE 3: DUELO FINAL (2 > 1)",
                    GamePhase.VictoryScreen => "¡VICTORIA!",
                    _ => "COLOR FUN"
                };
            }

            // Actualizar contador de vivos
            if (livingPlayersText != null)
            {
                livingPlayersText.text = $"Sobrevivientes: {gameManager.LivingPlayerCount}";
            }

            // Estado del microloop
            bool isTelegraphing = gameManager.CurrentRoundState == RoundMicroLoopState.Telegraphing;
            if (announcementRoot != null)
            {
                announcementRoot.SetActive(isTelegraphing || gameManager.CurrentRoundState == RoundMicroLoopState.Scramble);
            }
        }

        private void HandleSafeColorAnnounced(TileColorType colorType)
        {
            if (safeColorText != null)
            {
                safeColorText.text = $"¡CORRE AL {colorType.ToDisplayName()}!";
                safeColorText.color = colorType.ToColor();
            }

            if (safeColorPreviewImage != null)
            {
                safeColorPreviewImage.color = colorType.ToColor();
            }
        }
    }
}
