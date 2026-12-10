using System.Collections;
using System.Text;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ColorFun.Core;
using ColorFun.Ghost;
using ColorFun.Grid;
using ColorFun.Maps;
using ColorFun.Networking;
using ColorFun.Player;

namespace ColorFun.UI
{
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
        [SerializeField] private Image targetColorSwatch;
        [SerializeField] private Text timerText;
        [SerializeField] private Slider timerBar;
        [SerializeField] private Image timerBarFillImage;
        [SerializeField] private Text livingPlayersText;
        [SerializeField] private Text dashCooldownText;

        [Header("Eliminated Lobby Panel")]
        [SerializeField] private GameObject eliminatedPanelRoot;
        [SerializeField] private Text eliminatedPanelText;
        [SerializeField] private Button deathReturnToMenuButton;
        [SerializeField] private Button deathRetryButton;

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
        [SerializeField] private ParticleSystem victoryParticles;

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
        private bool _winnerCelebrationShown;
        private bool _waitingForNextRound;
        private MatchState _lastVisibleState = (MatchState)byte.MaxValue;
        private readonly StringBuilder _lobbyBuilder = new StringBuilder(256);
        private AudioClip _fallbackCollapseWarningSfx;
        private AudioClip _fallbackCollapseFallSfx;
        private Vector3 _stateBannerBaseScale = Vector3.one;
        private Color _stateBannerBaseColor = Color.white;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Evita superposición de paneles antes de que la red inicialice
            if (lobbyPanelRoot != null) lobbyPanelRoot.SetActive(GameSessionConfig.IsMultiplayer);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(false);
            if (podiumPanelRoot != null) podiumPanelRoot.SetActive(false);
            if (eliminatedPanelRoot != null) eliminatedPanelRoot.SetActive(false);

            ConfigureVictoryParticles();
            if (trollingMistCanvasGroup != null)
            {
                trollingMistCanvasGroup.alpha = 0f;
                trollingMistCanvasGroup.gameObject.SetActive(false);
            }

