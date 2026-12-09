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
    public static class ColorFunAcidMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string PrefabsFolder = "Assets/Prefabs/Maps";
        private const string AcidThemePath = ThemesFolder + "/Acid.asset";
        private const string PuddleMaterialPath = MaterialsFolder + "/Acid_Puddle.mat";
        private const string BubbleMaterialPath = MaterialsFolder + "/Acid_Bubbles.mat";
        private const string PuddlePrefabPath = PrefabsFolder + "/Acid_Puddle.prefab";

        [MenuItem("ColorFun/Maps/Build Map 03 - Acid")]
        public static void BuildAcidMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa Acid debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar AcidMapMechanic.");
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
                Debug.LogError("No se encontró un shader URP Unlit para las partículas ácidas.");
                return;
            }

            MapThemeData acidTheme = CreateAcidTheme(litShader);
            Material puddleMaterial = CreatePuddleMaterial(litShader);
            Material bubbleMaterial = CreateParticleMaterial(
                BubbleMaterialPath, particleShader, new Color(0.35f, 1f, 0.08f, 1f));
            ParticleSystem puddlePrefab = CreatePuddlePrefab(puddleMaterial, bubbleMaterial);
            if (puddlePrefab == null) return;

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform acidRoot = FindOrCreateChild(variantsRoot, "Map_03_Acid");
            acidRoot.localPosition = Vector3.zero;
            acidRoot.localRotation = Quaternion.identity;
            acidRoot.localScale = Vector3.one;
            ReplaceChild(acidRoot, "Acid_Bubbles_Arena");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            BuildArenaBubbleSystem(acidRoot, bubbleMaterial, boardExtents);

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

            AcidMapMechanic acidMechanic = gameManager.GetComponent<AcidMapMechanic>();
            if (acidMechanic == null)
                acidMechanic = Undo.AddComponent<AcidMapMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 2, acidTheme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 2, acidRoot.gameObject);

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

            SerializedObject mechanicData = new SerializedObject(acidMechanic);
            mechanicData.FindProperty("acidPuddlePrefab").objectReferenceValue = puddlePrefab;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty acidMechanicReference = gameManagerData.FindProperty("acidMapMechanic");
            if (acidMechanicReference != null)
                acidMechanicReference.objectReferenceValue = acidMechanic;
            gameManagerData.ApplyModifiedProperties();

            acidRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(acidTheme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(acidMechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = acidRoot.gameObject;
            Debug.Log("Mapa 03 - Acid creado y conectado en Gameplay_Managers. Revisa sus componentes en el Inspector.", acidRoot.gameObject);
        }

        private static MapThemeData CreateAcidTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(AcidThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, AcidThemePath);
            }

            theme.mapName = "Laboratorio de Ácido";
            theme.specialMechanic = MapMechanicType.Acid;
            theme.skyColor = new Color(0.08f, 0.19f, 0.055f);
            theme.fogColor = new Color(0.025f, 0.075f, 0.018f);
            theme.fogDensity = 0.018f;
            theme.directionalLightColor = new Color(0.58f, 0.92f, 0.36f);
            theme.directionalLightIntensity = 1.35f;
            theme.stadiumRingColor = new Color(0.34f, 1f, 0.035f, 1f);
            theme.gravityMultiplier = 1f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/Acid_Environment.mat", litShader,
                new Color(0.08f, 0.17f, 0.035f), new Color(0.08f, 0.36f, 0.02f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/Acid_Hazard.mat", litShader,
                new Color(0.025f, 0.09f, 0.012f), new Color(0.15f, 0.65f, 0.025f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/Acid_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 1.25f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.75f);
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
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.82f);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", emissionColor);
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreatePuddleMaterial(Shader shader)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(PuddleMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, PuddleMaterialPath);
            }

            material.shader = shader;
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_BaseColor", new Color(0.3f, 0.95f, 0.035f, 0.68f));
            material.SetColor("_EmissionColor", new Color(0.12f, 1.6f, 0.015f, 1f));
            material.SetFloat("_Smoothness", 0.9f);
            material.EnableKeyword("_EMISSION");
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

        private static ParticleSystem CreatePuddlePrefab(Material puddleMaterial,
            Material bubbleMaterial)
        {
            GameObject puddleRoot = new GameObject("Acid_Puddle");
            ParticleSystem bubbles = puddleRoot.AddComponent<ParticleSystem>();
            ConfigurePuddleBubbles(bubbles, bubbleMaterial);

            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = "Acid_PuddleSurface";
            cylinder.transform.SetParent(puddleRoot.transform, false);
            cylinder.transform.localPosition = new Vector3(0f, 0.018f, 0f);
            cylinder.transform.localScale = new Vector3(3.35f, 0.025f, 3.35f);
            Collider puddleCollider = cylinder.GetComponent<Collider>();
            if (puddleCollider != null) Object.DestroyImmediate(puddleCollider);
            cylinder.GetComponent<Renderer>().sharedMaterial = puddleMaterial;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(puddleRoot, PuddlePrefabPath);
            Object.DestroyImmediate(puddleRoot);
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
        }

        private static void ConfigurePuddleBubbles(ParticleSystem particles, Material material)
        {
            ParticleSystem.MainModule main = particles.main;
            main.duration = 2.5f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.38f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.12f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.36f, 1f, 0.08f, 0.95f),
                new Color(0.82f, 1f, 0.24f, 0.9f));
            main.maxParticles = 24;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 6f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.25f;
            shape.position = new Vector3(0f, 0.04f, 0f);

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = new ParticleSystem.MinMaxCurve(0.18f, 0.52f);

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient bubbleGradient = new Gradient();
            bubbleGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.34f, 1f, 0.055f), 0f),
                    new GradientColorKey(new Color(0.78f, 1f, 0.18f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.95f, 0.15f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = bubbleGradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
        }

        private static void BuildArenaBubbleSystem(Transform parent, Material material,
            Vector2 boardExtents)
        {
            GameObject bubblesObject = new GameObject("Acid_Bubbles_Arena");
            Undo.RegisterCreatedObjectUndo(bubblesObject, "Build arena acid bubbles");
            bubblesObject.transform.SetParent(parent, false);
            bubblesObject.transform.localPosition = new Vector3(0f, -2.4f, 0f);

            ParticleSystem particles = bubblesObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 5f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.03f, 0.14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.16f, 0.85f, 0.025f, 0.82f),
                new Color(0.78f, 1f, 0.08f, 0.95f));
            main.maxParticles = 500;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 48f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3((boardExtents.x + 2f) * 2f, 0.1f, (boardExtents.y + 2f) * 2f);

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.75f, 1.7f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.22f;
            noise.frequency = 0.45f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient acidGradient = new Gradient();
            acidGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.18f, 0.92f, 0.025f), 0f),
                    new GradientColorKey(new Color(0.75f, 1f, 0.04f), 0.78f),
                    new GradientColorKey(new Color(0.3f, 0.8f, 0.015f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.88f, 0.1f),
                    new GradientAlphaKey(0.78f, 0.76f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = acidGradient;

            ParticleSystem.SizeOverLifetimeModule size = particles.sizeOverLifetime;
            size.enabled = true;
            AnimationCurve popCurve = new AnimationCurve(
                new Keyframe(0f, 0.35f),
                new Keyframe(0.72f, 1f),
                new Keyframe(0.9f, 0.92f),
                new Keyframe(1f, 0.05f));
            size.size = new ParticleSystem.MinMaxCurve(1f, popCurve);

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create acid map container");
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
