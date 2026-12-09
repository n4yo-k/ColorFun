using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Fusion;
using ColorFun.Maps;
using ColorFun.Networking;

namespace ColorFun.Editor
{
    public static class ColorFunMapSetupEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";

        private struct MapPreset
        {
            public string name;
            public MapMechanicType mechanic;
            public Color sky;
            public Color fog;
            public Color light;
            public Color ring;
            public float lightIntensity;
            public float fogDensity;
            public float gravity;
            public float friction;

            public MapPreset(string name, MapMechanicType mechanic, Color sky, Color fog,
                Color light, Color ring, float lightIntensity, float fogDensity, float gravity,
                float friction)
            {
                this.name = name;
                this.mechanic = mechanic;
                this.sky = sky;
                this.fog = fog;
                this.light = light;
                this.ring = ring;
                this.lightIntensity = lightIntensity;
                this.fogDensity = fogDensity;
                this.gravity = gravity;
                this.friction = friction;
            }
        }

        private static readonly MapPreset[] Presets =
        {
            new MapPreset("Lava", MapMechanicType.Lava,
                new Color(0.28f, 0.08f, 0.09f), new Color(0.16f, 0.035f, 0.025f),
                new Color(1f, 0.52f, 0.28f), new Color(1f, 0.24f, 0.06f), 1.45f, 0.012f, 1f, 1f),
            new MapPreset("Ice", MapMechanicType.Ice,
                new Color(0.16f, 0.36f, 0.62f), new Color(0.08f, 0.22f, 0.42f),
                new Color(0.64f, 0.84f, 1f), new Color(0.18f, 0.78f, 1f), 1.3f, 0.009f, 0.95f, 0.18f),
            new MapPreset("Acid", MapMechanicType.Acid,
                new Color(0.14f, 0.32f, 0.12f), new Color(0.035f, 0.16f, 0.045f),
                new Color(0.72f, 1f, 0.46f), new Color(0.3f, 1f, 0.08f), 1.35f, 0.014f, 0.95f, 0.72f),
            new MapPreset("ElectricMesh", MapMechanicType.ElectricMesh,
                new Color(0.08f, 0.16f, 0.38f), new Color(0.025f, 0.06f, 0.2f),
                new Color(0.5f, 0.72f, 1f), new Color(0.12f, 0.48f, 1f), 1.5f, 0.01f, 1.05f, 0.9f),
            new MapPreset("Trampoline", MapMechanicType.Trampoline,
                new Color(0.38f, 0.2f, 0.48f), new Color(0.17f, 0.065f, 0.25f),
                new Color(1f, 0.68f, 0.84f), new Color(1f, 0.24f, 0.68f), 1.4f, 0.011f, 0.9f, 1f),
            new MapPreset("AbyssGravity", MapMechanicType.AbyssGravity,
                new Color(0.06f, 0.08f, 0.2f), new Color(0.01f, 0.015f, 0.055f),
                new Color(0.48f, 0.52f, 0.9f), new Color(0.36f, 0.28f, 1f), 1.2f, 0.018f, 1.5f, 0.85f),
            new MapPreset("CyberSweepers", MapMechanicType.CyberSweepers,
                new Color(0.07f, 0.3f, 0.34f), new Color(0.015f, 0.12f, 0.16f),
                new Color(0.44f, 0.96f, 0.94f), new Color(0.05f, 1f, 0.82f), 1.45f, 0.012f, 1f, 1.15f),
            new MapPreset("WindStorm", MapMechanicType.WindStorm,
                new Color(0.28f, 0.34f, 0.48f), new Color(0.1f, 0.13f, 0.22f),
                new Color(0.78f, 0.86f, 1f), new Color(0.36f, 0.62f, 1f), 1.25f, 0.016f, 1.15f, 0.78f),
            new MapPreset("NeonDisco", MapMechanicType.NeonDisco,
                new Color(0.3f, 0.06f, 0.38f), new Color(0.08f, 0.015f, 0.14f),
                new Color(1f, 0.56f, 0.9f), new Color(1f, 0.08f, 0.62f), 1.55f, 0.01f, 1f, 0.95f),
            new MapPreset("FloatingIslands", MapMechanicType.FloatingIslands,
                new Color(0.12f, 0.36f, 0.34f), new Color(0.035f, 0.16f, 0.17f),
                new Color(0.7f, 1f, 0.84f), new Color(0.16f, 1f, 0.62f), 1.35f, 0.012f, 0.75f, 0.7f)
        };

