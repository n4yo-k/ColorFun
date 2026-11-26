using UnityEngine;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Hazards;
using ColorFun.PowerUps;
using ColorFun.Player;
using ColorFun.Ghost;
using ColorFun.Biomes;
using ColorFun.UI;
using ColorFun.Display;
using Fusion;

namespace ColorFun
{
    /// <summary>
    /// Componente que asegura que la Arena y todos sus sistemas existan en la escena.
    /// Si la arena no existe al presionar Play o en modo edición, la autoconstruye al instante,
    /// incluyendo el jugador local para pruebas en solitario (Single Player), BiomeManager,
    /// estructura visual flotante, foso de peligro visible y Jumbotron funcional.
    /// </summary>
    [ExecuteAlways]
    public class ArenaAutoSetup : MonoBehaviour
    {
        [Header("Configuración Automática")]
        [SerializeField] private bool autoBuildOnStart = true;

        private void Start()
        {
            if (autoBuildOnStart)
            {
                CleanUpObsoleteWalkways();

                var existingArena = GameObject.Find("Arena_ColorBlock");
                var existingGrid = FindAnyObjectByType<TileGridNetworked>();
                var existingJumbotron = FindAnyObjectByType<JumbotronController>();

                bool needsRebuild = existingArena == null || existingGrid == null || existingJumbotron == null;

                if (existingGrid != null && existingGrid.Tiles != null && existingGrid.Tiles.Count > 0)
                {
                    if (existingGrid.Tiles[0] != null && existingGrid.Tiles[0].transform.localScale.x < 3.8f)
                    {
                        needsRebuild = true;
                    }
                }

                if (needsRebuild)
                {
                    BuildArenaInScene(forceRebuild: true);
                }
                else
                {
                    RemoveInvisiblePerimeterWalls(existingArena.transform);
                    EnsureJumbotronScreen(existingArena.transform);
                }

                var arenaForDressing = GameObject.Find("Arena_ColorBlock");
                if (Application.isPlaying && arenaForDressing != null)
                {
                    EnsureArenaDressing(arenaForDressing.transform);
                }
            }
        }

        private void CleanUpObsoleteWalkways()
        {
            // Elimina suelos de nieve obsoletos que tapaban el foso de peligro
            var snowWalkways = GameObject.Find("Walkways_Snow");
            if (snowWalkways != null)
            {
                DestroyImmediate(snowWalkways);
            }

            // Eliminar cualquier duplicado suelto
            var allObjects = FindObjectsByType<GameObject>();
            foreach (var go in allObjects)
            {
                if (go != null && go.name.Contains("Walkways_Snow"))
                {
                    DestroyImmediate(go);
                }
            }
        }

        [ContextMenu("Construir Arena Ahora")]
        public void BuildArenaInScene(bool forceRebuild = false)
        {
            CleanUpObsoleteWalkways();

            var existingArena = GameObject.Find("Arena_ColorBlock");
            if (existingArena != null)
            {
                if (forceRebuild)
                {
                    DestroyImmediate(existingArena);
                }
                else
                {
                    Debug.Log("[ColorFun] La arena ya existe en la escena. Usa 'forceRebuild' para regenerar.");
                    return;
                }
            }

            GameObject arenaRoot = new GameObject("Arena_ColorBlock");

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Color acidHazardColor = new Color(0.045f, 0.17f, 0.06f, 1f);
            Material acidHazardMat = new Material(litShader) { color = acidHazardColor };
            acidHazardMat.EnableKeyword("_EMISSION");
            acidHazardMat.SetColor("_EmissionColor", new Color(0.1f, 0.55f, 0.14f) * 0.45f);

            // 1. Cuadrícula 8x8 con baldosas masivas de 4.2m
            GameObject gridGo = new GameObject("Grid_8x8");
            gridGo.transform.SetParent(arenaRoot.transform);
            var grid = gridGo.AddComponent<TileGridNetworked>();
            grid.BuildGridGeometry();

            // 2. Foso de peligro (Hazard Pit) visible debajo de toda la plataforma a Y = -3.5f
            GameObject pit = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pit.name = "HazardPit";
            pit.transform.SetParent(arenaRoot.transform);
            pit.transform.position = new Vector3(0, -3.5f, 0);
            pit.transform.localScale = new Vector3(46f, 1.5f, 46f);
            pit.GetComponent<MeshRenderer>().material = acidHazardMat;

            var pitCollider = pit.GetComponent<BoxCollider>();
            pitCollider.isTrigger = true;
            pit.AddComponent<AcidHazard>();

            // 3. El borde queda abierto para que los empujones puedan sacar rivales.
            RemoveInvisiblePerimeterWalls(arenaRoot.transform);

            // 4. Pantalla Gigante / Jumbotron funcional en el fondo de la arena
            EnsureJumbotronScreen(arenaRoot.transform);

            // 5. Gestores de red y Gameplay
            GameObject managers = new GameObject("Gameplay_Managers");
            managers.transform.SetParent(arenaRoot.transform);
            managers.AddComponent<NetworkRunner>();
            var gm = managers.AddComponent<GameManagerNetworked>();
            var spawner = managers.AddComponent<PowerUpSpawnerNetworked>();
            if (managers.GetComponent<BiomeManager>() == null) managers.AddComponent<BiomeManager>();
            if (managers.GetComponent<SinglePlayerTesterHUD>() == null) managers.AddComponent<SinglePlayerTesterHUD>();

            var gridProp = typeof(GameManagerNetworked).GetField("grid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (gridProp != null) gridProp.SetValue(gm, grid);

            var spawnerProp = typeof(GameManagerNetworked).GetField("powerUpSpawner", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (spawnerProp != null) spawnerProp.SetValue(gm, spawner);

            // 6. Crear Jugador Local para pruebas si no existe
            EnsureLocalPlayerExists(arenaRoot.transform, gm);
            if (Application.isPlaying)
            {
                EnsureArenaDressing(arenaRoot.transform);
            }

            // 7. Configurar Cámara panorámica con vista limpia a la arena y al Jumbotron
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0, 27f, -31f);
                cam.transform.rotation = Quaternion.Euler(38f, 0f, 0f);
                var follow = cam.gameObject.GetComponent<CameraFollowTarget>() ?? cam.gameObject.AddComponent<CameraFollowTarget>();
                var player = FindAnyObjectByType<PlayerNetworkController>();
                if (player != null) follow.SetTarget(player.transform);
            }

            Debug.Log("<color=green>[ColorFun] Arena 8x8 flotante con bordes abiertos y Jumbotron lista.</color>");
        }

