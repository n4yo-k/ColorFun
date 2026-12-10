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
    public static class ColorFunNeonDiscoMapBuilderEditor
    {
        private const string ThemesFolder = "Assets/ScriptableObjects/MapThemes";
        private const string MaterialsFolder = "Assets/Materials/MapThemes";
        private const string ThemePath = ThemesFolder + "/NeonDisco.asset";
        private const string ConfettiMaterialPath = MaterialsFolder + "/NeonDisco_Confetti.mat";

        [MenuItem("ColorFun/Maps/Build Map 09 - NeonDisco")]
        public static void BuildNeonDiscoMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("El mapa NeonDisco debe construirse fuera de Play Mode.");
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
                Debug.LogError("Gameplay_Managers necesita un NetworkObject para alojar NeonDiscoMechanic.");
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
            Material confettiMaterial = CreateParticleMaterial(
                ConfettiMaterialPath, particleShader, new Color(0.9f, 0.72f, 1f, 0.9f));

            Transform variantsRoot = FindOrCreateChild(gameManager.transform, "Map_Environment_Containers");
            Transform discoRoot = FindOrCreateChild(variantsRoot, "Map_09_NeonDisco");
            discoRoot.localPosition = Vector3.zero;
            discoRoot.localRotation = Quaternion.identity;
            discoRoot.localScale = Vector3.one;
            ReplaceChild(discoRoot, "Neon_Disco_Light_Rig");
            ReplaceChild(discoRoot, "Neon_Confetti");

            TileGridNetworked tileGrid = Object.FindAnyObjectByType<TileGridNetworked>();
            Vector2 boardExtents = tileGrid != null ? tileGrid.BoardHalfExtents : new Vector2(30f, 26f);
            Vector3 boardCenter = GetBoardCenter(tileGrid);
            Transform spotlightRig = BuildSpotlightRig(discoRoot, boardCenter, boardExtents);
            BuildConfetti(discoRoot, boardCenter, boardExtents, confettiMaterial);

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

            NeonDiscoMechanic mechanic = gameManager.GetComponent<NeonDiscoMechanic>();
            if (mechanic == null)
                mechanic = Undo.AddComponent<NeonDiscoMechanic>(gameManager.gameObject);

            SerializedObject managerData = new SerializedObject(mapManager);
            SetArrayElement(managerData, "mapThemes", 8, theme);
            SetArrayElement(managerData, "mapEnvironmentContainers", 8, discoRoot.gameObject);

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
            mechanicData.FindProperty("spotlightRig").objectReferenceValue = spotlightRig;
            mechanicData.FindProperty("colorPulseInterval").floatValue = 1.5f;
            mechanicData.FindProperty("stableColorWindow").floatValue = 2.5f;
            mechanicData.FindProperty("spotlightRotationDegreesPerSecond").floatValue = 14f;
            mechanicData.ApplyModifiedProperties();

            SerializedObject gameManagerData = new SerializedObject(gameManager);
            SerializedProperty mapManagerReference = gameManagerData.FindProperty("mapManager");
            if (mapManagerReference != null)
                mapManagerReference.objectReferenceValue = mapManager;
            SerializedProperty mechanicReference = gameManagerData.FindProperty("neonDiscoMechanic");
            if (mechanicReference != null)
                mechanicReference.objectReferenceValue = mechanic;
            gameManagerData.ApplyModifiedProperties();

            discoRoot.gameObject.SetActive(true);
            EditorUtility.SetDirty(theme);
            EditorUtility.SetDirty(mapManager);
            EditorUtility.SetDirty(mechanic);
            EditorUtility.SetDirty(gameManager);
            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = discoRoot.gameObject;
            Debug.Log("Mapa 09 - NeonDisco creado y conectado en Gameplay_Managers. Revisa las referencias en el Inspector.", discoRoot.gameObject);
        }

        private static MapThemeData CreateTheme(Shader litShader)
        {
            MapThemeData theme = AssetDatabase.LoadAssetAtPath<MapThemeData>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<MapThemeData>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.mapName = "Arena Disco / Neón";
            theme.specialMechanic = MapMechanicType.NeonDisco;
            theme.skyColor = new Color(0.045f, 0.018f, 0.12f);
            theme.fogColor = new Color(0.012f, 0.006f, 0.035f);
            theme.fogDensity = 0.012f;
            theme.directionalLightColor = new Color(0.38f, 0.27f, 0.62f);
            theme.directionalLightIntensity = 0.42f;
            theme.stadiumRingColor = new Color(1f, 0.05f, 0.72f);
            theme.gravityMultiplier = 1f;
            theme.frictionMultiplier = 1f;
            theme.environmentMaterial = CreateLitMaterial(
                MaterialsFolder + "/NeonDisco_Environment.mat", litShader,
                new Color(0.018f, 0.008f, 0.045f), new Color(0.11f, 0.018f, 0.15f));
            theme.hazardMaterial = CreateLitMaterial(
                MaterialsFolder + "/NeonDisco_Hazard.mat", litShader,
                new Color(0.008f, 0.004f, 0.025f), new Color(0.12f, 0.015f, 0.22f));

            Shader skyboxShader = Shader.Find("Skybox/Procedural");
            if (skyboxShader != null)
            {
                string skyboxPath = MaterialsFolder + "/NeonDisco_Skybox.mat";
                Material skybox = AssetDatabase.LoadAssetAtPath<Material>(skyboxPath);
                if (skybox == null)
                {
                    skybox = new Material(skyboxShader);
                    AssetDatabase.CreateAsset(skybox, skyboxPath);
                }
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", theme.skyColor);
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", theme.fogColor);
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", 0.48f);
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 0.58f);
                theme.skyboxMaterial = skybox;
                EditorUtility.SetDirty(skybox);
            }

            EditorUtility.SetDirty(theme);
            return theme;
        }

        private static Transform BuildSpotlightRig(Transform parent, Vector3 boardCenter,
            Vector2 boardExtents)
        {
            GameObject rigObject = new GameObject("Neon_Disco_Light_Rig");
            Undo.RegisterCreatedObjectUndo(rigObject, "Create NeonDisco spotlight rig");
            Transform rig = rigObject.transform;
            rig.SetParent(parent, true);
            rig.position = boardCenter + Vector3.up * 19f;
            rig.rotation = Quaternion.identity;
            rig.localScale = Vector3.one;

            Color[] colors =
            {
                new Color(1f, 0.04f, 0.72f),
                new Color(0.04f, 0.88f, 1f),
                new Color(1f, 0.78f, 0.04f),
                new Color(0.12f, 1f, 0.24f)
            };
            float x = boardExtents.x * 0.58f;
            float z = boardExtents.y * 0.58f;
            Vector3[] positions =
            {
                new Vector3(-x, 0f, -z),
                new Vector3(x, 0f, -z),
                new Vector3(-x, 0f, z),
                new Vector3(x, 0f, z)
            };

            for (int i = 0; i < positions.Length; i++)
            {
                GameObject lightObject = new GameObject($"Disco_Spot_{i + 1}");
                Undo.RegisterCreatedObjectUndo(lightObject, "Create NeonDisco spotlight");
                lightObject.transform.SetParent(rig, false);
                lightObject.transform.localPosition = positions[i];
                lightObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

                Light spot = lightObject.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.color = colors[i];
                spot.intensity = 7f;
                spot.range = Mathf.Max(boardExtents.x, boardExtents.y) * 2.2f;
                spot.spotAngle = 72f;
                spot.innerSpotAngle = 42f;
                spot.shadows = LightShadows.None;
                spot.renderMode = LightRenderMode.Auto;
            }

            return rig;
        }

        private static ParticleSystem BuildConfetti(Transform parent, Vector3 boardCenter,
            Vector2 boardExtents, Material material)
        {
            GameObject particleObject = new GameObject("Neon_Confetti");
            Undo.RegisterCreatedObjectUndo(particleObject, "Create NeonDisco confetti");
            particleObject.transform.SetParent(parent, true);
            particleObject.transform.position = boardCenter + Vector3.up * 14f;

            ParticleSystem particles = particleObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.duration = 8f;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 6.5f);
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.08f, 0.72f, 1f),
                new Color(0.03f, 0.92f, 1f, 1f));
            main.maxParticles = 650;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 75f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(boardExtents.x * 2f, 0.4f, boardExtents.y * 2f);

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            velocity.y = -1.8f;
            velocity.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);

            ParticleSystem.RotationOverLifetimeModule rotation = particles.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-3.5f, 3.5f);

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient alphaGradient = new Gradient();
            alphaGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.9f, 0.8f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = alphaGradient;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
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
            Undo.RegisterCreatedObjectUndo(childObject, "Create NeonDisco map container");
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
