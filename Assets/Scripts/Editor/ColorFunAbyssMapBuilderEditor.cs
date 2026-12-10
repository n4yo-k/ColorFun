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
    public static class ColorFunAbyssMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string PrefabsFolder = "Assets/Prefabs/Maps";
        private const string ThemePath = ThemesFolder + "/Abyss.asset";
        private const string CoreMaterialPath = MaterialsFolder + "/Abyss_Core.mat";
        private const string HaloMaterialPath = MaterialsFolder + "/Abyss_Halo.mat";
        private const string ParticleMaterialPath = MaterialsFolder + "/Abyss_Accretion.mat";

        [MenuItem("ColorFun/Maps/Build Map 06 - Abyss")]
        public static void BuildAbyssMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa Abyss debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar AbyssMapMechanic.");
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
            Material coreMaterial = CreateCoreMaterial(litShader);
            Material haloMaterial = CreateHaloMaterial(litShader);
            Material particleMaterial = CreateParticleMaterial(
                ParticleMaterialPath, particleShader, new Color(0.52f, 0.16f, 1f, 1f));

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform abyssRoot = FindOrCreateChild(variantsRoot, "Map_06_Abyss");
            abyssRoot.localPosition = Vector3.zero;
            abyssRoot.localRotation = Quaternion.identity;
            abyssRoot.localScale = Vector3.one;
            ReplaceChild(abyssRoot, "Abyss_Gravity_Core");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector3 boardCenter = GetBoardCenter(tileGrid);
            Transform core = BuildCore(abyssRoot, boardCenter, coreMaterial, haloMaterial, particleMaterial);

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

            AbyssMapMechanic mechanic = gameManager.GetComponent<AbyssMapMechanic>();
            if (mechanic == null)
                mechanic = Undo.AddComponent<AbyssMapMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 5, theme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 5, abyssRoot.gameObject);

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
            mechanicData.FindProperty("attractionCenter").objectReferenceValue = core;
            mechanicData.FindProperty("baseAttractionAcceleration").floatValue = 1.8f;
            mechanicData.FindProperty("closeRangeBonus").floatValue = 1.2f;
            mechanicData.FindProperty("closeRangeRadius").floatValue = 8f;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty mechanicReference = gameManagerData.FindProperty("abyssMapMechanic");
            if (mechanicReference != null)
                mechanicReference.objectReferenceValue = mechanic;
            gameManagerData.ApplyModifiedProperties();

            abyssRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(theme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(mechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = abyssRoot.gameObject;
            Debug.Log("Mapa 06 - Abyss creado y conectado en Gameplay_Managers. Revisa las referencias en el Inspector.", abyssRoot.gameObject);
        }

        private static MapThemeData CreateTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.mapName = "Abismo Gravitacional";
            theme.specialMechanic = MapMechanicType.AbyssGravity;
            theme.skyColor = new Color(0.035f, 0.015f, 0.12f);
            theme.fogColor = new Color(0.008f, 0.004f, 0.032f);
            theme.fogDensity = 0.016f;
            theme.directionalLightColor = new Color(0.38f, 0.22f, 0.78f);
            theme.directionalLightIntensity = 1.2f;
            theme.stadiumRingColor = new Color(0.55f, 0.12f, 1f, 1f);
            theme.gravityMultiplier = 1f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/Abyss_Environment.mat", litShader,
                new Color(0.025f, 0.012f, 0.065f), new Color(0.14f, 0.025f, 0.38f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/Abyss_Hazard.mat", litShader,
                new Color(0.008f, 0.004f, 0.025f), new Color(0.11f, 0.02f, 0.32f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/Abyss_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 0.55f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.58f);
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

        private static Material CreateCoreMaterial(Shader shader)
        {
            Material material = LoadOrCreateMaterial(CoreMaterialPath, shader);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", new Color(0.002f, 0.001f, 0.009f, 1f));
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.35f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.98f);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", new Color(0.015f, 0.004f, 0.045f, 1f));
                material.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateHaloMaterial(Shader shader)
        {
            Material material = LoadOrCreateMaterial(HaloMaterialPath, shader);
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
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", new Color(0.3f, 0.08f, 0.85f, 0.16f));
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", new Color(0.32f, 0.045f, 1.5f, 1f));
                material.EnableKeyword("_EMISSION");
            }
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.95f);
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

        private static Transform BuildCore(Transform parent, Vector3 boardCenter,
            Material coreMaterial, Material haloMaterial, Material particleMaterial)
        {
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "Abyss_Gravity_Core";
            Undo.RegisterCreatedObjectUndo(core, "Create gravitational core");
            core.transform.SetParent(parent, true);
            core.transform.position = boardCenter + Vector3.up * 1.35f;
            core.transform.localScale = Vector3.one * 2.2f;
            Collider coreCollider = core.GetComponent<Collider>();
            if (coreCollider != null) Object.DestroyImmediate(coreCollider);
            core.GetComponent<Renderer>().sharedMaterial = coreMaterial;

            GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            halo.name = "Purple_Emissive_Halo";
            Undo.RegisterCreatedObjectUndo(halo, "Create purple core halo");
            halo.transform.SetParent(core.transform, false);
            halo.transform.localPosition = Vector3.zero;
            halo.transform.localScale = Vector3.one * 1.65f;
            Collider haloCollider = halo.GetComponent<Collider>();
            if (haloCollider != null) Object.DestroyImmediate(haloCollider);
            halo.GetComponent<Renderer>().sharedMaterial = haloMaterial;

            GameObject accretionObject = new GameObject("Abyss_Accretion_Particles");
            Undo.RegisterCreatedObjectUndo(accretionObject, "Create accretion particles");
            accretionObject.transform.SetParent(core.transform, false);
            ParticleSystem particles = accretionObject.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = particles.main;
            main.duration = 6f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.28f, 0.72f, 1f, 0.9f),
                new Color(0.78f, 0.22f, 1f, 1f));
            main.maxParticles = 360;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 52f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 6.2f;

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.radial = new ParticleSystem.MinMaxCurve(-1.35f, -2.3f);
            velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(1.3f);
            velocity.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
            velocity.y = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 0.4f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.22f, 0.65f, 1f), 0f),
                    new GradientColorKey(new Color(0.8f, 0.3f, 1f), 0.55f),
                    new GradientColorKey(new Color(0.22f, 0.65f, 1f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.88f, 0.12f),
                    new GradientAlphaKey(0.78f, 0.8f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer particleRenderer = particles.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.sharedMaterial = particleMaterial;
            return core.transform;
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create abyss map container");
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