        private void RemoveInvisiblePerimeterWalls(Transform parent)
        {
            Transform existingWalls = parent.Find("Invisible_Perimeter_Walls");
            if (existingWalls == null) return;

            if (Application.isPlaying) Destroy(existingWalls.gameObject);
            else DestroyImmediate(existingWalls.gameObject);
        }

        private void EnsureArenaDressing(Transform parent)
        {
            if (parent.Find("Arena_Studio_Dressing") != null) return;

            Transform hazardSurface = parent.Find("HazardPit") ?? parent.Find("HazardPit_Acid");
            if (hazardSurface != null)
            {
                hazardSurface.localScale = new Vector3(46f, hazardSurface.localScale.y, 46f);
            }

            var dressing = new GameObject("Arena_Studio_Dressing");
            dressing.transform.SetParent(parent, false);

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material steel = CreateDressingMaterial(litShader, "Arena_DeepSteel", new Color(0.025f, 0.04f, 0.09f), Color.black);
            Material blue = CreateDressingMaterial(litShader, "Arena_BlueTrim", TileColorType.Blue.ToColor(), TileColorType.Blue.ToColor() * 2.2f);
            Material red = CreateDressingMaterial(litShader, "Arena_RedTrim", TileColorType.Red.ToColor(), TileColorType.Red.ToColor() * 1.8f);
            Material yellow = CreateDressingMaterial(litShader, "Arena_YellowTrim", TileColorType.Yellow.ToColor(), TileColorType.Yellow.ToColor() * 1.8f);

            const float edge = 17.9f;
            CreateDressingCube(dressing.transform, "Rim_North", new Vector3(0, 0.19f, edge), new Vector3(36.8f, 0.24f, 0.48f), steel);
            CreateDressingCube(dressing.transform, "Rim_South", new Vector3(0, 0.19f, -edge), new Vector3(36.8f, 0.24f, 0.48f), steel);
            CreateDressingCube(dressing.transform, "Rim_East", new Vector3(edge, 0.19f, 0), new Vector3(0.48f, 0.24f, 36.8f), steel);
            CreateDressingCube(dressing.transform, "Rim_West", new Vector3(-edge, 0.19f, 0), new Vector3(0.48f, 0.24f, 36.8f), steel);

            CreateDressingCube(dressing.transform, "Light_North", new Vector3(0, 0.34f, edge), new Vector3(35.8f, 0.07f, 0.12f), blue);
            CreateDressingCube(dressing.transform, "Light_South", new Vector3(0, 0.34f, -edge), new Vector3(35.8f, 0.07f, 0.12f), red);
            CreateDressingCube(dressing.transform, "Light_East", new Vector3(edge, 0.34f, 0), new Vector3(0.12f, 0.07f, 35.8f), yellow);
            CreateDressingCube(dressing.transform, "Light_West", new Vector3(-edge, 0.34f, 0), new Vector3(0.12f, 0.07f, 35.8f), blue);

            for (int x = -1; x <= 1; x += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 corner = new Vector3(x * 18.8f, -1.65f, z * 18.8f);
                    CreateDressingCube(dressing.transform, $"Support_{x}_{z}", corner, new Vector3(0.9f, 3.2f, 0.9f), steel);
                    CreateDressingCube(dressing.transform, $"SupportLight_{x}_{z}", corner + new Vector3(-x * 0.47f, 0, 0), new Vector3(0.08f, 2.6f, 0.08f), (x == z) ? blue : red);
                    CreateDressingOrb(dressing.transform, $"Beacon_{x}_{z}", new Vector3(x * 19.7f, 2.1f, z * 19.7f), yellow);
                }
            }

