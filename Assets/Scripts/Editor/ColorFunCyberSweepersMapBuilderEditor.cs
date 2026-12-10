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
    public static class ColorFunCyberSweepersMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string PrefabsFolder = "Assets/Prefabs/Maps";
        private const string ThemePath = ThemesFolder + "/CyberSweepers.asset";
        private const string SparkPrefabPath = PrefabsFolder + "/Cyber_Sweeper_Impact.prefab";

        [MenuItem("ColorFun/Maps/Build Map 07 - CyberSweepers")]
        public static void BuildCyberSweepersMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa CyberSweepers debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar CyberSweepersMechanic.");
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
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (litShader == null || unlitShader == null)
            {
                Debug.LogError("No se encontraron los shaders Lit/Unlit de Universal Render Pipeline.");
                return;
            }
            if (particleShader == null) particleShader = unlitShader;

            MapThemeData theme = CreateTheme(litShader);
            Material pinkMaterial = CreateEmissionMaterial(
                MaterialsFolder + "/Cyber_Sweeper_Pink.mat", unlitShader,
                new Color(1f, 0.045f, 0.62f, 1f) * 2.2f);
            Material yellowMaterial = CreateEmissionMaterial(
                MaterialsFolder + "/Cyber_Sweeper_Yellow.mat", unlitShader,
                new Color(1f, 0.78f, 0.04f, 1f) * 1.8f);
            Material axisMaterial = CreateLitMaterial(
                MaterialsFolder + "/Cyber_Sweeper_Axis.mat", litShader,
                new Color(0.025f, 0.04f, 0.1f), new Color(0.04f, 0.28f, 0.48f));
            Material sparkMaterial = CreateParticleMaterial(
                MaterialsFolder + "/Cyber_Sweeper_Sparks.mat", particleShader,
                new Color(1f, 0.48f, 0.1f, 1f));
            ParticleSystem sparkPrefab = CreateImpactSparkPrefab(sparkMaterial);
            if (sparkPrefab == null) return;

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform cyberRoot = FindOrCreateChild(variantsRoot, "Map_07_CyberSweepers");
            cyberRoot.localPosition = Vector3.zero;
            cyberRoot.localRotation = Quaternion.identity;
            cyberRoot.localScale = Vector3.one;
            ReplaceChild(cyberRoot, "Sweepers_Axis");
            ReplaceChild(cyberRoot, "Sweeper_Rotor");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            Vector3 boardCenter = GetBoardCenter(tileGrid);
            float armReach = Mathf.Max(boardExtents.x, boardExtents.y) + 1.3f;
            BuildSweeperAssembly(cyberRoot, boardCenter, armReach, pinkMaterial, yellowMaterial, axisMaterial);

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

            CyberSweepersMechanic mechanic = gameManager.GetComponent<CyberSweepersMechanic>();
            if (mechanic == null)
                mechanic = Undo.AddComponent<CyberSweepersMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 6, theme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 6, cyberRoot.gameObject);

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

            Transform rotor = cyberRoot.Find("Sweeper_Rotor");
            SerializedObject mechanicData = new SerializedObject(mechanic);
            mechanicData.FindProperty("sweeperRotor").objectReferenceValue = rotor;
            mechanicData.FindProperty("impactSparkPrefab").objectReferenceValue = sparkPrefab;
            mechanicData.FindProperty("armReach").floatValue = armReach;
            mechanicData.FindProperty("armThickness").floatValue = 0.34f;
            mechanicData.FindProperty("rotationDegreesPerSecond").floatValue = 62f;
            mechanicData.FindProperty("impactVelocity").floatValue = 10.5f;
            mechanicData.FindProperty("upwardImpactVelocity").floatValue = 1.8f;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty mechanicReference = gameManagerData.FindProperty("cyberSweepersMechanic");
            if (mechanicReference != null)
                mechanicReference.objectReferenceValue = mechanic;
            gameManagerData.ApplyModifiedProperties();

            cyberRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(theme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(mechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = cyberRoot.gameObject;
            Debug.Log("Mapa 07 - CyberSweepers creado y conectado en Gameplay_Managers. Revisa las referencias en el Inspector.", cyberRoot.gameObject);
        }

        private static MapThemeData CreateTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.mapName = "Fábrica Cibernética";
            theme.specialMechanic = MapMechanicType.CyberSweepers;
            theme.skyColor = new Color(0.018f, 0.035f, 0.11f);
            theme.fogColor = new Color(0.006f, 0.012f, 0.04f);
            theme.fogDensity = 0.014f;
            theme.directionalLightColor = new Color(0.18f, 0.58f, 0.92f);
            theme.directionalLightIntensity = 1.3f;
            theme.stadiumRingColor = new Color(1f, 0.045f, 0.62f, 1f);
            theme.gravityMultiplier = 1f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/Cyber_Sweepers_Environment.mat", litShader,
                new Color(0.018f, 0.035f, 0.085f), new Color(0.02f, 0.16f, 0.38f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/Cyber_Sweepers_Hazard.mat", litShader,
                new Color(0.008f, 0.012f, 0.045f), new Color(0.16f, 0.025f, 0.2f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/Cyber_Sweepers_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 0.72f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.68f);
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
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.84f);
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

        private static void BuildSweeperAssembly(Transform parent, Vector3 boardCenter,
            float armReach, Material pinkMaterial, Material yellowMaterial, Material axisMaterial)
        {
            GameObject axis = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            axis.name = "Sweepers_Axis";
            Undo.RegisterCreatedObjectUndo(axis, "Create cyber sweeper axis");
            axis.transform.SetParent(parent, true);
            axis.transform.position = boardCenter + Vector3.up * 0.8f;
            axis.transform.localScale = new Vector3(0.48f, 0.95f, 0.48f);
            Collider axisCollider = axis.GetComponent<Collider>();
            if (axisCollider != null) Object.DestroyImmediate(axisCollider);
            axis.GetComponent<Renderer>().sharedMaterial = axisMaterial;

            Transform rotor = new GameObject("Sweeper_Rotor").transform;
            Undo.RegisterCreatedObjectUndo(rotor.gameObject, "Create rotating sweeper assembly");
            rotor.SetParent(parent, true);
            rotor.position = boardCenter + Vector3.up * 0.72f;
            rotor.rotation = Quaternion.identity;
            rotor.localScale = Vector3.one;

            CreateArm(rotor, "Sweeper_Arm_Pink", armReach, 1f, pinkMaterial);
            CreateArm(rotor, "Sweeper_Arm_Yellow", armReach, -1f, yellowMaterial);
            CreateTrailTip(rotor, "Sweeper_Trail_Pink", armReach, 1f, pinkMaterial);
            CreateTrailTip(rotor, "Sweeper_Trail_Yellow", armReach, -1f, yellowMaterial);
        }

        private static void CreateArm(Transform rotor, string name, float length, float sign,
            Material material)
        {
            GameObject arm = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arm.name = name;
            Undo.RegisterCreatedObjectUndo(arm, "Create sweeper arm");
            arm.transform.SetParent(rotor, false);
            arm.transform.localPosition = new Vector3(sign * length * 0.5f, 0f, 0f);
            arm.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            arm.transform.localScale = new Vector3(0.32f, length * 0.5f, 0.32f);
            Collider armCollider = arm.GetComponent<Collider>();
            if (armCollider != null) Object.DestroyImmediate(armCollider);
            arm.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static void CreateTrailTip(Transform rotor, string name, float reach, float sign,
            Material material)
        {
            GameObject tip = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(tip, "Create sweeper trail tip");
            tip.transform.SetParent(rotor, false);
            tip.transform.localPosition = new Vector3(sign * reach, 0f, 0f);

            TrailRenderer trail = tip.AddComponent<TrailRenderer>();
            trail.time = 0.42f;
            trail.minVertexDistance = 0.06f;
            trail.startWidth = 0.24f;
            trail.endWidth = 0.008f;
            trail.emitting = true;
            trail.autodestruct = false;
            trail.textureMode = LineTextureMode.Stretch;
            trail.alignment = LineAlignment.View;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.sharedMaterial = material;

            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(material.color, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.9f, 0f),
                    new GradientAlphaKey(0.55f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            trail.colorGradient = gradient;
        }

        private static ParticleSystem CreateImpactSparkPrefab(Material material)
        {
            GameObject root = new GameObject("Cyber_Sweeper_Impact");
            ParticleSystem particles = root.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.4f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.09f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.68f, 0.12f, 1f),
                new Color(1f, 0.18f, 0.72f, 1f));
            main.maxParticles = 48;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.16f;
            noise.frequency = 4f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.8f, 0.2f), 0f),
                    new GradientColorKey(new Color(1f, 0.2f, 0.68f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.9f, 0.24f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, SparkPrefabPath);
            Object.DestroyImmediate(root);
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create CyberSweepers map container");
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
