using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Networking;

namespace ColorFun.Grid
{
    /// <summary>
    /// Cuadrícula sincronizada en red mediante Photon Fusion 2 (Host Mode).
    /// Controla la paleta de colores de baja latencia con NetworkArray,
    /// el mosaico multicolor con porcentaje garantizado de color seguro (15-20%),
    /// el anuncio del color seguro y las físicas autoritativas de colapso.
    /// </summary>
    public class TileGridNetworked : NetworkBehaviour
    {
        [Header("Grid Setup (Escala de Arena Masiva)")]
        [SerializeField] private int gridWidth = 8;
        [SerializeField] private int gridHeight = 8;
        [SerializeField] private float tileSize = 4.2f;
        [SerializeField] private float tileSpacing = 0.16f;
        [SerializeField] private GameObject tilePrefab;
        [SerializeField] private Transform tilesParent;

        [Header("Materials (Optional fallback)")]
        [SerializeField] private Material[] colorMaterials;

        [Header("Runtime References")]
        [SerializeField] private List<TileController> tiles = new List<TileController>();

        // Propiedades de Red Sincronizadas
        private NetworkArray<byte> _tileColorIndices = new NetworkArray<byte>(64);

        [Networked, Capacity(64)]
        public NetworkArray<byte> TileColorIndices
        {
            get => _tileColorIndices ??= new NetworkArray<byte>(64);
            set => _tileColorIndices = value;
        }

        [Networked]
        public byte CurrentSafeColorIndex { get; set; }

        [Networked]
        public NetworkBool IsCollapsed { get; set; }

        [Networked]
        public NetworkBool IsFlickering { get; set; }

        public TileColorType CurrentSafeColor => (TileColorType)CurrentSafeColorIndex;
        public int TotalTiles => gridWidth * gridHeight;
        public IReadOnlyList<TileController> Tiles => tiles;

        public event Action<TileColorType> OnSafeColorAnnounced;
        public event Action OnCollapseTriggered;
        public event Action OnGridRestored;

        private bool _paletteInitialized = false;
        private GamePhase _lastAppliedPhase = GamePhase.LobbyWaiting;
        private int _lastSurfaceRound = -1;
        private GamePhase _lastSurfacePhase = GamePhase.LobbyWaiting;
        private ArenaRoundModifier _lastRoundModifier = (ArenaRoundModifier)byte.MaxValue;

        private void Awake()
        {
            if (tiles.Count == 0 && tilesParent != null && tilesParent.childCount > 0)
            {
                tiles.Clear();
                foreach (Transform child in tilesParent)
                {
                    var tc = child.GetComponent<TileController>();
                    if (tc != null) tiles.Add(tc);
                }
            }
        }

        private void Start()
        {
            if (tiles.Count == 0)
            {
                BuildGridGeometry();
            }

            if (!_paletteInitialized)
            {
                GenerateNewPalette();
            }
        }

        public override void Spawned()
        {
            if (tiles.Count == 0)
            {
                BuildGridGeometry();
            }

            if (Object.HasStateAuthority)
            {
                GenerateNewPalette();
            }
            else
            {
                ApplyNetworkStateToTiles(forceUpdate: true);
            }
        }

        public void BuildGridGeometry()
        {
            if (tilesParent != null)
            {
                for (int i = tilesParent.childCount - 1; i >= 0; i--)
                {
                    DestroyImmediate(tilesParent.GetChild(i).gameObject);
                }
            }

            tiles.Clear();
            float offsetX = (gridWidth - 1) * (tileSize + tileSpacing) * 0.5f;
            float offsetZ = (gridHeight - 1) * (tileSize + tileSpacing) * 0.5f;

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            int index = 0;
            for (int z = 0; z < gridHeight; z++)
            {
                for (int x = 0; x < gridWidth; x++)
                {
                    Vector3 localPos = new Vector3(
                        x * (tileSize + tileSpacing) - offsetX,
                        0f,
                        z * (tileSize + tileSpacing) - offsetZ
                    );

                    GameObject tileObj;
                    if (tilePrefab != null)
                    {
                        tileObj = Instantiate(tilePrefab, tilesParent != null ? tilesParent : transform);
                        tileObj.transform.localPosition = localPos;
                    }
                    else
                    {
                        tileObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        tileObj.name = $"Tile_{x}_{z}";
                        tileObj.transform.SetParent(tilesParent != null ? tilesParent : transform);
                        tileObj.transform.localPosition = localPos;
                        tileObj.transform.localScale = new Vector3(tileSize, 0.45f, tileSize);

                        // Asignar material URP lit individual
                        var rend = tileObj.GetComponent<MeshRenderer>();
                        if (rend != null)
                        {
                            var mat = new Material(litShader);
                            mat.EnableKeyword("_EMISSION");
                            rend.material = mat;
                        }
                    }

                    var controller = tileObj.GetComponent<TileController>();
                    if (controller == null)
                    {
                        controller = tileObj.AddComponent<TileController>();
                    }

                    controller.Initialize(index);
                    tiles.Add(controller);
                    index++;
                }
            }
        }

