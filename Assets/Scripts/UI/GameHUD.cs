using System.Collections;
using System.Text;
using Fusion;
using UnityEngine;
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

        [Header("Eliminated Lobby Panel")]
        [SerializeField] private GameObject eliminatedPanelRoot;
        [SerializeField] private Text eliminatedPanelText;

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

            // Evita superposición de paneles antes de que la red inicialice
            if (lobbyPanelRoot != null) lobbyPanelRoot.SetActive(GameSessionConfig.IsMultiplayer);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(false);
            if (podiumPanelRoot != null) podiumPanelRoot.SetActive(false);
            if (eliminatedPanelRoot != null) eliminatedPanelRoot.SetActive(false);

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
            ConfigureRoundHudLayout();
            EnsureEliminatedPanel();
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

            // Guarda estricta: no procesar HUD si la red no está spawneada
            if (gameManager == null || gameManager.Object == null || !gameManager.Object.IsValid)
                return;

            if (_lastVisibleState != gameManager.CurrentState)
            {
                RefreshPanelVisibility();
            }

            ResolveLocalActors();
            UpdateEliminatedPanel();
            UpdateMatchHud();
        }

        private void ResolveLocalActors()
        {
            if (_localPlayer == null)
            {
                PlayerNetworkController[] players = FindObjectsByType<PlayerNetworkController>(FindObjectsSortMode.None);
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
                GhostNetworkController[] ghosts = FindObjectsByType<GhostNetworkController>(FindObjectsSortMode.None);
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

            if (state == MatchState.GameOver) return;

            if (roundNumberText != null)
                roundNumberText.text = $"Ronda {gameManager.CurrentRoundNumber}";

            if (livingPlayersText != null)
                livingPlayersText.text = $"Vivos: {gameManager.LivingPlayersCount}/{gameManager.ConnectedPlayersCount}";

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
            }

            float remaining = gameManager.GetRemainingStateTime();
            float normalized = gameManager.GetRemainingStateNormalized();

            if (timerText != null)
            {
                timerText.text = state == MatchState.Scramble
                    ? Mathf.CeilToInt(remaining).ToString()
                    : state == MatchState.Collapse ? "0" : "";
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
            panelRect.sizeDelta = new Vector2(460f, 160f);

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

            eliminatedPanelText.text = "ELIMINADO\nESPERANDO SIGUIENTE RONDA";
            eliminatedPanelText.font = safeColorText != null && safeColorText.font != null
                ? safeColorText.font
                : Resources.GetBuiltinResource<Font>("Arial.ttf");
            eliminatedPanelText.fontSize = 28;
            eliminatedPanelText.fontStyle = FontStyle.Bold;
            eliminatedPanelText.alignment = TextAnchor.MiddleCenter;
            eliminatedPanelText.color = Color.white;
            eliminatedPanelText.raycastTarget = false;

            RectTransform textRect = eliminatedPanelText.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(18f, 12f);
            textRect.offsetMax = new Vector2(-18f, -12f);
            eliminatedPanelRoot.SetActive(false);
        }

        private void UpdateEliminatedPanel()
        {
            if (eliminatedPanelRoot == null) return;
            bool show = _localPlayer != null && !_localPlayer.IsAlive && _localPlayer.IsInLobby;
            if (eliminatedPanelRoot.activeSelf != show)
                eliminatedPanelRoot.SetActive(show);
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

            if (lobbyPanelRoot != null)
                lobbyPanelRoot.SetActive(GameSessionConfig.IsMultiplayer && state == MatchState.WaitingForPlayers);
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(state == MatchState.Telegraphing || state == MatchState.Scramble || state == MatchState.Collapse);
            if (podiumPanelRoot != null) podiumPanelRoot.SetActive(state == MatchState.GameOver);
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