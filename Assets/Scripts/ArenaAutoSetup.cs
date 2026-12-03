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
    public class ArenaAutoSetup : MonoBehaviour
    {
        [Header("Modular Scene References")]
        [SerializeField] private NetworkRunner networkRunner;
        [SerializeField] private FusionInputProvider inputProvider;
        [SerializeField] private GameManagerNetworked gameManager;
        [SerializeField] private TileGridNetworked tileGrid;
        [SerializeField] private PowerUpSpawnerNetworked powerUpSpawner;
        [SerializeField] private GameHUD gameHud;

        [Header("3D Environment Props (Arrastra aquí frostisland)")]
        [SerializeField] private GameObject[] environmentDecorations;
        [SerializeField, Min(0.1f)] private float decorationScale = 4f;
        [SerializeField] private float decorationRingRadius = 24f;
        [SerializeField] private int decorationCount = 6;

        private void Awake()
        {
            ValidateSceneWiring();
            SpawnPerimeterDecorations();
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

        private void SpawnPerimeterDecorations()
        {
            if (environmentDecorations == null || environmentDecorations.Length == 0) return;

            Transform holder = new GameObject("Environment_Decorations").transform;
            holder.SetParent(transform);

            for (int i = 0; i < decorationCount; i++)
            {
                GameObject prefab = environmentDecorations[i % environmentDecorations.Length];
                if (prefab == null) continue;

                float angle = i * Mathf.PI * 2f / decorationCount;
                Vector3 pos = new Vector3(
                    Mathf.Cos(angle) * decorationRingRadius,
                    Random.Range(-3.5f, 1.5f),
                    Mathf.Sin(angle) * decorationRingRadius
                );

                GameObject instance = Instantiate(prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), holder);
                instance.transform.localScale *= decorationScale;

                // Desactivar colliders decorativos para no interferir con la arena
                foreach (Collider col in instance.GetComponentsInChildren<Collider>())
                {
                    col.enabled = false;
                }
            }
        }
    }
}