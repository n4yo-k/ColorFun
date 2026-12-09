using System.IO;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Maps;
using ColorFun.Networking;

namespace ColorFun.Editor
{
    public static class ColorFunLavaMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string PrefabsFolder = "Assets/Prefabs/Maps";
        private const string LavaThemePath = ThemesFolder + "/Lava.asset";
        private const string MagmaMaterialPath = MaterialsFolder + "/Lava_MagmaFloor.mat";
        private const string EmberMaterialPath = MaterialsFolder + "/Lava_Embers.mat";
        private const string SmokePrefabPath = PrefabsFolder + "/Lava_BurnSmoke.prefab";

        [MenuItem("ColorFun/Maps/Build Map 01 - Lava")]
        public static void BuildLavaMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa Lava debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar LavaMapMechanic.");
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
                Debug.LogError("No se encontró un shader URP Unlit para las partículas de Lava.");
                return;
            }

            MapThemeData lavaTheme = CreateLavaTheme(litShader);
            Material magmaMaterial = CreateMagmaMaterial(litShader);
            Material emberMaterial = CreateParticleMaterial(particleShader, "Lava Embers", new Color(1f, 0.46f, 0.08f, 1f));
            Material smokeMaterial = CreateParticleMaterial(particleShader, "Lava Burn Smoke", new Color(0.26f, 0.23f, 0.21f, 0.82f));
            ParticleSystem smokePrefab = CreateSmokePrefab(smokeMaterial);
            if (smokePrefab == null) return;

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform lavaRoot = FindOrCreateChild(variantsRoot, "Map_01_Lava");
            lavaRoot.localPosition = Vector3.zero;
            lavaRoot.localRotation = Quaternion.identity;
            lavaRoot.localScale = Vector3.one;
            ReplaceChild(lavaRoot, "Lava_Embers");
            ReplaceChild(lavaRoot, "Magma_AbyssFloor");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            BuildEmberSystem(lavaRoot, emberMaterial, boardExtents);
            Renderer magmaRenderer = BuildMagmaFloor(lavaRoot, magmaMaterial, boardExtents);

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

            LavaMapMechanic lavaMechanic = gameManager.GetComponent<LavaMapMechanic>();
            if (lavaMechanic == null)
                lavaMechanic = Undo.AddComponent<LavaMapMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 0, lavaTheme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 0, lavaRoot.gameObject);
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

            SerializedObject mechanicData = new SerializedObject(lavaMechanic);
            mechanicData.FindProperty("magmaFloorRenderer").objectReferenceValue = magmaRenderer;
            mechanicData.FindProperty("burnSmokePrefab").objectReferenceValue = smokePrefab;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty lavaMechanicReference = gameManagerData.FindProperty("lavaMapMechanic");
            if (lavaMechanicReference != null)
                lavaMechanicReference.objectReferenceValue = lavaMechanic;
            gameManagerData.ApplyModifiedProperties();

            lavaRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(lavaTheme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(lavaMechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = lavaRoot.gameObject;
            Debug.Log("Mapa 01 - Lava creado y conectado en Gameplay_Managers. Revisa sus componentes en el Inspector.", lavaRoot.gameObject);
        }

        private static MapThemeData CreateLavaTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(LavaThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, LavaThemePath);
            }

            theme.mapName = "Volcán de Lava";
            theme.specialMechanic = MapMechanicType.Lava;
            theme.skyColor = new Color(0.28f, 0.08f, 0.09f);
            theme.fogColor = new Color(0.16f, 0.035f, 0.025f);
            theme.fogDensity = 0.012f;
            theme.directionalLightColor = new Color(1f, 0.42f, 0.2f);
            theme.directionalLightIntensity = 1.45f;
            theme.stadiumRingColor = new Color(1f, 0.18f, 0.035f, 1f);
            theme.gravityMultiplier = 1f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateMaterial(
                MaterialsFolder + "/Lava_Environment.mat", litShader,
                new Color(0.18f, 0.055f, 0.035f), new Color(1f, 0.12f, 0.015f) * 1.2f);
            theme.hazardMaterial = CreateMaterial(
                MaterialsFolder + "/Lava_Hazard.mat", litShader,
                new Color(0.12f, 0.025f, 0.015f), new Color(1f, 0.16f, 0.015f) * 0.5f);

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/Lava_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 1.15f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.7f);
                theme.skyboxMaterial = skybox;
                EditorUtility.SetDirty(skybox);
            }

            EditorUtility.SetDirty(theme);
            return theme;
        }

        private static Material CreateMaterial(string path, Shader shader, Color baseColor,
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
            else if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", emissionColor);
                material.EnableKeyword("_EMISSION");
            }
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.82f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateMagmaMaterial(Shader shader)
        {
            Material material = CreateMaterial(
                MagmaMaterialPath, shader,
                new Color(0.16f, 0.018f, 0.004f, 1f),
                new Color(3.2f, 0.11f, 0.008f, 1f));
            material.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateParticleMaterial(Shader shader, string name, Color color)
        {
            string path = MaterialsFolder + "/" + name.Replace(" ", "_") + ".mat";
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

        private static ParticleSystem CreateSmokePrefab(Material material)
        {
            GameObject smokeObject = new GameObject("Lava_BurnSmoke");
            ParticleSystem particles = smokeObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.45f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.5f);
            main.startColor = new Color(0.32f, 0.28f, 0.25f, 0.85f);
            main.maxParticles = 24;
            main.stopAction = ParticleSystemStopAction.Destroy;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 12, 16) });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 22f;
            shape.radius = 0.12f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient smokeGradient = new Gradient();
            smokeGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.42f, 0.32f, 0.25f), 0f),
                    new GradientColorKey(new Color(0.2f, 0.19f, 0.18f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.8f, 0f),
                    new GradientAlphaKey(0.45f, 0.45f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = smokeGradient;

            ParticleSystemRenderer renderer = smokeObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(smokeObject, SmokePrefabPath);
            Object.DestroyImmediate(smokeObject);
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
        }

        private static void BuildEmberSystem(Transform parent, Material material, Vector2 boardExtents)
        {
            GameObject emitterObject = new GameObject("Lava_Embers");
            Undo.RegisterCreatedObjectUndo(emitterObject, "Build lava embers");
            emitterObject.transform.SetParent(parent, false);
            emitterObject.transform.localPosition = new Vector3(0f, -2.5f, 0f);

            ParticleSystem particles = emitterObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 5f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.16f, 0.015f),
                new Color(1f, 0.78f, 0.18f));
            main.maxParticles = 550;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 110f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3((boardExtents.x + 2f) * 2f, 0.1f, (boardExtents.y + 2f) * 2f);

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient emberGradient = new Gradient();
            emberGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.9f, 0.35f), 0f),
                    new GradientColorKey(new Color(1f, 0.32f, 0.025f), 0.55f),
                    new GradientColorKey(new Color(0.35f, 0.045f, 0.008f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.75f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = emberGradient;

            ParticleSystemRenderer renderer = emitterObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
        }

        private static Renderer BuildMagmaFloor(Transform parent, Material material, Vector2 boardExtents)
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Undo.RegisterCreatedObjectUndo(floor, "Build lava abyss floor");
            floor.name = "Magma_AbyssFloor";
            floor.transform.SetParent(parent, false);
            floor.transform.localPosition = new Vector3(0f, -18f, 0f);
            floor.transform.localScale = new Vector3(
                (boardExtents.x + 10f) * 2f / 10f,
                1f,
                (boardExtents.y + 10f) * 2f / 10f);
            floor.GetComponent<Renderer>().sharedMaterial = material;
            Collider floorCollider = floor.GetComponent<Collider>();
            if (floorCollider != null) Undo.DestroyObjectImmediate(floorCollider);
            return floor.GetComponent<Renderer>();
        }

        private static Renderer[] FindStadiumRings()
        {
            Renderer[] allRenderers = Object.FindObjectsByType<Renderer>();
            System.Collections.Generic.List<Renderer> rings = new System.Collections.Generic.List<Renderer>();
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create lava map container");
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
