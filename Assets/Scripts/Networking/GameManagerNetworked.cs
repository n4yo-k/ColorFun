using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Player;
using ColorFun.PowerUps;
using ColorFun.Biomes;
using ColorFun.UI;
using ColorFun.Ghost;

namespace ColorFun.Networking
{
    public enum GamePhase : byte
    {
        LobbyWaiting = 0,
        Phase1_Qualification = 1, // 8 -> 4 jugadores (8x8)
        Phase2_SemiFinal = 2,     // 4 -> 2 jugadores (6x6 con desniveles/fakes)
        Phase3_FinalDuel = 3,     // 2 -> 1 jugador (Plataforma reducida)
        VictoryScreen = 4
    }

    public enum RoundMicroLoopState : byte
    {
        Idle = 0,
        Telegraphing = 1,   // 1.5s: Anuncio del color objetivo
        Scramble = 2,       // 3.5s - 5.0s: Carrera hacia el color
        WarningFlicker = 3, // 0.8s: Parpadeo acelerado
        Collapse = 4,       // 0.8s: Caída física de baldosas
        Respiro = 5         // 2.0s: Regeneración y nuevos orbes
    }

    public enum ArenaRoundModifier : byte
    {
        Standard = 0,
        IceDrift = 1,
        BounceParty = 2,
        ElectricPulse = 3,
        SlimeRush = 4
    }

    /// <summary>
    /// Director general de partida en red con Photon Fusion 2 (Host Mode).
    /// Coordina las fases del torneo, el micro-loop de la arena, el conteo de sobrevivientes
    /// y el flujo de juego competitivo sin tiempos muertos.
    /// </summary>
    public class GameManagerNetworked : NetworkBehaviour
    {
        public static GameManagerNetworked Instance { get; private set; }

        [Header("Scene References")]
        [SerializeField] private TileGridNetworked grid;
        [SerializeField] private PowerUpSpawnerNetworked powerUpSpawner;

        [Header("Timing Balance (Exact GDD Phase 1 Loop)")]
        [SerializeField] private float telegraphingDuration = 1.5f;
        [SerializeField] private float scrambleDuration = 4.5f;
        [SerializeField] private float warningFlickerDuration = 0.8f;
        [SerializeField] private float collapseDuration = 0.8f;
        [SerializeField] private float respiroDuration = 2.0f;
        [SerializeField] private float semiFinalTelegraphingDuration = 1.2f;
        [SerializeField] private float semiFinalScrambleDuration = 3.2f;
        [SerializeField] private float semiFinalWarningDuration = 0.6f;
        [SerializeField] private float semiFinalCollapseDuration = 0.7f;
        [SerializeField] private float semiFinalRespiroDuration = 1.5f;
        [SerializeField] private float finalTelegraphingDuration = 0.9f;
        [SerializeField] private float finalScrambleDuration = 2.2f;
        [SerializeField] private float finalWarningDuration = 0.4f;
        [SerializeField] private float finalCollapseDuration = 0.5f;
        [SerializeField] private float finalRespiroDuration = 1.2f;

        [Header("Runtime Players")]
        [SerializeField] private List<PlayerNetworkController> registeredPlayers = new List<PlayerNetworkController>();

        [Header("Single Player & Testing")]
        [SerializeField] private bool singlePlayerTestMode = false;

        // Propiedades de Red
        [Networked] public GamePhase CurrentPhase { get; set; } = GamePhase.Phase1_Qualification;
        [Networked] public RoundMicroLoopState CurrentRoundState { get; set; } = RoundMicroLoopState.Idle;
        [Networked] public float RoundTimer { get; set; }
        [Networked] public int LivingPlayerCount { get; set; }
        [Networked] public int CurrentRoundNumber { get; set; } = 1;
        [Networked] public ArenaRoundModifier CurrentRoundModifier { get; set; }

        public bool IsPracticeMode => singlePlayerTestMode;

        public event Action<GamePhase> OnPhaseChanged;
        public event Action<RoundMicroLoopState> OnRoundStateChanged;
        public event Action<TileColorType> OnSafeColorAnnounced;

        private Coroutine _loopRoutine;

        private void Awake()
        {
            if (Instance == null) Instance = this;

            EnsureSinglePlayerSetup();
        }

