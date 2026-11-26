using System.Collections.Generic;
using UnityEngine;
using ColorFun.Biomes;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Player;
using ColorFun.PowerUps;
using ColorFun.Utils;
using ColorFun.AI;

namespace ColorFun.UI
{
    /// <summary>
    /// HUD interactivo y accesible para pruebas en solitario (Single Player).
    /// Permite probar con 1 clic:
    /// - Control estricto de hasta 7 rivales con IA (máximo 8 jugadores en partida).
    /// - Visualización de ronda, estado y botón de Reiniciar Ronda.
    /// - Uso directo de armas y power-ups.
    /// - Interfaz compacta y colapsable que no obstruye el Jumbotron ni la arena.
    /// </summary>
    public class SinglePlayerTesterHUD : MonoBehaviour
    {
        private PlayerNetworkController _localPlayer;
        private TileGridNetworked _grid;
        private GameManagerNetworked _gm;
        private BiomeManager _biomeMgr;

        [SerializeField] private bool autoFillRivalsOnStart = true;
        private bool _isPanelExpanded = false; // Comienza colapsado para vista despejada del Jumbotron
        private int _currentCategoryTab = 0; // 0: Rivales & Ronda, 1: Armas, 2: Biomas & Suelo

        private GUIStyle _hudHeaderStyle;
        private GUIStyle _hudTargetStyle;
        private GUIStyle _hudTimerStyle;
        private GUIStyle _hudInfoStyle;

        private const int MAX_AI_RIVALS = 7; // 1 jugador local + 7 rivales = 8 participantes

        private void Start()
        {
            FindReferences();
            if (autoFillRivalsOnStart)
            {
                FillToMaxRivales();
            }
        }

        private void Update()
        {
            if (_localPlayer == null || _grid == null || _gm == null)
            {
                FindReferences();
            }

            bool practiceMode = _gm != null && _gm.IsPracticeMode;
            if (practiceMode && UnifiedInput.GetKeyDown(KeyCode.Tab)) _isPanelExpanded = !_isPanelExpanded;

            if (practiceMode)
            {
                if (UnifiedInput.GetKeyDown(KeyCode.Alpha1)) SwitchBiome(BiomeType.ToxicAcid);
                if (UnifiedInput.GetKeyDown(KeyCode.Alpha2)) SwitchBiome(BiomeType.ScorchingLava);
                if (UnifiedInput.GetKeyDown(KeyCode.Alpha3)) SwitchBiome(BiomeType.CosmicAbyss);

                if (UnifiedInput.GetKeyDown(KeyCode.Alpha4)) EquipWeapon(PowerUpType.GiantBounceHammer, 3);
                if (UnifiedInput.GetKeyDown(KeyCode.Alpha5)) EquipWeapon(PowerUpType.DisplacementLaser, 3);
                if (UnifiedInput.GetKeyDown(KeyCode.Alpha6)) EquipWeapon(PowerUpType.IndustrialBlower, 5);
                if (UnifiedInput.GetKeyDown(KeyCode.Alpha7)) EquipWeapon(PowerUpType.SlimeBomb, 3);
                if (UnifiedInput.GetKeyDown(KeyCode.Alpha8)) EquipWeapon(PowerUpType.SpeedFruit, 3);
            }

            if (UnifiedInput.GetKeyDown(KeyCode.R))
            {
                if (_gm != null && _gm.CurrentPhase == GamePhase.VictoryScreen) _gm.RestartTournament();
                else if (practiceMode) RespawnPlayer();
            }
        }

        private void FindReferences()
        {
            if (_localPlayer == null)
            {
                var players = FindObjectsByType<PlayerNetworkController>();
                foreach (var p in players)
                {
                    if (p != null && !p.isAI)
                    {
                        _localPlayer = p;
                        break;
                    }
                }
            }
            if (_grid == null) _grid = FindAnyObjectByType<TileGridNetworked>();
            if (_gm == null) _gm = FindAnyObjectByType<GameManagerNetworked>();
            if (_biomeMgr == null) _biomeMgr = FindAnyObjectByType<BiomeManager>();
        }

