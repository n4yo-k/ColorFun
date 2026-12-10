using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using ColorFun.Core;

namespace ColorFun.Grid
{
    /// <summary>
    /// Tablero 8x8 sincronizado en red con Photon Fusion 2.
    /// Maneja paleta por ronda, colapso y zonas temporales de Slime.
    /// 100% modular por referencias serializadas ([SerializeField]).
    /// </summary>
    public class TileGridNetworked : NetworkBehaviour
    {
        public const int GridWidth = 8;
        public const int GridHeight = 8;
        public const int MaxTiles = GridWidth * GridHeight;
        private static readonly int[] FloatingIslandSpawnTileIndices = { 0, 7, 56, 63, 8, 15, 48, 55 };

        [Header("Modular Grid References")]
        [SerializeField] private TileController tilePrefab;
        [SerializeField] private Transform tilesParent;
        [SerializeField] private float tileSize = 4.2f;
        [SerializeField] private float tileSpacing = 0f;

        [Header("Color Palette & Warning Materials")]
        [SerializeField] private TileColorVisual[] colorPalette = new TileColorVisual[6];
        [SerializeField] private Material collapseWarningMaterial;
        [SerializeField] private Material slimeOverrideMaterial;

        [Header("Balance")]
        [SerializeField, Range(8, 24)] private int minSafeTilesPerRound = 12;
        [SerializeField, Range(10, 28)] private int maxSafeTilesPerRound = 16;

        // --- Estado Sincronizado en Red (Sintaxis Fusion 2 IL Weaver + fallback offline) ---
#if FUSION_WEAVER || PHOTON_FUSION
        [Networked, Capacity(MaxTiles)]
        public NetworkArray<byte> TileColorIndices => default;

        [Networked, Capacity(MaxTiles)]
        public NetworkArray<NetworkBool> TileActiveStates => default;

        [Networked, Capacity(MaxTiles)]
        public NetworkArray<NetworkBool> TileSlimeStates => default;

        [Networked, Capacity(MaxTiles)]
        public NetworkArray<NetworkBool> TilePermanentInactiveStates => default;
#else
        private readonly NetworkArray<byte> _tileColorIndices = new NetworkArray<byte>(MaxTiles);
        private readonly NetworkArray<NetworkBool> _tileActiveStates = new NetworkArray<NetworkBool>(MaxTiles);
        private readonly NetworkArray<NetworkBool> _tileSlimeStates = new NetworkArray<NetworkBool>(MaxTiles);
        private readonly NetworkArray<NetworkBool> _tilePermanentInactiveStates =
            new NetworkArray<NetworkBool>(MaxTiles);

        [Networked, Capacity(MaxTiles)]
        public NetworkArray<byte> TileColorIndices => _tileColorIndices;

        [Networked, Capacity(MaxTiles)]
        public NetworkArray<NetworkBool> TileActiveStates => _tileActiveStates;

        [Networked, Capacity(MaxTiles)]
        public NetworkArray<NetworkBool> TileSlimeStates => _tileSlimeStates;

        [Networked, Capacity(MaxTiles)]
        public NetworkArray<NetworkBool> TilePermanentInactiveStates => _tilePermanentInactiveStates;
#endif

        [Networked] public byte SafeColorIndex { get; set; }
        [Networked] public NetworkBool IsWarningActive { get; set; }
        [Networked] public NetworkBool IsCollapsed { get; set; }

        public TileColorType SafeColor => (TileColorType)SafeColorIndex;
        public IReadOnlyList<TileController> Tiles => _tiles;
        public float TileSize => tileSize;
        public float TileSpacing => tileSpacing;
        public Vector2 BoardHalfExtents
        {
            get
            {
                float radius = tileSize * 0.5f;
                float horizontalStep = radius * Mathf.Sqrt(3f) + tileSpacing;
                float verticalStep = radius * 1.5f + tileSpacing;
                float halfWidth = (GridWidth - 1) * 0.5f * horizontalStep
                    + (GridHeight / 2) / (float)GridHeight * 0.5f * horizontalStep
                    + radius * Mathf.Sqrt(3f) * 0.5f;
                float halfDepth = (GridHeight - 1) * 0.5f * verticalStep + radius;
                return new Vector2(halfWidth, halfDepth);
            }
        }

