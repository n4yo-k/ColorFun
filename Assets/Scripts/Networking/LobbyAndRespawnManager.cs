using Fusion;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Player;

namespace ColorFun.Networking
{
    public class LobbyAndRespawnManager : NetworkBehaviour
    {
        public static LobbyAndRespawnManager Instance { get; private set; }

        [SerializeField] private GameManagerNetworked gameManager;
        [SerializeField] private TileGridNetworked tileGrid;
        [SerializeField] private Transform[] lobbySpawnPoints = new Transform[0];

        private bool _missingSpawnPointsReported;

        private void Awake()
        {
            Instance = this;
            ResolveReferences();
        }

        public override void Spawned()
        {
            Instance = this;
            ResolveReferences();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
        }

        public void SetSceneReferences(GameManagerNetworked manager, TileGridNetworked grid,
            Transform[] spawnPoints)
        {
            gameManager = manager;
            tileGrid = grid;
            lobbySpawnPoints = spawnPoints;
        }

        public void PlacePlayerInLobby(PlayerNetworkController player, bool eliminated)
        {
            if (player == null || player.Object == null || !player.Object.IsValid
                || !player.Object.HasStateAuthority)
            {
                return;
            }

            ResolveReferences();
            Vector3 position = GetLobbySpawnPosition(player.Object.InputAuthority);
            player.TeleportToLobby(position, eliminated);
        }

        public Vector3 GetLobbySpawnPosition(PlayerRef player)
        {
            ResolveReferences();
            if (lobbySpawnPoints != null && lobbySpawnPoints.Length > 0)
            {
                int slot = player.IsValid ? Mathf.Abs(player.PlayerId) : 0;
                Transform point = lobbySpawnPoints[slot % lobbySpawnPoints.Length];
                if (point != null) return point.position;
            }

            if (!_missingSpawnPointsReported)
            {
                _missingSpawnPointsReported = true;
                Debug.LogError(
                    "[LobbyAndRespawnManager] No hay puntos de lobby. Ejecuta ColorFun/Build Lobby Perimeter en SampleScene.");
            }

            Vector3 origin = tileGrid != null ? tileGrid.transform.position : transform.position;
            Vector2 halfExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(18f, 16f);
            int fallbackSlot = player.IsValid ? Mathf.Abs(player.PlayerId) : 0;
            float angle = fallbackSlot * Mathf.PI * 0.25f;
            return origin + new Vector3(
                Mathf.Cos(angle) * (halfExtents.x + 3f),
                2.5f,
                Mathf.Sin(angle) * (halfExtents.y + 3f));
        }

        private void ResolveReferences()
        {
            if (gameManager == null)
                gameManager = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
            if (tileGrid == null)
                tileGrid = FindAnyObjectByType<TileGridNetworked>();
        }
    }
}