        private void EnsureSinglePlayerSetup()
        {
            if (FindAnyObjectByType<BiomeManager>() == null)
            {
                gameObject.AddComponent<BiomeManager>();
            }

            if (FindAnyObjectByType<SinglePlayerTesterHUD>() == null)
            {
                gameObject.AddComponent<SinglePlayerTesterHUD>();
            }

            if (FindAnyObjectByType<PlayerNetworkController>() == null)
            {
                CreateLocalTestPlayer();
            }
        }

        private void CreateLocalTestPlayer()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            GameObject playerGo = new GameObject("Player_Local_Chibi");
            playerGo.transform.position = new Vector3(0, 1.2f, 0);

            var cc = playerGo.AddComponent<CharacterController>();
            cc.radius = 0.45f;
            cc.height = 1.6f;
            cc.center = new Vector3(0, 0.8f, 0);

            var pnc = playerGo.AddComponent<PlayerNetworkController>();

            // Visuales Vivas Chibi-Gothic
            GameObject liveRoot = new GameObject("LiveVisuals");
            liveRoot.transform.SetParent(playerGo.transform, false);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(liveRoot.transform, false);
            body.transform.localPosition = new Vector3(0, 0.6f, 0);
            body.transform.localScale = new Vector3(0.7f, 0.6f, 0.7f);
            DestroyImmediate(body.GetComponent<Collider>());
            var bodyRend = body.GetComponent<MeshRenderer>();
            bodyRend.material = new Material(litShader) { color = new Color(0.92f, 0.18f, 0.22f) };

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(liveRoot.transform, false);
            head.transform.localPosition = new Vector3(0, 1.35f, 0);
            head.transform.localScale = Vector3.one * 1.35f;
            DestroyImmediate(head.GetComponent<Collider>());
            var headRend = head.GetComponent<MeshRenderer>();
            headRend.material = new Material(litShader) { color = new Color(0.35f, 0.10f, 0.15f) };

            GameObject eyeL = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eyeL.name = "EyeLeft";
            eyeL.transform.SetParent(head.transform, false);
            eyeL.transform.localPosition = new Vector3(-0.25f, 0.05f, 0.40f);
            eyeL.transform.localScale = Vector3.one * 0.28f;
            DestroyImmediate(eyeL.GetComponent<Collider>());
            var eyeMat = new Material(litShader) { color = Color.yellow };
            eyeMat.EnableKeyword("_EMISSION");
            eyeMat.SetColor("_EmissionColor", Color.yellow * 1.8f);
            eyeL.GetComponent<MeshRenderer>().material = eyeMat;

            GameObject eyeR = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eyeR.name = "EyeRight";
            eyeR.transform.SetParent(head.transform, false);
            eyeR.transform.localPosition = new Vector3(0.25f, 0.05f, 0.40f);
            eyeR.transform.localScale = Vector3.one * 0.28f;
            DestroyImmediate(eyeR.GetComponent<Collider>());
            eyeR.GetComponent<MeshRenderer>().material = eyeMat;

            // Modo Fantasma
            GameObject ghostGo = new GameObject("GhostVisuals");
            ghostGo.transform.SetParent(playerGo.transform, false);
            ghostGo.transform.localPosition = new Vector3(0, 1.0f, 0);
            var ghostSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ghostSphere.name = "GhostBody";
            ghostSphere.transform.SetParent(ghostGo.transform, false);
            DestroyImmediate(ghostSphere.GetComponent<Collider>());
            var ghostMat = new Material(litShader) { color = new Color(0.5f, 0.9f, 1.0f, 0.4f) };
            ghostSphere.GetComponent<MeshRenderer>().material = ghostMat;

            var gnc = ghostGo.AddComponent<GhostNetworkController>();
            ghostGo.SetActive(false);

