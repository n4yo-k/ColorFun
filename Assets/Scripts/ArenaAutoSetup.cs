using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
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
            ConfigureArenaLighting();
            CreateStadiumRails();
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

        private void ConfigureArenaLighting()
        {
            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                Material skybox = new Material(skyShader)
                {
                    name = "Runtime Midnight Arena Sky"
                };
                skybox.SetColor("_SkyTint", new Color(0.28f, 0.29f, 0.55f));
                skybox.SetColor("_GroundColor", new Color(0.045f, 0.025f, 0.12f));
                skybox.SetFloat("_AtmosphereThickness", 1.15f);
                skybox.SetFloat("_Exposure", 0.65f);
                skybox.SetFloat("_SunSize", 0.025f);
                RenderSettings.skybox = skybox;
            }
            else
            {
                Debug.LogWarning("[ArenaAutoSetup] No se encontró Skybox/Procedural; se conserva el cielo actual.", this);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.28f, 0.52f);
            RenderSettings.ambientEquatorColor = new Color(0.13f, 0.12f, 0.3f);
            RenderSettings.ambientGroundColor = new Color(0.035f, 0.025f, 0.11f);
            RenderSettings.ambientIntensity = 1.1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.055f, 0.035f, 0.14f);
            RenderSettings.fogStartDistance = 35f;
            RenderSettings.fogEndDistance = 90f;

            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type != LightType.Directional) continue;

                lights[i].color = new Color(1f, 0.9f, 0.78f);
                lights[i].intensity = 1.65f;
                lights[i].shadows = LightShadows.Soft;
                RenderSettings.sun = lights[i];
                break;
            }
        }

        private void CreateStadiumRails()
        {
            Transform existing = transform.Find("Arena_Stadium_Rails");
            if (existing != null) return;

            Transform rails = new GameObject("Arena_Stadium_Rails").transform;
            rails.SetParent(transform, false);

            Material blueRail = CreateEnvironmentMaterial(
                new Color(0.06f, 0.16f, 0.42f), new Color(0.08f, 0.24f, 1.1f));
            Material violetRail = CreateEnvironmentMaterial(
                new Color(0.16f, 0.09f, 0.38f), new Color(0.42f, 0.12f, 0.9f));
            CreateRail(rails, "Lower_Stadium_Ring", 27f, 0.18f, 0.25f, blueRail);
            CreateRail(rails, "Upper_Stadium_Ring", 28.2f, 0.12f, 2.2f, violetRail);
        }

        private static void CreateRail(Transform parent, string railName, float radius,
            float width, float height, Material material)
        {
            const int segments = 96;
            List<Vector3> vertices = new List<Vector3>(segments * 8);
            List<int> triangles = new List<int>(segments * 18);

            for (int i = 0; i < segments; i++)
            {
                float angleA = i * Mathf.PI * 2f / segments;
                float angleB = (i + 1) * Mathf.PI * 2f / segments;
                float innerRadius = radius - width * 0.5f;
                float outerRadius = radius + width * 0.5f;
                Vector3 innerA = new Vector3(Mathf.Cos(angleA) * innerRadius, height, Mathf.Sin(angleA) * innerRadius);
                Vector3 outerA = new Vector3(Mathf.Cos(angleA) * outerRadius, height, Mathf.Sin(angleA) * outerRadius);
                Vector3 innerB = new Vector3(Mathf.Cos(angleB) * innerRadius, height, Mathf.Sin(angleB) * innerRadius);
                Vector3 outerB = new Vector3(Mathf.Cos(angleB) * outerRadius, height, Mathf.Sin(angleB) * outerRadius);
                Vector3 outerBottomA = outerA - Vector3.up * 0.22f;
                Vector3 outerBottomB = outerB - Vector3.up * 0.22f;
                Vector3 innerBottomA = innerA - Vector3.up * 0.22f;
                Vector3 innerBottomB = innerB - Vector3.up * 0.22f;
                int first = vertices.Count;

                vertices.Add(innerA);
                vertices.Add(outerA);
                vertices.Add(innerB);
                vertices.Add(outerB);
                vertices.Add(outerBottomA);
                vertices.Add(outerBottomB);
                vertices.Add(innerBottomA);
                vertices.Add(innerBottomB);

                AddQuad(triangles, first, first + 2, first + 3, first + 1);
                AddQuad(triangles, first + 1, first + 5, first + 4, first + 3);
                AddQuad(triangles, first, first + 6, first + 7, first + 2);
            }

            Mesh mesh = new Mesh { name = railName + " Mesh" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();

            GameObject rail = new GameObject(railName);
            rail.transform.SetParent(parent, false);
            MeshFilter filter = rail.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = rail.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
        }

        private static void AddQuad(List<int> triangles, int a, int b, int c, int d)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
            triangles.Add(a);
            triangles.Add(c);
            triangles.Add(d);
        }

        private static Material CreateEnvironmentMaterial(Color baseColor, Color emissionColor)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("[ArenaAutoSetup] No se encontró Universal Render Pipeline/Lit para el estadio.");
                return null;
            }

            Material material = new Material(shader)
            {
                name = "Runtime Stadium Material",
                enableInstancing = true
            };
            material.SetColor("_BaseColor", baseColor);
            material.SetColor("_EmissionColor", emissionColor);
            material.SetFloat("_Smoothness", 0.8f);
            material.EnableKeyword("_EMISSION");
            return material;
        }
    }
}