        private void OnGUI()
        {
            // Barra superior compacta siempre visible
            DrawGameOverlay();

            if (!_isPanelExpanded || _gm == null || !_gm.IsPracticeMode) return;

            // Ventana flotante compacta de QA (esquina inferior izquierda)
            int panelWidth = 270;
            int panelHeight = 360;
            int startX = 15;
            int startY = 48;

            GUI.Box(new Rect(startX, startY, panelWidth, panelHeight), "<b>⚙️ PANEL DE CONTROL QA</b>");

            int y = startY + 28;

            // Pestañas de categoría
            string[] tabs = new string[] { "Partida", "Armas", "Arena" };
            _currentCategoryTab = GUI.Toolbar(new Rect(startX + 8, y, panelWidth - 16, 26), _currentCategoryTab, tabs);
            y += 34;

            switch (_currentCategoryTab)
            {
                case 0: // Partida y Rivales IA
                    DrawRoundAndRivalesSection(startX + 10, y, panelWidth - 20);
                    break;
                case 1: // Arsenal
                    DrawArsenalSection(startX + 10, y, panelWidth - 20);
                    break;
                case 2: // Biomas y Baldosas especiales
                    DrawBiomesAndTilesSection(startX + 10, y, panelWidth - 20);
                    break;
            }
        }

        private void DrawGameOverlay()
        {
            EnsureHudStyles();
            DrawHudPanel(new Rect(14, 14, 382, 128));
            DrawHudPanel(new Rect(Screen.width - 212, 14, 198, 76));

            string phase = GetPhaseName(_gm != null ? _gm.CurrentPhase : GamePhase.Phase1_Qualification);
            GUI.Label(new Rect(28, 22, 350, 22), $"COLOR COLLAPSE  /  {phase}", _hudHeaderStyle);

            TileColorType safeColor = _grid != null ? _grid.CurrentSafeColor : TileColorType.Green;
            Color safeColorValue = safeColor.ToColor();
            DrawColoredRect(new Rect(28, 51, 52, 52), safeColorValue);
            GUI.Label(new Rect(90, 51, 190, 38), safeColor.ToDisplayName(), _hudTargetStyle);
            GUI.Label(new Rect(90, 88, 178, 20), GetRoundStateName(_gm != null ? _gm.CurrentRoundState : RoundMicroLoopState.Idle), _hudInfoStyle);

            float timer = _gm != null ? _gm.RoundTimer : 0f;
            _hudTimerStyle.normal.textColor = timer <= 1.5f ? new Color(1f, 0.32f, 0.3f) : Color.white;
            GUI.Label(new Rect(282, 52, 94, 40), _gm != null ? timer.ToString("0.0") : "--", _hudTimerStyle);
            GUI.Label(new Rect(28, 113, 350, 20),
                $"RONDA {_gm?.CurrentRoundNumber ?? 1}  •  {GetModifierName(_gm != null ? _gm.CurrentRoundModifier : ArenaRoundModifier.Standard)}",
                _hudInfoStyle);

            int alive = _gm != null ? _gm.LivingPlayerCount : 1;
            GUI.Label(new Rect(Screen.width - 198, 23, 170, 20), "JUGADORES EN ARENA", _hudHeaderStyle);
            GUI.Label(new Rect(Screen.width - 198, 45, 170, 34), $"{alive} / 8", _hudTargetStyle);

            DrawHudPanel(new Rect(14, Screen.height - 48, 500, 34));
            string weapon = _localPlayer != null && _localPlayer.CurrentPowerUp != PowerUpType.None
                ? $"{_localPlayer.CurrentPowerUp} x{_localPlayer.PowerUpCharges}"
                : "Busca un orbe";
            GUI.Label(new Rect(26, Screen.height - 42, 482, 24),
                $"WASD mover   •   ESPACIO saltar   •   F empujar   •   E usar   •   EQUIPO: {weapon}",
                _hudInfoStyle);

            if (_gm != null && _gm.CurrentPhase == GamePhase.VictoryScreen)
            {
                DrawHudPanel(new Rect(Screen.width * 0.5f - 220, Screen.height * 0.5f - 86, 440, 172));
                GUI.Label(new Rect(Screen.width * 0.5f - 195, Screen.height * 0.5f - 64, 390, 40),
                    "¡CAMPEÓN!", _hudTimerStyle);
                GUI.Label(new Rect(Screen.width * 0.5f - 195, Screen.height * 0.5f - 20, 390, 30),
                    _gm.GetWinnerLabel(), _hudTargetStyle);
                if (GUI.Button(new Rect(Screen.width * 0.5f - 105, Screen.height * 0.5f + 32, 210, 34), "JUGAR OTRA PARTIDA [R]"))
                {
                    _gm.RestartTournament();
                }
            }
            else if (_gm != null && _gm.IsPracticeMode)
            {
                if (GUI.Button(new Rect(Screen.width - 148, 100, 134, 30), _isPanelExpanded ? "CERRAR TOOLS" : "TOOLS [TAB]"))
                {
                    _isPanelExpanded = !_isPanelExpanded;
                }
            }
        }