            for (int i = 0; i < 36; i++)
            {
                float angle = i * 2.399963f;
                float radius = 30f + (i % 5) * 6f;
                float height = 14f + (i * 13 % 25);
                Vector3 starPosition = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
                CreateDressingOrb(dressing.transform, $"VoidStar_{i}", starPosition, (i % 3 == 0) ? yellow : blue, 0.12f);
            }

            RenderSettings.ambientLight = new Color(0.23f, 0.2f, 0.34f);
            Camera arenaCamera = Camera.main;
            if (arenaCamera != null)
            {
                arenaCamera.clearFlags = CameraClearFlags.SolidColor;
                arenaCamera.backgroundColor = new Color(0.018f, 0.025f, 0.075f);
            }
        }

        private Material CreateDressingMaterial(Shader shader, string name, Color color, Color emission)
        {
            var material = new Material(shader) { name = name, color = color };
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.55f);
            if (emission.maxColorComponent > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
            }
            return material;
        }

        private void CreateDressingCube(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = name;
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = position;
            piece.transform.localScale = scale;
            piece.GetComponent<MeshRenderer>().sharedMaterial = material;
            Destroy(piece.GetComponent<Collider>());
        }

        private void CreateDressingOrb(Transform parent, string name, Vector3 position, Material material, float size = 0.42f)
        {
            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            beacon.name = name;
            beacon.transform.SetParent(parent, false);
            beacon.transform.localPosition = position;
            beacon.transform.localScale = Vector3.one * size;
            beacon.GetComponent<MeshRenderer>().sharedMaterial = material;
            Destroy(beacon.GetComponent<Collider>());
        }

        private void EnsureJumbotronScreen(Transform parent)
        {
            Transform existingJumbo = parent.Find("Jumbotron_Scoreboard");
            if (existingJumbo != null) DestroyImmediate(existingJumbo.gameObject);

            GameObject jumbotron = new GameObject("Jumbotron_Scoreboard");
            jumbotron.transform.SetParent(parent, false);
            jumbotron.transform.position = new Vector3(0, 9.5f, 21.5f);
            jumbotron.transform.rotation = Quaternion.Euler(12f, 0, 0); // Inclinación suave hacia la cámara

            // Marco exterior oscuro
            GameObject frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
            frame.name = "ScreenFrame";
            frame.transform.SetParent(jumbotron.transform, false);
            frame.transform.localScale = new Vector3(22.8f, 7.8f, 0.8f);
            DestroyImmediate(frame.GetComponent<Collider>());

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var frameMat = new Material(litShader) { color = new Color(0.12f, 0.12f, 0.16f) };
            frame.GetComponent<MeshRenderer>().material = frameMat;

            // Pantalla central activa
            GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            screen.name = "BoardScreen";
            screen.transform.SetParent(jumbotron.transform, false);
            screen.transform.localPosition = new Vector3(0, 0, -0.2f);
            screen.transform.localScale = new Vector3(21.5f, 6.5f, 0.4f);
            DestroyImmediate(screen.GetComponent<Collider>());

            jumbotron.AddComponent<JumbotronController>();
        }

        private void EnsureLocalPlayerExists(Transform parent, GameManagerNetworked gm)
        {
            var existing = FindAnyObjectByType<PlayerNetworkController>();
            if (existing != null && !existing.isAI) return;

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            GameObject playerGo = new GameObject("Player_Local_Chibi");
            playerGo.transform.SetParent(parent);
            playerGo.transform.position = new Vector3(0, 1.2f, 0);

            var cc = playerGo.AddComponent<CharacterController>();
            cc.radius = 0.45f;
            cc.height = 1.6f;
            cc.center = new Vector3(0, 0.8f, 0);

            var pnc = playerGo.AddComponent<PlayerNetworkController>();

            // 1. Jerarquía Visual Viva (Chibi-Gothic)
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

            // 2. Modo Fantasma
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

            SetPrivateField(pnc, "liveVisualsRoot", liveRoot);
            SetPrivateField(pnc, "ghostController", gnc);

            var appearance = playerGo.AddComponent<PlayerAppearance>();
            SetPrivateField(pnc, "appearance", appearance);

            if (gm != null)
            {
                gm.RegisterPlayer(pnc);
            }
        }

        private void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field != null) field.SetValue(target, value);
        }
    }
}
