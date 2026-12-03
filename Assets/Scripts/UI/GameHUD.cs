using System.Collections;
using System.Text;
using Fusion;
using UnityEngine;
using UnityEngine.UI;
using ColorFun.Core;
using ColorFun.Ghost;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Player;

namespace ColorFun.UI
{
    /// <summary>
    /// HUD MVP conectado a las propiedades [Networked] de Fusion 2.
    /// Gestiona Lobby (Ready + Bioma), HUD de partida (Color objetivo, barra pulsante últimos 1.5s, vivos, slot de power-up),
    /// Modo Fantasma, overlay de Niebla Trolling (1.2s), Podio de GameOver y hooks de AudioSource.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        public static GameHUD Instance { get; private set; }

        [Header("Core References")]
        [SerializeField] private GameManagerNetworked gameManager;
        [SerializeField] private TileGridNetworked tileGrid;

        [Header("Lobby Panel (WaitingForPlayers)")]
        [SerializeField] private GameObject lobbyPanelRoot;
        [SerializeField] private Text lobbyPlayersListText;
        [SerializeField] private Text lobbyBiomeText;
        [SerializeField] private Button readyButton;
        [SerializeField] private Text readyButtonLabel;
        [SerializeField] private Button startMatchButton;
        [SerializeField] private Button selectLavaButton;
        [SerializeField] private Button selectIceButton;

        [Header("Gameplay Panel")]
        [SerializeField] private GameObject gameplayHudRoot;
        [SerializeField] private Text roundNumberText;
        [SerializeField] private Text stateBannerText;
        [SerializeField] private Text safeColorText;
        [SerializeField] private Image safeColorIcon;
        [SerializeField] private Text timerText;
        [SerializeField] private Slider timerBar;
        [SerializeField] private Image timerBarFillImage;
        [SerializeField] private Text livingPlayersText;

        [Header("Timer Pulse Tuning (Últimos 1.5s)")]
        [SerializeField] private float urgentPulseThreshold = 1.5f;
        [SerializeField] private float urgentPulseSpeed = 12f;
        [SerializeField] private float urgentPulseScale = 1.12f;
        [SerializeField] private Color normalTimerColor = new Color(0.2f, 0.85f, 0.45f);
        [SerializeField] private Color urgentTimerColor = new Color(1.0f, 0.2f, 0.2f);

        [Header("Power-Up Slot")]
        [SerializeField] private GameObject powerUpSlotRoot;
        [SerializeField] private Image powerUpIconImage;
        [SerializeField] private Text powerUpNameText;
        [SerializeField] private Text powerUpChargesText;
        [SerializeField] private Sprite blowerIcon;
        [SerializeField] private Sprite hammerIcon;
        [SerializeField] private Sprite slimeIcon;

        [Header("Ghost & Trolling Mist Overlay")]
        [SerializeField] private GameObject ghostHudRoot;
        [SerializeField] private Text ghostEctoplasmText;
        [SerializeField] private GameObject ghostSabotageReadyBadge;
        [SerializeField] private CanvasGroup trollingMistCanvasGroup;

        [Header("GameOver / Podium Panel")]
        [SerializeField] private GameObject podiumPanelRoot;
        [SerializeField] private Text winnerText;
        [SerializeField] private Button rematchButton;
        [SerializeField] private Button returnToLobbyButton;

        [Header("Audio Hooks (SFX)")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip colorAnnouncedSfx;
        [SerializeField] private AudioClip urgentTickSfx;
        [SerializeField] private AudioClip collapseWarningSfx;
        [SerializeField] private AudioClip collapseFallSfx;
        [SerializeField] private AudioClip tackleSfx;
        [SerializeField] private AudioClip powerUpPickupSfx;
        [SerializeField] private AudioClip powerUpUseSfx;
        [SerializeField] private AudioClip eliminationSfx;
        [SerializeField] private AudioClip trollingMistSfx;
        [SerializeField] private AudioClip victorySfx;

        private PlayerNetworkController _localPlayer;
        private GhostNetworkController _localGhost;
        private Coroutine _mistRoutine;
        private int _lastUrgentSecond = -1;
        private bool _eventsBound;
        private MatchState _lastVisibleState = (MatchState)byte.MaxValue;
        private readonly StringBuilder _lobbyBuilder = new StringBuilder(256);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (trollingMistCanvasGroup != null)
            {
                trollingMistCanvasGroup.alpha = 0f;
                trollingMistCanvasGroup.gameObject.SetActive(false);
            }
        }

        private void Start()
        {
            BindSceneReferences();
            BindButtons();
            RefreshPanelVisibility();
        }

