using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;
using ColorFun.Networking;
using ColorFun.Player;
using ColorFun.UI;

namespace ColorFun.Core
{
    public class GameCharacterSpawner : MonoBehaviour, INetworkRunnerCallbacks
    {
        [SerializeField] private GameObject[] characterPrefabs;
        [SerializeField] private Transform[] spawnPoints;

        private readonly HashSet<PlayerRef> _spawnedPlayers = new HashSet<PlayerRef>();
        private GameObject[] _currentCharacterPrefabs;
        private NetworkRunner _runner;
        private bool _sessionReady;
        private bool _connectionFailureHandled;

        private IEnumerator Start()
        {
            _currentCharacterPrefabs = BuildCurrentCharacterRoster();
            int defaultCharacterIndex = ResolveAvailableCharacterIndex(
                _currentCharacterPrefabs, GameSessionConfig.DefaultCharacterIndex);
            if (defaultCharacterIndex < 0)
            {
                Debug.LogError("[GameCharacterSpawner] Asigna al menos un prefab vigente (Aqua, Denia, Mel o PR) en el Inspector.", this);
                yield break;
            }

            GameSessionConfig.SelectedCharacterIndex = ResolveAvailableCharacterIndex(
                _currentCharacterPrefabs, GameSessionConfig.SelectedCharacterIndex);
            if (GameSessionConfig.SelectedCharacterIndex < 0)
                GameSessionConfig.SelectedCharacterIndex = defaultCharacterIndex;

            _runner = FindAnyObjectByType<NetworkRunner>();
            if (_runner == null)
            {
                GameObject runnerObject = new GameObject("ColorFunNetworkRunner");
                _runner = runnerObject.AddComponent<NetworkRunner>();
                runnerObject.AddComponent<FusionInputProvider>();
            }

            INetworkSceneManager sceneManager = _runner.GetComponent<INetworkSceneManager>();
            if (sceneManager == null)
                sceneManager = _runner.gameObject.AddComponent<NetworkSceneManagerDefault>();

            INetworkObjectProvider objectProvider = _runner.GetComponent<INetworkObjectProvider>();
            if (objectProvider == null)
                objectProvider = _runner.gameObject.AddComponent<NetworkObjectProviderDefault>();

            _runner.ProvideInput = true;
            _runner.AddCallbacks(this);

            if (!_runner.IsRunning)
            {
                var activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || activeScene.buildIndex < 0)
                {
                    Debug.LogError("[GameCharacterSpawner] SampleScene debe estar incluida en Build Settings para iniciar Fusion.", this);
                    yield break;
                }

                GameMode gameMode = !GameSessionConfig.IsMultiplayer
                    ? GameMode.Single
                    : GameSessionConfig.IsHost ? GameMode.Host : GameMode.Client;
                var sceneInfo = new NetworkSceneInfo();
                sceneInfo.AddSceneRef(SceneRef.FromIndex(activeScene.buildIndex), LoadSceneMode.Additive);

                byte[] connectionToken = gameMode == GameMode.Client
                    ? new[] { (byte)GameSessionConfig.SelectedCharacterIndex }
                    : null;

                Task<StartGameResult> startTask = _runner.StartGame(new StartGameArgs
                {
                    GameMode = gameMode,
                    SessionName = string.IsNullOrWhiteSpace(GameSessionConfig.RoomName)
                        ? "ColorFunRoom"
                        : GameSessionConfig.RoomName.Trim(),
                    PlayerCount = gameMode == GameMode.Single ? 1 : GameManagerNetworked.MaxPlayers,
                    Scene = sceneInfo,
                    SceneManager = sceneManager,
                    ObjectProvider = objectProvider,
                    ConnectionToken = connectionToken
                });

                while (!startTask.IsCompleted)
                    yield return null;

                if (startTask.IsFaulted)
                {
                    ReturnToCharacterSelect(startTask.Exception != null
                        ? startTask.Exception.GetBaseException().Message
                        : "Fusion falló al iniciar la conexión.");
                    yield break;
                }
                if (startTask.IsCanceled)
                {
                    ReturnToCharacterSelect("El inicio de Fusion fue cancelado.");
                    yield break;
                }

                StartGameResult startResult = startTask.Result;
                if (!startResult.Ok)
                {
                    ReturnToCharacterSelect($"{startResult.ShutdownReason}. {startResult.ErrorMessage}");
                    yield break;
                }
            }

            yield return null;
            if (!_runner.IsServer)
                yield break;

            GameManagerNetworked gameManager = GameManagerNetworked.Instance
                ?? FindAnyObjectByType<GameManagerNetworked>();
            if (gameManager == null)
            {
                Debug.LogError("[GameCharacterSpawner] No se encontró GameManagerNetworked para iniciar la ronda.", this);
                yield break;
            }

            _sessionReady = true;
            foreach (PlayerRef player in _runner.ActivePlayers)
            {
                gameManager.RegisterPlayer(player);
                SpawnCharacterForPlayer(player);
            }

            yield return null;
            gameManager.HostStartMatchImmediately();
        }

        private void OnDestroy()
        {
            if (_runner != null)
                _runner.RemoveCallbacks(this);
        }

