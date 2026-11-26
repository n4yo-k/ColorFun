using UnityEngine;
using UnityEditor;
using UnityEngine.UI;
using ColorFun.Grid;
using ColorFun.Networking;
using ColorFun.Hazards;
using ColorFun.PowerUps;
using ColorFun.Player;
using ColorFun.UI;
using Fusion;

namespace ColorFun.Editor
{
    public static class ArenaBuilderEditor
    {
        [MenuItem("ColorFun/Build Complete Color Block Arena")]
        public static void BuildCompleteArena()
        {
            // 1. Root
            GameObject arenaRoot = GameObject.Find("Arena_ColorBlock");
            if (arenaRoot != null)
            {
                if (!EditorUtility.DisplayDialog("Reemplazar Arena", "Ya existe un objeto Arena_ColorBlock. ¿Deseas reconstruirlo?", "Sí", "No"))
                {
                    return;
                }
                Undo.DestroyObjectImmediate(arenaRoot);
            }

            arenaRoot = new GameObject("Arena_ColorBlock");
            Undo.RegisterCreatedObjectUndo(arenaRoot, "Build Arena");

            // 2. Materiales básicos
            Material snowMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            snowMat.color = new Color(0.92f, 0.95f, 1.0f);
            snowMat.name = "Mat_SnowWhite";

            Material wallMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            wallMat.color = new Color(0.22f, 0.12f, 0.10f); // Borde oscuro de foso como en la imagen
            wallMat.name = "Mat_PitWall";

            Material bluePostMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            bluePostMat.color = new Color(0.12f, 0.65f, 0.95f);
            bluePostMat.name = "Mat_RailingBlue";

            Material redRailMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            redRailMat.color = new Color(0.95f, 0.28f, 0.25f);
            redRailMat.name = "Mat_RailingRed";

            Material acidHazardMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            acidHazardMat.color = new Color(0.15f, 0.95f, 0.25f, 0.85f);
            acidHazardMat.name = "Mat_AcidHazard";

            // 3. Central Grid (8x8)
            GameObject gridGo = new GameObject("Grid_8x8");
            gridGo.transform.SetParent(arenaRoot.transform);
            gridGo.transform.position = Vector3.zero;

            GameObject tilesParent = new GameObject("TilesParent");
            tilesParent.transform.SetParent(gridGo.transform);
            tilesParent.transform.localPosition = Vector3.zero;

            var gridNetworked = gridGo.AddComponent<TileGridNetworked>();
            var gridField = typeof(TileGridNetworked).GetField("tilesParent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (gridField != null) gridField.SetValue(gridNetworked, tilesParent.transform);

            gridNetworked.BuildGridGeometry();

            // 4. Foso de Peligro (Hazard Pit) bajo la cuadrícula
            GameObject hazardPit = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hazardPit.name = "HazardPit_Acid";
            hazardPit.transform.SetParent(arenaRoot.transform);
            hazardPit.transform.position = new Vector3(0, -3.5f, 0);
            hazardPit.transform.localScale = new Vector3(22f, 1f, 22f);
            hazardPit.GetComponent<MeshRenderer>().material = acidHazardMat;
            var hazardCol = hazardPit.GetComponent<BoxCollider>();
            hazardCol.isTrigger = true;
            hazardPit.AddComponent<AcidHazard>();

            // 5. Muros del foso (Pit Walls)
            CreatePitWalls(arenaRoot.transform, wallMat);

            // 6. Plataforma Perimetral / Pasillo de Nieve (Walkway & Spectator Area)
            CreateSurroundingWalkways(arenaRoot.transform, snowMat);

            // 7. Barandas Decorativas (Postes azules y rieles rojos como en la referencia)
            CreateRailings(arenaRoot.transform, bluePostMat, redRailMat);

            // 8. Podios de Exhibición para los 8 Jugadores
            CreatePlayerPodiums(arenaRoot.transform, snowMat);

            // 9. Pantalla Gigante / Jumbotron ("COLOR BLOCK" & Safe Color Telegraph)
            CreateJumbotron(arenaRoot.transform);

            // 10. Gestores de Red y Juego
            CreateGameplayManagers(arenaRoot.transform, gridNetworked);

            // 11. Canvas y HUD
            CreateGameHUD(arenaRoot.transform, gridNetworked);

            Selection.activeGameObject = arenaRoot;
            Debug.Log("<color=green>✔ ¡Arena Color Block y sistema de fases creada con éxito!</color>");
        }

        private static void CreatePitWalls(Transform parent, Material mat)
        {
            GameObject wallsRoot = new GameObject("PitWalls");
            wallsRoot.transform.SetParent(parent);

            float size = 18f;
            float height = 4f;
            float thickness = 1.2f;

            // Norte, Sur, Este, Oeste
            CreateWall(wallsRoot.transform, new Vector3(0, -1.8f, size * 0.5f), new Vector3(size + thickness * 2, height, thickness), mat);
            CreateWall(wallsRoot.transform, new Vector3(0, -1.8f, -size * 0.5f), new Vector3(size + thickness * 2, height, thickness), mat);
            CreateWall(wallsRoot.transform, new Vector3(size * 0.5f, -1.8f, 0), new Vector3(thickness, height, size), mat);
            CreateWall(wallsRoot.transform, new Vector3(-size * 0.5f, -1.8f, 0), new Vector3(thickness, height, size), mat);
        }

        private static void CreateWall(Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(parent);
            wall.transform.position = pos;
            wall.transform.localScale = scale;
            wall.GetComponent<MeshRenderer>().material = mat;
        }

        private static void CreateSurroundingWalkways(Transform parent, Material mat)
        {
            GameObject walkways = new GameObject("Walkways_Snow");
            walkways.transform.SetParent(parent);

            float width = 8f;
            float arenaExtent = 18f;
            float floorY = 0.2f;

            // Norte
            CreateWall(walkways.transform, new Vector3(0, floorY, arenaExtent * 0.5f + width * 0.5f), new Vector3(arenaExtent + width * 2, 0.4f, width), mat);
            // Sur
            CreateWall(walkways.transform, new Vector3(0, floorY, -(arenaExtent * 0.5f + width * 0.5f)), new Vector3(arenaExtent + width * 2, 0.4f, width), mat);
            // Este (Mirador amplio extendido como en la foto)
            CreateWall(walkways.transform, new Vector3(arenaExtent * 0.5f + width, floorY, 0), new Vector3(width * 2f, 0.4f, arenaExtent), mat);
            // Oeste
            CreateWall(walkways.transform, new Vector3(-(arenaExtent * 0.5f + width * 0.5f), floorY, 0), new Vector3(width, 0.4f, arenaExtent), mat);
        }

        private static void CreateRailings(Transform parent, Material blueMat, Material redMat)
        {
            GameObject railings = new GameObject("Railings_Perimeter");
            railings.transform.SetParent(parent);

            float innerBoundary = 8.8f;
            int postsPerSide = 9;
            float step = (innerBoundary * 2f) / (postsPerSide - 1);

            // Generar postes azules y rieles horizontales rojos
            for (int i = 0; i < postsPerSide; i++)
            {
                float offset = -innerBoundary + i * step;

                // Norte y Sur
                CreateRailingPost(railings.transform, new Vector3(offset, 0.7f, innerBoundary), blueMat);
                CreateRailingPost(railings.transform, new Vector3(offset, 0.7f, -innerBoundary), blueMat);

                // Este y Oeste
                CreateRailingPost(railings.transform, new Vector3(innerBoundary, 0.7f, offset), blueMat);
                CreateRailingPost(railings.transform, new Vector3(-innerBoundary, 0.7f, offset), blueMat);
            }

            // Rieles horizontales rojos superiores e intermedios
            float railThick = 0.16f;
            CreateWall(railings.transform, new Vector3(0, 0.9f, innerBoundary), new Vector3(innerBoundary * 2f, railThick, railThick), redMat);
            CreateWall(railings.transform, new Vector3(0, 0.5f, innerBoundary), new Vector3(innerBoundary * 2f, railThick, railThick), redMat);

            CreateWall(railings.transform, new Vector3(0, 0.9f, -innerBoundary), new Vector3(innerBoundary * 2f, railThick, railThick), redMat);
            CreateWall(railings.transform, new Vector3(0, 0.5f, -innerBoundary), new Vector3(innerBoundary * 2f, railThick, railThick), redMat);

            CreateWall(railings.transform, new Vector3(innerBoundary, 0.9f, 0), new Vector3(railThick, railThick, innerBoundary * 2f), redMat);
            CreateWall(railings.transform, new Vector3(innerBoundary, 0.5f, 0), new Vector3(railThick, railThick, innerBoundary * 2f), redMat);

            CreateWall(railings.transform, new Vector3(-innerBoundary, 0.9f, 0), new Vector3(railThick, railThick, innerBoundary * 2f), redMat);
            CreateWall(railings.transform, new Vector3(-innerBoundary, 0.5f, 0), new Vector3(railThick, railThick, innerBoundary * 2f), redMat);
        }

        private static void CreateRailingPost(Transform parent, Vector3 pos, Material mat)
        {
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.transform.SetParent(parent);
            post.transform.position = pos;
            post.transform.localScale = new Vector3(0.35f, 0.6f, 0.35f);
            post.GetComponent<MeshRenderer>().material = mat;
        }

        private static void CreatePlayerPodiums(Transform parent, Material snowMat)
        {
            GameObject podiums = new GameObject("PlayerPodiums_8Positions");
            podiums.transform.SetParent(parent);

            float startX = -7f;
            float stepX = 2.0f;
            float zPos = 14.5f;

            for (int i = 0; i < 8; i++)
            {
                GameObject ped = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ped.name = $"Podium_Player_{i + 1}";
                ped.transform.SetParent(podiums.transform);
                ped.transform.position = new Vector3(startX + i * stepX, 0.5f, zPos);
                ped.transform.localScale = new Vector3(1.2f, 0.3f, 1.2f);
                ped.GetComponent<MeshRenderer>().material = snowMat;
            }
        }

        private static void CreateJumbotron(Transform parent)
        {
            GameObject jumbotron = new GameObject("Jumbotron_Scoreboard");
            jumbotron.transform.SetParent(parent);
            jumbotron.transform.position = new Vector3(0, 9f, 16f);

            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "BoardScreen";
            board.transform.SetParent(jumbotron.transform);
            board.transform.localPosition = Vector3.zero;
            board.transform.localScale = new Vector3(14f, 4.5f, 0.6f);

            Material darkMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            darkMat.color = new Color(0.1f, 0.12f, 0.16f);
            board.GetComponent<MeshRenderer>().material = darkMat;
        }

        private static void CreateGameplayManagers(Transform parent, TileGridNetworked grid)
        {
            GameObject managers = new GameObject("Gameplay_Managers");
            managers.transform.SetParent(parent);

            managers.AddComponent<NetworkRunner>();
            var gm = managers.AddComponent<GameManagerNetworked>();
            var spawner = managers.AddComponent<PowerUpSpawnerNetworked>();

            // Asignar referencias por reflexión o campos
            var gridProp = typeof(GameManagerNetworked).GetField("grid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (gridProp != null) gridProp.SetValue(gm, grid);

            var spawnerProp = typeof(GameManagerNetworked).GetField("powerUpSpawner", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (spawnerProp != null) spawnerProp.SetValue(gm, spawner);

            var gridSpawnerProp = typeof(PowerUpSpawnerNetworked).GetField("grid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (gridSpawnerProp != null) gridSpawnerProp.SetValue(spawner, grid);
        }

        private static void CreateGameHUD(Transform parent, TileGridNetworked grid)
        {
            GameObject canvasGo = new GameObject("HUD_Canvas");
            canvasGo.transform.SetParent(parent);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<CanvasScaler>();
            canvasGo.AddComponent<GraphicRaycaster>();

            var hud = canvasGo.AddComponent<GameHUD>();

            // Panel de anuncio superior
            GameObject banner = new GameObject("AnnouncementBanner");
            banner.transform.SetParent(canvasGo.transform);
            var rect = banner.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0, -20);
            rect.sizeDelta = new Vector2(500, 100);

            var bannerImg = banner.AddComponent<Image>();
            bannerImg.color = new Color(0, 0, 0, 0.65f);

            // Texto de anuncio
            GameObject textGo = new GameObject("SafeColorText");
            textGo.transform.SetParent(banner.transform);
            var textRect = textGo.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            var txt = textGo.AddComponent<Text>();
            txt.alignment = TextAnchor.MiddleCenter;
            txt.fontSize = 32;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.text = "¡PREPÁRATE!";
            txt.color = Color.white;

            // Vinculación con GameHUD
            var annRootField = typeof(GameHUD).GetField("announcementRoot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (annRootField != null) annRootField.SetValue(hud, banner);

            var txtField = typeof(GameHUD).GetField("safeColorText", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (txtField != null) txtField.SetValue(hud, txt);

            var gridField = typeof(GameHUD).GetField("grid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (gridField != null) gridField.SetValue(hud, grid);
        }
    }
}
