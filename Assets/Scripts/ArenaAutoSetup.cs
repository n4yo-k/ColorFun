using UnityEngine;
using Fusion;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Player;
using ColorFun.PowerUps;
using ColorFun.UI;

namespace ColorFun
{
    /// <summary>
    /// Director modular de escena para ColorFun MVP.
    /// Vincula las referencias serializadas de la escena sin instanciar primitivas procedurales en runtime.
    /// </summary>
    public class ArenaAutoSetup : MonoBehaviour
    {
        [Header("Modular Scene References")]
        [SerializeField] private NetworkRunner networkRunner;
        [SerializeField] private FusionInputProvider inputProvider;
        [SerializeField] private GameManagerNetworked gameManager;
        [SerializeField] private TileGridNetworked tileGrid;
        [SerializeField] private PowerUpSpawnerNetworked powerUpSpawner;
        [SerializeField] private GameHUD gameHud;

        private void Awake()
        {
            ValidateSceneWiring();
        }

        [ContextMenu("Validar Conexiones MVP")]
        public void ValidateSceneWiring()
        {
            if (networkRunner == null) networkRunner = FindAnyObjectByType<NetworkRunner>();
            if (gameManager == null) gameManager = FindAnyObjectByType<GameManagerNetworked>();
            if (tileGrid == null) tileGrid = FindAnyObjectByType<TileGridNetworked>();
            if (powerUpSpawner == null) powerUpSpawner = FindAnyObjectByType<PowerUpSpawnerNetworked>();
            if (gameHud == null) gameHud = FindAnyObjectByType<GameHUD>();

            if (networkRunner != null && inputProvider == null)
            {
                inputProvider = networkRunner.GetComponent<FusionInputProvider>()
                    ?? networkRunner.gameObject.AddComponent<FusionInputProvider>();
            }
        }
    }
}