        /// <summary>
        /// Genera una nueva distribución aleatoria multicolor asegurando un mosaico diverso
        /// y garantizando siempre que entre un 15% y 23% de las baldosas correspondan al color seguro.
        /// </summary>
        public void GenerateNewPalette(int minimumSafeTiles = 12, int maximumSafeTiles = 15)
        {
            int colorCount = 6; // 6 colores centrales: Rojo(0), Verde(1), Azul(2), Amarillo(3), Morado(4), Naranja(5)
            byte safeColor = (byte)UnityEngine.Random.Range(0, colorCount);
            CurrentSafeColorIndex = safeColor;

            List<int> activeTileIndices = new List<int>();
            for (int i = 0; i < tiles.Count && i < 64; i++)
            {
                if (tiles[i] != null && tiles[i].gameObject.activeInHierarchy)
                {
                    activeTileIndices.Add(i);
                }
            }

            if (activeTileIndices.Count == 0) return;

            int minimum = Mathf.Clamp(minimumSafeTiles, 1, activeTileIndices.Count);
            int maximum = Mathf.Clamp(maximumSafeTiles, minimum, activeTileIndices.Count);
            int safeTileGuaranteedCount = UnityEngine.Random.Range(minimum, maximum + 1);

            // Algoritmo Fisher-Yates para barajar posiciones
            for (int i = 0; i < activeTileIndices.Count; i++)
            {
                int temp = activeTileIndices[i];
                int rand = UnityEngine.Random.Range(i, activeTileIndices.Count);
                activeTileIndices[i] = activeTileIndices[rand];
                activeTileIndices[rand] = temp;
            }

            // Asignar el color seguro a los primeros N casilleros garantizados
            for (int i = 0; i < safeTileGuaranteedCount; i++)
            {
                TileColorIndices.Set(activeTileIndices[i], safeColor);
            }

            // Asignar colores distribuidos aleatoriamente al resto de casillas (garantizando variedad)
            for (int i = safeTileGuaranteedCount; i < activeTileIndices.Count; i++)
            {
                byte otherColor;
                do
                {
                    otherColor = (byte)UnityEngine.Random.Range(0, colorCount);
                } while (otherColor == safeColor);

                TileColorIndices.Set(activeTileIndices[i], otherColor);
            }

            IsCollapsed = false;
            IsFlickering = false;
            _paletteInitialized = true;

            ApplyNetworkStateToTiles(forceUpdate: true);
            OnSafeColorAnnounced?.Invoke((TileColorType)CurrentSafeColorIndex);
            OnGridRestored?.Invoke();
        }

        public void SetWarningFlicker(bool flickering)
        {
            if (Object.HasStateAuthority)
            {
                IsFlickering = flickering;
            }

            for (int i = 0; i < tiles.Count && i < 64; i++)
            {
                if (tiles[i] == null || !tiles[i].gameObject.activeInHierarchy) continue;
                byte colorIdx = TileColorIndices[i];
                bool isSafe = (colorIdx == CurrentSafeColorIndex) || tiles[i].IsOverriddenSafe;
                if (!isSafe)
                {
                    tiles[i].SetFlickering(flickering);
                }
            }
        }

        public void ExecuteCollapse()
        {
            if (Object.HasStateAuthority)
            {
                IsFlickering = false;
                IsCollapsed = true;
            }

            for (int i = 0; i < tiles.Count && i < 64; i++)
            {
                if (tiles[i] == null || !tiles[i].gameObject.activeInHierarchy) continue;
                byte colorIdx = TileColorIndices[i];
                bool isSafe = (colorIdx == CurrentSafeColorIndex) || tiles[i].IsOverriddenSafe;
                if (!isSafe)
                {
                    tiles[i].Collapse();
                }
            }

            OnCollapseTriggered?.Invoke();
        }