        public event Action<TileColorType> OnSafeColorAnnounced;
        public event Action OnGridCollapsed;
        public event Action OnGridRestored;

        private readonly List<TileController> _tiles = new List<TileController>(MaxTiles);
        private readonly float[] _slimeTimers = new float[MaxTiles];
        private readonly List<int> _shuffledIndicesBuffer = new List<int>(MaxTiles);
        private ChangeDetector _changeDetector;

        public override void Spawned()
        {
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            EnsureDefaultPaletteMetadata();
            EnsureGridSpawned();

            if (Object.HasStateAuthority)
            {
                ResetGridForLobby();
            }
            else
            {
                SyncAllTilesFromNetwork();
            }
        }

        private void EnsureDefaultPaletteMetadata()
        {
            if (colorPalette == null || colorPalette.Length != 6)
            {
                colorPalette = new TileColorVisual[6];
            }

            for (int i = 0; i < colorPalette.Length; i++)
            {
                TileColorType ct = (TileColorType)i;
                if (colorPalette[i].uiColor.a <= 0.01f)
                {
                    colorPalette[i].colorType = ct;
                    colorPalette[i].displayName = ct.ToDisplayName();
                    colorPalette[i].uiColor = ct.ToColor();
                }
            }
        }

        public void EnsureGridSpawned()
        {
            if (_tiles.Count == MaxTiles && _tiles[0] != null) return;

            _tiles.Clear();
            Transform parent = tilesParent != null ? tilesParent : transform;

            for (int i = 0; i < parent.childCount; i++)
            {
                if (parent.GetChild(i).TryGetComponent(out TileController existing))
                {
                    if (_tiles.Count >= MaxTiles)
                    {
                        if (Application.isPlaying) Destroy(existing.gameObject);
                        else DestroyImmediate(existing.gameObject);
                        continue;
                    }
                    existing.Configure(i, colorPalette, collapseWarningMaterial, slimeOverrideMaterial);
                    _tiles.Add(existing);
                }
            }

            if (_tiles.Count == MaxTiles)
            {
                PositionTilesAsHexGrid();
                return;
            }

            if (tilePrefab == null)
            {
                Debug.LogWarning("[TileGridNetworked] Asigna un prefab de baldosa en 'tilePrefab' o preconstruye los 64 hijos TileController.", this);
                return;
            }

            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Destroy(parent.GetChild(i).gameObject);
            }
            _tiles.Clear();

            int index = 0;
            for (int z = 0; z < GridHeight; z++)
            {
                for (int x = 0; x < GridWidth; x++)
                {
                    TileController tile = Instantiate(tilePrefab, parent);
                    tile.name = $"Tile_{x}_{z}";
                    tile.Configure(index, colorPalette, collapseWarningMaterial, slimeOverrideMaterial);
                    _tiles.Add(tile);
                    index++;
                }
            }

            PositionTilesAsHexGrid();
        }

        [ContextMenu("Reordenar Hexágonos Ahora")]
        public void ReorderHexagonsNow()
        {
            EnsureGridSpawned();
            PositionTilesAsHexGrid();
        }

        private void Awake()
        {
            if (Application.isPlaying)
            {
                DisableDuplicateBoard("ArenaTiles");
                DisableDuplicateBoard("DynamicHexArena");
                EnsureGridSpawned();
            }
        }

        private void DisableDuplicateBoard(string boardName)
        {
            GameObject other = GameObject.Find(boardName);
            if (other != null && other != gameObject && !transform.IsChildOf(other.transform) && !other.transform.IsChildOf(transform))
            {
                other.SetActive(false);
            }
        }

