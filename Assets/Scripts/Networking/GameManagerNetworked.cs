using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Maps;
using ColorFun.PowerUps;

namespace ColorFun.Networking
{
    public class GameManagerNetworked : NetworkBehaviour
    {
        public static GameManagerNetworked Instance { get; private set; }

        [Header("Scene References (Modular)")]
        [SerializeField] private TileGridNetworked tileGrid;
        [SerializeField] private PowerUpSpawnerNetworked powerUpSpawner;
        [SerializeField] private MeshRenderer hazardPitRenderer;
        [SerializeField] private Transform[] playerSpawnPoints;
        [SerializeField] private MapManager mapManager;
        [SerializeField] private LavaMapMechanic lavaMapMechanic;
        [SerializeField] private AcidMapMechanic acidMapMechanic;
        [SerializeField] private ElectricMapMechanic electricMapMechanic;
        [SerializeField] private TrampolineMapMechanic trampolineMapMechanic;
        [SerializeField] private AbyssMapMechanic abyssMapMechanic;
        [SerializeField] private CyberSweepersMechanic cyberSweepersMechanic;
        [SerializeField] private WindStormMechanic windStormMechanic;
        [SerializeField] private NeonDiscoMechanic neonDiscoMechanic;
        [SerializeField] private FloatingIslandsMechanic floatingIslandsMechanic;

        [Header("Gameplay Music")]
        [SerializeField] private AudioSource gameplayMusic;
        [SerializeField, Range(0f, 1f)] private float gameplayMusicVolume = 0.4f;

        [Header("Biomes (Configurables en Inspector)")]
        [SerializeField] private BiomeConfigSO lavaBiomeConfig;
        [SerializeField] private BiomeConfigSO iceBiomeConfig;
        [SerializeField] private BiomeType initialBiome = BiomeType.Lava;

        [Header("Fallback Biome Physics (Si no hay SO asignado)")]
        [SerializeField] private float lavaAcceleration = 45f;
        [SerializeField] private float lavaDeceleration = 26f;
        [SerializeField] private float iceAcceleration = 22f;
        [SerializeField] private float iceDeceleration = 3.2f;

        [Header("MVP Timing (Segundos)")]
        [SerializeField] private float telegraphingDuration = 1.5f;
        [SerializeField] private float scrambleDuration = 5.0f;
        [SerializeField] private float preCollapseWarningDuration = 0.8f;
        [SerializeField] private float collapseFallDuration = 0.8f;
        [SerializeField] private float postCollapseRecoveryDuration = 1.5f;

        [Header("Lobby Rules")]
        [SerializeField] private int minPlayersToStart = 2;
        [SerializeField] private bool allowSoloStartForTesting = true;
        [SerializeField] private bool autoStartWhenAllReady = false; // Apagado por defecto para que tú presiones Iniciar Partida

        [Networked] public MatchState CurrentState { get; set; }
        [Networked] public BiomeType ActiveBiome { get; set; }
        [Networked] public TickTimer StateTimer { get; set; }
        [Networked] public float CurrentStateTotalDuration { get; set; }
        [Networked] public NetworkBool IsPreCollapseWarning { get; set; }
        [Networked] public int CurrentRoundNumber { get; set; }
        [Networked] public int LivingPlayersCount { get; set; }
        [Networked] public int ConnectedPlayersCount { get; set; }
        [Networked] public PlayerRef WinnerPlayer { get; set; }
        [Networked] public NetworkString<_32> WinnerName { get; set; }
        [Networked] public NetworkString<_32> WinnerCharacterName { get; set; }

        public const int MaxPlayers = 8;

        [Networked, Capacity(MaxPlayers)]
        public NetworkArray<PlayerRef> ConnectedPlayers => default;

        [Networked, Capacity(MaxPlayers)]
        public NetworkArray<NetworkBool> PlayerReadyStates => default;

        [Networked, Capacity(MaxPlayers)]
        public NetworkArray<NetworkBool> PlayerAliveStates => default;

