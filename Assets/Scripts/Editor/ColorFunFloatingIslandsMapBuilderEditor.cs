using System.Collections.Generic;
using System.IO;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ColorFun.Grid;
using ColorFun.Maps;
using ColorFun.Networking;

namespace ColorFun.Editor
{
    public static class ColorFunFloatingIslandsMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string PrefabsFolder = "Assets/Prefabs/Maps";
        private const string ThemePath = ThemesFolder + "/FloatingIslands.asset";
        private const string RayMaterialPath = MaterialsFolder + "/FloatingIslands_Golden_Rays.mat";
        private const string JumpWindMaterialPath = MaterialsFolder + "/FloatingIslands_Jump_Wind.mat";
        private const string JumpWindPrefabPath = PrefabsFolder + "/Floating_Islands_Jump_Wind.prefab";

        [MenuItem("ColorFun/Maps/Build Map 10 - FloatingIslands")]
        public static void BuildFloatingIslandsMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa FloatingIslands debe construirse fuera de Play Mode.");
                return;
            }

            GameManagerNetworked gameManager = Object.FindAnyObjectByType<GameManagerNetworked>();
            if (gameManager == null)
            {
                Debug.LogError("SampleScene debe contener un GameManagerNetworked activo.");
                return;
            }

            if (gameManager.GetComponent<NetworkObject>() == null)
            {
                Undo.AddComponent<NetworkObject>(gameManager.gameObject);
                if (gameManager.GetComponent<NetworkObject>() == null)
                {
                    Debug.LogError("No se pudo agregar NetworkObject a Gameplay_Managers; no se puede construir el Mapa 10.");
                    return;
                }
            }

            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder(ThemesFolder);
            EnsureFolder("Assets/Materials");
            EnsureFolder(MaterialsFolder);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(PrefabsFolder);

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (litShader == null || unlitShader == null)
            {
                Debug.LogError("No se encontraron los shaders Lit/Unlit de Universal Render Pipeline.");
                return;
            }
            if (particleShader == null) particleShader = unlitShader;

            MapThemeData theme = CreateTheme(litShader);
            Material rayMaterial = CreateParticleMaterial(
                RayMaterialPath, particleShader, new Color(1f, 0.63f, 0.15f, 0.88f));
            Material jumpWindMaterial = CreateParticleMaterial(
                JumpWindMaterialPath, particleShader, new Color(1f, 0.82f, 0.38f, 0.92f));
            ParticleSystem jumpWindPrefab = CreateJumpWindPrefab(jumpWindMaterial);
            if (jumpWindPrefab == null) return;

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform islandsRoot = FindOrCreateChild(variantsRoot, "Map_10_FloatingIslands");
            islandsRoot.localPosition = Vector3.zero;
            islandsRoot.localRotation = Quaternion.identity;
            islandsRoot.localScale = Vector3.one;
            ReplaceChild(islandsRoot, "Golden_Abyss_Rays");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            Vector3 boardCenter = GetBoardCenter(tileGrid);
            BuildGoldenRays(islandsRoot, boardCenter, boardExtents, rayMaterial);

            MapManager mapManager = gameManager.GetComponent<MapManager>();
            if (mapManager == null)
                mapManager = Undo.AddComponent<MapManager>(gameManager.gameObject);

            AudioManager audioManager = gameManager.GetComponent<AudioManager>();
            if (audioManager == null)
                audioManager = Undo.AddComponent<AudioManager>(gameManager.gameObject);
            AudioSource audioSource = gameManager.GetComponent<AudioSource>();
            if (audioSource == null)
                audioSource = Undo.AddComponent<AudioSource>(gameManager.gameObject);
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;

            FloatingIslandsMechanic mechanic = gameManager.GetComponent<FloatingIslandsMechanic>();
            if (mechanic == null)
                mechanic = Undo.AddComponent<FloatingIslandsMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 9, theme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 9, islandsRoot.gameObject);

            Light directionalLight = FindDirectionalLight();
            if (directionalLight != null)
                managerData.FindProperty("directionalLight").objectReferenceValue = directionalLight;

            Renderer[] stadiumRings = FindStadiumRings();
            SerializedProperty ringArray = managerData.FindProperty("stadiumRingRenderers");
            ringArray.arraySize = stadiumRings.Length;
            for (int i = 0; i < stadiumRings.Length; i++)
                ringArray.GetArrayElementAtIndex(i).objectReferenceValue = stadiumRings[i];

            GameObject hazard = GameObject.Find("HazardPit");
            if (hazard != null)
            {
                Renderer hazardRenderer = hazard.GetComponent<Renderer>();
                if (hazardRenderer != null)
                    managerData.FindProperty("hazardPitRenderer").objectReferenceValue = hazardRenderer;
            }
            managerData.ApplyModifiedProperties();

            SerializedObject mechanicData = new SerializedObject(mechanic);
            mechanicData.FindProperty("firstGapRow").intValue = 2;
            mechanicData.FindProperty("secondGapRow").intValue = 5;
            mechanicData.FindProperty("jumpWindParticlesPrefab").objectReferenceValue = jumpWindPrefab;
            mechanicData.FindProperty("jumpWindClip").objectReferenceValue = null;
            mechanicData.FindProperty("ambientClip").objectReferenceValue = null;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty mechanicReference = gameManagerData.FindProperty("floatingIslandsMechanic");
            if (mechanicReference != null)
                mechanicReference.objectReferenceValue = mechanic;
            gameManagerData.ApplyModifiedProperties();

            islandsRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(theme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(mechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = islandsRoot.gameObject;
            Debug.Log("Mapa 10 - FloatingIslands creado y conectado en Gameplay_Managers. Revisa las referencias en el Inspector.", islandsRoot.gameObject);
        }

        private static MapThemeData CreateTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.mapName = "Ruinas Flotantes";
            theme.specialMechanic = MapMechanicType.FloatingIslands;
            theme.skyColor = new Color(0.72f, 0.38f, 0.16f);
            theme.fogColor = new Color(0.16f, 0.055f, 0.12f);
            theme.fogDensity = 0.011f;
            theme.directionalLightColor = new Color(1f, 0.67f, 0.34f);
            theme.directionalLightIntensity = 1.25f;
            theme.stadiumRingColor = new Color(1f, 0.61f, 0.16f);
            theme.gravityMultiplier = 1f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/FloatingIslands_Environment.mat", litShader,
                new Color(0.16f, 0.085f, 0.055f), new Color(0.38f, 0.16f, 0.035f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/FloatingIslands_Hazard.mat", litShader,
                new Color(0.045f, 0.018f, 0.055f), new Color(0.24f, 0.08f, 0.12f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/FloatingIslands_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 0.82f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.88f);
                theme.skyboxMaterial = skybox;
                EditorUtility.SetDirty(skybox);
            }

            EditorUtility.SetDirty(theme);
            return theme;
        }

        private static void BuildGoldenRays(Transform parent, Vector3 boardCenter,
            Vector2 boardExtents, Material material)
        {
            GameObject particleObject = new GameObject("Golden_Abyss_Rays");
            Undo.RegisterCreatedObjectUndo(particleObject, "Create FloatingIslands golden rays");
            particleObject.transform.SetParent(parent, true);
            particleObject.transform.position = boardCenter + Vector3.down * 8f;

            ParticleSystem particles = particleObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 8f;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.55f, 0.08f, 0.92f),
                new Color(1f, 0.9f, 0.34f, 0.78f));
            main.maxParticles = 700;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 62f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(boardExtents.x * 2f, 0.6f, boardExtents.y * 2f);

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(1.1f, 2.1f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.43f, 0.04f), 0f),
                    new GradientColorKey(new Color(1f, 0.88f, 0.36f), 0.62f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.85f, 0.18f),
                    new GradientAlphaKey(0.55f, 0.85f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.12f;
            renderer.lengthScale = 1.4f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;
        }

        private static ParticleSystem CreateJumpWindPrefab(Material material)
        {
            GameObject root = new GameObject("Floating_Islands_Jump_Wind");
            ParticleSystem particles = root.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.42f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 3.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.72f, 0.22f, 1f),
                new Color(0.82f, 0.96f, 1f, 0.9f));
            main.maxParticles = 32;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 0.08f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.86f, 0.38f), 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.8f, 0.3f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, JumpWindPrefabPath);
            Object.DestroyImmediate(root);
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
        }

        private static Material CreateLitMaterial(string path, Shader shader, Color baseColor,
            Color emissionColor)
        {
            Material material = LoadOrCreateMaterial(path, shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.78f);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", emissionColor);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateParticleMaterial(string path, Shader shader, Color color)
        {
            Material material = LoadOrCreateMaterial(path, shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", color * 1.5f);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material LoadOrCreateMaterial(string path, Shader shader)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Vector3 GetBoardCenter(TileGridNetworked tileGrid)
        {
            if (tileGrid == null) return Vector3.zero;
            TileController[] tiles = tileGrid.GetComponentsInChildren<TileController>(true);
            if (tiles.Length == 0) return tileGrid.transform.position;

            Vector3 center = Vector3.zero;
            int count = 0;
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] == null) continue;
                center += tiles[i].transform.position;
                count++;
            }
            return count > 0 ? center / count : tileGrid.transform.position;
        }

        private static Renderer[] FindStadiumRings()
        {
            Renderer[] renderers = Object.FindObjectsByType<Renderer>();
            List<Renderer> rings = new List<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].name.Contains("Stadium_Ring"))
                    rings.Add(renderers[i]);
            }
            return rings.ToArray();
        }

        private static Light FindDirectionalLight()
        {
            Light[] lights = Object.FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                    return lights[i];
            }
            return null;
        }

        private static void SetArrayElement(SerializedObject serializedObject, string propertyName,
            int index, Object value)
        {
            SerializedProperty array = serializedObject.FindProperty(propertyName);
            if (array == null || !array.isArray)
            {
                Debug.LogError("No se encontró el arreglo serializado '" + propertyName + "'.");
                return;
            }

            if (array.arraySize <= index) array.arraySize = index + 1;
            array.GetArrayElementAtIndex(index).objectReferenceValue = value;
        }

        private static Transform FindOrCreateChild(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null) return child;
            GameObject childObject = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(childObject, "Create FloatingIslands map container");
            childObject.transform.SetParent(parent, false);
            return childObject.transform;
        }

        private static void ReplaceChild(Transform parent, string childName)
        {
            Transform existing = parent.Find(childName);
            if (existing != null)
                Undo.DestroyObjectImmediate(existing.gameObject);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(path))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