            EnsureCollapseAudioFeedback();
        }

        private void Start()
        {
            BindSceneReferences();
            BindButtons();
            ConfigureRoundHudLayout();
            EnsureDashCooldownText();
            EnsureEliminatedPanel();
            if (winnerText != null)
            {
                winnerText.rectTransform.sizeDelta = new Vector2(460f, 110f);
                winnerText.fontSize = 28;
                winnerText.resizeTextForBestFit = true;
                winnerText.resizeTextMinSize = 18;
                winnerText.resizeTextMaxSize = 28;
                winnerText.alignment = TextAnchor.MiddleCenter;
            }
            SetButtonLabel(rematchButton, "Jugar de nuevo");
            SetButtonLabel(returnToLobbyButton, "Volver a selección");
            RefreshPanelVisibility();
        }

        private void OnDestroy()
        {
            UnbindEvents();
            if (_fallbackCollapseWarningSfx != null) Destroy(_fallbackCollapseWarningSfx);
            if (_fallbackCollapseFallSfx != null) Destroy(_fallbackCollapseFallSfx);
        }

        private void BindSceneReferences()
        {
            if (gameManager == null) gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            if (tileGrid == null) tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (victoryParticles == null)
                victoryParticles = FindVictoryParticles();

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
        }

        private void BindButtons()
        {
            if (readyButton != null) readyButton.onClick.AddListener(OnReadyClicked);
            if (startMatchButton != null) startMatchButton.onClick.AddListener(OnStartMatchClicked);
            if (selectLavaButton != null) selectLavaButton.onClick.AddListener(() => OnSelectBiomeClicked(BiomeType.Lava));
            if (selectIceButton != null) selectIceButton.onClick.AddListener(() => OnSelectBiomeClicked(BiomeType.Ice));
            if (rematchButton != null) rematchButton.onClick.AddListener(OnRematchClicked);
            if (returnToLobbyButton != null) returnToLobbyButton.onClick.AddListener(ReturnToCharacterSelect);
        }

        private void Update()
        {
            if (gameManager == null)
            {
                BindSceneReferences();
            }

            // Guarda estricta: no procesar HUD si la red no está spawneada
            if (gameManager == null || gameManager.Object == null || !gameManager.Object.IsValid)
                return;

            if (_lastVisibleState != gameManager.CurrentState)
            {
                RefreshPanelVisibility();
            }

            ResolveLocalActors();
            UpdateEliminatedPanel();
            UpdateDashCooldownHud();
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

        private void UpdateMatchHud()
        {
            MatchState state = gameManager.CurrentState;

            if (state == MatchState.WaitingForPlayers)
            {
                RefreshLobbyUI();
                return;
            }

            if (roundNumberText != null)
                roundNumberText.text = $"Ronda {gameManager.CurrentRoundNumber}";

            if (livingPlayersText != null)
                livingPlayersText.text = $"Vivos: {gameManager.LivingPlayersCount}/{gameManager.ConnectedPlayersCount}";

            if (state == MatchState.GameOver) return;

            if (stateBannerText != null)
            {
                bool windGustActive = WindStormMechanic.Instance != null &&
                                      WindStormMechanic.Instance.IsWindGustActive;
                stateBannerText.text = windGustActive
                    ? "¡Viento Fuerte!"
                    : state switch
                    {
                        MatchState.Telegraphing => "¡ATENCIÓN AL COLOR!",
                        MatchState.Scramble => "¡CORRE A LA BALDOSA!",
                        MatchState.Collapse => gameManager.IsPreCollapseWarning ? "¡TIEMBLA EL SUELO!" : "¡COLAPSO!",
                        _ => ""
                    };

                bool collapseWarning = state == MatchState.Collapse && gameManager.IsPreCollapseWarning;
                if (collapseWarning)
                {
                    float pulse = 1f + Mathf.Abs(Mathf.Sin(Time.time * 14f)) * 0.08f;
                    stateBannerText.color = Color.Lerp(_stateBannerBaseColor, urgentTimerColor,
                        0.35f + 0.35f * Mathf.Abs(Mathf.Sin(Time.time * 14f)));
                    stateBannerText.rectTransform.localScale = _stateBannerBaseScale * pulse;
                }
                else
                {
                    stateBannerText.color = _stateBannerBaseColor;
                    stateBannerText.rectTransform.localScale = _stateBannerBaseScale;
                }
            }

            float remaining = gameManager.GetRemainingStateTime();
            float normalized = gameManager.GetRemainingStateNormalized();

            if (timerText != null)
            {
                timerText.text = state == MatchState.Telegraphing ||
                                 state == MatchState.Scramble ||
                                 state == MatchState.Collapse
                    ? Mathf.CeilToInt(remaining).ToString()
                    : "";
            }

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
            if (state != MatchState.GameOver)
            {
                _winnerCelebrationShown = false;
                if (state == MatchState.Telegraphing)
                    RestoreLocalCameraTarget();
            }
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
                safeColorText.color = new Color(0.1f, 0.1f, 0.12f, 1f);
            }

            if (safeColorIcon != null)
            {
                safeColorIcon.color = visual.uiColor;
            }

            if (targetColorSwatch != null)
            {
                targetColorSwatch.color = visual.uiColor;
            }
        }

        private void ConfigureRoundHudLayout()
        {
            var jumbotron = GameObject.Find("Jumbotron_Scoreboard");
            if (jumbotron != null) jumbotron.SetActive(false);

            Transform parentCanvas = safeColorText != null ? safeColorText.transform.parent : transform;

            GameObject topBar = GameObject.Find("ColorBlockTopBar");
            if (topBar == null)
            {
                topBar = new GameObject("ColorBlockTopBar", typeof(RectTransform));
                topBar.transform.SetParent(parentCanvas, false);
            }
            var barRect = topBar.GetComponent<RectTransform>();
            SetTopCenterRect(barRect, new Vector2(0f, -45f), new Vector2(420f, 75f));

            // a) CountdownBox (75x75, fondo oscuro, izquierda)
            var countdownBox = topBar.transform.Find("CountdownBox")?.gameObject;
            if (countdownBox == null)
            {
                countdownBox = new GameObject("CountdownBox", typeof(RectTransform), typeof(Image));
                countdownBox.transform.SetParent(barRect, false);
            }
            var cbRect = countdownBox.GetComponent<RectTransform>();
            cbRect.anchorMin = cbRect.anchorMax = cbRect.pivot = new Vector2(0.5f, 0.5f);
            cbRect.anchoredPosition = new Vector2(-172.5f, 0f);
            cbRect.sizeDelta = new Vector2(75f, 75f);
            countdownBox.GetComponent<Image>().color = new Color(0.12f, 0.12f, 0.16f, 0.92f);

            // b) ColorNameBox (250x75, fondo blanco semitransparente, centro)
            var colorNameBox = topBar.transform.Find("ColorNameBox")?.gameObject;
            if (colorNameBox == null)
            {
                colorNameBox = new GameObject("ColorNameBox", typeof(RectTransform), typeof(Image));
                colorNameBox.transform.SetParent(barRect, false);
            }
            var cnbRect = colorNameBox.GetComponent<RectTransform>();
            cnbRect.anchorMin = cnbRect.anchorMax = cnbRect.pivot = new Vector2(0.5f, 0.5f);
            cnbRect.anchoredPosition = new Vector2(-10f, 0f);
            cnbRect.sizeDelta = new Vector2(250f, 75f);
            colorNameBox.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.85f);

            // c) ColorSwatch (75x75, Image con Outline blanco, derecha)
            var swatchObj = topBar.transform.Find("ColorSwatch")?.gameObject;
            if (swatchObj == null)
            {
                swatchObj = new GameObject("ColorSwatch", typeof(RectTransform), typeof(Image), typeof(Outline));
                swatchObj.transform.SetParent(barRect, false);
            }
            var swRect = swatchObj.GetComponent<RectTransform>();
            swRect.anchorMin = swRect.anchorMax = swRect.pivot = new Vector2(0.5f, 0.5f);
            swRect.anchoredPosition = new Vector2(152.5f, 0f);
            swRect.sizeDelta = new Vector2(75f, 75f);
            var outline = swatchObj.GetComponent<Outline>();
            if (outline != null)
            {
                outline.effectColor = Color.white;
                outline.effectDistance = new Vector2(3f, -3f);
            }
            targetColorSwatch = swatchObj.GetComponent<Image>();

            if (safeColorIcon != null)
            {
                safeColorIcon.gameObject.SetActive(false);
            }

            if (safeColorText != null)
            {
                safeColorText.transform.SetParent(cnbRect, false);
                safeColorText.rectTransform.anchorMin = Vector2.zero;
                safeColorText.rectTransform.anchorMax = Vector2.one;
                safeColorText.rectTransform.offsetMin = new Vector2(10f, 4f);
                safeColorText.rectTransform.offsetMax = new Vector2(-10f, -4f);
                safeColorText.fontSize = 30;
                safeColorText.fontStyle = FontStyle.Bold;
                safeColorText.alignment = TextAnchor.MiddleCenter;
                safeColorText.color = new Color(0.1f, 0.1f, 0.12f, 1f);
            }

            if (timerText != null)
            {
                timerText.transform.SetParent(cbRect, false);
                timerText.rectTransform.anchorMin = Vector2.zero;
                timerText.rectTransform.anchorMax = Vector2.one;
                timerText.rectTransform.offsetMin = Vector2.zero;
                timerText.rectTransform.offsetMax = Vector2.zero;
                timerText.fontSize = 38;
                timerText.fontStyle = FontStyle.Bold;
                timerText.alignment = TextAnchor.MiddleCenter;
                timerText.color = Color.white;
            }

            if (timerBar != null)
            {
                SetTopCenterRect(timerBar.GetComponent<RectTransform>(), new Vector2(0f, -94f),
                    new Vector2(420f, 10f));
            }

            if (stateBannerText != null)
            {
                SetTopCenterRect(stateBannerText.rectTransform, new Vector2(0f, -205f),
                    new Vector2(520f, 46f));
                stateBannerText.fontSize = 24;
                stateBannerText.fontStyle = FontStyle.Bold;
                stateBannerText.alignment = TextAnchor.MiddleCenter;
                stateBannerText.color = Color.white;
                _stateBannerBaseScale = stateBannerText.rectTransform.localScale;
                _stateBannerBaseColor = stateBannerText.color;
                stateBannerText.raycastTarget = false;
            }

            if (roundNumberText != null)
            {
                SetTopLeftRect(roundNumberText.rectTransform, new Vector2(26f, -22f),
                    new Vector2(250f, 42f));
                roundNumberText.alignment = TextAnchor.MiddleLeft;
                roundNumberText.fontSize = 24;
                roundNumberText.fontStyle = FontStyle.Bold;
                roundNumberText.color = Color.white;
                roundNumberText.raycastTarget = false;
            }

            if (livingPlayersText != null)
            {
                SetTopRightRect(livingPlayersText.rectTransform, new Vector2(-26f, -22f),
                    new Vector2(280f, 42f));
                livingPlayersText.alignment = TextAnchor.MiddleRight;
                livingPlayersText.fontSize = 22;
                livingPlayersText.fontStyle = FontStyle.Bold;
                livingPlayersText.color = Color.white;
                livingPlayersText.raycastTarget = false;
            }
        }

        private static void SetTopCenterRect(RectTransform rect, Vector2 anchoredPosition, Vector2 size)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }

        private static void SetTopLeftRect(RectTransform rect, Vector2 anchoredPosition, Vector2 size)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }

        private static void SetTopRightRect(RectTransform rect, Vector2 anchoredPosition, Vector2 size)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }

        private void EnsureDashCooldownText()
        {
            if (dashCooldownText == null)
            {
                Canvas canvas = FindAnyObjectByType<Canvas>();
                if (canvas == null) return;

                GameObject textObject = new GameObject("DashCooldownText",
                    typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                textObject.transform.SetParent(canvas.transform, false);
                dashCooldownText = textObject.GetComponent<Text>();
            }

            RectTransform rect = dashCooldownText.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 24f);
            rect.sizeDelta = new Vector2(260f, 38f);
            dashCooldownText.font = safeColorText != null && safeColorText.font != null
                ? safeColorText.font
                : Resources.GetBuiltinResource<Font>("Arial.ttf");
            dashCooldownText.fontSize = 18;
            dashCooldownText.fontStyle = FontStyle.Bold;
            dashCooldownText.alignment = TextAnchor.MiddleCenter;
            dashCooldownText.color = Color.white;
            dashCooldownText.raycastTarget = false;
            dashCooldownText.gameObject.SetActive(false);
        }

        private void UpdateDashCooldownHud()
        {
            if (dashCooldownText == null) return;

            bool matchActive = gameManager != null &&
                               (gameManager.CurrentState == MatchState.Telegraphing ||
                                gameManager.CurrentState == MatchState.Scramble ||
                                gameManager.CurrentState == MatchState.Collapse);
            bool show = matchActive && _localPlayer != null && _localPlayer.IsAlive && !_localPlayer.IsInLobby;
            dashCooldownText.gameObject.SetActive(show);
            if (!show) return;

            float remaining = _localPlayer.GetDashCooldownRemaining();
            dashCooldownText.text = remaining > 0.05f
                ? $"CTRL + DASH: {remaining:0.0}s"
                : "CTRL + DASH: LISTO";
        }

        private void EnsureCollapseAudioFeedback()
        {
            if (sfxSource == null)
            {
                sfxSource = GetComponent<AudioSource>();
                if (sfxSource == null) sfxSource = gameObject.AddComponent<AudioSource>();
            }

            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;
            if (collapseWarningSfx == null)
                _fallbackCollapseWarningSfx = CreateWarningTone("CollapseWarning", 620f, 0.2f);
            if (collapseFallSfx == null)
                _fallbackCollapseFallSfx = CreateWarningTone("CollapseFall", 390f, 0.28f);
        }

        private static AudioClip CreateWarningTone(string clipName, float frequency, float duration)
        {
            const int sampleRate = 22050;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];
            for (int i = 0; i < samples.Length; i++)
            {
                float fadeIn = Mathf.Clamp01(i / (sampleRate * 0.015f));
                float fadeOut = Mathf.Clamp01((samples.Length - i) / (sampleRate * 0.04f));
                float envelope = Mathf.Min(fadeIn, fadeOut);
                samples[i] = Mathf.Sin(2f * Mathf.PI * frequency * i / sampleRate) * envelope * 0.22f;
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void EnsureEliminatedPanel()
        {
            if (eliminatedPanelRoot == null)
            {
                Canvas canvas = GetComponentInParent<Canvas>();
                if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
                if (canvas == null)
                {
                    Debug.LogError("[GameHUD] No Canvas activo para el panel de eliminación.", this);
                    return;
                }

                Transform existingPanel = canvas.transform.Find("EliminatedWaitingPanel");
                if (existingPanel != null)
                {
                    eliminatedPanelRoot = existingPanel.gameObject;
                }
                else
                {
                    eliminatedPanelRoot = new GameObject("EliminatedWaitingPanel",
                        typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                    eliminatedPanelRoot.transform.SetParent(canvas.transform, false);
                }
            }

            RawImage panelImage = eliminatedPanelRoot.GetComponent<RawImage>();
            if (panelImage == null) panelImage = eliminatedPanelRoot.AddComponent<RawImage>();
            panelImage.color = new Color(0.035f, 0.045f, 0.13f, 0.94f);
            panelImage.raycastTarget = false;

            RectTransform panelRect = eliminatedPanelRoot.GetComponent<RectTransform>();
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = new Vector2(540f, 260f);

            if (eliminatedPanelText == null)
            {
                eliminatedPanelText = eliminatedPanelRoot.GetComponentInChildren<Text>(true);
                if (eliminatedPanelText == null)
                {
                    GameObject textObject = new GameObject("Message",
                        typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                    textObject.transform.SetParent(eliminatedPanelRoot.transform, false);
                    eliminatedPanelText = textObject.GetComponent<Text>();
                }
            }

            eliminatedPanelText.text = "¡MORISTE!";
            eliminatedPanelText.font = safeColorText != null && safeColorText.font != null
                ? safeColorText.font
                : Resources.GetBuiltinResource<Font>("Arial.ttf");
            eliminatedPanelText.fontSize = 30;
            eliminatedPanelText.fontStyle = FontStyle.Bold;
            eliminatedPanelText.alignment = TextAnchor.MiddleCenter;
            eliminatedPanelText.color = Color.white;
            eliminatedPanelText.raycastTarget = false;

            RectTransform textRect = eliminatedPanelText.rectTransform;
            textRect.anchorMin = new Vector2(0f, 0.4f);
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(18f, 4f);
            textRect.offsetMax = new Vector2(-18f, -12f);

            deathReturnToMenuButton = EnsureEliminatedPanelButton(
                "ReturnToMenuButton", "Volver al Menú", new Vector2(-120f, 28f));
            deathRetryButton = EnsureEliminatedPanelButton(
                "RetryButton", "Reintentar", new Vector2(120f, 28f));
            deathReturnToMenuButton.onClick.RemoveListener(OnDeathReturnToMenuClicked);
            deathReturnToMenuButton.onClick.AddListener(OnDeathReturnToMenuClicked);
            deathRetryButton.onClick.RemoveListener(OnDeathRetryClicked);
            deathRetryButton.onClick.AddListener(OnDeathRetryClicked);
            eliminatedPanelRoot.SetActive(false);
        }

        private Button EnsureEliminatedPanelButton(string objectName, string label, Vector2 position)
        {
            Transform existing = eliminatedPanelRoot.transform.Find(objectName);
            GameObject buttonObject = existing != null
                ? existing.gameObject
                : new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer),
                    typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(eliminatedPanelRoot.transform, false);

            Image image = buttonObject.GetComponent<Image>();
            image.color = new Color(0.2f, 0.45f, 0.95f, 1f);
            image.raycastTarget = true;

            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = image;
            RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
            buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(0.5f, 0f);
            buttonRect.pivot = new Vector2(0.5f, 0f);
            buttonRect.anchoredPosition = position;
            buttonRect.sizeDelta = new Vector2(210f, 46f);

            Text labelText = buttonObject.GetComponentInChildren<Text>(true);
            if (labelText == null)
            {
                GameObject textObject = new GameObject("Label",
                    typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                textObject.transform.SetParent(buttonObject.transform, false);
                labelText = textObject.GetComponent<Text>();
            }

            labelText.text = label;
            labelText.font = eliminatedPanelText.font;
            labelText.fontSize = 19;
            labelText.fontStyle = FontStyle.Bold;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.color = Color.white;
            labelText.raycastTarget = false;
            RectTransform labelRect = labelText.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            return button;
        }

        private void UpdateEliminatedPanel()
        {
            if (eliminatedPanelRoot == null) return;
            bool show = _localPlayer != null && !_localPlayer.IsAlive;
            if (eliminatedPanelRoot.activeSelf != show)
                eliminatedPanelRoot.SetActive(show);

            if (!show)
            {
                _waitingForNextRound = false;
                if (deathRetryButton != null)
                    deathRetryButton.gameObject.SetActive(true);
                return;
            }

            int reachedRound = gameManager != null ? gameManager.CurrentRoundNumber : 0;
            string status = GameSessionConfig.IsMultiplayer
                ? _waitingForNextRound
                    ? "\nEsperando el fin de ronda..."
                    : "\nPulsa Reintentar para esperar la ronda."
                : string.Empty;
            eliminatedPanelText.text = $"¡MORISTE!\nRonda alcanzada: {reachedRound}{status}";

            if (deathRetryButton != null)
            {
                SetButtonLabel(deathRetryButton,
                    GameSessionConfig.IsMultiplayer ? "Esperar fin de ronda" : "Reintentar");
                deathRetryButton.gameObject.SetActive(!_waitingForNextRound);
            }

            if (gameplayHudRoot != null)
                gameplayHudRoot.SetActive(false);
            if (podiumPanelRoot != null)
                podiumPanelRoot.SetActive(false);
        }

        private void HandleCollapseWarning() => PlaySfx(collapseWarningSfx ?? _fallbackCollapseWarningSfx);
        private void HandleCollapseFall() => PlaySfx(collapseFallSfx ?? _fallbackCollapseFallSfx);

        private void HandleWinnerDeclared(PlayerRef winner, string winnerDisplayName)
        {
            if (!_winnerCelebrationShown)
            {
                _winnerCelebrationShown = true;
                PlaySfx(victorySfx);
                FocusWinnerAndCelebrate(winner);
            }
            RefreshPanelVisibility();
            RefreshWinnerText(winnerDisplayName);
        }

        private void RefreshPanelVisibility()
        {
            if (gameManager == null || gameManager.Object == null || !gameManager.Object.IsValid) return;

            MatchState state = gameManager.CurrentState;
            _lastVisibleState = state;

            if (lobbyPanelRoot != null)
                lobbyPanelRoot.SetActive(GameSessionConfig.IsMultiplayer && state == MatchState.WaitingForPlayers);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(state == MatchState.Telegraphing || state == MatchState.Scramble || state == MatchState.Collapse);
            if (podiumPanelRoot != null) podiumPanelRoot.SetActive(state == MatchState.GameOver);
            if (state == MatchState.GameOver)
                RefreshWinnerText();
        }

        private void RefreshWinnerText(string fallbackName = null)
        {
            if (winnerText == null || gameManager == null) return;

            string winnerName = gameManager.WinnerName.ToString();
            if (string.IsNullOrWhiteSpace(winnerName))
                winnerName = fallbackName ?? "Empate";

            string characterName = gameManager.WinnerCharacterName.ToString();
            if (string.IsNullOrWhiteSpace(characterName))
                characterName = "Sin personaje";

            string headline = !GameSessionConfig.IsMultiplayer
                ? "PARTIDA FINALIZADA"
                : gameManager.WinnerPlayer.IsValid ? "GANADOR" : "EMPATE";
            winnerText.text =
                $"🏆 {headline}: {winnerName}\nPERSONAJE: {characterName}\nRONDA: {gameManager.CurrentRoundNumber}";
        }

        private void FocusWinnerAndCelebrate(PlayerRef winner)
        {
            Transform winnerTransform = null;
            if (winner.IsValid && gameManager != null && gameManager.Runner != null)
            {
                NetworkObject winnerObject = gameManager.Runner.GetPlayerObject(winner);
                if (winnerObject != null && winnerObject.IsValid)
                    winnerTransform = winnerObject.transform;
            }

            if (winnerTransform == null && winner.IsValid)
            {
                PlayerNetworkController[] players =
                    FindObjectsByType<PlayerNetworkController>(FindObjectsInactive.Exclude);
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] != null && players[i].Object != null &&
                        players[i].Object.InputAuthority == winner)
                    {
                        winnerTransform = players[i].transform;
                        break;
                    }
                }
            }

            if (winnerTransform != null)
            {
                CameraFollowTarget[] cameras =
                    FindObjectsByType<CameraFollowTarget>(FindObjectsInactive.Exclude);
                for (int i = 0; i < cameras.Length; i++)
                    cameras[i].SetTarget(winnerTransform);

                if (victoryParticles != null)
                    victoryParticles.transform.position = winnerTransform.position + Vector3.up * 3f;
            }

            if (victoryParticles != null && winner.IsValid)
                victoryParticles.Play(true);
        }

        private void ConfigureVictoryParticles()
        {
            if (victoryParticles == null)
                victoryParticles = FindVictoryParticles();

            if (victoryParticles == null) return;
            ParticleSystem.MainModule main = victoryParticles.main;
            main.playOnAwake = false;
            main.loop = false;
            victoryParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            victoryParticles.transform.SetParent(null, true);
            victoryParticles.gameObject.SetActive(true);
        }

        private static ParticleSystem FindVictoryParticles()
        {
            ParticleSystem[] systems = FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include);
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] != null && systems[i].gameObject.name == "Neon_Confetti")
                    return systems[i];
            }

            return null;
        }

        private void OnRematchClicked()
        {
            ResolveLocalActors();
            RestoreLocalCameraTarget();
            if (gameManager != null)
                gameManager.RequestRematch();
        }

        private void OnDeathReturnToMenuClicked()
        {
            if (gameManager != null)
                gameManager.ReturnToMainMenu();
            else
                SceneManager.LoadScene("MainMenu");
        }

        private void OnDeathRetryClicked()
        {
            ResolveLocalActors();
            if (GameSessionConfig.IsMultiplayer)
            {
                _waitingForNextRound = true;
                UpdateEliminatedPanel();
                return;
            }

            if (gameManager != null)
                gameManager.RequestRematch();
        }

        private void RestoreLocalCameraTarget()
        {
            if (_localPlayer == null || !_localPlayer.gameObject.activeInHierarchy) return;

            CameraFollowTarget[] cameras =
                FindObjectsByType<CameraFollowTarget>(FindObjectsInactive.Exclude);
            for (int i = 0; i < cameras.Length; i++)
                cameras[i].SetTarget(_localPlayer.transform);
        }

        private static void SetButtonLabel(Button button, string label)
        {
            if (button == null) return;
            Text buttonText = button.GetComponentInChildren<Text>(true);
            if (buttonText != null)
                buttonText.text = label;
        }

        private static void ReturnToCharacterSelect()
        {
            SceneManager.LoadScene("CharacterSelect");
        }

        private void RefreshLobbyUI()
        {
            if (gameManager == null || gameManager.Object == null || !gameManager.Object.IsValid) return;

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
                    _lobbyBuilder.AppendLine($"Jugador {p.PlayerId + 1} — {readyMark}");
                }
                lobbyPlayersListText.text = count > 0 ? _lobbyBuilder.ToString() : "Conectando Host...";
            }

            if (readyButtonLabel != null && gameManager.Runner != null && gameManager.Runner.LocalPlayer.IsValid)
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
            if (gameManager == null || gameManager.Runner == null || !gameManager.Runner.LocalPlayer.IsValid) return;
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