        [MenuItem("ColorFun/Maps/Setup 10 Sample Maps")]
        public static void SetupSampleMaps()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("La configuración de mapas debe ejecutarse fuera de Play Mode.");
                return;
            }

            GameManagerNetworked gameManager =
                Object.FindAnyObjectByType<GameManagerNetworked>();
            if (gameManager == null)
            {
                Debug.LogError("SampleScene debe contener un GameManagerNetworked activo.");
                return;
            }

            if (gameManager.GetComponent<NetworkObject>() == null)
            {
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar MapManager.");
                return;
            }

            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder(ThemesFolder);
            EnsureFolder("Assets/Materials");
            EnsureFolder(MaterialsFolder);

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null) litShader = Shader.Find("Standard");
            if (litShader == null)
            {
                Debug.LogError("No se encontró un shader Lit para generar materiales de mapas.");
                return;
            }

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            MapThemeData[] themes = new MapThemeData[Presets.Length];
            for (int i = 0; i < Presets.Length; i++)
                themes[i] = CreateThemeAsset(Presets[i], litShader, skyboxShader);

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            GameObject[] containers = new GameObject[Presets.Length];
            for (int i = 0; i < Presets.Length; i++)
            {
                Transform container = FindOrCreateChild(variantsRoot, $"Map_{i + 1:00}_{Presets[i].name}");
                containers[i] = container.gameObject;
                container.gameObject.SetActive(false);
            }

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

            SerializedObject managerData = new SerializedObject(mapManager);
            SetObjectArray(managerData, "mapThemes", themes);
            SetObjectArray(managerData, "mapEnvironmentContainers", containers);

            Light directionalLight = FindDirectionalLight();
            if (directionalLight != null)
                managerData.FindProperty("directionalLight").objectReferenceValue = directionalLight;

            GameObject hazard = GameObject.Find("HazardPit");
            if (hazard != null)
            {
                Renderer hazardRenderer = hazard.GetComponent<Renderer>();
                if (hazardRenderer != null)
                    managerData.FindProperty("hazardPitRenderer").objectReferenceValue = hazardRenderer;
            }

            managerData.ApplyModifiedProperties();
            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            gameManagerData.ApplyModifiedProperties();
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(gameManager);
            EditorUtility.SetDirty(audioManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("Listos 10 MapThemeData y sus contenedores. Añade obstáculos/VFX nativos dentro de cada Map_Environment_Containers/Map_*.");
        }

        private static MapThemeData CreateThemeAsset(MapPreset preset, Shader litShader, Shader skyboxShader)
        {
            string assetPath = $"{ThemesFolder}/{preset.name}.asset";
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(assetPath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, assetPath);
            }

            theme.mapName = preset.name;
            theme.specialMechanic = preset.mechanic;
            theme.skyColor = preset.sky;
            theme.fogColor = preset.fog;
            theme.fogDensity = preset.fogDensity;
            theme.directionalLightColor = preset.light;
            theme.directionalLightIntensity = preset.lightIntensity;
            theme.stadiumRingColor = preset.ring;
            theme.gravityMultiplier = preset.gravity;
            theme.frictionMultiplier = preset.friction;

            theme.environmentMaterial = CreateMaterial(
                $"{MaterialsFolder}/{preset.name}_Environment.mat", litShader,
                Color.Lerp(preset.ring, preset.fog, 0.35f), preset.ring * 1.35f);
            theme.hazardMaterial = CreateMaterial(
                $"{MaterialsFolder}/{preset.name}_Hazard.mat", litShader,
                Color.Lerp(preset.fog, Color.black, 0.35f), preset.ring * 0.45f);

            if (skyboxShader != null)
            {
                string skyboxPath = $"{MaterialsFolder}/{preset.name}_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }

                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", preset.sky);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", preset.fog);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 1.15f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.7f);
                theme.skyboxMaterial = skybox;
                EditorUtility.SetDirty(skybox);
            }
            else
            {
                theme.skyboxMaterial = null;
                Debug.LogWarning("No se encontró Skybox/Procedural; se usarán skyColor y fogColor como iluminación ambiental.");
            }

            EditorUtility.SetDirty(theme);
            return theme;
        }

        private static Material CreateMaterial(string path, Shader shader, Color baseColor, Color emissionColor)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.82f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.18f);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", emissionColor);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void SetObjectArray(SerializedObject serializedObject, string propertyName,
            Object[] values)
        {
            SerializedProperty array = serializedObject.FindProperty(propertyName);
            if (array == null || !array.isArray)
            {
                Debug.LogError($"No se encontró el arreglo serializado '{propertyName}'.");
                return;
            }

            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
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

        private static Transform FindOrCreateChild(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null) return child;

            GameObject childObject = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(childObject, "Create map environment container");
            childObject.transform.SetParent(parent, false);
            return childObject.transform;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            string name = System.IO.Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(path))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