        public void RestoreAllTiles()
        {
            if (Object.HasStateAuthority)
            {
                IsCollapsed = false;
                IsFlickering = false;
            }

            foreach (var tile in tiles)
            {
                if (tile != null && tile.gameObject.activeInHierarchy) tile.RestoreTile();
            }
        }

        public override void Render()
        {
            GameManagerNetworked gameManager = GameManagerNetworked.Instance;
            if (gameManager != null)
            {
                if (gameManager.CurrentPhase != GamePhase.VictoryScreen &&
                    gameManager.CurrentPhase != GamePhase.LobbyWaiting &&
                    _lastAppliedPhase != gameManager.CurrentPhase)
                {
                    ApplyArenaPhase(gameManager.CurrentPhase);
                }

                ConfigureRoundSurfaces(
                    gameManager.CurrentRoundNumber,
                    gameManager.CurrentPhase,
                    gameManager.CurrentRoundModifier);
            }

            // En clientes remotos, si el estado de colapso o colores no coinciden, actualizar
            if (IsCollapsed)
            {
                for (int i = 0; i < tiles.Count && i < 64; i++)
                {
                    if (tiles[i] == null || !tiles[i].gameObject.activeInHierarchy) continue;
                    bool isSafe = (TileColorIndices[i] == CurrentSafeColorIndex) || tiles[i].IsOverriddenSafe;
                    if (!isSafe && tiles[i].IsPhysicallyActive)
                    {
                        tiles[i].Collapse();
                    }
                }
            }
        }

        public void ApplyNetworkStateToTiles(bool forceUpdate = false)
        {
            if (TileColorIndices == null || tiles == null) return;

            for (int i = 0; i < tiles.Count && i < 64; i++)
            {
                if (tiles[i] == null || !tiles[i].gameObject.activeInHierarchy) continue;
                byte colorIdx = TileColorIndices[i];
                Material mat = (colorMaterials != null && colorIdx < colorMaterials.Length) ? colorMaterials[colorIdx] : null;

                tiles[i].SetColor((TileColorType)colorIdx, mat);

                bool isSafe = (colorIdx == CurrentSafeColorIndex) || tiles[i].IsOverriddenSafe;
                tiles[i].SetSafeHighlight(isSafe);

                if (IsCollapsed && !isSafe)
                {
                    if (tiles[i].IsPhysicallyActive)
                    {
                        tiles[i].Collapse();
                    }
                }
                else if (!IsCollapsed && !tiles[i].IsPhysicallyActive)
                {
                    tiles[i].RestoreTile();
                }
            }
        }

        public void ApplyArenaPhase(GamePhase phase)
        {
            if (phase != GamePhase.Phase1_Qualification &&
                phase != GamePhase.Phase2_SemiFinal &&
                phase != GamePhase.Phase3_FinalDuel) return;
            if (_lastAppliedPhase == phase) return;

            _lastAppliedPhase = phase;
            float centerX = (gridWidth - 1) * 0.5f;
            float centerZ = (gridHeight - 1) * 0.5f;

            for (int i = 0; i < tiles.Count && i < 64; i++)
            {
                TileController tile = tiles[i];
                if (tile == null) continue;

                int x = i % gridWidth;
                int z = i / gridWidth;
                bool inArena = phase switch
                {
                    GamePhase.Phase1_Qualification => true,
                    GamePhase.Phase2_SemiFinal => x >= 1 && x < gridWidth - 1 && z >= 1 && z < gridHeight - 1,
                    GamePhase.Phase3_FinalDuel => (new Vector2(x - centerX, z - centerZ)).sqrMagnitude <= 4.1f,
                    _ => true
                };

                if (inArena)
                {
                    if (!tile.gameObject.activeSelf) tile.gameObject.SetActive(true);
                    tile.RestoreTile();
                    tile.SetSafeHighlight(false);
                }
                else if (tile.gameObject.activeSelf)
                {
                    tile.RestoreTile();
                    tile.SetSafeHighlight(false);
                    tile.gameObject.SetActive(false);
                }
            }

            _lastSurfaceRound = -1;
        }

