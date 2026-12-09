using System.IO;
using System.Collections.Generic;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Maps;
using ColorFun.Networking;

namespace ColorFun.Editor
{
    public static class ColorFunIceMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string PrefabsFolder = "Assets/Prefabs/Maps";
        private const string IceThemePath = ThemesFolder + "/Ice.asset";
        private const string SnowMaterialPath = MaterialsFolder + "/Ice_Snow.mat";
        private const string FrostMaterialPath = MaterialsFolder + "/Ice_RunFrost.mat";
        private const string RunFrostPrefabPath = PrefabsFolder + "/Ice_RunFrost.prefab";

        [MenuItem("ColorFun/Maps/Build Map 02 - Ice")]
        public static void BuildIceMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa Ice debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar IceMapMechanic.");
                return;
            }

            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder(ThemesFolder);
            EnsureFolder("Assets/Materials");
            EnsureFolder(MaterialsFolder);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(PrefabsFolder);

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null)
            {
                Debug.LogError("No se encontró Universal Render Pipeline/Lit.");
                return;
            }

            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleShader == null)
                particleShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (particleShader == null)
            {
                Debug.LogError("No se encontró un shader URP Unlit para las partículas de nieve.");
                return;
            }

            MapThemeData iceTheme = CreateIceTheme(litShader);
            Material snowMaterial = CreateParticleMaterial(
                SnowMaterialPath, particleShader, new Color(0.82f, 0.94f, 1f, 0.9f));
            Material frostMaterial = CreateParticleMaterial(
                FrostMaterialPath, particleShader, new Color(0.55f, 0.88f, 1f, 0.85f));
            ParticleSystem frostPrefab = CreateRunFrostPrefab(frostMaterial);
            if (frostPrefab == null) return;

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform iceRoot = FindOrCreateChild(variantsRoot, "Map_02_Ice");
            iceRoot.localPosition = Vector3.zero;
            iceRoot.localRotation = Quaternion.identity;
            iceRoot.localScale = Vector3.one;
            ReplaceChild(iceRoot, "Ice_Snowfall");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            BuildSnowfallSystem(iceRoot, snowMaterial, boardExtents);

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

            IceMapMechanic iceMechanic = gameManager.GetComponent<IceMapMechanic>();
            if (iceMechanic == null)
                iceMechanic = Undo.AddComponent<IceMapMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 1, iceTheme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 1, iceRoot.gameObject);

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

            SerializedObject mechanicData = new SerializedObject(iceMechanic);
            mechanicData.FindProperty("runningFrostPrefab").objectReferenceValue = frostPrefab;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            gameManagerData.ApplyModifiedProperties();

            iceRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(iceTheme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(iceMechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = iceRoot.gameObject;
            Debug.Log("Mapa 02 - Ice creado y conectado en Gameplay_Managers. Revisa sus componentes en el Inspector.", iceRoot.gameObject);
        }

        private static MapThemeData CreateIceTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(IceThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, IceThemePath);
            }

            theme.mapName = "Glaciar Ártico";
            theme.specialMechanic = MapMechanicType.Ice;
            theme.skyColor = new Color(0.56f, 0.79f, 0.96f);
            theme.fogColor = new Color(0.64f, 0.84f, 0.96f);
            theme.fogDensity = 0.008f;
            theme.directionalLightColor = new Color(0.78f, 0.9f, 1f);
            theme.directionalLightIntensity = 1.35f;
            theme.stadiumRingColor = new Color(0.06f, 0.85f, 1f, 1f);
            theme.gravityMultiplier = 0.95f;
            theme.frictionMultiplier = 0.18f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/Ice_Environment.mat", litShader,
                new Color(0.28f, 0.52f, 0.66f), new Color(0.035f, 0.2f, 0.3f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/Ice_Hazard.mat", litShader,
                new Color(0.06f, 0.16f, 0.24f), new Color(0.025f, 0.22f, 0.35f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/Ice_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 0.9f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 1.1f);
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
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.92f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.08f);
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

        private static void BuildSnowfallSystem(Transform parent, Material material, Vector2 boardExtents)
        {
            GameObject snowObject = new GameObject("Ice_Snowfall");
            Undo.RegisterCreatedObjectUndo(snowObject, "Build ice snowfall");
            snowObject.transform.SetParent(parent, false);
            snowObject.transform.localPosition = new Vector3(0f, 10.5f, 0f);

            ParticleSystem particles = snowObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 8f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8.5f, 10.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.78f, 0.92f, 1f, 0.8f),
                new Color(1f, 1f, 1f, 1f));
            main.maxParticles = 900;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 72f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3((boardExtents.x + 3f) * 2f, 0.1f, (boardExtents.y + 3f) * 2f);

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            velocity.y = new ParticleSystem.MinMaxCurve(-1.35f, -0.95f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient snowGradient = new Gradient();
            snowGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.78f, 0.91f, 1f), 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.85f, 0.12f),
                    new GradientAlphaKey(0.78f, 0.8f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = snowGradient;

            ParticleSystemRenderer renderer = snowObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
        }

        private static ParticleSystem CreateRunFrostPrefab(Material material)
        {
            GameObject frostObject = new GameObject("Ice_RunFrost");
            ParticleSystem particles = frostObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.32f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.09f);
            main.startColor = new Color(0.65f, 0.9f, 1f, 0.85f);
            main.maxParticles = 16;
            main.stopAction = ParticleSystemStopAction.Destroy;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 5, 8) });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.08f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient frostGradient = new Gradient();
            frostGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.62f, 0.9f, 1f), 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.75f, 0f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = frostGradient;

            ParticleSystemRenderer renderer = frostObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(frostObject, RunFrostPrefabPath);
            Object.DestroyImmediate(frostObject);
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
        }

        private static Renderer[] FindStadiumRings()
        {
            Renderer[] allRenderers = Object.FindObjectsByType<Renderer>();
            List<Renderer> rings = new List<Renderer>();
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create ice map container");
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