        private void PositionTilesAsHexGrid()
        {
            if (_tiles.Count == 0) return;

            const float overlapFactor = 0.96f;
            float hexWidth = tileSize;
            float hexDepth = tileSize;

            // Medir tamaño real desde MeshFilter.sharedMesh.bounds.size * localScale
            for (int i = 0; i < _tiles.Count; i++)
            {
                if (_tiles[i] == null) continue;
                var mf = _tiles[i].GetComponentInChildren<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Vector3 meshSize = mf.sharedMesh.bounds.size;
                    Vector3 scale = _tiles[i].transform.localScale;
                    float w = meshSize.x * Mathf.Abs(scale.x);
                    float d = meshSize.z * Mathf.Abs(scale.z);
                    if (w > 0.01f && d > 0.01f)
                    {
                        hexWidth = w;
                        hexDepth = d;
                    }
                    break;
                }
            }

            bool isFlatTop = hexWidth > hexDepth * 1.05f;
            float stepX = (isFlatTop ? hexWidth * 0.75f : hexWidth) * overlapFactor;
            float stepZ = (isFlatTop ? hexDepth : hexDepth * 0.75f) * overlapFactor;

            for (int i = 0; i < _tiles.Count && i < MaxTiles; i++)
            {
                TileController tile = _tiles[i];
                if (tile == null) continue;

                for (int c = 0; c < tile.transform.childCount; c++)
                {
                    Transform child = tile.transform.GetChild(c);
                    string childName = child.name.ToLowerInvariant();
                    if (childName.Contains("border") || childName.Contains("outline") || childName.Contains("rim"))
                    {
                        child.gameObject.SetActive(false);
                    }
                    else
                    {
                        for (int gc = 0; gc < child.childCount; gc++)
                        {
                            Transform grandChild = child.GetChild(gc);
                            string gcName = grandChild.name.ToLowerInvariant();
                            if (gcName.Contains("border") || gcName.Contains("outline") || gcName.Contains("rim"))
                            {
                                grandChild.gameObject.SetActive(false);
                            }
                        }
                    }
                }

                int x = i % GridWidth;
                int z = i / GridWidth;
                float localX = (x - (GridWidth - 1) * 0.5f) * stepX;
                float localZ = (z - (GridHeight - 1) * 0.5f) * stepZ;

                if (isFlatTop)
                {
                    if (x % 2 == 1) localZ += stepZ * 0.5f;
                }
                else
                {
                    if (z % 2 == 1) localX += stepX * 0.5f;
                }

                tile.transform.localPosition = new Vector3(localX, 0f, localZ);
                tile.transform.localRotation = Quaternion.identity;
            }
        }

        #region Host Authority Simulation

        public override void FixedUpdateNetwork()
        {
            if (!Object.HasStateAuthority) return;

            float dt = Runner.DeltaTime;
            for (int i = 0; i < MaxTiles; i++)
            {
                if (_slimeTimers[i] > 0f)
                {
                    _slimeTimers[i] -= dt;
                    if (_slimeTimers[i] <= 0f)
                    {
                        _slimeTimers[i] = 0f;
                        TileSlimeStates.Set(i, false);
                        if (i < _tiles.Count && _tiles[i] != null)
                        {
                            _tiles[i].SetSlimeState(false);
                        }
                    }
                }
            }
        }

        public void ResetGridForLobby()
        {
            if (!Object.HasStateAuthority) return;

            IsWarningActive = false;
            IsCollapsed = false;
            SafeColorIndex = (byte)TileColorType.Green;

            for (int i = 0; i < MaxTiles; i++)
            {
                _slimeTimers[i] = 0f;
                TileColorIndices.Set(i, (byte)(i % Mathf.Max(1, colorPalette.Length)));
                TileActiveStates.Set(i, true);
                TileSlimeStates.Set(i, false);
                TilePermanentInactiveStates.Set(i, false);
            }

            SyncAllTilesFromNetwork();
        }

        public void GenerateRoundPalette()
        {
            if (!Object.HasStateAuthority) return;

            IsWarningActive = false;
            IsCollapsed = false;

            int colorCount = Mathf.Max(2, colorPalette.Length);
            byte chosenSafeColor = (byte)UnityEngine.Random.Range(0, colorCount);
            SafeColorIndex = chosenSafeColor;

            IsWarningActive = false;
            IsCollapsed = false;

            _shuffledIndicesBuffer.Clear();
            for (int i = 0; i < MaxTiles; i++)
            {
                if (TilePermanentInactiveStates[i])
                {
                    TileActiveStates.Set(i, false);
                    TileSlimeStates.Set(i, false);
                    _slimeTimers[i] = 0f;
                    continue;
                }

                _shuffledIndicesBuffer.Add(i);
                TileActiveStates.Set(i, true);
            }

            int availableTileCount = _shuffledIndicesBuffer.Count;
            if (availableTileCount == 0)
            {
                Debug.LogError("[TileGridNetworked] No hay baldosas disponibles para generar una ronda.", this);
                return;
            }

            int minSafe = Mathf.Clamp(minSafeTilesPerRound, 1, availableTileCount);
            int maxSafe = Mathf.Clamp(maxSafeTilesPerRound, minSafe, availableTileCount);
            int safeCount = UnityEngine.Random.Range(minSafe, maxSafe + 1);
            safeCount = Mathf.Clamp(
                Mathf.Max(safeCount, Mathf.CeilToInt(availableTileCount * 0.15f)),
                1,
                availableTileCount);

            for (int i = 0; i < _shuffledIndicesBuffer.Count; i++)
            {
                int r = UnityEngine.Random.Range(i, _shuffledIndicesBuffer.Count);
                (_shuffledIndicesBuffer[i], _shuffledIndicesBuffer[r]) = (_shuffledIndicesBuffer[r], _shuffledIndicesBuffer[i]);
            }

            for (int i = 0; i < availableTileCount; i++)
            {
                int tileIdx = _shuffledIndicesBuffer[i];

                if (i < safeCount)
                {
                    TileColorIndices.Set(tileIdx, chosenSafeColor);
                }
                else
                {
                    byte nonSafeColor;
                    do
                    {
                        nonSafeColor = (byte)UnityEngine.Random.Range(0, colorCount);
                    } while (nonSafeColor == chosenSafeColor);

                    TileColorIndices.Set(tileIdx, nonSafeColor);
                }
            }

            SyncAllTilesFromNetwork();
            OnSafeColorAnnounced?.Invoke(SafeColor);
        }

        public void SetCollapseWarning(bool active)
        {
            if (!Object.HasStateAuthority) return;
            IsWarningActive = active;
            ApplyWarningVisualsToTiles(active);
        }

        public void TriggerCollapse()
        {
            if (!Object.HasStateAuthority) return;

            IsWarningActive = false;
            IsCollapsed = true;

            for (int i = 0; i < MaxTiles; i++)
            {
                bool isSafe = !TilePermanentInactiveStates[i] &&
                              TileColorIndices[i] == SafeColorIndex;
                TileActiveStates.Set(i, isSafe);
                if (!isSafe)
                {
                    _slimeTimers[i] = 0f;
                    TileSlimeStates.Set(i, false);
                }
            }

            SyncCollapseStateToTiles();
            OnGridCollapsed?.Invoke();
        }

        public void RestoreAllTiles()
        {
            if (!Object.HasStateAuthority) return;

            IsWarningActive = false;
            IsCollapsed = false;

            for (int i = 0; i < MaxTiles; i++)
            {
                TileActiveStates.Set(i, !TilePermanentInactiveStates[i]);
            }

            SyncAllTilesFromNetwork();
            OnGridRestored?.Invoke();
        }

        public void SetTileRowPermanentlyUnavailable(int row, bool unavailable)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;
            if (row < 0 || row >= GridHeight)
            {
                Debug.LogError($"[TileGridNetworked] Fila fuera de rango: {row}.", this);
                return;
            }

            int firstIndex = row * GridWidth;
            for (int x = 0; x < GridWidth; x++)
            {
                int index = firstIndex + x;
                TilePermanentInactiveStates.Set(index, unavailable);
                if (unavailable)
                {
                    TileActiveStates.Set(index, false);
                    TileSlimeStates.Set(index, false);
                    _slimeTimers[index] = 0f;
                }
                else
                {
                    bool shouldBeActive = !IsCollapsed ||
                                          TileColorIndices[index] == SafeColorIndex;
                    TileActiveStates.Set(index, shouldBeActive);
                }
            }

            SyncAllTilesFromNetwork();
        }

        public void ClearPermanentUnavailableTiles()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
                return;

            for (int i = 0; i < MaxTiles; i++)
            {
                TilePermanentInactiveStates.Set(i, false);
                bool shouldBeActive = !IsCollapsed ||
                                      TileColorIndices[i] == SafeColorIndex;
                TileActiveStates.Set(i, shouldBeActive);
            }

            SyncAllTilesFromNetwork();
        }

        public void ApplySlimeToTileAtPosition(Vector3 worldPos, float duration)
        {
            if (!Object.HasStateAuthority) return;

            TileController tile = GetTileAtPosition(worldPos);
            if (tile == null || !tile.IsPhysicallyActive) return;

            int idx = tile.TileIndex;
            if (idx < 0 || idx >= MaxTiles) return;

            _slimeTimers[idx] = Mathf.Max(_slimeTimers[idx], duration);
            TileSlimeStates.Set(idx, true);
            tile.SetSlimeState(true);
        }

        #endregion

        #region Render & Change Detection

        public override void Render()
        {
            if (_changeDetector == null) return;

            bool refreshAll = false;
            bool refreshWarning = false;
            bool refreshCollapse = false;
            bool refreshSlime = false;

            foreach (var change in _changeDetector.DetectChanges(this))
            {
                switch (change)
                {
                    case nameof(TileColorIndices):
                    case nameof(SafeColorIndex):
                        refreshAll = true;
                        break;

                    case nameof(IsWarningActive):
                        refreshWarning = true;
                        break;

                    case nameof(IsCollapsed):
                    case nameof(TileActiveStates):
                    case nameof(TilePermanentInactiveStates):
                        refreshCollapse = true;
                        break;

                    case nameof(TileSlimeStates):
                        refreshSlime = true;
                        break;
                }
            }

            if (refreshAll)
            {
                SyncAllTilesFromNetwork();
                OnSafeColorAnnounced?.Invoke(SafeColor);
            }

            if (refreshWarning) ApplyWarningVisualsToTiles(IsWarningActive);
            if (refreshSlime) SyncSlimeStateToTiles();

            if (refreshCollapse)
            {
                SyncCollapseStateToTiles();
                if (IsCollapsed) OnGridCollapsed?.Invoke();
                else OnGridRestored?.Invoke();
            }
        }

        private void SyncAllTilesFromNetwork()
        {
            for (int i = 0; i < _tiles.Count && i < MaxTiles; i++)
            {
                TileController tile = _tiles[i];
                if (tile == null) continue;

                tile.RestoreImmediate();
                tile.SetColor((TileColorType)TileColorIndices[i]);
                tile.SetSlimeState(TileSlimeStates[i]);
                if (TilePermanentInactiveStates[i])
                    tile.BeginCollapse();
            }

            ApplyWarningVisualsToTiles(IsWarningActive);
            if (IsCollapsed) SyncCollapseStateToTiles();
        }

        private void ApplyWarningVisualsToTiles(bool warningActive)
        {
            for (int i = 0; i < _tiles.Count && i < MaxTiles; i++)
            {
                TileController tile = _tiles[i];
                if (tile == null) continue;

                bool isSafe = TileColorIndices[i] == SafeColorIndex ||
                              TilePermanentInactiveStates[i];
                tile.SetWarningState(warningActive && !isSafe);
            }
        }

        private void SyncSlimeStateToTiles()
        {
            for (int i = 0; i < _tiles.Count && i < MaxTiles; i++)
            {
                if (_tiles[i] != null)
                    _tiles[i].SetSlimeState(TileSlimeStates[i]);
            }
        }

        private void SyncCollapseStateToTiles()
        {
            for (int i = 0; i < _tiles.Count && i < MaxTiles; i++)
            {
                TileController tile = _tiles[i];
                if (tile == null) continue;

                bool shouldBeActive = TileActiveStates[i] &&
                                      !TilePermanentInactiveStates[i];
                if (!shouldBeActive && tile.IsPhysicallyActive)
                {
                    tile.BeginCollapse();
                }
                else if (shouldBeActive && !tile.IsPhysicallyActive)
                {
                    tile.RestoreImmediate();
                }
            }
        }

        #endregion

        #region Public Queries

        public Vector3 GetSpawnPositionForSlot(int slotIndex)
        {
            if (_tiles.Count == 0) return new Vector3(0f, 1.5f, 0f);
            int[] preferredSlots = { 18, 21, 42, 45, 19, 44, 28, 35 };
            int tileIdx = preferredSlots[slotIndex % preferredSlots.Length];
            if (tileIdx >= _tiles.Count || _tiles[tileIdx] == null ||
                !_tiles[tileIdx].IsPhysicallyActive)
            {
                tileIdx = FloatingIslandSpawnTileIndices[slotIndex % FloatingIslandSpawnTileIndices.Length];
                if (tileIdx >= _tiles.Count || _tiles[tileIdx] == null ||
                    !_tiles[tileIdx].IsPhysicallyActive)
                {
                    int startIndex = Mathf.Abs(slotIndex) % _tiles.Count;
                    for (int offset = 0; offset < _tiles.Count; offset++)
                    {
                        int candidateIndex = (startIndex + offset) % _tiles.Count;
                        if (_tiles[candidateIndex] != null &&
                            _tiles[candidateIndex].IsPhysicallyActive)
                        {
                            tileIdx = candidateIndex;
                            break;
                        }
                    }
                }
            }

            if (tileIdx >= _tiles.Count || _tiles[tileIdx] == null ||
                !_tiles[tileIdx].IsPhysicallyActive)
                return new Vector3(0f, 1.5f, 0f);
            return _tiles[tileIdx].transform.position + Vector3.up * 1.2f;
        }

        public bool IsPositionOnSlimedTile(Vector3 worldPos)
        {
            if (Object == null || !Object.IsValid || TileSlimeStates == null) return false;
            TileController tile = GetTileAtPosition(worldPos);
            if (tile == null || tile.TileIndex < 0 || tile.TileIndex >= MaxTiles) return false;
            return TileSlimeStates[tile.TileIndex];
        }

        public TileController GetTileAtPosition(Vector3 worldPos)
        {
            TileController closest = null;
            float bestDistSqr = float.MaxValue;
            float maxDistSqr = (tileSize * 0.75f) * (tileSize * 0.75f);

            for (int i = 0; i < _tiles.Count; i++)
            {
                TileController tile = _tiles[i];
                if (tile == null || !tile.IsPhysicallyActive) continue;

                Vector3 diff = worldPos - tile.transform.position;
                diff.y = 0f;
                float distSqr = diff.sqrMagnitude;
                if (distSqr < bestDistSqr && distSqr <= maxDistSqr)
                {
                    bestDistSqr = distSqr;
                    closest = tile;
                }
            }

            return closest;
        }

        public TileController GetRandomActiveTile()
        {
            _shuffledIndicesBuffer.Clear();
            for (int i = 0; i < _tiles.Count; i++)
            {
                if (_tiles[i] != null && _tiles[i].IsPhysicallyActive)
                {
                    _shuffledIndicesBuffer.Add(i);
                }
            }

            if (_shuffledIndicesBuffer.Count == 0) return null;
            return _tiles[_shuffledIndicesBuffer[UnityEngine.Random.Range(0, _shuffledIndicesBuffer.Count)]];
        }

        public TileColorVisual GetColorVisual(TileColorType colorType)
        {
            for (int i = 0; i < colorPalette.Length; i++)
            {
                if (colorPalette[i].colorType == colorType) return colorPalette[i];
            }

            return new TileColorVisual
            {
                colorType = colorType,
                displayName = colorType.ToDisplayName(),
                uiColor = colorType.ToColor()
            };
        }

        #endregion
    }
}