        private void EnsureHudStyles()
        {
            if (_hudHeaderStyle != null) return;

            _hudHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _hudHeaderStyle.normal.textColor = new Color(0.65f, 0.83f, 1f);

            _hudTargetStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 25,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _hudTargetStyle.normal.textColor = Color.white;

            _hudTimerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };

            _hudInfoStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft
            };
            _hudInfoStyle.normal.textColor = new Color(0.78f, 0.84f, 0.93f);
        }

        private void DrawHudPanel(Rect rect)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0.025f, 0.04f, 0.09f, 0.9f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void DrawColoredRect(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private string GetPhaseName(GamePhase phase)
        {
            return phase switch
            {
                GamePhase.Phase2_SemiFinal => "SEMIFINAL",
                GamePhase.Phase3_FinalDuel => "DUELO FINAL",
                GamePhase.VictoryScreen => "FINAL",
                _ => "CLASIFICACIÓN"
            };
        }

        private string GetRoundStateName(RoundMicroLoopState state)
        {
            return state switch
            {
                RoundMicroLoopState.Telegraphing => "PREPÁRATE",
                RoundMicroLoopState.Scramble => "¡CORRE!",
                RoundMicroLoopState.WarningFlicker => "¡COLAPSO INMINENTE!",
                RoundMicroLoopState.Collapse => "BALDOSAS COLAPSANDO",
                RoundMicroLoopState.Respiro => "REPOSICIÓN",
                _ => "LISTO"
            };
        }

        private string GetModifierName(ArenaRoundModifier modifier)
        {
            return modifier switch
            {
                ArenaRoundModifier.IceDrift => "HIELO",
                ArenaRoundModifier.BounceParty => "REBOTE",
                ArenaRoundModifier.ElectricPulse => "MALLA ELÉCTRICA",
                ArenaRoundModifier.SlimeRush => "SLIME",
                _ => "ESTÁNDAR"
            };
        }

        private void DrawRoundAndRivalesSection(int x, int y, int width)
        {
            int rivalCount = GetCurrentRivalCount();

            GUI.Label(new Rect(x, y, width, 20), $"<b>👥 Rivales Activos: {rivalCount} / {MAX_AI_RIVALS}</b>");
            y += 22;

            if (GUI.Button(new Rect(x, y, width * 0.48f, 28), "+3 Rivales"))
            {
                SpawnRivalDummies(3);
            }
            if (GUI.Button(new Rect(x + width * 0.52f, y, width * 0.48f, 28), "🔥 Llenar 7"))
            {
                FillToMaxRivales();
            }
            y += 32;

            if (GUI.Button(new Rect(x, y, width, 26), "🧹 Limpiar Todos los Rivales"))
            {
                ClearAllRivals();
            }
            y += 36;

            GUI.Label(new Rect(x, y, width, 20), "<b>⏱️ Control de Ronda:</b>");
            y += 22;

            if (GUI.Button(new Rect(x, y, width * 0.48f, 28), "🔄 Reiniciar Ronda"))
            {
                if (_gm != null) _gm.RestartRound();
            }
            if (GUI.Button(new Rect(x + width * 0.52f, y, width * 0.48f, 28), "💥 Forzar Colapso"))
            {
                if (_grid != null) _grid.ExecuteCollapse();
            }
            y += 32;

            if (GUI.Button(new Rect(x, y, width, 26), "📍 Reaparecer Jugador [R]"))
            {
                RespawnPlayer();
            }
            y += 34;

            string weaponStatus = _localPlayer != null ? $"{_localPlayer.CurrentPowerUp} ({_localPlayer.PowerUpCharges}x)" : "Ninguna";
            GUI.Label(new Rect(x, y, width, 20), $"Arma: <b>{weaponStatus}</b>");
            y += 22;

            string actionLabel = (_localPlayer != null && _localPlayer.ActivePowerUpType != 0) ? "⚡ USAR ARMA (E)" : "👊 EMPUJÓN TACKLE (F)";
            if (GUI.Button(new Rect(x, y, width, 28), $"<b>{actionLabel}</b>"))
            {
                if (_localPlayer != null) _localPlayer.TriggerWeaponFromUI();
            }
        }

        private void DrawArsenalSection(int x, int y, int width)
        {
            GUI.Label(new Rect(x, y, width, 20), "<b>⚔️ Equipar Arsenal (Uso: Tecla E):</b>");
            y += 22;

            if (GUI.Button(new Rect(x, y, width, 26), "[4] Martillo Rebote (x2)")) EquipWeapon(PowerUpType.GiantBounceHammer, 2);
            y += 28;
            if (GUI.Button(new Rect(x, y, width, 26), "[5] Láser Knockback (x2)")) EquipWeapon(PowerUpType.DisplacementLaser, 2);
            y += 28;
            if (GUI.Button(new Rect(x, y, width, 26), "[6] Soplador de Aire (x3)")) EquipWeapon(PowerUpType.IndustrialBlower, 3);
            y += 28;
            if (GUI.Button(new Rect(x, y, width, 26), "[7] Bomba de Slime (x2)")) EquipWeapon(PowerUpType.SlimeBomb, 2);
            y += 28;
            if (GUI.Button(new Rect(x, y, width, 26), "[8] Fruta Velocidad (x2)")) EquipWeapon(PowerUpType.SpeedFruit, 2);
            y += 28;
            if (GUI.Button(new Rect(x, y, width, 26), "Hack Baldosa Segura (x1)")) EquipWeapon(PowerUpType.TileOverrideHack, 1);
        }

        private void DrawBiomesAndTilesSection(int x, int y, int width)
        {
            GUI.Label(new Rect(x, y, width, 20), "<b>🌍 Bioma de Fondo:</b>");
            y += 22;

            float w3 = (width - 8) / 3f;
            if (GUI.Button(new Rect(x, y, w3, 26), "Ácido [1]")) SwitchBiome(BiomeType.ToxicAcid);
            if (GUI.Button(new Rect(x + w3 + 4, y, w3, 26), "Lava [2]")) SwitchBiome(BiomeType.ScorchingLava);
            if (GUI.Button(new Rect(x + (w3 + 4) * 2, y, w3, 26), "Abismo [3]")) SwitchBiome(BiomeType.CosmicAbyss);
            y += 34;

            GUI.Label(new Rect(x, y, width, 20), "<b>🧊 Baldosas Especiales:</b>");
            y += 22;

            if (GUI.Button(new Rect(x, y, width * 0.48f, 26), "Hielo [H]")) ConvertRandomTilesTo(TileSurfaceType.Ice, 8);
            if (GUI.Button(new Rect(x + width * 0.52f, y, width * 0.48f, 26), "Trampolín [T]")) ConvertRandomTilesTo(TileSurfaceType.Trampoline, 6);
            y += 30;

            if (GUI.Button(new Rect(x, y, width * 0.48f, 26), "Malla Eléctrica [M]")) ConvertRandomTilesTo(TileSurfaceType.ElectricGrid, 8);
            if (GUI.Button(new Rect(x + width * 0.52f, y, width * 0.48f, 26), "Restablecer Normal")) ResetAllTilesSurface();
        }

        public int GetCurrentRivalCount()
        {
            var brains = FindObjectsByType<DummyAIBrain>();
            return brains != null ? brains.Length : 0;
        }

        public void ClearAllRivals()
        {
            var brains = FindObjectsByType<DummyAIBrain>();
            foreach (var b in brains)
            {
                if (b != null) DestroyImmediate(b.gameObject);
            }
        }

        public void FillToMaxRivales()
        {
            int current = GetCurrentRivalCount();
            int needed = MAX_AI_RIVALS - current;
            if (needed > 0)
            {
                SpawnRivalDummies(needed);
            }
        }

        public void SpawnRivalDummies(int count)
        {
            int current = GetCurrentRivalCount();
            int canSpawn = Mathf.Min(count, MAX_AI_RIVALS - current);
            if (canSpawn <= 0)
            {
                Debug.Log($"[ColorFun] Ya se alcanzó el límite máximo de {MAX_AI_RIVALS} rivales IA (total 8 participantes).");
                return;
            }

            if (_grid == null) _grid = FindAnyObjectByType<TileGridNetworked>();
            if (_grid == null || _grid.Tiles == null || _grid.Tiles.Count == 0) return;

            // Obtener baldosas disponibles para colocar rivales centrados
            List<TileController> candidateTiles = new List<TileController>();
            foreach (var t in _grid.Tiles)
            {
                if (t != null && t.IsPhysicallyActive)
                {
                    // No spawnear directamente sobre la posición del jugador local
                    if (_localPlayer != null && Vector3.Distance(t.transform.position, _localPlayer.transform.position) < 2.5f)
                        continue;

                    candidateTiles.Add(t);
                }
            }

            // Barajar baldosas candidatas
            for (int i = 0; i < candidateTiles.Count; i++)
            {
                int r = Random.Range(i, candidateTiles.Count);
                var temp = candidateTiles[i];
                candidateTiles[i] = candidateTiles[r];
                candidateTiles[r] = temp;
            }

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Color[] dummyColors = new Color[]
            {
                new Color(0.2f, 0.7f, 1.0f),
                new Color(1.0f, 0.8f, 0.1f),
                new Color(0.85f, 0.2f, 0.9f),
                new Color(0.15f, 0.95f, 0.5f),
                new Color(1.0f, 0.45f, 0.1f),
                new Color(0.95f, 0.2f, 0.35f),
                new Color(0.3f, 0.9f, 0.95f)
            };

            for (int i = 0; i < canSpawn; i++)
            {
                Vector3 spawnPos = (i < candidateTiles.Count)
                    ? candidateTiles[i].transform.position + Vector3.up * 1.0f
                    : new Vector3(Random.Range(-10f, 10f), 1.0f, Random.Range(-10f, 10f));

                int rivalIndex = current + i + 1;
                GameObject dummy = new GameObject($"Rival_AI_{rivalIndex}");
                dummy.transform.position = spawnPos;

                var cc = dummy.AddComponent<CharacterController>();
                cc.radius = 0.45f;
                cc.height = 1.6f;
                cc.center = new Vector3(0, 0.8f, 0);

                var pnc = dummy.AddComponent<PlayerNetworkController>();
                pnc.isAI = true;

                Color col = dummyColors[(rivalIndex - 1) % dummyColors.Length];

                GameObject liveRoot = new GameObject("LiveVisuals");
                liveRoot.transform.SetParent(dummy.transform, false);

                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Body";
                body.transform.SetParent(liveRoot.transform, false);
                body.transform.localPosition = new Vector3(0, 0.6f, 0);
                body.transform.localScale = new Vector3(0.7f, 0.6f, 0.7f);
                DestroyImmediate(body.GetComponent<Collider>());
                body.GetComponent<MeshRenderer>().material = new Material(litShader) { color = col };

                GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                head.name = "Head";
                head.transform.SetParent(liveRoot.transform, false);
                head.transform.localPosition = new Vector3(0, 1.35f, 0);
                head.transform.localScale = Vector3.one * 1.35f;
                DestroyImmediate(head.GetComponent<Collider>());
                head.GetComponent<MeshRenderer>().material = new Material(litShader) { color = col * 0.85f };

                GameObject eyeL = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                eyeL.transform.SetParent(head.transform, false);
                eyeL.transform.localPosition = new Vector3(-0.25f, 0.05f, 0.40f);
                eyeL.transform.localScale = Vector3.one * 0.28f;
                DestroyImmediate(eyeL.GetComponent<Collider>());
                eyeL.GetComponent<MeshRenderer>().material = new Material(litShader) { color = Color.white };

                GameObject eyeR = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                eyeR.transform.SetParent(head.transform, false);
                eyeR.transform.localPosition = new Vector3(0.25f, 0.05f, 0.40f);
                eyeR.transform.localScale = Vector3.one * 0.28f;
                DestroyImmediate(eyeR.GetComponent<Collider>());
                eyeR.GetComponent<MeshRenderer>().material = new Material(litShader) { color = Color.white };

                var liveField = typeof(PlayerNetworkController).GetField("liveVisualsRoot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (liveField != null) liveField.SetValue(pnc, liveRoot);

                dummy.AddComponent<DummyAIBrain>();

                if (i % 2 == 0) pnc.AssignPowerUp(PowerUpType.GiantBounceHammer, 2);

                if (_gm != null) _gm.RegisterPlayer(pnc);
            }
        }

        private void SwitchBiome(BiomeType biome)
        {
            if (_biomeMgr == null) _biomeMgr = FindAnyObjectByType<BiomeManager>();
            if (_biomeMgr != null) _biomeMgr.SetBiome(biome);
        }

        private void EquipWeapon(PowerUpType weapon, int charges)
        {
            if (_localPlayer != null) _localPlayer.AssignPowerUp(weapon, charges);
        }

        private void ConvertRandomTilesTo(TileSurfaceType surface, int count)
        {
            if (_grid == null || _grid.Tiles == null || _grid.Tiles.Count == 0) return;

            for (int i = 0; i < count; i++)
            {
                int randomIdx = Random.Range(0, _grid.Tiles.Count);
                var tile = _grid.Tiles[randomIdx];
                if (tile != null) tile.SetSurfaceType(surface);
            }
        }

        private void ResetAllTilesSurface()
        {
            if (_grid == null || _grid.Tiles == null) return;
            foreach (var t in _grid.Tiles)
            {
                if (t != null) t.SetSurfaceType(TileSurfaceType.Normal);
            }
        }

        private void RespawnPlayer()
        {
            if (_localPlayer != null) _localPlayer.RespawnAt(new Vector3(0, 1.5f, 0));
        }
    }
}
