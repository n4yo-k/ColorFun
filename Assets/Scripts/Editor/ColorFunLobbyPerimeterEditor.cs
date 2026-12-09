using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Fusion;
using ColorFun.Grid;
using ColorFun.Networking;

namespace ColorFun.Editor
{
    public static class ColorFunLobbyPerimeterEditor
    {
        private const string RootName = "LobbyPerimeter_Generated";
        private const string MaterialsFolder = "Assets/Materials";
        private const string DeckMaterialPath = MaterialsFolder + "/Mat_LobbyDeck.mat";
        private const string FenceMaterialPath = MaterialsFolder + "/Mat_LobbyFence.mat";

        [MenuItem("ColorFun/Build Lobby Perimeter")]
        public static void BuildLobbyPerimeter()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("Build Lobby Perimeter debe ejecutarse fuera de Play Mode.");
                return;
            }

            TileGridNetworked grid = UnityEngine.Object.FindAnyObjectByType<TileGridNetworked>();
            GameManagerNetworked gameManager = UnityEngine.Object.FindAnyObjectByType<GameManagerNetworked>();
            if (grid == null || gameManager == null)
            {
                Debug.LogError("SampleScene debe contener TileGridNetworked y GameManagerNetworked activos.");
                return;
            }

            if (gameManager.GetComponent<NetworkObject>() == null)
            {
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar LobbyAndRespawnManager.");
                return;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("No se encontró un shader Lit compatible para el lobby.");
                return;
            }

            EnsureMaterialsFolder();
            Material deckMaterial = GetOrCreateMaterial(DeckMaterialPath, shader,
                new Color(0.13f, 0.1f, 0.28f), new Color(0.08f, 0.035f, 0.2f), 0.72f);
            Material fenceMaterial = GetOrCreateMaterial(FenceMaterialPath, shader,
                new Color(0.58f, 0.82f, 1f), new Color(0.12f, 0.3f, 0.55f), 0.84f);

            Transform root = FindOrCreateChild(grid.transform, RootName);
            Transform platform = FindOrCreateChild(root, "Platform");
            Transform fence = FindOrCreateChild(root, "InnerFence");
            Transform spawnPointsRoot = FindOrCreateChild(root, "LobbySpawnPoints");
            ClearChildren(platform);
            ClearChildren(fence);
            ClearChildren(spawnPointsRoot);

            float deckTop = 1.5f;
            Vector2 boardHalfExtents = grid.BoardHalfExtents;
            float innerX = boardHalfExtents.x + 1.1f;
            float innerZ = boardHalfExtents.y + 1.1f;
            float outerX = innerX + 5.2f;
            float outerZ = innerZ + 5.2f;
            float deckThickness = 0.5f;
            float deckCenterY = deckTop - deckThickness * 0.5f;

            CreateCube(platform, "LobbyDeck_North", new Vector3(0f, deckCenterY, (innerZ + outerZ) * 0.5f),
                new Vector3(outerX * 2f, deckThickness, outerZ - innerZ), deckMaterial);
            CreateCube(platform, "LobbyDeck_South", new Vector3(0f, deckCenterY, -(innerZ + outerZ) * 0.5f),
                new Vector3(outerX * 2f, deckThickness, outerZ - innerZ), deckMaterial);
            float sideCenterX = (innerX + outerX) * 0.5f;
            float sideWidth = outerX - innerX;
            CreateCube(platform, "LobbyDeck_East", new Vector3(sideCenterX, deckCenterY, 0f),
                new Vector3(sideWidth, deckThickness, innerZ * 2f), deckMaterial);
            CreateCube(platform, "LobbyDeck_West", new Vector3(-sideCenterX, deckCenterY, 0f),
                new Vector3(sideWidth, deckThickness, innerZ * 2f), deckMaterial);

            BuildFenceLine(fence, true, innerX, innerZ, deckTop, fenceMaterial);
            BuildFenceLine(fence, true, innerX, -innerZ, deckTop, fenceMaterial);
            BuildFenceLine(fence, false, innerZ, innerX, deckTop, fenceMaterial);
            BuildFenceLine(fence, false, innerZ, -innerX, deckTop, fenceMaterial);
            BuildFenceLine(fence, true, outerX, outerZ, deckTop, fenceMaterial);
            BuildFenceLine(fence, true, outerX, -outerZ, deckTop, fenceMaterial);
            BuildFenceLine(fence, false, outerZ, outerX, deckTop, fenceMaterial);
            BuildFenceLine(fence, false, outerZ, -outerX, deckTop, fenceMaterial);

            Transform[] spawnPoints = CreateLobbySpawnPoints(spawnPointsRoot, innerX, innerZ,
                outerX, outerZ, deckTop);
            LobbyAndRespawnManager lobbyManager = gameManager.GetComponent<LobbyAndRespawnManager>();
            if (lobbyManager == null)
                lobbyManager = Undo.AddComponent<LobbyAndRespawnManager>(gameManager.gameObject);