            var liveField = typeof(PlayerNetworkController).GetField("liveVisualsRoot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (liveField != null) liveField.SetValue(pnc, liveRoot);

            var ghostField = typeof(PlayerNetworkController).GetField("ghostController", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (ghostField != null) ghostField.SetValue(pnc, gnc);

            var appearance = playerGo.AddComponent<PlayerAppearance>();
            var appField = typeof(PlayerNetworkController).GetField("appearance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (appField != null) appField.SetValue(pnc, appearance);

            RegisterPlayer(pnc);

            Camera cam = Camera.main;
            if (cam != null)
            {
                var follow = cam.gameObject.GetComponent<CameraFollowTarget>() ?? cam.gameObject.AddComponent<CameraFollowTarget>();
                follow.SetTarget(playerGo.transform);
            }
        }

        private void Start()
        {
            if (grid == null) grid = FindAnyObjectByType<TileGridNetworked>();
            if (powerUpSpawner == null) powerUpSpawner = FindAnyObjectByType<PowerUpSpawnerNetworked>();

            if (_loopRoutine == null)
            {
                StartCoroutine(DelayedGameStart());
            }
        }

        public override void Spawned()
        {
            if (grid == null) grid = FindAnyObjectByType<TileGridNetworked>();
            if (powerUpSpawner == null) powerUpSpawner = FindAnyObjectByType<PowerUpSpawnerNetworked>();

            if (_loopRoutine == null)
            {
                StartCoroutine(DelayedGameStart());
            }
        }

        private IEnumerator DelayedGameStart()
        {
            yield return new WaitForSeconds(1.0f);
            if (CurrentRoundState == RoundMicroLoopState.Idle)
            {
                StartMatch(GamePhase.Phase1_Qualification);
            }
        }

        public void RestartRound()
        {
            if (_loopRoutine != null)
            {
                StopCoroutine(_loopRoutine);
                _loopRoutine = null;
            }

            if (grid != null)
            {
                grid.RestoreAllTiles();
            }

            StartMatch(CurrentPhase);
        }

        public void RegisterPlayer(PlayerNetworkController player)
        {
            if (!registeredPlayers.Contains(player))
            {
                registeredPlayers.Add(player);
                LivingPlayerCount = GetLivingPlayers().Count;
                player.OnEliminated += (h) => HandlePlayerElimination(player, h);
            }
        }

        public List<PlayerNetworkController> GetLivingPlayers()
        {
            List<PlayerNetworkController> living = new List<PlayerNetworkController>();
            foreach (var p in registeredPlayers)
            {
                if (p != null && p.IsAlive) living.Add(p);
            }
            return living;
        }

        public void RefreshLivingPlayerCount()
        {
            LivingPlayerCount = GetLivingPlayers().Count;
        }

        public void StartMatch(GamePhase initialPhase)
        {
            if (!Object.HasStateAuthority) return;

            CurrentPhase = initialPhase;
            ConfigurePhaseTimings(initialPhase);
            ApplyPhaseEnvironment(initialPhase);
            CurrentRoundNumber = 1;
            LivingPlayerCount = registeredPlayers.Count > 0 ? registeredPlayers.Count : 8;

            if (_loopRoutine != null) StopCoroutine(_loopRoutine);
            _loopRoutine = StartCoroutine(MatchLoopRoutine());
        }

        public void RestartTournament()
        {
            if (!Object.HasStateAuthority) return;

            if (_loopRoutine != null)
            {
                StopCoroutine(_loopRoutine);
                _loopRoutine = null;
            }

            if (grid != null)
            {
                grid.ApplyArenaPhase(GamePhase.Phase1_Qualification);
                grid.RestoreAllTiles();
            }
            if (powerUpSpawner != null) powerUpSpawner.ClearAllOrbs();

            for (int i = 0; i < registeredPlayers.Count; i++)
            {
                PlayerNetworkController player = registeredPlayers[i];
                if (player == null) continue;

                TileController tile = grid != null && grid.Tiles.Count > 0
                    ? grid.Tiles[(i * 9) % grid.Tiles.Count]
                    : null;
                Vector3 spawnPosition = tile != null
                    ? tile.transform.position + Vector3.up
                    : new Vector3(0, 1.5f, 0);
                player.ResetMatchState(spawnPosition);
            }

            StartMatch(GamePhase.Phase1_Qualification);
        }

        public string GetWinnerLabel()
        {
            foreach (PlayerNetworkController player in registeredPlayers)
            {
                if (player == null || !player.IsAlive) continue;
                return player.isAI ? player.gameObject.name.Replace("Rival_AI_", "Rival ") : "TÚ";
            }

            return "SIN GANADOR";
        }

        private IEnumerator MatchLoopRoutine()
        {
            while (CurrentPhase != GamePhase.VictoryScreen)
            {
                CurrentRoundModifier = GetModifierForRound(CurrentRoundNumber);

                // 1. TELEGRAPHING (1.5s): Anuncio del color objetivo
                CurrentRoundState = RoundMicroLoopState.Telegraphing;
                OnRoundStateChanged?.Invoke(CurrentRoundState);
                RoundTimer = telegraphingDuration;

                if (grid != null)
                {
                    grid.ApplyArenaPhase(CurrentPhase);
                    grid.ConfigureRoundSurfaces(CurrentRoundNumber, CurrentPhase, CurrentRoundModifier);
                    GetSafeTileRange(CurrentPhase, out int minimumSafeTiles, out int maximumSafeTiles);
                    grid.GenerateNewPalette(minimumSafeTiles, maximumSafeTiles);
                    OnSafeColorAnnounced?.Invoke(grid.CurrentSafeColor);
                }

                while (RoundTimer > 0f)
                {
                    RoundTimer -= Time.deltaTime;
                    yield return null;
                }

                // 2. SCRAMBLE: Carrera hacia la baldosa segura con cuenta regresiva
                CurrentRoundState = RoundMicroLoopState.Scramble;
                OnRoundStateChanged?.Invoke(CurrentRoundState);
                RoundTimer = scrambleDuration;

                while (RoundTimer > 0f)
                {
                    RoundTimer -= Time.deltaTime;
                    yield return null;
                }

                // 3. WARNING FLICKER: Aviso visual independiente antes de la caída
                CurrentRoundState = RoundMicroLoopState.WarningFlicker;
                OnRoundStateChanged?.Invoke(CurrentRoundState);
                RoundTimer = warningFlickerDuration;
                if (grid != null) grid.SetWarningFlicker(true);

                while (RoundTimer > 0f)
                {
                    RoundTimer -= Time.deltaTime;
                    yield return null;
                }

                if (grid != null) grid.SetWarningFlicker(false);

                // 4. THE COLLAPSE: Desaparición física total de baldosas incorrectas
                CurrentRoundState = RoundMicroLoopState.Collapse;
                OnRoundStateChanged?.Invoke(CurrentRoundState);
                RoundTimer = collapseDuration;

                if (grid != null) grid.ExecuteCollapse();

                while (RoundTimer > 0f)
                {
                    RoundTimer -= Time.deltaTime;
                    yield return null;
                }

                // 5. REPOSICIÓN Y RESPIRO: Regeneración y preparación de siguiente ronda
                CurrentRoundState = RoundMicroLoopState.Respiro;
                OnRoundStateChanged?.Invoke(CurrentRoundState);
                RoundTimer = respiroDuration;

                if (powerUpSpawner != null) powerUpSpawner.SpawnRoundPowerUps();

                while (RoundTimer > 0f)
                {
                    RoundTimer -= Time.deltaTime;
                    yield return null;
                }

                if (grid != null) grid.RestoreAllTiles();
                CurrentRoundNumber++;

                // Chequeo de progresión de fases del torneo
                CheckTournamentProgression();
            }
        }

        private void HandlePlayerElimination(PlayerNetworkController player, string hazard)
        {
            if (!Object.HasStateAuthority) return;
            LivingPlayerCount = GetLivingPlayers().Count;

            if (singlePlayerTestMode)
            {
                if (player != null && !player.isAI)
                {
                    StartCoroutine(PracticeRespawnRoutine(player));
                }
                return;
            }
        }

        private IEnumerator PracticeRespawnRoutine(PlayerNetworkController player)
        {
            yield return new WaitForSeconds(2.5f);
            if (player == null || player.IsAlive) yield break;

            TileController safeTile = grid != null ? grid.GetRandomSafeTile() : null;
            if (safeTile == null && grid != null)
            {
                foreach (TileController tile in grid.Tiles)
                {
                    if (tile != null && tile.gameObject.activeInHierarchy && tile.IsPhysicallyActive)
                    {
                        safeTile = tile;
                        break;
                    }
                }
            }

            Vector3 spawnPosition = safeTile != null
                ? safeTile.transform.position + Vector3.up
                : new Vector3(0, 1.5f, 0);
            player.RespawnAt(spawnPosition);
        }

        private void CheckTournamentProgression()
        {
            if (singlePlayerTestMode) return;

            int living = LivingPlayerCount;

            if (living <= 1)
            {
                TransitionToPhase(GamePhase.VictoryScreen);
            }
            else if (CurrentPhase == GamePhase.Phase1_Qualification && living <= 2)
            {
                TransitionToPhase(GamePhase.Phase3_FinalDuel);
            }
            else if (CurrentPhase == GamePhase.Phase1_Qualification && living <= 4)
            {
                TransitionToPhase(GamePhase.Phase2_SemiFinal);
            }
            else if (CurrentPhase == GamePhase.Phase2_SemiFinal && living <= 2)
            {
                TransitionToPhase(GamePhase.Phase3_FinalDuel);
            }
            else if (CurrentPhase == GamePhase.Phase3_FinalDuel && living <= 1)
            {
                TransitionToPhase(GamePhase.VictoryScreen);
            }
        }

        private void TransitionToPhase(GamePhase nextPhase)
        {
            CurrentPhase = nextPhase;
            ConfigurePhaseTimings(nextPhase);
            ApplyPhaseEnvironment(nextPhase);
            if (nextPhase == GamePhase.Phase2_SemiFinal ||
                nextPhase == GamePhase.Phase3_FinalDuel)
            {
                RepositionSurvivorsInsideArena();
            }
            OnPhaseChanged?.Invoke(nextPhase);
        }

        private void RepositionSurvivorsInsideArena()
        {
            if (grid == null) return;

            foreach (PlayerNetworkController player in registeredPlayers)
            {
                if (player == null || !player.IsAlive ||
                    grid.GetActiveTileAtPosition(player.transform.position) != null)
                {
                    continue;
                }

                TileController tile = grid.GetNearestActiveTile(player.transform.position);
                if (tile != null) player.RespawnAt(tile.transform.position + Vector3.up);
            }
        }

        private ArenaRoundModifier GetModifierForRound(int roundNumber)
        {
            if (roundNumber < 2) return ArenaRoundModifier.Standard;
            int modifierIndex = ((roundNumber - 2) / 2) % 4;
            return (ArenaRoundModifier)(modifierIndex + 1);
        }

        private void GetSafeTileRange(GamePhase phase, out int minimum, out int maximum)
        {
            switch (phase)
            {
                case GamePhase.Phase2_SemiFinal:
                    minimum = 8;
                    maximum = 10;
                    break;
                case GamePhase.Phase3_FinalDuel:
                    minimum = 2;
                    maximum = 3;
                    break;
                default:
                    minimum = 12;
                    maximum = 15;
                    break;
            }
        }

        private void ApplyPhaseEnvironment(GamePhase phase)
        {
            if (phase == GamePhase.VictoryScreen || phase == GamePhase.LobbyWaiting) return;

            if (grid != null && phase != GamePhase.VictoryScreen)
            {
                grid.ApplyArenaPhase(phase);
            }

            BiomeManager biomeManager = BiomeManager.Instance;
            if (biomeManager == null) biomeManager = FindAnyObjectByType<BiomeManager>();
            if (biomeManager == null) return;

            BiomeType biome = phase switch
            {
                GamePhase.Phase2_SemiFinal => BiomeType.ScorchingLava,
                GamePhase.Phase3_FinalDuel => BiomeType.CosmicAbyss,
                _ => BiomeType.ToxicAcid
            };
            biomeManager.SetBiome(biome);
        }

        private void ConfigurePhaseTimings(GamePhase phase)
        {
            if (phase == GamePhase.Phase2_SemiFinal)
            {
                telegraphingDuration = semiFinalTelegraphingDuration;
                scrambleDuration = semiFinalScrambleDuration;
                warningFlickerDuration = semiFinalWarningDuration;
                collapseDuration = semiFinalCollapseDuration;
                respiroDuration = semiFinalRespiroDuration;
            }
            else if (phase == GamePhase.Phase3_FinalDuel)
            {
                telegraphingDuration = finalTelegraphingDuration;
                scrambleDuration = finalScrambleDuration;
                warningFlickerDuration = finalWarningDuration;
                collapseDuration = finalCollapseDuration;
                respiroDuration = finalRespiroDuration;
            }
        }

        public override void Render()
        {
            // Notificar a observadores si cambia el estado del microloop
        }
    }
}
