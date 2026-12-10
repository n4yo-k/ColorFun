using System.IO;
using System.Collections.Generic;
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
    public static class ColorFunTrampolineMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string PrefabsFolder = "Assets/Prefabs/Maps";
        private const string ThemePath = ThemesFolder + "/Trampoline.asset";
        private const string RingMaterialPath = MaterialsFolder + "/Trampoline_Ring.mat";
        private const string StarMaterialPath = MaterialsFolder + "/Trampoline_Stars.mat";
        private const string SpiralMaterialPath = MaterialsFolder + "/Trampoline_Spiral.mat";
        private const string BounceMaterialPath = MaterialsFolder + "/Trampoline_Bounce.mat";
        private const string SpiralPrefabPath = PrefabsFolder + "/Trampoline_Tile_Spiral.prefab";
        private const string BouncePrefabPath = PrefabsFolder + "/Trampoline_Bounce.prefab";

        [MenuItem("ColorFun/Maps/Build Map 05 - Trampoline")]
        public static void BuildTrampolineMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa Trampoline debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar TrampolineMapMechanic.");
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

            MapThemeData theme = CreateTheme(litShader);
            Material ringMaterial = CreateEmissionMaterial(
                RingMaterialPath, unlitShader, new Color(1f, 0.08f, 0.85f, 1f) * 2f);
            Material cyanRingMaterial = CreateEmissionMaterial(
                MaterialsFolder + "/Trampoline_Cyan_Ring.mat", unlitShader,
                new Color(0.06f, 0.82f, 1f, 1f) * 2f);
            Material starMaterial = CreateParticleMaterial(
                StarMaterialPath, particleShader, new Color(0.72f, 0.82f, 1f, 1f));
            Material spiralMaterial = CreateParticleMaterial(
                SpiralMaterialPath, particleShader, new Color(1f, 0.14f, 0.9f, 1f));
            Material bounceMaterial = CreateParticleMaterial(
                BounceMaterialPath, particleShader, new Color(0.12f, 0.88f, 1f, 1f));

            ParticleSystem spiralPrefab = CreateSpiralPrefab(spiralMaterial);
            ParticleSystem bouncePrefab = CreateBouncePrefab(bounceMaterial);
            if (spiralPrefab == null || bouncePrefab == null) return;

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform trampolineRoot = FindOrCreateChild(variantsRoot, "Map_05_Trampoline");
            trampolineRoot.localPosition = Vector3.zero;
            trampolineRoot.localRotation = Quaternion.identity;
            trampolineRoot.localScale = Vector3.one;
            ReplaceChild(trampolineRoot, "Cosmic_Stars");
            ReplaceChild(trampolineRoot, "Cosmic_Rings");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            BuildStarField(trampolineRoot, starMaterial, boardExtents);
            BuildCosmicRings(trampolineRoot, ringMaterial, cyanRingMaterial, boardExtents);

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

            TrampolineMapMechanic mechanic = gameManager.GetComponent<TrampolineMapMechanic>();
            if (mechanic == null)
                mechanic = Undo.AddComponent<TrampolineMapMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 4, theme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 4, trampolineRoot.gameObject);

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

            SerializedObject mechanicData = new SerializedObject(mechanic);
            mechanicData.FindProperty("trampolineRingMaterial").objectReferenceValue = ringMaterial;
            mechanicData.FindProperty("spiralParticlesPrefab").objectReferenceValue = spiralPrefab;
            mechanicData.FindProperty("bounceParticlesPrefab").objectReferenceValue = bouncePrefab;
            mechanicData.FindProperty("gravityMultiplier").floatValue = 0.7f;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty mechanicReference = gameManagerData.FindProperty("trampolineMapMechanic");
            if (mechanicReference != null)
                mechanicReference.objectReferenceValue = mechanic;
            gameManagerData.ApplyModifiedProperties();

            trampolineRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(theme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(mechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = trampolineRoot.gameObject;
            Debug.Log("Mapa 05 - Trampoline creado y conectado en Gameplay_Managers. Revisa sus componentes en el Inspector.", trampolineRoot.gameObject);
        }

        private static MapThemeData CreateTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.mapName = "Trampolín Cósmico";
            theme.specialMechanic = MapMechanicType.Trampoline;
            theme.skyColor = new Color(0.17f, 0.035f, 0.36f);
            theme.fogColor = new Color(0.045f, 0.012f, 0.12f);
            theme.fogDensity = 0.009f;
            theme.directionalLightColor = new Color(0.73f, 0.42f, 1f);
            theme.directionalLightIntensity = 1.35f;
            theme.stadiumRingColor = new Color(1f, 0.06f, 0.78f, 1f);
            theme.gravityMultiplier = 0.7f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/Trampoline_Environment.mat", litShader,
                new Color(0.045f, 0.018f, 0.12f), new Color(0.36f, 0.025f, 0.48f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/Trampoline_Hazard.mat", litShader,
                new Color(0.018f, 0.008f, 0.07f), new Color(0.2f, 0.025f, 0.55f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/Trampoline_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 0.62f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.85f);
                theme.skyboxMaterial = skybox;
                EditorUtility.SetDirty(skybox);
            }

            EditorUtility.SetDirty(theme);
            return theme;
        }

        private static Material CreateLitMaterial(string path, Shader shader, Color baseColor,
            Color emissionColor)
        {
            Material material = LoadOrCreateMaterial(path, shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.8f);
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
            Material material = LoadOrCreateMaterial(path, shader);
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
            Material material = LoadOrCreateMaterial(path, shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", color);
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

        private static ParticleSystem CreateSpiralPrefab(Material material)
        {
            GameObject root = new GameObject("Trampoline_Tile_Spiral");
            ParticleSystem particles = root.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 2f;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.24f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.085f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.22f, 0.9f, 0.92f),
                new Color(0.18f, 0.84f, 1f, 0.98f));
            main.maxParticles = 72;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 22f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.78f;

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = new ParticleSystem.MinMaxCurve(0.38f, 0.85f);
            velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(2.15f);
            velocity.orbitalZ = new ParticleSystem.MinMaxCurve(0f);

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.18f, 0.9f), 0f),
                    new GradientColorKey(new Color(0.12f, 0.82f, 1f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.9f, 0.12f),
                    new GradientAlphaKey(0.75f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, SpiralPrefabPath);
            Object.DestroyImmediate(root);
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
        }

        private static ParticleSystem CreateBouncePrefab(Material material)
        {
            GameObject root = new GameObject("Trampoline_Bounce");
            ParticleSystem particles = root.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.65f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.14f, 0.85f, 1f, 1f),
                new Color(1f, 0.24f, 0.92f, 1f));
            main.maxParticles = 56;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 34f;
            shape.radius = 0.2f;

            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.16f;
            noise.frequency = 3.5f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(new Color(0.2f, 0.8f, 1f), 0.5f),
                    new GradientColorKey(new Color(0.95f, 0.14f, 0.85f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.88f, 0.28f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, BouncePrefabPath);
            Object.DestroyImmediate(root);
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
        }

        private static void BuildStarField(Transform parent, Material material, Vector2 boardExtents)
        {
            GameObject starRoot = new GameObject("Cosmic_Stars");
            Undo.RegisterCreatedObjectUndo(starRoot, "Build cosmic star field");
            starRoot.transform.SetParent(parent, false);
            starRoot.transform.localPosition = new Vector3(0f, 8f, 0f);

            ParticleSystem stars = starRoot.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = stars.main;
            main.duration = 20f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(12f, 24f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.58f, 0.62f, 1f, 0.72f),
                new Color(1f, 0.68f, 0.98f, 1f));
            main.maxParticles = 450;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = stars.emission;
            emission.rateOverTime = 20f;

            ParticleSystem.ShapeModule shape = stars.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(
                (boardExtents.x + 14f) * 2f,
                16f,
                (boardExtents.y + 14f) * 2f);

            ParticleSystem.NoiseModule noise = stars.noise;
            noise.enabled = true;
            noise.strength = 0.06f;
            noise.frequency = 0.12f;

            ParticleSystem.VelocityOverLifetimeModule velocity = stars.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.07f, 0.07f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.07f, 0.07f);

            ParticleSystem.ColorOverLifetimeModule color = stars.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.55f, 0.62f, 1f), 0f),
                    new GradientColorKey(new Color(1f, 0.72f, 0.96f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.85f, 0.15f),
                    new GradientAlphaKey(0.82f, 0.82f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = stars.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
        }

        private static void BuildCosmicRings(Transform parent, Material magentaMaterial,
            Material cyanMaterial, Vector2 boardExtents)
        {
            GameObject ringsRoot = new GameObject("Cosmic_Rings");
            Undo.RegisterCreatedObjectUndo(ringsRoot, "Build cosmic neon rings");
            ringsRoot.transform.SetParent(parent, false);

            CreateOrbitRing(ringsRoot.transform, "Cosmic_Ring_Magenta", magentaMaterial,
                boardExtents.x + 3.2f, boardExtents.y + 2.8f, 1.5f, 0.32f);
            CreateOrbitRing(ringsRoot.transform, "Cosmic_Ring_Cyan", cyanMaterial,
                boardExtents.x + 5.2f, boardExtents.y + 4.8f, 2.25f, 0.22f);
        }

        private static void CreateOrbitRing(Transform parent, string name, Material material,
            float radiusX, float radiusZ, float height, float width)
        {
            GameObject ringObject = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(ringObject, "Create cosmic orbit ring");
            ringObject.transform.SetParent(parent, false);
            ringObject.transform.localPosition = Vector3.up * height;

            LineRenderer line = ringObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 96;
            line.startWidth = width;
            line.endWidth = width;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = material;

            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2f / line.positionCount;
                line.SetPosition(i, new Vector3(
                    Mathf.Cos(angle) * radiusX,
                    0f,
                    Mathf.Sin(angle) * radiusZ));
            }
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create trampoline map container");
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
