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
    public static class ColorFunWindStormMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string ThemePath = ThemesFolder + "/WindStorm.asset";
        private const string WindMaterialPath = MaterialsFolder + "/WindStorm_Streaks.mat";

        [MenuItem("ColorFun/Maps/Build Map 08 - WindStorm")]
        public static void BuildWindStormMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa WindStorm debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar WindStormMechanic.");
                return;
            }

            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder(ThemesFolder);
            EnsureFolder("Assets/Materials");
            EnsureFolder(MaterialsFolder);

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
            Material streakMaterial = CreateParticleMaterial(
                WindMaterialPath, particleShader, new Color(0.52f, 0.96f, 1f, 0.92f));

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform windRoot = FindOrCreateChild(variantsRoot, "Map_08_WindStorm");
            windRoot.localPosition = Vector3.zero;
            windRoot.localRotation = Quaternion.identity;
            windRoot.localScale = Vector3.one;
            ReplaceChild(windRoot, "Wind_Gust_Lines");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            Vector3 boardCenter = GetBoardCenter(tileGrid);
            ParticleSystem windParticles = BuildWindParticles(
                windRoot, boardCenter, boardExtents, streakMaterial);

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

            WindStormMechanic mechanic = gameManager.GetComponent<WindStormMechanic>();
            if (mechanic == null)
                mechanic = Undo.AddComponent<WindStormMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 7, theme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 7, windRoot.gameObject);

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
            mechanicData.FindProperty("windParticles").objectReferenceValue = windParticles;
            mechanicData.FindProperty("windAcceleration").floatValue = 5.5f;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty mechanicReference = gameManagerData.FindProperty("windStormMechanic");
            if (mechanicReference != null)
                mechanicReference.objectReferenceValue = mechanic;
            gameManagerData.ApplyModifiedProperties();

            windRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(theme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(mechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = windRoot.gameObject;
            Debug.Log("Mapa 08 - WindStorm creado y conectado en Gameplay_Managers. Revisa las referencias en el Inspector.", windRoot.gameObject);
        }

        private static MapThemeData CreateTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.mapName = "Tormenta de Viento";
            theme.specialMechanic = MapMechanicType.WindStorm;
            theme.skyColor = new Color(0.12f, 0.62f, 0.72f);
            theme.fogColor = new Color(0.035f, 0.19f, 0.24f);
            theme.fogDensity = 0.013f;
            theme.directionalLightColor = new Color(0.62f, 0.9f, 0.94f);
            theme.directionalLightIntensity = 1.35f;
            theme.stadiumRingColor = new Color(0.025f, 0.84f, 0.92f);
            theme.gravityMultiplier = 1f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/WindStorm_Environment.mat", litShader,
                new Color(0.035f, 0.15f, 0.19f), new Color(0.018f, 0.22f, 0.28f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/WindStorm_Hazard.mat", litShader,
                new Color(0.018f, 0.085f, 0.12f), new Color(0.015f, 0.18f, 0.24f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/WindStorm_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 1.15f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.8f);
                theme.skyboxMaterial = skybox;
                EditorUtility.SetDirty(skybox);
            }

            EditorUtility.SetDirty(theme);
            return theme;
        }

        private static ParticleSystem BuildWindParticles(Transform parent, Vector3 boardCenter,
            Vector2 boardExtents, Material material)
        {
            GameObject particleObject = new GameObject("Wind_Gust_Lines");
            Undo.RegisterCreatedObjectUndo(particleObject, "Create WindStorm particles");
            particleObject.transform.SetParent(parent, true);
            particleObject.transform.position = boardCenter;
            particleObject.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);

            ParticleSystem particles = particleObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 1f;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(34f, 44f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f);
            main.startColor = new Color(0.62f, 0.98f, 1f, 0.88f);
            main.maxParticles = 700;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 150f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = Vector3.up * 2.8f;
            shape.scale = new Vector3(boardExtents.x * 2f, 4.6f, boardExtents.y * 2f);

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.36f, 0.88f, 0.98f), 0f),
                    new GradientColorKey(new Color(0.82f, 1f, 1f), 0.55f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.82f, 0.16f),
                    new GradientAlphaKey(0.58f, 0.78f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = gradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.1f;
            renderer.lengthScale = 1.65f;
            renderer.cameraVelocityScale = 0f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;
            return particles;
        }

        private static Material CreateLitMaterial(string path, Shader shader, Color baseColor,
            Color emissionColor)
        {
            Material material = LoadOrCreateMaterial(path, shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.72f);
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create WindStorm map container");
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