        public event Action<MatchState> OnMatchStateChanged;
        public event Action<BiomeType> OnBiomeChanged;
        public event Action<PlayerRef, string> OnWinnerDeclared;
        public event Action OnCollapseWarningStarted;
        public event Action OnCollapseFallStarted;
        public event Action<bool> OnCleanMatchResetRequested;
        public event Action OnLobbyUpdated;

        private ChangeDetector _changeDetector;
        private bool _collapseFallTriggeredThisRound;
        private bool _lobbyInitialized;
        private bool _isReturningToMainMenu;
        private float _gameplayMusicBaseVolume;
        private readonly Dictionary<PlayerRef, string> _playerNames = new Dictionary<PlayerRef, string>();
        private bool HasActiveStateAuthority =>
            Object != null && Object.IsValid && Object.HasStateAuthority && Runner != null;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (gameplayMusic != null)
                gameplayMusic.Stop();
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (IsEscapePressed())
                ReturnToMainMenu();
        }

        private static bool IsEscapePressed()
        {
            bool pressed = false;
#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
            pressed = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            pressed |= Input.GetKeyDown(KeyCode.Escape);
#endif
            return pressed;
        }

        public async void ReturnToMainMenu()
        {
            if (_isReturningToMainMenu) return;
            _isReturningToMainMenu = true;

            Time.timeScale = 1f;
            if (gameplayMusic != null)
                gameplayMusic.Stop();

            NetworkRunner[] runners = FindObjectsByType<NetworkRunner>(FindObjectsInactive.Include);
            NetworkObject[] networkObjects = FindObjectsByType<NetworkObject>(FindObjectsInactive.Include);
            for (int i = 0; i < runners.Length; i++)
            {
                NetworkRunner runner = runners[i];
                if (runner == null) continue;

                if (runner.IsRunning)
                {
                    try
                    {
                        await runner.Shutdown();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, runner);
                    }
                }

                if (runner != null)
                    Destroy(runner.gameObject);
            }

            for (int i = 0; i < networkObjects.Length; i++)
            {
                NetworkObject networkObject = networkObjects[i];
                if (networkObject != null &&
                    networkObject.gameObject.scene.name == "DontDestroyOnLoad")
                {
                    Destroy(networkObject.gameObject);
                }
            }