        private void SpawnCharacterForPlayer(PlayerRef player)
        {
            if (_runner == null || !_runner.IsServer || !player.IsValid || _spawnedPlayers.Contains(player))
                return;

            GameManagerNetworked gameManager = GameManagerNetworked.Instance
                ?? FindAnyObjectByType<GameManagerNetworked>();
            if (gameManager != null)
                gameManager.RegisterPlayer(player);

            int characterIndex = GameSessionConfig.SelectedCharacterIndex;
            if (player != _runner.LocalPlayer)
            {
                byte[] connectionToken = _runner.GetPlayerConnectionToken(player);
                if (connectionToken != null && connectionToken.Length > 0)
                    characterIndex = GameSessionConfig.NormalizeCharacterIndex(connectionToken[0]);
                else
                    characterIndex = GameSessionConfig.DefaultCharacterIndex;
            }

            characterIndex = ResolveAvailableCharacterIndex(_currentCharacterPrefabs, characterIndex);
            if (characterIndex < 0)
            {
                Debug.LogError($"[GameCharacterSpawner] No hay prefab disponible para el jugador {player}.", this);
                return;
            }

            GameObject prefab = _currentCharacterPrefabs[characterIndex];
            NetworkObject networkPrefab = prefab.GetComponent<NetworkObject>();
            if (networkPrefab == null)
            {
                Debug.LogError($"[GameCharacterSpawner] El prefab {prefab.name} no tiene NetworkObject en su raíz.", prefab);
                return;
            }

            int playerIndex = Mathf.Abs(player.PlayerId);
            Transform spawnPoint = spawnPoints != null && spawnPoints.Length > 0
                ? spawnPoints[playerIndex % spawnPoints.Length]
                : null;
            Vector3 position = spawnPoint != null
                ? spawnPoint.position
                : gameManager != null
                    ? gameManager.GetSpawnPosition(player)
                    : new Vector3(0f, 1.2f, 0f);
            Quaternion rotation = spawnPoint != null ? spawnPoint.rotation : Quaternion.identity;

            NetworkObject spawnedObject = _runner.Spawn(networkPrefab, position, rotation, player);
            if (spawnedObject == null)
            {
                Debug.LogError($"[GameCharacterSpawner] Fusion no pudo instanciar {prefab.name} para {player}.", this);
                return;
            }

            _spawnedPlayers.Add(player);
            if (player == _runner.LocalPlayer)
            {
                PlayerNetworkController playerController = spawnedObject.GetComponent<PlayerNetworkController>();
                CameraFollowTarget cameraFollow = FindAnyObjectByType<CameraFollowTarget>();
                if (playerController != null && cameraFollow != null)
                    cameraFollow.SetTarget(playerController.transform);
            }
        }

        private GameObject[] BuildCurrentCharacterRoster()
        {
            var roster = new GameObject[GameSessionConfig.CharacterNames.Length];
            if (characterPrefabs == null) return roster;

            for (int i = 0; i < characterPrefabs.Length; i++)
            {
                GameObject prefab = characterPrefabs[i];
                if (prefab == null) continue;

                int characterIndex = GameSessionConfig.FindCharacterIndex(prefab.name);
                if (characterIndex >= 0 && roster[characterIndex] == null)
                    roster[characterIndex] = prefab;
            }

            return roster;
        }

        private static int ResolveAvailableCharacterIndex(GameObject[] roster, int preferredIndex)
        {
            if (roster == null || roster.Length == 0) return -1;

            preferredIndex = GameSessionConfig.NormalizeCharacterIndex(preferredIndex);
            if (roster[preferredIndex] != null) return preferredIndex;

            int defaultIndex = GameSessionConfig.DefaultCharacterIndex;
            if (defaultIndex >= 0 && defaultIndex < roster.Length && roster[defaultIndex] != null)
                return defaultIndex;

            for (int i = 0; i < roster.Length; i++)
            {
                if (roster[i] != null) return i;
            }

            return -1;
        }

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (!runner.IsServer || !_sessionReady) return;

            GameManagerNetworked gameManager = GameManagerNetworked.Instance
                ?? FindAnyObjectByType<GameManagerNetworked>();
            if (gameManager != null)
                gameManager.RegisterPlayer(player);

            SpawnCharacterForPlayer(player);
            if (gameManager != null)
                gameManager.HostStartMatchImmediately();
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            _spawnedPlayers.Remove(player);
        }

        public void OnInput(NetworkRunner runner, NetworkInput input) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            ReturnToCharacterSelect(reason.ToString());
        }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }

        private void ReturnToCharacterSelect(string details)
        {
            if (_connectionFailureHandled) return;
            _connectionFailureHandled = true;
            details = details ?? string.Empty;

            bool missingRoom = !GameSessionConfig.IsHost &&
                (details.IndexOf("32758", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 details.IndexOf("GameNotFound", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 details.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 details.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) >= 0);
            string status = missingRoom
                ? "No se encontró la sala (32758). Verifica el nombre y que el Host ya la haya creado."
                : GameSessionConfig.IsHost
                    ? "No se pudo crear la sala. Revisa tu conexión o prueba otro nombre."
                    : "No se pudo conectar a la sala. Comprueba tu conexión e inténtalo de nuevo.";

            Debug.LogError($"[GameCharacterSpawner] No se pudo iniciar Fusion: {details}", this);
            CharacterSelectController.ReportConnectionFailure(status);
            SceneManager.LoadScene("CharacterSelect");
        }
    }
}
