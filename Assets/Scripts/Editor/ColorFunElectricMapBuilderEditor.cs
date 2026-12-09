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
    public static class ColorFunElectricMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string PrefabsFolder = "Assets/Prefabs/Maps";
        private const string ElectricThemePath = ThemesFolder + "/Electric.asset";
        private const string ArcMaterialPath = MaterialsFolder + "/Electric_Arc.mat";
        private const string SparkMaterialPath = MaterialsFolder + "/Electric_Sparks.mat";
        private const string ShockSparkPrefabPath = PrefabsFolder + "/Electric_Shock_Sparks.prefab";

        [MenuItem("ColorFun/Maps/Build Map 04 - Electric")]
        public static void BuildElectricMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa Electric debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar ElectricMapMechanic.");
                return;
            }

            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder(ThemesFolder);
            EnsureFolder("Assets/Materials");
            EnsureFolder(MaterialsFolder);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(PrefabsFolder);

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (litShader == null || unlitShader == null)
            {
                Debug.LogError("No se encontraron los shaders Lit/Unlit de Universal Render Pipeline.");
                return;
            }

            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleShader == null) particleShader = unlitShader;

            MapThemeData electricTheme = CreateElectricTheme(litShader);
            Material arcMaterial = CreateEmissionMaterial(
                ArcMaterialPath, unlitShader, new Color(0.12f, 0.72f, 1f, 1f) * 2.5f);
            Material sparkMaterial = CreateParticleMaterial(
                SparkMaterialPath, particleShader, new Color(0.18f, 0.78f, 1f, 1f));
            ParticleSystem shockSparkPrefab = CreateShockSparkPrefab(sparkMaterial);
            if (shockSparkPrefab == null) return;

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform electricRoot = FindOrCreateChild(variantsRoot, "Map_04_Electric");
            electricRoot.localPosition = Vector3.zero;
            electricRoot.localRotation = Quaternion.identity;
            electricRoot.localScale = Vector3.one;
            ReplaceChild(electricRoot, "Electric_Edge_Sparks");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            BuildEdgeSparkSystems(electricRoot, sparkMaterial, boardExtents);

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

            ElectricMapMechanic electricMechanic = gameManager.GetComponent<ElectricMapMechanic>();
            if (electricMechanic == null)
                electricMechanic = Undo.AddComponent<ElectricMapMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 3, electricTheme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 3, electricRoot.gameObject);

            Light directionalLight = FindDirectionalLight();
            if (directionalLight != null)
                managerData.FindProperty("directionalLight").objectReferenceValue = directionalLight;

            Renderer[] rings = FindStadiumRings();
            SerializedProperty ringArray = managerData.FindProperty("stadiumRingRenderers");
            ringArray.arraySize = rings.Length;
            for (int i = 0; i < rings.Length; i++)
                ringArray.GetArrayElementAtIndex(i).objectReferenceValue = rings[i];

            GameObject hazard = GameObject.Find("HazardPit");
            if (hazard != null)
            {
                Renderer hazardRenderer = hazard.GetComponent<Renderer>();
                if (hazardRenderer != null)
                    managerData.FindProperty("hazardPitRenderer").objectReferenceValue = hazardRenderer;
            }

            managerData.ApplyModifiedProperties();

            SerializedObject mechanicData = new SerializedObject(electricMechanic);
            mechanicData.FindProperty("electricArcMaterial").objectReferenceValue = arcMaterial;
            mechanicData.FindProperty("shockSparkPrefab").objectReferenceValue = shockSparkPrefab;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty electricMechanicReference = gameManagerData.FindProperty("electricMapMechanic");
            if (electricMechanicReference != null)
                electricMechanicReference.objectReferenceValue = electricMechanic;
            gameManagerData.ApplyModifiedProperties();

            electricRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(electricTheme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(electricMechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = electricRoot.gameObject;
            Debug.Log("Mapa 04 - Electric creado y conectado en Gameplay_Managers. Revisa sus componentes en el Inspector.", electricRoot.gameObject);
        }

        private static MapThemeData CreateElectricTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(ElectricThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, ElectricThemePath);
            }

            theme.mapName = "Malla Electrificada";
            theme.specialMechanic = MapMechanicType.ElectricMesh;
            theme.skyColor = new Color(0.025f, 0.075f, 0.22f);
            theme.fogColor = new Color(0.008f, 0.018f, 0.065f);
            theme.fogDensity = 0.015f;
            theme.directionalLightColor = new Color(0.18f, 0.48f, 1f);
            theme.directionalLightIntensity = 1.65f;
            theme.stadiumRingColor = new Color(0.08f, 0.46f, 1f, 1f);
            theme.gravityMultiplier = 1f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/Electric_Environment.mat", litShader,
                new Color(0.025f, 0.04f, 0.13f), new Color(0.025f, 0.1f, 0.48f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/Electric_Hazard.mat", litShader,
                new Color(0.01f, 0.018f, 0.07f), new Color(0.015f, 0.1f, 0.5f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/Electric_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 0.8f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.62f);
                theme.skyboxMaterial = skybox;
                EditorUtility.SetDirty(skybox);
            }

            EditorUtility.SetDirty(theme);
            return theme;
        }

        private static Material CreateLitMaterial(string path, Shader shader, Color baseColor,
            Color emissionColor)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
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

        private static Material CreateEmissionMaterial(string path, Shader shader, Color color)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", color);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateParticleMaterial(string path, Shader shader, Color color)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static ParticleSystem CreateShockSparkPrefab(Material material)
        {
            GameObject sparkRoot = new GameObject("Electric_Shock_Sparks");
            ParticleSystem particles = sparkRoot.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.52f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.095f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.2f, 0.72f, 1f, 1f),
                new Color(0.82f, 0.96f, 1f, 1f));
            main.maxParticles = 48;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 20) });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.18f;
            noise.frequency = 4f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.45f, 0.86f, 1f), 0f),
                    new GradientColorKey(Color.white, 0.3f),
                    new GradientColorKey(new Color(0.12f, 0.42f, 1f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.95f, 0.35f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(sparkRoot, ShockSparkPrefabPath);
            Object.DestroyImmediate(sparkRoot);
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
        }

        private static void BuildEdgeSparkSystems(Transform electricRoot, Material material,
            Vector2 boardExtents)
        {
            GameObject edgeRoot = new GameObject("Electric_Edge_Sparks");
            Undo.RegisterCreatedObjectUndo(edgeRoot, "Build electric edge sparks");
            edgeRoot.transform.SetParent(electricRoot, false);

            float x = Mathf.Max(1f, boardExtents.x - 0.35f);
            float z = Mathf.Max(1f, boardExtents.y - 0.35f);
            CreateEdgeEmitter(edgeRoot.transform, "Electric_Edge_East",
                new Vector3(x, 0.2f, 0f), new Vector3(0.18f, 0.14f, z * 2f), material);
            CreateEdgeEmitter(edgeRoot.transform, "Electric_Edge_West",
                new Vector3(-x, 0.2f, 0f), new Vector3(0.18f, 0.14f, z * 2f), material);
            CreateEdgeEmitter(edgeRoot.transform, "Electric_Edge_North",
                new Vector3(0f, 0.2f, z), new Vector3(x * 2f, 0.14f, 0.18f), material);
            CreateEdgeEmitter(edgeRoot.transform, "Electric_Edge_South",
                new Vector3(0f, 0.2f, -z), new Vector3(x * 2f, 0.14f, 0.18f), material);
        }

        private static void CreateEdgeEmitter(Transform parent, string name, Vector3 position,
            Vector3 shapeSize, Material material)
        {
            GameObject edgeObject = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(edgeObject, "Create electric edge emitter");
            edgeObject.transform.SetParent(parent, false);
            edgeObject.transform.localPosition = position;

            ParticleSystem particles = edgeObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 2f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 1.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.075f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.12f, 0.5f, 1f, 0.95f),
                new Color(0.8f, 0.96f, 1f, 1f));
            main.maxParticles = 180;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 24f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = shapeSize;

            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.24f;
            noise.frequency = 5f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.1f, 0.4f, 1f), 0f),
                    new GradientColorKey(new Color(0.75f, 0.96f, 1f), 0.45f),
                    new GradientColorKey(new Color(0.15f, 0.6f, 1f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.95f, 0.12f),
                    new GradientAlphaKey(0.7f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
        }

        private static Renderer[] FindStadiumRings()
        {
            Renderer[] allRenderers = Object.FindObjectsByType<Renderer>();
            System.Collections.Generic.List<Renderer> rings =
                new System.Collections.Generic.List<Renderer>();
            for (int i = 0; i < allRenderers.Length; i++)
            {
                if (allRenderers[i] != null && allRenderers[i].name.Contains("Stadium_Ring"))
                    rings.Add(allRenderers[i]);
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create electric map container");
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