            GameSessionConfig.IsMultiplayer = false;
            GameSessionConfig.IsHost = true;
            GameSessionConfig.RoomName = "ColorFunRoom";
            SceneManager.LoadScene("MainMenu");
        }

        private void ResetPlayerSlotsToNone()
        {
            if (Object == null || !Object.IsValid) return;
            for (int i = 0; i < MaxPlayers; i++)
            {
                ConnectedPlayers.Set(i, PlayerRef.None);
                PlayerReadyStates.Set(i, false);
                PlayerAliveStates.Set(i, false);
            }
            _lobbyInitialized = true;
        }

        public override void Spawned()
        {
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            ConfigureGameplayMusic();

            if (tileGrid == null) tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (powerUpSpawner == null) powerUpSpawner = FindAnyObjectByType<PowerUpSpawnerNetworked>();
            if (mapManager == null) mapManager = GetComponent<MapManager>();
            if (mapManager == null) mapManager = FindAnyObjectByType<MapManager>();
            if (lavaMapMechanic == null) lavaMapMechanic = GetComponent<LavaMapMechanic>();
            if (lavaMapMechanic == null) lavaMapMechanic = FindAnyObjectByType<LavaMapMechanic>();
            if (acidMapMechanic == null) acidMapMechanic = GetComponent<AcidMapMechanic>();
            if (acidMapMechanic == null) acidMapMechanic = FindAnyObjectByType<AcidMapMechanic>();
            if (electricMapMechanic == null) electricMapMechanic = GetComponent<ElectricMapMechanic>();
            if (electricMapMechanic == null) electricMapMechanic = FindAnyObjectByType<ElectricMapMechanic>();
            if (trampolineMapMechanic == null) trampolineMapMechanic = GetComponent<TrampolineMapMechanic>();
            if (trampolineMapMechanic == null) trampolineMapMechanic = FindAnyObjectByType<TrampolineMapMechanic>();
            if (abyssMapMechanic == null) abyssMapMechanic = GetComponent<AbyssMapMechanic>();
            if (abyssMapMechanic == null) abyssMapMechanic = FindAnyObjectByType<AbyssMapMechanic>();
            if (cyberSweepersMechanic == null) cyberSweepersMechanic = GetComponent<CyberSweepersMechanic>();
            if (cyberSweepersMechanic == null) cyberSweepersMechanic = FindAnyObjectByType<CyberSweepersMechanic>();
            if (windStormMechanic == null) windStormMechanic = GetComponent<WindStormMechanic>();
            if (windStormMechanic == null) windStormMechanic = FindAnyObjectByType<WindStormMechanic>();
            if (neonDiscoMechanic == null) neonDiscoMechanic = GetComponent<NeonDiscoMechanic>();
            if (neonDiscoMechanic == null) neonDiscoMechanic = FindAnyObjectByType<NeonDiscoMechanic>();
            if (floatingIslandsMechanic == null) floatingIslandsMechanic = GetComponent<FloatingIslandsMechanic>();
            if (floatingIslandsMechanic == null) floatingIslandsMechanic = FindAnyObjectByType<FloatingIslandsMechanic>();

            if (Object.HasStateAuthority)
            {
                InitializeLobbyState();

                // Registrar inmediatamente al Host local para que aparezca en el lobby (1 Jugador)
                if (Runner != null && Runner.LocalPlayer.IsValid)
                {
                    RegisterPlayer(Runner.LocalPlayer, "Host (Tú)");
                }
            }

            ApplyBiomeVisuals(ActiveBiome);
            UpdateGameplayMusicPlayback();
            OnLobbyUpdated?.Invoke();
        }

        private void InitializeLobbyState()
        {
            CurrentState = MatchState.WaitingForPlayers;
            ActiveBiome = initialBiome;
            CurrentRoundNumber = 0;
            IsPreCollapseWarning = false;
            WinnerPlayer = PlayerRef.None;
            WinnerName = string.Empty;
            WinnerCharacterName = string.Empty;
            StateTimer = TickTimer.None;
            CurrentStateTotalDuration = 0f;

            ResetPlayerSlotsToNone();
            RecalculatePlayerCounts();

            if (tileGrid != null) tileGrid.ResetGridForLobby();
            if (powerUpSpawner != null) powerUpSpawner.ClearAllSpawnedEntities();
        }

        #region Lobby & Player Lifecycle (Host Authority)

        public void RegisterPlayer(PlayerRef player, string displayName = null)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority || !player.IsValid) return;

            if (!_lobbyInitialized) ResetPlayerSlotsToNone();

            if (!string.IsNullOrEmpty(displayName))
            {
                _playerNames[player] = displayName;
            }
            else if (!_playerNames.ContainsKey(player))
            {
                _playerNames[player] = $"Jugador {player.PlayerId + 1}";
            }

            if (FindPlayerSlot(player) != -1) return;

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (!ConnectedPlayers[i].IsValid)
                {
                    ConnectedPlayers.Set(i, player);
                    PlayerReadyStates.Set(i, false);
                    PlayerAliveStates.Set(i, CurrentState == MatchState.WaitingForPlayers);
                    RecalculatePlayerCounts();
                    OnLobbyUpdated?.Invoke();
                    break;
                }
            }
        }

        public void UnregisterPlayer(PlayerRef player)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority || !player.IsValid) return;

            int slot = FindPlayerSlot(player);
            if (slot == -1) return;

            ConnectedPlayers.Set(slot, PlayerRef.None);
            PlayerReadyStates.Set(slot, false);
            PlayerAliveStates.Set(slot, false);
            _playerNames.Remove(player);
            RecalculatePlayerCounts();
            OnLobbyUpdated?.Invoke();

            if (CurrentState != MatchState.WaitingForPlayers && CurrentState != MatchState.GameOver)
            {
                EvaluateVictoryCondition();
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ToggleReady(PlayerRef sender)
        {
            if (CurrentState != MatchState.WaitingForPlayers) return;

            int slot = FindPlayerSlot(sender);
            if (slot == -1)
            {
                RegisterPlayer(sender);
                slot = FindPlayerSlot(sender);
            }
            if (slot == -1) return;

            PlayerReadyStates.Set(slot, !PlayerReadyStates[slot]);
            OnLobbyUpdated?.Invoke();

            if (autoStartWhenAllReady && CanStartMatch())
            {
                StartNewMatchInternal();
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_HostSetBiome(BiomeType biome)
        {
            if (CurrentState != MatchState.WaitingForPlayers) return;
            ActiveBiome = biome;
            ApplyBiomeVisuals(biome);
            OnBiomeChanged?.Invoke(biome);
        }

        public void HostStartMatch()
        {
            if (Runner == null || Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
            if (CurrentState != MatchState.WaitingForPlayers) return;
            if (!CanStartMatch()) return;

            if (allowSoloStartForTesting && ConnectedPlayersCount <= 1 && Runner.LocalPlayer.IsValid)
            {
                if (FindPlayerSlot(Runner.LocalPlayer) == -1) RegisterPlayer(Runner.LocalPlayer, "Host (Tú)");
                int slot = FindPlayerSlot(Runner.LocalPlayer);
                if (slot != -1) PlayerReadyStates.Set(slot, true);
            }

            StartNewMatchInternal();
        }

        public void HostStartMatchImmediately()
        {
            if (Runner == null || Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
            if (CurrentState != MatchState.WaitingForPlayers) return;

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (ConnectedPlayers[i].IsValid)
                    PlayerReadyStates.Set(i, true);
            }

            HostStartMatch();
        }

        public bool CanStartMatch()
        {
            if (Runner == null || Object == null || !Object.IsValid)
                return false;

            int connected = 0;
            int ready = 0;

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (!ConnectedPlayers[i].IsValid) continue;
                connected++;
                if (PlayerReadyStates[i]) ready++;
            }

            // Solo la sesión local puede iniciar con un jugador; una partida Host/Client espera al mínimo configurado.
            if (allowSoloStartForTesting && !GameSessionConfig.IsMultiplayer && connected <= 1)
                return true;

            return connected >= minPlayersToStart && ready == connected;
        }

        public bool IsPlayerReady(PlayerRef player)
        {
            if (Object == null || !Object.IsValid) return false;
            int slot = FindPlayerSlot(player);
            return slot != -1 && PlayerReadyStates[slot];
        }

        public void ReportPlayerEliminated(PlayerRef player)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority || !player.IsValid) return;

            int slot = FindPlayerSlot(player);
            if (slot == -1)
            {
                RegisterPlayer(player);
                slot = FindPlayerSlot(player);
            }

            if (slot != -1 && PlayerAliveStates[slot])
            {
                PlayerAliveStates.Set(slot, false);
                RecalculatePlayerCounts();
                OnLobbyUpdated?.Invoke();

                if (CurrentState != MatchState.WaitingForPlayers &&
                    CurrentState != MatchState.GameOver)
                {
                    EvaluateVictoryCondition();
                }
            }
        }

        public void HostRestartMatch(bool returnToLobby = false)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;

            WinnerPlayer = PlayerRef.None;
            WinnerName = string.Empty;
            WinnerCharacterName = string.Empty;
            CurrentRoundNumber = 0;
            IsPreCollapseWarning = false;
            _collapseFallTriggeredThisRound = false;

            if (tileGrid != null) tileGrid.ResetGridForLobby();
            if (powerUpSpawner != null) powerUpSpawner.ClearAllSpawnedEntities();

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (!ConnectedPlayers[i].IsValid) continue;
                PlayerAliveStates.Set(i, true);
                if (returnToLobby) PlayerReadyStates.Set(i, false);
            }

            RecalculatePlayerCounts();

            if (returnToLobby)
            {
                CurrentState = MatchState.WaitingForPlayers;
                StateTimer = TickTimer.None;
                CurrentStateTotalDuration = 0f;
                RPC_NotifyCleanReset(true);
                OnMatchStateChanged?.Invoke(CurrentState);
            }
            else
            {
                StartNewMatchInternal();
            }
        }

        public void RequestRematch()
        {
            if (Object == null || !Object.IsValid || CurrentState != MatchState.GameOver) return;
            if (Object.HasStateAuthority)
                HostRestartMatch(false);
            else
                RPC_RequestRematch();
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestRematch()
        {
            if (CurrentState == MatchState.GameOver)
                HostRestartMatch(false);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_NotifyCleanReset(bool returnToLobby)
        {
            OnCleanMatchResetRequested?.Invoke(returnToLobby);
        }

        public Vector3 GetSpawnPosition(PlayerRef player)
        {
            int slot = Mathf.Max(0, FindPlayerSlot(player));
            if (playerSpawnPoints != null && playerSpawnPoints.Length > 0)
            {
                Transform point = playerSpawnPoints[slot % playerSpawnPoints.Length];
                if (point != null) return point.position;
            }

            if (tileGrid != null)
            {
                return tileGrid.GetSpawnPositionForSlot(slot);
            }

            return new Vector3(0f, 1.5f, 0f);
        }

        #endregion

        #region Simulation Loop (FixedUpdateNetwork)

        public override void FixedUpdateNetwork()
        {
            if (!HasActiveStateAuthority) return;

            switch (CurrentState)
            {
                case MatchState.WaitingForPlayers:
                    break;

                case MatchState.Telegraphing:
                    if (StateTimer.Expired(Runner))
                    {
                        EnterScrambleState();
                    }
                    break;

                case MatchState.Scramble:
                    if (StateTimer.Expired(Runner))
                    {
                        EnterCollapseState();
                    }
                    break;

                case MatchState.Collapse:
                    UpdateCollapseState();
                    break;

                case MatchState.GameOver:
                    break;
            }
        }

        private void StartNewMatchInternal()
        {
            if (!HasActiveStateAuthority)
            {
                Debug.LogError("[GameManagerNetworked] No se puede iniciar una ronda sin State Authority activa.", this);
                return;
            }

            if (mapManager == null) mapManager = GetComponent<MapManager>();
            if (mapManager == null) mapManager = FindAnyObjectByType<MapManager>();
            if (tileGrid == null) tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (mapManager != null)
                mapManager.SelectMap(GameSessionConfig.SelectedMapIndex);
            else
                Debug.LogWarning("[GameManagerNetworked] No se encontró MapManager; se inicia sin selección aleatoria de mapa.", this);

            RPC_NotifyCleanReset(false);
            CurrentRoundNumber = 1;
            WinnerPlayer = PlayerRef.None;
            WinnerName = string.Empty;
            WinnerCharacterName = string.Empty;

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (ConnectedPlayers[i].IsValid)
                {
                    PlayerAliveStates.Set(i, true);
                }
            }

            RecalculatePlayerCounts();
            EnterTelegraphingState();
        }

        private void EnterTelegraphingState()
        {
            CurrentState = MatchState.Telegraphing;
            IsPreCollapseWarning = false;
            _collapseFallTriggeredThisRound = false;
            CurrentStateTotalDuration = telegraphingDuration;
            StateTimer = TickTimer.CreateFromSeconds(Runner, telegraphingDuration);

            if (tileGrid == null)
                tileGrid = FindAnyObjectByType<TileGridNetworked>();

            if (tileGrid != null)
            {
                tileGrid.EnsureGridSpawned();
                if (tileGrid.Object != null && tileGrid.Object.IsValid &&
                    tileGrid.Object.HasStateAuthority)
                {
                    tileGrid.GenerateRoundPalette();
                }
                else
                {
                    Debug.LogError("[GameManagerNetworked] TileGridNetworked debe tener un NetworkObject activo con State Authority.", tileGrid);
                }
            }
            else
            {
                Debug.LogError("[GameManagerNetworked] No se encontró TileGridNetworked; no se puede generar el color seguro.", this);
            }

            if (floatingIslandsMechanic != null)
                floatingIslandsMechanic.BeginRound();
            if (lavaMapMechanic != null)
                lavaMapMechanic.BeginRound();
            if (acidMapMechanic != null)
                acidMapMechanic.BeginRound();
            if (electricMapMechanic != null)
                electricMapMechanic.BeginRound();
            if (trampolineMapMechanic != null)
                trampolineMapMechanic.BeginRound();

            if (powerUpSpawner != null)
            {
                powerUpSpawner.SpawnRoundEntities();
            }

            OnMatchStateChanged?.Invoke(CurrentState);
        }

        private void EnterScrambleState()
        {
            CurrentState = MatchState.Scramble;
            CurrentStateTotalDuration = scrambleDuration;
            StateTimer = TickTimer.CreateFromSeconds(Runner, scrambleDuration);
            if (neonDiscoMechanic != null)
                neonDiscoMechanic.BeginRound();
            OnMatchStateChanged?.Invoke(CurrentState);
        }

        private void EnterCollapseState()
        {
            CurrentState = MatchState.Collapse;
            IsPreCollapseWarning = true;
            _collapseFallTriggeredThisRound = false;

            float totalCollapseDuration = preCollapseWarningDuration + collapseFallDuration + postCollapseRecoveryDuration;
            CurrentStateTotalDuration = totalCollapseDuration;
            StateTimer = TickTimer.CreateFromSeconds(Runner, totalCollapseDuration);

            if (tileGrid != null)
            {
                tileGrid.SetCollapseWarning(true);
            }

            OnMatchStateChanged?.Invoke(CurrentState);
            OnCollapseWarningStarted?.Invoke();
        }

        private void UpdateCollapseState()
        {
            float remaining = StateTimer.RemainingTime(Runner) ?? 0f;
            float elapsed = CurrentStateTotalDuration - remaining;

            if (!_collapseFallTriggeredThisRound && elapsed >= preCollapseWarningDuration)
            {
                _collapseFallTriggeredThisRound = true;
                IsPreCollapseWarning = false;

                if (tileGrid != null)
                {
                    tileGrid.SetCollapseWarning(false);
                    tileGrid.TriggerCollapse();
                }

                OnCollapseFallStarted?.Invoke();
            }

            if (StateTimer.Expired(Runner))
            {
                if (EvaluateVictoryCondition()) return;

                if (tileGrid != null)
                {
                    tileGrid.RestoreAllTiles();
                }

                CurrentRoundNumber++;
                EnterTelegraphingState();
            }
        }

        private bool EvaluateVictoryCondition()
        {
            int aliveCount = 0;
            PlayerRef lastAlive = PlayerRef.None;
            PlayerRef lastConnected = PlayerRef.None;
            int totalConnected = 0;

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (!ConnectedPlayers[i].IsValid) continue;
                totalConnected++;
                lastConnected = ConnectedPlayers[i];
                if (PlayerAliveStates[i])
                {
                    aliveCount++;
                    lastAlive = ConnectedPlayers[i];
                }
            }

            bool shouldEnd = totalConnected > 1
                ? aliveCount <= 1
                : totalConnected == 1 && (GameSessionConfig.IsMultiplayer ? aliveCount <= 1 : aliveCount == 0);
            if (!shouldEnd) return false;

            bool soloElimination = totalConnected == 1 &&
                                   !GameSessionConfig.IsMultiplayer &&
                                   aliveCount == 0;
            PlayerRef resultPlayer = soloElimination
                ? PlayerRef.None
                : lastAlive.IsValid
                ? lastAlive
                : totalConnected == 1 ? lastConnected : PlayerRef.None;
            WinnerPlayer = resultPlayer;
            WinnerName = soloElimination
                ? "Sin sobrevivientes"
                : resultPlayer.IsValid && _playerNames.TryGetValue(resultPlayer, out string name)
                ? name
                : (resultPlayer.IsValid ? resultPlayer.ToString() : "Empate");
            WinnerCharacterName = GetCharacterName(resultPlayer);

            CurrentState = MatchState.GameOver;
            IsPreCollapseWarning = false;
            StateTimer = TickTimer.None;
            CurrentStateTotalDuration = 0f;

            if (powerUpSpawner != null)
            {
                powerUpSpawner.ClearAllSpawnedEntities();
            }

            OnMatchStateChanged?.Invoke(CurrentState);
            OnWinnerDeclared?.Invoke(WinnerPlayer, WinnerName.ToString());
            return true;
        }

        private string GetCharacterName(PlayerRef player)
        {
            if (!player.IsValid || Runner == null) return string.Empty;

            NetworkObject playerObject = Runner.GetPlayerObject(player);
            if (playerObject == null || !playerObject.IsValid)
            {
                NetworkObject[] playerObjects =
                    FindObjectsByType<NetworkObject>(FindObjectsInactive.Exclude);
                for (int i = 0; i < playerObjects.Length; i++)
                {
                    if (playerObjects[i] != null && playerObjects[i].IsValid &&
                        playerObjects[i].InputAuthority == player)
                    {
                        playerObject = playerObjects[i];
                        break;
                    }
                }
            }

            if (playerObject == null || !playerObject.IsValid) return string.Empty;

            string objectName = playerObject.gameObject.name;
            int cloneSuffixIndex = objectName.IndexOf("(Clone)", StringComparison.OrdinalIgnoreCase);
            if (cloneSuffixIndex >= 0)
                objectName = objectName.Substring(0, cloneSuffixIndex).Trim();

            int characterIndex = GameSessionConfig.FindCharacterIndex(objectName);
            if (characterIndex < 0)
            {
                for (int i = 0; i < GameSessionConfig.CharacterNames.Length; i++)
                {
                    if (objectName.IndexOf(GameSessionConfig.CharacterNames[i],
                            StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        characterIndex = i;
                        break;
                    }
                }
            }

            return characterIndex >= 0
                ? GameSessionConfig.CharacterNames[characterIndex]
                : string.Empty;
        }

        #endregion

        #region Render & Public Queries

        public override void Render()
        {
            UpdateGameplayMusicPlayback();
            if (_changeDetector == null) return;

            foreach (var change in _changeDetector.DetectChanges(this))
            {
                switch (change)
                {
                    case nameof(CurrentState):
                        OnMatchStateChanged?.Invoke(CurrentState);
                        break;

                    case nameof(ActiveBiome):
                        ApplyBiomeVisuals(ActiveBiome);
                        OnBiomeChanged?.Invoke(ActiveBiome);
                        break;

                    case nameof(IsPreCollapseWarning):
                        if (IsPreCollapseWarning) OnCollapseWarningStarted?.Invoke();
                        else if (CurrentState == MatchState.Collapse) OnCollapseFallStarted?.Invoke();
                        break;

                    case nameof(WinnerPlayer):
                    case nameof(WinnerName):
                    case nameof(WinnerCharacterName):
                        if (CurrentState == MatchState.GameOver)
                            OnWinnerDeclared?.Invoke(WinnerPlayer, WinnerName.ToString());
                        break;

                    case nameof(ConnectedPlayers):
                    case nameof(PlayerReadyStates):
                    case nameof(LivingPlayersCount):
                    case nameof(ConnectedPlayersCount):
                        OnLobbyUpdated?.Invoke();
                        break;
                }
            }
        }

        private void ConfigureGameplayMusic()
        {
            if (gameplayMusic == null)
                gameplayMusic = GetComponent<AudioSource>();
            if (gameplayMusic == null)
            {
                Debug.LogWarning("[GameManagerNetworked] Asigna un AudioSource para la música de partida.", this);
                return;
            }

            gameplayMusic.loop = true;
            gameplayMusic.playOnAwake = false;
            gameplayMusic.spatialBlend = 0f;
            _gameplayMusicBaseVolume = gameplayMusicVolume;
            gameplayMusic.volume = _gameplayMusicBaseVolume;
            gameplayMusic.Stop();
        }

        private void UpdateGameplayMusicPlayback()
        {
            if (gameplayMusic == null) return;

            gameplayMusic.mute = GameSessionConfig.IsAudioMuted;
            if (GameSessionConfig.IsAudioMuted)
            {
                if (gameplayMusic.isPlaying)
                    gameplayMusic.Pause();
                return;
            }

            if (CurrentState == MatchState.WaitingForPlayers)
            {
                if (gameplayMusic.isPlaying)
                    gameplayMusic.Pause();
                return;
            }

            if (CurrentState == MatchState.GameOver)
            {
                if (!gameplayMusic.isPlaying) return;
                float reducedVolume = _gameplayMusicBaseVolume * 0.18f;
                float fadeRate = _gameplayMusicBaseVolume / 0.75f;
                gameplayMusic.volume = Mathf.MoveTowards(
                    gameplayMusic.volume, reducedVolume, fadeRate * Time.deltaTime);
                if (Mathf.Approximately(gameplayMusic.volume, reducedVolume))
                    gameplayMusic.Pause();
                return;
            }

            if (gameplayMusic.isPlaying) return;
            if (gameplayMusic.time > 0f)
                gameplayMusic.UnPause();
            else
                gameplayMusic.Play();
            gameplayMusic.volume = Mathf.MoveTowards(
                gameplayMusic.volume, _gameplayMusicBaseVolume,
                _gameplayMusicBaseVolume * 2f * Time.deltaTime);
        }

        public BiomeConfigSO GetActiveBiomeConfig()
        {
            return ActiveBiome == BiomeType.Ice ? iceBiomeConfig : lavaBiomeConfig;
        }

        public void GetActiveBiomeMovementTuning(out float acceleration, out float deceleration)
        {
            BiomeConfigSO config = GetActiveBiomeConfig();
            if (config != null)
            {
                acceleration = config.groundAcceleration;
                deceleration = config.groundDeceleration;
                return;
            }

            if (ActiveBiome == BiomeType.Ice)
            {
                acceleration = iceAcceleration;
                deceleration = iceDeceleration;
            }
            else
            {
                acceleration = lavaAcceleration;
                deceleration = lavaDeceleration;
            }
        }

        public float GetRemainingStateTime()
        {
            if (Runner == null || !StateTimer.IsRunning) return 0f;
            return StateTimer.RemainingTime(Runner) ?? 0f;
        }

        public float GetRemainingStateNormalized()
        {
            if (CurrentStateTotalDuration <= 0.001f) return 0f;
            return Mathf.Clamp01(GetRemainingStateTime() / CurrentStateTotalDuration);
        }

        private void ApplyBiomeVisuals(BiomeType biome)
        {
            if (mapManager != null && mapManager.CurrentTheme != null)
                return;

            BiomeConfigSO config = biome == BiomeType.Ice ? iceBiomeConfig : lavaBiomeConfig;

            if (config != null)
            {
                if (hazardPitRenderer != null && config.hazardPitMaterial != null)
                {
                    hazardPitRenderer.sharedMaterial = config.hazardPitMaterial;
                }

                RenderSettings.fog = true;
                RenderSettings.fogColor = config.fogColor;
                RenderSettings.fogDensity = config.fogDensity;
            }
        }

        private int FindPlayerSlot(PlayerRef player)
        {
            if (Object == null || !Object.IsValid) return -1;
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (ConnectedPlayers[i] == player) return i;
            }
            return -1;
        }

        private void RecalculatePlayerCounts()
        {
            if (Object == null || !Object.IsValid) return;
            int connected = 0;
            int living = 0;
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (!ConnectedPlayers[i].IsValid) continue;
                connected++;
                if (PlayerAliveStates[i]) living++;
            }
            ConnectedPlayersCount = connected;
            LivingPlayersCount = living;
        }

        #endregion
    }
}