        private void OnDestroy()
        {
            UnbindEvents();
        }

        private void BindSceneReferences()
        {
            if (gameManager == null) gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            if (tileGrid == null) tileGrid = FindAnyObjectByType<TileGridNetworked>();

            if (!_eventsBound && gameManager != null)
            {
                _eventsBound = true;
                gameManager.OnMatchStateChanged += HandleMatchStateChanged;
                gameManager.OnBiomeChanged += HandleBiomeChanged;
                gameManager.OnCollapseWarningStarted += HandleCollapseWarning;
                gameManager.OnCollapseFallStarted += HandleCollapseFall;
                gameManager.OnWinnerDeclared += HandleWinnerDeclared;
                gameManager.OnLobbyUpdated += RefreshLobbyUI;

                if (tileGrid != null)
                {
                    tileGrid.OnSafeColorAnnounced += HandleSafeColorAnnounced;
                }
            }
        }

        private void UnbindEvents()
        {
            if (gameManager != null)
            {
                gameManager.OnMatchStateChanged -= HandleMatchStateChanged;
                gameManager.OnBiomeChanged -= HandleBiomeChanged;
                gameManager.OnCollapseWarningStarted -= HandleCollapseWarning;
                gameManager.OnCollapseFallStarted -= HandleCollapseFall;
                gameManager.OnWinnerDeclared -= HandleWinnerDeclared;
                gameManager.OnLobbyUpdated -= RefreshLobbyUI;
            }

            if (tileGrid != null)
            {
                tileGrid.OnSafeColorAnnounced -= HandleSafeColorAnnounced;
            }

            UnbindLocalPlayerEvents();
        }

        private void BindButtons()
        {
            if (readyButton != null) readyButton.onClick.AddListener(OnReadyClicked);
            if (startMatchButton != null) startMatchButton.onClick.AddListener(OnStartMatchClicked);
            if (selectLavaButton != null) selectLavaButton.onClick.AddListener(() => OnSelectBiomeClicked(BiomeType.Lava));
            if (selectIceButton != null) selectIceButton.onClick.AddListener(() => OnSelectBiomeClicked(BiomeType.Ice));
            if (rematchButton != null) rematchButton.onClick.AddListener(() => gameManager?.HostRestartMatch(false));
            if (returnToLobbyButton != null) returnToLobbyButton.onClick.AddListener(() => gameManager?.HostRestartMatch(true));
        }

        private void Update()
        {
            if (gameManager == null)
            {
                BindSceneReferences();
            }

            if (gameManager == null || gameManager.Object == null || !gameManager.Object.IsValid)
                return;

            if (_lastVisibleState != gameManager.CurrentState)
            {
                RefreshPanelVisibility();
            }

            ResolveLocalActors();
            UpdateMatchHud();
        }