            lobbyManager.SetSceneReferences(gameManager, grid, spawnPoints);
            EditorUtility.SetDirty(lobbyManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();

            Debug.Log("Lobby generado: anillo a +1.5 unidades, vallas interiores con colliders y 8 puntos de respawn.");
        }

        private static void BuildFenceLine(Transform parent, bool horizontal, float halfXOrZ,
            float fixedCoordinate, float deckTop, Material material)
        {
            const float maxPostSpacing = 2.5f;
            const float postWidth = 0.22f;
            const float postHeight = 1.35f;
            const float railHeight = 0.13f;
            const float railDepth = 0.16f;
            float halfLength = halfXOrZ;
            int segmentCount = Mathf.Max(1, Mathf.CeilToInt(halfLength * 2f / maxPostSpacing));
            float segmentLength = halfLength * 2f / segmentCount;
            float postY = deckTop + postHeight * 0.5f;

            for (int i = 0; i <= segmentCount; i++)
            {
                float along = -halfLength + i * segmentLength;
                Vector3 position = horizontal
                    ? new Vector3(along, postY, fixedCoordinate)
                    : new Vector3(fixedCoordinate, postY, along);
                CreateCube(parent, $"FencePost_{horizontal}_{fixedCoordinate}_{i}", position,
                    new Vector3(postWidth, postHeight, postWidth), material);

                if (i == segmentCount) continue;

                float midpoint = along + segmentLength * 0.5f;
                for (int rail = 0; rail < 2; rail++)
                {
                    float y = deckTop + (rail == 0 ? 0.42f : 0.98f);
                    Vector3 railPosition = horizontal
                        ? new Vector3(midpoint, y, fixedCoordinate)
                        : new Vector3(fixedCoordinate, y, midpoint);
                    Vector3 railScale = horizontal
                        ? new Vector3(segmentLength, railHeight, railDepth)
                        : new Vector3(railDepth, railHeight, segmentLength);
                    CreateCube(parent, $"FenceRail_{horizontal}_{fixedCoordinate}_{i}_{rail}",
                        railPosition, railScale, material);
                }
            }
        }

        private static Transform[] CreateLobbySpawnPoints(Transform parent, float innerX, float innerZ,
            float outerX, float outerZ, float deckTop)
        {
            float middleX = (innerX + outerX) * 0.5f;
            float middleZ = (innerZ + outerZ) * 0.5f;
            Vector3[] positions =
            {
                new Vector3(-middleX, deckTop + 1.2f, middleZ),
                new Vector3(0f, deckTop + 1.2f, middleZ),
                new Vector3(middleX, deckTop + 1.2f, middleZ),
                new Vector3(middleX, deckTop + 1.2f, 0f),
                new Vector3(middleX, deckTop + 1.2f, -middleZ),
                new Vector3(0f, deckTop + 1.2f, -middleZ),
                new Vector3(-middleX, deckTop + 1.2f, -middleZ),
                new Vector3(-middleX, deckTop + 1.2f, 0f)
            };
            Transform[] result = new Transform[positions.Length];

            for (int i = 0; i < positions.Length; i++)
            {
                GameObject point = new GameObject($"LobbySpawn_{i + 1}");
                Undo.RegisterCreatedObjectUndo(point, "Create lobby spawn point");
                point.transform.SetParent(parent, false);
                point.transform.localPosition = positions[i];
                Vector3 inward = new Vector3(-positions[i].x, 0f, -positions[i].z);
                if (inward.sqrMagnitude > 0.001f)
                    point.transform.localRotation = Quaternion.LookRotation(inward.normalized);
                result[i] = point.transform;
            }

            return result;
        }

        private static GameObject CreateCube(Transform parent, string objectName, Vector3 position,
            Vector3 scale, Material material)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Undo.RegisterCreatedObjectUndo(cube, "Create lobby perimeter geometry");
            cube.name = objectName;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localRotation = Quaternion.identity;
            cube.transform.localScale = scale;

            MeshRenderer renderer = cube.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return cube;
        }

        private static Transform FindOrCreateChild(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null) return child;

            GameObject childObject = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(childObject, "Create lobby perimeter root");
            childObject.transform.SetParent(parent, false);
            return childObject.transform;
        }

        private static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
                Undo.DestroyObjectImmediate(parent.GetChild(i).gameObject);
        }

        private static void EnsureMaterialsFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
        }

        private static Material GetOrCreateMaterial(string assetPath, Shader shader, Color baseColor,
            Color emissionColor, float smoothness)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, assetPath);
            }

            material.shader = shader;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.25f);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", emissionColor);
                material.EnableKeyword("_EMISSION");
            }

            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
