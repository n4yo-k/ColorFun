using System;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using ColorFun.Utils;

namespace ColorFun.Networking
{
    /// <summary>
    /// Captura input del jugador local y lo empaqueta en NetworkInputData para Fusion 2.
    /// Desacopla la lectura de hardware de la simulación física en FixedUpdateNetwork().
    /// </summary>
    public class FusionInputProvider : MonoBehaviour, INetworkRunnerCallbacks
    {
        [SerializeField] private NetworkRunner targetRunner;

        private bool _queuedJump;
        private bool _queuedTackle;
        private bool _queuedUsePowerUp;
        private bool _queuedDash;
        private bool _queuedProjectile;

        private void Awake()
        {
            if (targetRunner == null) targetRunner = FindAnyObjectByType<NetworkRunner>();
            if (targetRunner != null) targetRunner.AddCallbacks(this);
        }

        private void Update()
        {
            if (UnifiedInput.GetKeyDown(KeyCode.Space)) _queuedJump = true;
            if (UnifiedInput.GetKeyDown(KeyCode.T)) _queuedTackle = true;
            if (UnifiedInput.GetKeyDown(KeyCode.F) || UnifiedInput.GetKeyDown(KeyCode.Mouse0)) _queuedProjectile = true;
            if (UnifiedInput.GetKeyDown(KeyCode.E) || UnifiedInput.GetKeyDown(KeyCode.Mouse1)) _queuedUsePowerUp = true;
            if (UnifiedInput.GetKeyDown(KeyCode.LeftControl)) _queuedDash = true;
        }

        public void OnInput(NetworkRunner runner, NetworkInput input)
        {
            var data = new NetworkInputData
            {
                Movement = UnifiedInput.GetMovementVector()
            };

            data.Buttons.Set(NetworkInputData.ButtonJump, _queuedJump || UnifiedInput.GetKey(KeyCode.Space));
            data.Buttons.Set(NetworkInputData.ButtonTackle, _queuedTackle);
            data.Buttons.Set(NetworkInputData.ButtonUsePowerUp, _queuedUsePowerUp);
            data.Buttons.Set(NetworkInputData.ButtonVerticalUp, UnifiedInput.GetKey(KeyCode.Space));
            data.Buttons.Set(NetworkInputData.ButtonVerticalDown, UnifiedInput.GetKey(KeyCode.LeftShift) || UnifiedInput.GetKey(KeyCode.C));
            data.Buttons.Set(NetworkInputData.ButtonDash,
                _queuedDash || UnifiedInput.GetKey(KeyCode.LeftControl));
            data.Buttons.Set(NetworkInputData.ButtonProjectile, _queuedProjectile);

            _queuedJump = false;
            _queuedTackle = false;
            _queuedUsePowerUp = false;
            _queuedDash = false;
            _queuedProjectile = false;

            input.Set(data);
        }

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (runner.IsServer && GameManagerNetworked.Instance != null)
            {
                GameManagerNetworked.Instance.RegisterPlayer(player);
            }
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            if (runner.IsServer && GameManagerNetworked.Instance != null)
            {
                GameManagerNetworked.Instance.UnregisterPlayer(player);
            }
        }

        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
    }
}