        private void ResolveLocalActors()
        {
            if (_localPlayer == null)
            {
                PlayerNetworkController[] players = FindObjectsByType<PlayerNetworkController>();
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] != null && players[i].HasInputAuthority)
                    {
                        _localPlayer = players[i];
                        BindLocalPlayerEvents(_localPlayer);
                        break;
                    }
                }
            }

            if (_localGhost == null && _localPlayer != null && !_localPlayer.IsAlive)
            {
                GhostNetworkController[] ghosts = FindObjectsByType<GhostNetworkController>();
                for (int i = 0; i < ghosts.Length; i++)
                {
                    if (ghosts[i] != null && ghosts[i].HasInputAuthority)
                    {
                        _localGhost = ghosts[i];
                        break;
                    }
                }
            }
        }

        private void BindLocalPlayerEvents(PlayerNetworkController player)
        {
            player.OnTacklePerformed += () => PlaySfx(tackleSfx);
            player.OnPowerUpPickedUp += (_) => PlaySfx(powerUpPickupSfx);
            player.OnPowerUpUsed += (_) => PlaySfx(powerUpUseSfx);
            player.OnPlayerEliminated += () => PlaySfx(eliminationSfx);
        }

        private void UnbindLocalPlayerEvents()
        {
            if (_localPlayer == null) return;
            _localPlayer.OnTacklePerformed -= () => PlaySfx(tackleSfx);
        }

        private void UpdateMatchHud()
        {
            MatchState state = gameManager.CurrentState;

            if (state == MatchState.WaitingForPlayers)
            {
                RefreshLobbyUI();
                return;
            }

            if (state == MatchState.GameOver) return;

            if (roundNumberText != null)
                roundNumberText.text = $"Ronda {gameManager.CurrentRoundNumber}";

            if (livingPlayersText != null)
                livingPlayersText.text = $"Vivos: {gameManager.LivingPlayersCount}/{gameManager.ConnectedPlayersCount}";

            if (stateBannerText != null)
            {
                stateBannerText.text = state switch
                {
                    MatchState.Telegraphing => "¡ATENCIÓN AL COLOR!",
                    MatchState.Scramble => "¡CORRE A LA BALDOSA!",
                    MatchState.Collapse => gameManager.IsPreCollapseWarning ? "¡TIEMBLA EL SUELO!" : "¡COLAPSO!",
                    _ => ""
                };
            }

            float remaining = gameManager.GetRemainingStateTime();
            float normalized = gameManager.GetRemainingStateNormalized();

            if (timerText != null)
                timerText.text = $"{remaining:0.0}s";

            if (timerBar != null)
            {
                timerBar.value = normalized;

                bool urgent = state == MatchState.Scramble && remaining > 0f && remaining <= urgentPulseThreshold;
                if (urgent)
                {
                    float pulse = 1f + Mathf.Abs(Mathf.Sin(Time.time * urgentPulseSpeed)) * (urgentPulseScale - 1f);
                    timerBar.transform.localScale = new Vector3(pulse, pulse, 1f);
                    if (timerBarFillImage != null) timerBarFillImage.color = urgentTimerColor;

                    int sec = Mathf.CeilToInt(remaining * 2f);
                    if (sec != _lastUrgentSecond)
                    {
                        _lastUrgentSecond = sec;
                        PlaySfx(urgentTickSfx);
                    }
                }
                else
                {
                    _lastUrgentSecond = -1;
                    timerBar.transform.localScale = Vector3.one;
                    if (timerBarFillImage != null) timerBarFillImage.color = normalTimerColor;
                }
            }

            UpdatePowerUpSlot();
            UpdateGhostHud();
        }

        private void UpdatePowerUpSlot()
        {
            if (powerUpSlotRoot == null) return;

            bool hasPlayer = _localPlayer != null && _localPlayer.IsAlive && _localPlayer.EquippedPowerUp != PowerUpType.None;
            powerUpSlotRoot.SetActive(hasPlayer);
            if (!hasPlayer) return;

            if (powerUpNameText != null)
            {
                powerUpNameText.text = _localPlayer.EquippedPowerUp switch
                {
                    PowerUpType.IndustrialBlower => "Soplador Industrial",
                    PowerUpType.BounceHammer => "Martillo de Rebote",
                    PowerUpType.SlimeBomb => "Bomba de Slime",
                    _ => ""
                };
            }

            if (powerUpChargesText != null)
                powerUpChargesText.text = $"x{_localPlayer.PowerUpCharges}";

            if (powerUpIconImage != null)
            {
                powerUpIconImage.sprite = _localPlayer.EquippedPowerUp switch
                {
                    PowerUpType.IndustrialBlower => blowerIcon,
                    PowerUpType.BounceHammer => hammerIcon,
                    PowerUpType.SlimeBomb => slimeIcon,
                    _ => null
                };
            }
        }

        private void UpdateGhostHud()
        {
            if (ghostHudRoot == null) return;

            bool isGhost = _localPlayer != null && !_localPlayer.IsAlive;
            ghostHudRoot.SetActive(isGhost);
            if (!isGhost || _localGhost == null) return;

            if (ghostEctoplasmText != null)
                ghostEctoplasmText.text = $"Ectoplasma: {_localGhost.EctoplasmCount}/{GhostNetworkController.EctoplasmRequired}";

            if (ghostSabotageReadyBadge != null)
                ghostSabotageReadyBadge.SetActive(_localGhost.HasTrollingMist);
        }

        public void ActivateTrollingMistOverlay(float duration)
        {
            if (trollingMistCanvasGroup == null) return;

            PlaySfx(trollingMistSfx);
            if (_mistRoutine != null) StopCoroutine(_mistRoutine);
            _mistRoutine = StartCoroutine(TrollingMistRoutine(duration));
        }

        private IEnumerator TrollingMistRoutine(float duration)
        {
            trollingMistCanvasGroup.gameObject.SetActive(true);
            trollingMistCanvasGroup.alpha = 0.92f;

            yield return new WaitForSeconds(Mathf.Max(0.2f, duration - 0.25f));

            float fadeElapsed = 0f;
            const float fadeDuration = 0.25f;
            while (fadeElapsed < fadeDuration)
            {
                fadeElapsed += Time.deltaTime;
                trollingMistCanvasGroup.alpha = Mathf.Lerp(0.92f, 0f, fadeElapsed / fadeDuration);
                yield return null;
            }

            trollingMistCanvasGroup.alpha = 0f;
            trollingMistCanvasGroup.gameObject.SetActive(false);
            _mistRoutine = null;
        }

        #region Event Handlers & Lobby Actions

        private void HandleMatchStateChanged(MatchState state)
        {
            RefreshPanelVisibility();
            if (state == MatchState.WaitingForPlayers) RefreshLobbyUI();
        }

        private void HandleBiomeChanged(BiomeType biome)
        {
            RefreshLobbyUI();
        }

        private void HandleSafeColorAnnounced(TileColorType safeColor)
        {
            PlaySfx(colorAnnouncedSfx);

            TileColorVisual visual = tileGrid != null
                ? tileGrid.GetColorVisual(safeColor)
                : new TileColorVisual { displayName = safeColor.ToDisplayName(), uiColor = safeColor.ToColor() };

            if (safeColorText != null)
            {
                safeColorText.text = visual.displayName;
                safeColorText.color = visual.uiColor;
            }

            if (safeColorIcon != null)
            {
                safeColorIcon.color = visual.uiColor;
            }
        }

        private void HandleCollapseWarning() => PlaySfx(collapseWarningSfx);
        private void HandleCollapseFall() => PlaySfx(collapseFallSfx);

        private void HandleWinnerDeclared(PlayerRef winner, string winnerDisplayName)
        {
            PlaySfx(victorySfx);
            RefreshPanelVisibility();
            if (winnerText != null)
            {
                winnerText.text = $"🏆 GANADOR: {winnerDisplayName}";
            }
        }

        private void RefreshPanelVisibility()
        {
            if (gameManager == null || gameManager.Object == null || !gameManager.Object.IsValid) return;

            MatchState state = gameManager.CurrentState;
            _lastVisibleState = state;

            if (lobbyPanelRoot != null) lobbyPanelRoot.SetActive(state == MatchState.WaitingForPlayers);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(state == MatchState.Telegraphing || state == MatchState.Scramble || state == MatchState.Collapse);
            if (podiumPanelRoot != null) podiumPanelRoot.SetActive(state == MatchState.GameOver);
        }

        private void RefreshLobbyUI()
        {
            if (gameManager == null || gameManager.Object == null || !gameManager.Object.IsValid) return;
            if (gameManager.ConnectedPlayers == null || gameManager.PlayerReadyStates == null) return;

            if (lobbyBiomeText != null)
                lobbyBiomeText.text = gameManager.ActiveBiome == BiomeType.Ice ? "Bioma: Hielo (Resbaladizo)" : "Bioma: Lava";

            if (lobbyPlayersListText != null)
            {
                _lobbyBuilder.Clear();
                int count = 0;
                for (int i = 0; i < GameManagerNetworked.MaxPlayers; i++)
                {
                    PlayerRef p = gameManager.ConnectedPlayers[i];
                    if (!p.IsValid) continue;
                    count++;
                    string readyMark = gameManager.PlayerReadyStates[i] ? "✔ LISTO" : "⏳ ESPERANDO";
                    _lobbyBuilder.AppendLine($"{p} — {readyMark}");
                }
                lobbyPlayersListText.text = count > 0 ? _lobbyBuilder.ToString() : "Esperando jugadores...";
            }

            if (readyButtonLabel != null && gameManager.Runner != null)
            {
                bool isReady = gameManager.IsPlayerReady(gameManager.Runner.LocalPlayer);
                readyButtonLabel.text = isReady ? "Cancelar Ready" : "¡LISTO!";
            }

            if (startMatchButton != null)
            {
                startMatchButton.gameObject.SetActive(gameManager.HasStateAuthority);
                startMatchButton.interactable = gameManager.CanStartMatch();
            }

            bool isHost = gameManager.HasStateAuthority;
            if (selectLavaButton != null) selectLavaButton.gameObject.SetActive(isHost);
            if (selectIceButton != null) selectIceButton.gameObject.SetActive(isHost);
        }

        private void OnReadyClicked()
        {
            if (gameManager == null || gameManager.Runner == null) return;
            gameManager.RPC_ToggleReady(gameManager.Runner.LocalPlayer);
        }

        private void OnStartMatchClicked()
        {
            gameManager?.HostStartMatch();
        }

        private void OnSelectBiomeClicked(BiomeType biome)
        {
            gameManager?.RPC_HostSetBiome(biome);
        }

        private void PlaySfx(AudioClip clip)
        {
            if (sfxSource != null && clip != null)
            {
                sfxSource.PlayOneShot(clip);
            }
        }

        #endregion
    }
}