        public void ConfigureRoundSurfaces(int roundNumber, GamePhase phase, ArenaRoundModifier modifier)
        {
            if (_lastSurfaceRound == roundNumber &&
                _lastSurfacePhase == phase &&
                _lastRoundModifier == modifier)
            {
                return;
            }

            _lastSurfaceRound = roundNumber;
            _lastSurfacePhase = phase;
            _lastRoundModifier = modifier;

            List<TileController> activeTiles = new List<TileController>();
            foreach (TileController tile in tiles)
            {
                if (tile == null || !tile.gameObject.activeInHierarchy) continue;
                tile.SetSurfaceType(TileSurfaceType.Normal);
                activeTiles.Add(tile);
            }

            if (modifier == ArenaRoundModifier.Standard || activeTiles.Count == 0) return;

            TileSurfaceType surface = modifier switch
            {
                ArenaRoundModifier.IceDrift => TileSurfaceType.Ice,
                ArenaRoundModifier.BounceParty => TileSurfaceType.Trampoline,
                ArenaRoundModifier.ElectricPulse => TileSurfaceType.ElectricGrid,
                ArenaRoundModifier.SlimeRush => TileSurfaceType.Slime,
                _ => TileSurfaceType.Normal
            };

            int affectedCount = phase switch
            {
                GamePhase.Phase2_SemiFinal => 8,
                GamePhase.Phase3_FinalDuel => 3,
                _ => 10
            };
            activeTiles.Sort((a, b) => SurfaceTileOrder(a.TileIndex, roundNumber, phase)
                .CompareTo(SurfaceTileOrder(b.TileIndex, roundNumber, phase)));

            for (int i = 0; i < Mathf.Min(affectedCount, activeTiles.Count); i++)
            {
                activeTiles[i].SetSurfaceType(surface);
            }
        }

        private int SurfaceTileOrder(int tileIndex, int roundNumber, GamePhase phase)
        {
            return (tileIndex * 37 + roundNumber * 17 + (int)phase * 11) % 64;
        }

        public TileController GetTileAtPosition(Vector3 worldPos)
        {
            TileController closest = null;
            float minDist = float.MaxValue;
            foreach (var tile in tiles)
            {
                if (tile == null || !tile.gameObject.activeInHierarchy) continue;
                float d = Vector3.Distance(worldPos, tile.transform.position);
                if (d < minDist)
                {
                    minDist = d;
                    closest = tile;
                }
            }
            return (minDist <= tileSize * 1.2f) ? closest : null;
        }

        public TileController GetActiveTileAtPosition(Vector3 worldPos)
        {
            foreach (TileController tile in tiles)
            {
                if (tile == null || !tile.gameObject.activeInHierarchy) continue;

                Vector3 difference = worldPos - tile.transform.position;
                if (Mathf.Abs(difference.x) <= tileSize * 0.5f &&
                    Mathf.Abs(difference.z) <= tileSize * 0.5f)
                {
                    return tile;
                }
            }

            return null;
        }

        public TileController GetNearestActiveTile(Vector3 worldPos)
        {
            TileController nearest = null;
            float minDistance = float.MaxValue;

            foreach (TileController tile in tiles)
            {
                if (tile == null || !tile.gameObject.activeInHierarchy) continue;

                float distance = (tile.transform.position - worldPos).sqrMagnitude;
                if (distance < minDistance)
                {
                    minDistance = distance;
                    nearest = tile;
                }
            }

            return nearest;
        }

        public TileController GetRandomSafeTile()
        {
            List<TileController> safeTiles = new List<TileController>();
            for (int i = 0; i < tiles.Count && i < 64; i++)
            {
                if (tiles[i] == null || !tiles[i].gameObject.activeInHierarchy) continue;
                bool isSafe = (TileColorIndices[i] == CurrentSafeColorIndex) || tiles[i].IsOverriddenSafe;
                if (isSafe && tiles[i].IsPhysicallyActive)
                {
                    safeTiles.Add(tiles[i]);
                }
            }
            if (safeTiles.Count == 0) return null;
            return safeTiles[UnityEngine.Random.Range(0, safeTiles.Count)];
        }

        public TileController GetNearestSafeTile(Vector3 worldPos)
        {
            TileController nearest = null;
            float minDist = float.MaxValue;

            for (int i = 0; i < tiles.Count && i < 64; i++)
            {
                if (tiles[i] == null || !tiles[i].gameObject.activeInHierarchy) continue;
                bool isSafe = (TileColorIndices[i] == CurrentSafeColorIndex) || tiles[i].IsOverriddenSafe;
                if (isSafe && tiles[i].IsPhysicallyActive)
                {
                    float d = Vector3.Distance(worldPos, tiles[i].transform.position);
                    if (d < minDist)
                    {
                        minDist = d;
                        nearest = tiles[i];
                    }
                }
            }
            return nearest;
        }
    }
}
