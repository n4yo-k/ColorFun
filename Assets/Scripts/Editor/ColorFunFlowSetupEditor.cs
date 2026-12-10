using System.IO;
using System.Linq;
using Fusion;
using Fusion.Editor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ColorFun.Core;
using ColorFun.Networking;
using ColorFun.Player;
using ColorFun.UI;

namespace ColorFun.Editor
{
    public static class ColorFunFlowSetupEditor
    {
        private const string CharactersDir = "Assets/3dDesign/Characters";
        private const string AnimationsDir = "Assets/3dDesign/Characters";
        private const string PrefabsDir = "Assets/Prefabs/Characters";
        private const string NetPrefabsDir = "Assets/Prefabs/Networking";
        private const string CharacterSelectNetworkPlayerPrefabPath =
            NetPrefabsDir + "/CharacterSelectNetworkPlayer.prefab";
        private const string ProjectilePrefabPath = NetPrefabsDir + "/ColorFunProjectile.prefab";
        private const string BlasterModelPath =
            "Assets/3dDesign/blaster/Meshy_AI_Turbo_Blaster_20261203_texture_fbx/Meshy_AI_Turbo_Blaster_20261203_texture.fbx";
        private const string BlasterTexturePath =
            "Assets/3dDesign/blaster/Meshy_AI_Turbo_Blaster_20261203_texture_fbx/Meshy_AI_Turbo_Blaster_20261203_texture.png";
        private const string BlasterMaterialPath = "Assets/Prefabs/Visuals/ColorFunBlaster.mat";
        private const string UiButtonsDir = "Assets/UI/Buttons";

        [MenuItem("ColorFun/Setup Full Character & Menu Flow")]
        public static void SetupAll()
        {
            EnsureDir("Assets/Prefabs");
            EnsureDir(PrefabsDir);
            EnsureDir(NetPrefabsDir);

            var controller = CreateAnimatorController();
            if (controller == null) return;
            var projectilePrefab = CreateProjectilePrefab();
            if (projectilePrefab == null) return;
            var charPrefabs = CreateCharacterPrefabs(controller, projectilePrefab);
            if (charPrefabs == null) return;
            string netPlayerPrefabPath = CreateNetworkPlayerPrefab();
            if (string.IsNullOrEmpty(netPlayerPrefabPath)) return;

            SetupMainMenuScene();
            CreateCharacterSelectScene(charPrefabs);
            SetupSampleScene(charPrefabs);
            SetupBuildSettings();

            AssetDatabase.SaveAssets();
            RebuildAndValidatePrefabTable(charPrefabs, netPlayerPrefabPath, projectilePrefab);
            AssetDatabase.Refresh();
            Debug.Log("[ColorFunFlowSetupEditor] Setup complete!");
        }

        [MenuItem("ColorFun/Setup Current Characters & Gameplay")]
        public static void SetupCurrentCharactersAndGameplay()
        {
            EnsureDir("Assets/Prefabs");
            EnsureDir(PrefabsDir);
            EnsureDir(NetPrefabsDir);

            var controller = CreateAnimatorController();
            if (controller == null) return;
            var projectilePrefab = CreateProjectilePrefab();
            if (projectilePrefab == null) return;
            var charPrefabs = CreateCharacterPrefabs(controller, projectilePrefab);
            if (charPrefabs == null) return;
            string netPlayerPrefabPath = CreateNetworkPlayerPrefab();
            if (string.IsNullOrEmpty(netPlayerPrefabPath)) return;

            CreateCharacterSelectScene(charPrefabs);
            SetupSampleScene(charPrefabs);

            AssetDatabase.SaveAssets();
            RebuildAndValidatePrefabTable(charPrefabs, netPlayerPrefabPath, projectilePrefab);
            AssetDatabase.Refresh();
            Debug.Log("[ColorFunFlowSetupEditor] Current character and gameplay setup complete!");
        }

        private static void EnsureDir(string path)
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                var parent = Path.GetDirectoryName(path).Replace("\\", "/");
                var folder = Path.GetFileName(path);
                AssetDatabase.CreateFolder(parent, folder);
            }
        }

        private static AnimatorController CreateAnimatorController()
        {
            string controllerPath = $"{AnimationsDir}/CharacterBaseController.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            }

            string idlePath = $"{AnimationsDir}/Idle.fbx";
            string runPath = $"{AnimationsDir}/Standard Run.fbx";
            if (!EnsureLoopingClip(idlePath) || !EnsureLoopingClip(runPath))
                return null;

            var idleClip = LoadFirstClip(idlePath);
            var runClip = LoadFirstClip(runPath);
            var punchClip = LoadFirstClip($"{AnimationsDir}/Cross Punch.fbx");
            if (idleClip == null || runClip == null)
            {
                Debug.LogError($"Idle or movement clip not found at {idlePath} or {runPath}.");
                return null;
            }

            var rootStateMachine = controller.layers[0].stateMachine;
            rootStateMachine.states = new ChildAnimatorState[0];

            EnsureAnimatorParameter(controller, "Speed", AnimatorControllerParameterType.Float);
            EnsureAnimatorParameter(controller, "Grounded", AnimatorControllerParameterType.Bool);
            EnsureAnimatorParameter(controller, "VerticalSpeed", AnimatorControllerParameterType.Float);

            var idleState = rootStateMachine.AddState("Idle");
            idleState.motion = idleClip;
            rootStateMachine.defaultState = idleState;

            if (runClip != null)
            {
                var runState = rootStateMachine.AddState("Run");
                runState.motion = runClip;

                AnimatorStateTransition startRunning = idleState.AddTransition(runState);
                startRunning.hasExitTime = false;
                startRunning.duration = 0.12f;
                startRunning.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

                AnimatorStateTransition stopRunning = runState.AddTransition(idleState);
                stopRunning.hasExitTime = false;
                stopRunning.duration = 0.12f;
                stopRunning.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            }

            if (punchClip != null)
            {
                var punchState = rootStateMachine.AddState("CrossPunch");
                punchState.motion = punchClip;
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void EnsureAnimatorParameter(AnimatorController controller, string name,
            AnimatorControllerParameterType type)
        {
            AnimatorControllerParameter[] parameters = controller.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter parameter = parameters[i];
                if (parameter.name != name) continue;
                if (parameter.type == type) return;

                controller.RemoveParameter(i);
                break;
            }

            controller.AddParameter(name, type);
        }

        private static bool EnsureLoopingClip(string fbxPath)
        {
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] No se pudo importar el clip: {fbxPath}");
                return false;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] El FBX no contiene clips de animación: {fbxPath}");
                return false;
            }

            bool changed = false;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i].loopTime && clips[i].loopPose) continue;
                clips[i].loopTime = true;
                clips[i].loopPose = true;
                changed = true;
            }

            if (changed)
            {
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }

            return true;
        }

        private static AnimationClip LoadFirstClip(string fbxPath)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            return assets.OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        }

        private static GameObject[] CreateCharacterPrefabs(
            AnimatorController controller, GameObject projectilePrefab)
        {
            if (controller == null || projectilePrefab == null)
            {
                Debug.LogError("[ColorFunFlowSetupEditor] Animator Controller or projectile prefab is missing.");
                return null;
            }

            string projectileGuid = AssetDatabase.AssetPathToGUID(
                AssetDatabase.GetAssetPath(projectilePrefab));
            if (string.IsNullOrEmpty(projectileGuid))
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] Could not resolve the Fusion GUID for {ProjectilePrefabPath}.");
                return null;
            }

            GameObject blasterModel = AssetDatabase.LoadAssetAtPath<GameObject>(BlasterModelPath);
            if (blasterModel == null)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] Blaster model not found: {BlasterModelPath}");
                return null;
            }
            Material blasterMaterial = CreateBlasterMaterial();
            if (blasterMaterial == null)
                return null;

            var projectilePrefabRef = new NetworkPrefabRef(projectileGuid);
            string[] names = GameSessionConfig.CharacterNames;
            var prefabs = new GameObject[names.Length];
            var models = new GameObject[names.Length];

            for (int i = 0; i < names.Length; i++)
            {
                string charName = names[i];
                string fbxPath = $"{CharactersDir}/{charName}/{charName}.fbx";
                models[i] = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (models[i] == null)
                {
                    Debug.LogError($"[ColorFunFlowSetupEditor] FBX vigente no encontrado: {fbxPath}. No se actualizarán las escenas.");
                    return null;
                }
            }

            for (int i = 0; i < names.Length; i++)
            {
                string charName = names[i];
                var instance = Object.Instantiate(models[i]);
                instance.name = charName;

                var animator = instance.GetComponentInChildren<Animator>(true);
                if (animator == null) animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                CharacterController characterController = instance.GetComponent<CharacterController>();
                if (characterController == null)
                    characterController = instance.AddComponent<CharacterController>();

                Transform blasterMuzzle = AttachBlasterAccessory(
                    instance, animator, characterController, blasterModel, blasterMaterial);
                if (blasterMuzzle == null)
                {
                    Object.DestroyImmediate(instance);
                    return null;
                }

                if (instance.GetComponent<NetworkObject>() == null)
                    instance.AddComponent<NetworkObject>();
                PlayerNetworkController playerController = instance.GetComponent<PlayerNetworkController>();
                if (playerController == null)
                    playerController = instance.AddComponent<PlayerNetworkController>();

                var playerControllerSerialized = new SerializedObject(playerController);
                SerializedProperty projectileProperty =
                    playerControllerSerialized.FindProperty("projectilePrefab");
                SerializedProperty muzzleProperty =
                    playerControllerSerialized.FindProperty("blasterMuzzle");
                if (projectileProperty == null || muzzleProperty == null)
                {
                    Debug.LogError($"[ColorFunFlowSetupEditor] Projectile or muzzle field not found on {charName}.");
                    Object.DestroyImmediate(instance);
                    return null;
                }

                if (!TrySetNetworkPrefabRef(projectileProperty, projectilePrefabRef, charName))
                {
                    Object.DestroyImmediate(instance);
                    return null;
                }
                muzzleProperty.objectReferenceValue = blasterMuzzle;
                playerControllerSerialized.ApplyModifiedProperties();

                AssignTexturesIfAny(instance, charName);

                string prefabPath = $"{PrefabsDir}/{charName}.prefab";
                prefabs[i] = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                Object.DestroyImmediate(instance);
                if (prefabs[i] == null)
                {
                    Debug.LogError($"[ColorFunFlowSetupEditor] No se pudo guardar el prefab: {prefabPath}");
                    return null;
                }
            }

            return prefabs;
        }

        private static unsafe bool TrySetNetworkPrefabRef(
            SerializedProperty property, NetworkPrefabRef prefabRef, string characterName)
        {
            if (property == null)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] projectilePrefab SerializedProperty is missing on {characterName}.");
                return false;
            }

            SerializedProperty rawGuidProperty =
                property.FindPropertyRelative(nameof(NetworkPrefabRef.RawGuidValue));
            if (rawGuidProperty == null || !rawGuidProperty.isFixedBuffer || rawGuidProperty.fixedBufferSize < 2)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] NetworkPrefabRef GUID buffer is invalid on {characterName}.");
                return false;
            }

            rawGuidProperty.GetFixedBufferElementAtIndex(0).longValue = prefabRef.RawGuidValue[0];
            rawGuidProperty.GetFixedBufferElementAtIndex(1).longValue = prefabRef.RawGuidValue[1];
            return true;
        }

        private static Transform AttachBlasterAccessory(
            GameObject character, Animator animator, CharacterController characterController,
            GameObject blasterModel, Material blasterMaterial)
        {
            if (animator == null || animator.avatar == null ||
                !animator.avatar.isValid || !animator.avatar.isHuman)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] {character.name} needs a valid Humanoid Avatar for the blaster.");
                return null;
            }

            Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (rightHand == null)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] RightHand bone not found on {character.name}.");
                return null;
            }

            Vector3 modelForwardAxis = GetBlasterForwardAxis(blasterModel);
            Quaternion modelAxisCorrection = Quaternion.FromToRotation(modelForwardAxis, Vector3.forward);
            GameObject accessory = Object.Instantiate(blasterModel, rightHand, false);
            accessory.name = "ColorFunBlaster";
            accessory.transform.localPosition = Vector3.zero;
            accessory.transform.localRotation =
                Quaternion.Inverse(rightHand.rotation) * character.transform.rotation * modelAxisCorrection;
            accessory.transform.localScale = Vector3.one;

            Renderer[] renderers = accessory.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] Blaster model has no Renderer: {BlasterModelPath}");
                Object.DestroyImmediate(accessory);
                return null;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                Material[] materials = renderers[i].sharedMaterials;
                if (materials.Length == 0)
                {
                    renderers[i].sharedMaterial = blasterMaterial;
                    continue;
                }
                for (int j = 0; j < materials.Length; j++)
                    materials[j] = blasterMaterial;
                renderers[i].sharedMaterials = materials;
            }

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                    bounds.Encapsulate(renderers[i].bounds);
            }

            float currentLength = bounds.size.z;
            if (currentLength <= 0.001f)
                currentLength = Mathf.Max(bounds.size.x, bounds.size.y);
            float targetLength = characterController.height * 0.22f;
            if (currentLength > 0.001f && targetLength > 0.001f)
                accessory.transform.localScale *= targetLength / currentLength;

            bounds = GetCombinedRendererBounds(renderers);
            Vector3 characterForward = character.transform.forward.normalized;
            float maxForward = Vector3.Dot(bounds.center, characterForward)
                + Vector3.Dot(new Vector3(
                    Mathf.Abs(characterForward.x),
                    Mathf.Abs(characterForward.y),
                    Mathf.Abs(characterForward.z)), bounds.extents);
            Vector3 muzzlePosition = bounds.center
                + characterForward * (maxForward - Vector3.Dot(bounds.center, characterForward) + 0.025f);

            GameObject muzzleObject = new GameObject("Muzzle");
            Transform muzzle = muzzleObject.transform;
            muzzle.SetParent(accessory.transform, true);
            muzzle.position = muzzlePosition;
            muzzle.rotation = Quaternion.LookRotation(characterForward, Vector3.up);
            return muzzle;
        }

        private static Material CreateBlasterMaterial()
        {
            EnsureDir("Assets/Prefabs/Visuals");

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("[ColorFunFlowSetupEditor] Could not find a supported shader for the blaster.");
                return null;
            }

            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(BlasterTexturePath);
            if (texture == null)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] Blaster texture not found: {BlasterTexturePath}");
                return null;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(BlasterMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, BlasterMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Vector3 GetBlasterForwardAxis(GameObject model)
        {
            MeshFilter[] meshFilters = model.GetComponentsInChildren<MeshFilter>(true);
            MeshFilter largestFilter = null;
            float largestMeshSize = 0f;
            for (int i = 0; i < meshFilters.Length; i++)
            {
                Mesh mesh = meshFilters[i].sharedMesh;
                if (mesh == null) continue;

                float meshSize = mesh.bounds.size.sqrMagnitude;
                if (meshSize <= largestMeshSize) continue;
                largestMeshSize = meshSize;
                largestFilter = meshFilters[i];
            }

            if (largestFilter == null || largestFilter.sharedMesh == null)
                return Vector3.forward;

            Vector3 size = largestFilter.sharedMesh.bounds.size;
            Vector3 meshAxis = size.x >= size.y && size.x >= size.z
                ? Vector3.right
                : size.y >= size.z ? Vector3.up : Vector3.forward;
            return model.transform.worldToLocalMatrix.MultiplyVector(
                largestFilter.transform.localToWorldMatrix.MultiplyVector(meshAxis)).normalized;
        }

        private static Bounds GetCombinedRendererBounds(Renderer[] renderers)
        {
            Bounds bounds = default;
            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer targetRenderer = renderers[i];
                if (targetRenderer == null) continue;
                if (!hasBounds)
                {
                    bounds = targetRenderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(targetRenderer.bounds);
                }
            }

            return bounds;
        }

        private static GameObject CreateProjectilePrefab()
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectilePrefabPath);
            GameObject prefabContents = existing != null
                ? PrefabUtility.LoadPrefabContents(ProjectilePrefabPath)
                : GameObject.CreatePrimitive(PrimitiveType.Sphere);

            try
            {
                prefabContents.name = "ColorFunProjectile";
                prefabContents.transform.localScale = Vector3.one * 0.32f;

                SphereCollider sphereCollider = prefabContents.GetComponent<SphereCollider>();
                if (sphereCollider == null)
                    sphereCollider = prefabContents.AddComponent<SphereCollider>();
                sphereCollider.isTrigger = true;
                sphereCollider.enabled = true;

                if (prefabContents.GetComponent<NetworkObject>() == null)
                    prefabContents.AddComponent<NetworkObject>();
                if (prefabContents.GetComponent<NetworkTransform>() == null)
                    prefabContents.AddComponent<NetworkTransform>();
                if (prefabContents.GetComponent<ColorFunProjectile>() == null)
                    prefabContents.AddComponent<ColorFunProjectile>();

                GameObject savedPrefab =
                    PrefabUtility.SaveAsPrefabAsset(prefabContents, ProjectilePrefabPath);
                if (savedPrefab == null)
                    Debug.LogError($"[ColorFunFlowSetupEditor] Could not save projectile prefab: {ProjectilePrefabPath}");

                return savedPrefab;
            }
            finally
            {
                if (existing != null)
                    PrefabUtility.UnloadPrefabContents(prefabContents);
                else
                    Object.DestroyImmediate(prefabContents);
            }
        }

        private static void AssignTexturesIfAny(GameObject instance, string charName)
        {
            string texFolder = $"{CharactersDir}/{charName}/textures";
            if (!AssetDatabase.IsValidFolder(texFolder)) return;

            var texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { texFolder });
            if (texGuids.Length == 0) return;

            var mainTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(texGuids[0]));
            if (mainTex == null) return;

            foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
            {
                foreach (var mat in renderer.sharedMaterials)
                {
                    if (mat != null && mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") == null)
                    {
                        mat.SetTexture("_BaseMap", mainTex);
                        EditorUtility.SetDirty(mat);
                    }
                    else if (mat != null && mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") == null)
                    {
                        mat.SetTexture("_MainTex", mainTex);
                        EditorUtility.SetDirty(mat);
                    }
                }
            }
        }

        private static string CreateNetworkPlayerPrefab()
        {
            string path = CharacterSelectNetworkPlayerPrefabPath;
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            GameObject prefabContents = existing != null
                ? PrefabUtility.LoadPrefabContents(path)
                : new GameObject("CharacterSelectNetworkPlayer");
            try
            {
                RemoveMissingScriptsRecursively(prefabContents);

                NetworkObject networkObject = prefabContents.GetComponent<NetworkObject>();
                if (networkObject == null)
                    networkObject = prefabContents.AddComponent<NetworkObject>();

                CharacterSelectNetworkPlayer networkPlayer =
                    prefabContents.GetComponent<CharacterSelectNetworkPlayer>();
                if (networkPlayer == null)
                    networkPlayer = prefabContents.AddComponent<CharacterSelectNetworkPlayer>();

                if (networkObject == null || networkPlayer == null)
                {
                    Debug.LogError("[ColorFunFlowSetupEditor] Could not restore required components on CharacterSelectNetworkPlayer.prefab.");
                    return null;
                }

                EditorUtility.SetDirty(prefabContents);
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(prefabContents, path);
                if (saved == null)
                {
                    Debug.LogError($"[ColorFunFlowSetupEditor] Could not save prefab: {path}");
                    return null;
                }

                AssetDatabase.SaveAssets();

                GameObject savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (savedPrefab == null ||
                    savedPrefab.GetComponent<NetworkObject>() == null ||
                    savedPrefab.GetComponent<CharacterSelectNetworkPlayer>() == null)
                {
                    Debug.LogError("[ColorFunFlowSetupEditor] Saved prefab is missing NetworkObject or CharacterSelectNetworkPlayer.");
                    return string.Empty;
                }

                return path;
            }
            finally
            {
                if (existing != null)
                    PrefabUtility.UnloadPrefabContents(prefabContents);
                else
                    Object.DestroyImmediate(prefabContents);
            }
        }

        private static void RemoveMissingScriptsRecursively(GameObject target)
        {
            if (target == null) return;

            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(target);
            for (int i = 0; i < target.transform.childCount; i++)
                RemoveMissingScriptsRecursively(target.transform.GetChild(i).gameObject);
        }

        private static void RebuildAndValidatePrefabTable(
            GameObject[] characterPrefabs, string characterSelectPrefabPath,
            GameObject projectilePrefab)
        {
            bool allRegistered = true;
            var characterPrefabPaths = new string[characterPrefabs.Length];

            for (int i = 0; i < characterPrefabs.Length; i++)
            {
                GameObject characterPrefab = characterPrefabs[i];
                if (characterPrefab != null)
                    characterPrefabPaths[i] = AssetDatabase.GetAssetPath(characterPrefab);

                if (!string.IsNullOrEmpty(characterPrefabPaths[i])) continue;

                Debug.LogError($"[ColorFunFlowSetupEditor] Could not resolve character prefab path at index {i}.");
                allRegistered = false;
            }

            string projectilePath = projectilePrefab != null
                ? AssetDatabase.GetAssetPath(projectilePrefab)
                : string.Empty;
            if (string.IsNullOrEmpty(projectilePath))
            {
                Debug.LogError("[ColorFunFlowSetupEditor] Could not resolve ColorFunProjectile prefab path.");
                allRegistered = false;
            }

            if (string.IsNullOrEmpty(characterSelectPrefabPath))
            {
                Debug.LogError("[ColorFunFlowSetupEditor] Could not resolve CharacterSelectNetworkPlayer prefab path.");
                allRegistered = false;
            }

            NetworkProjectConfigUtilities.RebuildPrefabTable();

            for (int i = 0; i < characterPrefabPaths.Length; i++)
            {
                string path = characterPrefabPaths[i];
                if (string.IsNullOrEmpty(path) || NetworkProjectConfigUtilities.TryGetPrefabId(path, out _))
                    continue;

                Debug.LogError($"[ColorFunFlowSetupEditor] Fusion no registró el prefab de personaje: {path}");
                allRegistered = false;
            }

            if (!string.IsNullOrEmpty(characterSelectPrefabPath) &&
                !NetworkProjectConfigUtilities.TryGetPrefabId(characterSelectPrefabPath, out _))
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] Fusion no registró el prefab de selección: {characterSelectPrefabPath}");
                allRegistered = false;
            }

            if (!string.IsNullOrEmpty(projectilePath) &&
                !NetworkProjectConfigUtilities.TryGetPrefabId(projectilePath, out _))
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] Fusion no registró el proyectil: {projectilePath}");
                allRegistered = false;
            }

            if (allRegistered)
                Debug.Log("[ColorFunFlowSetupEditor] Fusion registró los personajes, CharacterSelectNetworkPlayer y ColorFunProjectile.");
        }

        private static void SetupMainMenuScene()
        {
            string scenePath = "Assets/Scenes/MainMenu.unity";
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            var canvas = Object.FindFirstObjectByType<Canvas>();
            if (canvas == null)
            {
                Debug.LogError("Canvas not found in MainMenu.unity");
                return;
            }
            canvas.transform.localScale = Vector3.one;

            var oldPanel = canvas.transform.Find("MainMenuButtonsPanel");
            if (oldPanel != null) Object.DestroyImmediate(oldPanel.gameObject);

            var panelGo = new GameObject("MainMenuButtonsPanel", typeof(RectTransform));
            panelGo.transform.SetParent(canvas.transform, false);
            var panelRect = panelGo.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 0.5f);
            panelRect.anchorMax = new Vector2(0f, 0.5f);
            panelRect.pivot = new Vector2(0f, 0.5f);
            panelRect.anchoredPosition = new Vector2(60f, 0f);
            panelRect.sizeDelta = new Vector2(320f, 380f);

            var vlg = panelGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 20f;
            vlg.childAlignment = TextAnchor.MiddleLeft;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;

            var playBtn = CreateSpriteButton(panelGo.transform, "PlayBtn", $"{UiButtonsDir}/PlayBtn.png", new Vector2(280f, 90f));
            var multiBtn = CreateSpriteButton(panelGo.transform, "MultiplayerBtn", $"{UiButtonsDir}/MultiplayerBtn.png", new Vector2(280f, 90f));
            var soundBtn = CreateSpriteButton(panelGo.transform, "SoundBtn", $"{UiButtonsDir}/SoundBtn.png", new Vector2(90f, 90f));

            var controller = Object.FindFirstObjectByType<MainMenuController>();
            if (controller == null)
            {
                var ctrlGo = new GameObject("MainMenuController");
                controller = ctrlGo.AddComponent<MainMenuController>();
            }

            var so = new SerializedObject(controller);
            so.FindProperty("playBtn").objectReferenceValue = playBtn;
            so.FindProperty("multiplayerBtn").objectReferenceValue = multiBtn;
            so.FindProperty("soundBtn").objectReferenceValue = soundBtn;

            var videoPlayer = GameObject.Find("MenuVideoPlayer");
            if (videoPlayer != null)
                so.FindProperty("menuVideoAudioSource").objectReferenceValue = videoPlayer.GetComponent<AudioSource>();

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);
        }

        private static Button CreateSpriteButton(Transform parent, string name, string spritePath, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = size;

            var img = go.GetComponent<Image>();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            if (sprite != null)
            {
                img.sprite = sprite;
                img.preserveAspect = true;
            }
            else
            {
                Debug.LogError($"Button sprite not imported as a Sprite: {spritePath}");
            }
            img.color = Color.white;
            img.raycastTarget = true;
            return go.GetComponent<Button>();
        }

        private static void CreateCharacterSelectScene(GameObject[] charPrefabs)
        {
            string scenePath = "Assets/Scenes/CharacterSelect.unity";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0f, 1.45f, -4.8f);
                cam.transform.LookAt(new Vector3(0f, 0.95f, 0f));
                cam.fieldOfView = 38f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.025f, 0.035f, 0.08f);
            }

            var spawnPoint = new GameObject("PreviewSpawnPoint");
            spawnPoint.transform.position = new Vector3(0f, 0.12f, 0f);
            spawnPoint.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            var esGo = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.transform.localScale = Vector3.one;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var charBtnsGo = new GameObject("CharacterButtons", typeof(RectTransform),
                typeof(Image), typeof(HorizontalLayoutGroup));
            charBtnsGo.transform.SetParent(canvasGo.transform, false);
            var charBtnsRect = charBtnsGo.GetComponent<RectTransform>();
            charBtnsRect.anchorMin = new Vector2(0.5f, 0f);
            charBtnsRect.anchorMax = new Vector2(0.5f, 0f);
            charBtnsRect.pivot = new Vector2(0.5f, 0f);
            charBtnsRect.anchoredPosition = new Vector2(0f, 30f);
            charBtnsRect.sizeDelta = new Vector2(1040f, 96f);
            var charRowImage = charBtnsGo.GetComponent<Image>();
            charRowImage.color = new Color(0.025f, 0.04f, 0.08f, 0.72f);
            charRowImage.raycastTarget = false;
            var charLayout = charBtnsGo.GetComponent<HorizontalLayoutGroup>();
            charLayout.spacing = 14f;
            charLayout.childAlignment = TextAnchor.MiddleCenter;
            charLayout.childControlWidth = false;
            charLayout.childControlHeight = false;
            charLayout.childForceExpandWidth = false;
            charLayout.childForceExpandHeight = false;

            var charButtons = new Button[GameSessionConfig.CharacterNames.Length];
            for (int i = 0; i < GameSessionConfig.CharacterNames.Length; i++)
            {
                charButtons[i] = CreateTextButton(charBtnsGo.transform, GameSessionConfig.CharacterNames[i], new Vector2(160f, 60f));
            }

            var selectedText = CreateText(canvasGo.transform, "SelectedCharacterText", "Aqua", new Vector2(0f, 380f), 36);
            var selectedCard = new GameObject("SelectedCharacterCard", typeof(RectTransform), typeof(Image));
            selectedCard.transform.SetParent(canvasGo.transform, false);
            var selectedCardRect = selectedCard.GetComponent<RectTransform>();
            selectedCardRect.anchorMin = new Vector2(0.5f, 1f);
            selectedCardRect.anchorMax = new Vector2(0.5f, 1f);
            selectedCardRect.pivot = new Vector2(0.5f, 1f);
            selectedCardRect.anchoredPosition = new Vector2(0f, -34f);
            selectedCardRect.sizeDelta = new Vector2(560f, 72f);
            var selectedCardImage = selectedCard.GetComponent<Image>();
            selectedCardImage.color = new Color(0.025f, 0.04f, 0.08f, 0.78f);
            selectedCardImage.raycastTarget = false;
            selectedText.transform.SetParent(selectedCard.transform, false);
            var selectedTextRect = selectedText.rectTransform;
            selectedTextRect.anchorMin = Vector2.zero;
            selectedTextRect.anchorMax = Vector2.one;
            selectedTextRect.offsetMin = new Vector2(16f, 0f);
            selectedTextRect.offsetMax = new Vector2(-16f, 0f);
            selectedText.alignment = TextAnchor.MiddleCenter;
            selectedText.fontStyle = FontStyle.Bold;
            selectedText.color = Color.white;
            selectedText.raycastTarget = false;

            // Solo Panel
            var soloPanel = new GameObject("SoloPanel", typeof(RectTransform), typeof(Image));
            soloPanel.transform.SetParent(canvasGo.transform, false);
            var soloRect = soloPanel.GetComponent<RectTransform>();
            soloRect.anchorMin = new Vector2(1f, 0f);
            soloRect.anchorMax = new Vector2(1f, 0f);
            soloRect.pivot = new Vector2(1f, 0f);
            soloRect.anchoredPosition = new Vector2(-32f, 220f);
            soloRect.sizeDelta = new Vector2(300f, 104f);
            var soloPanelImage = soloPanel.GetComponent<Image>();
            soloPanelImage.color = new Color(0.025f, 0.04f, 0.08f, 0.78f);
            soloPanelImage.raycastTarget = false;
            var soloBtn = CreateTextButton(soloPanel.transform, "Jugar", new Vector2(220f, 70f));
            soloBtn.GetComponent<RectTransform>().anchorMin = new Vector2(0.5f, 0.5f);
            soloBtn.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0.5f);
            soloBtn.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);
            soloBtn.GetComponent<RectTransform>().anchoredPosition = Vector2.zero;
            soloBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(252f, 68f);

            // Multiplayer Panel
            var multiPanel = new GameObject("MultiplayerPanel", typeof(RectTransform), typeof(Image));
            multiPanel.transform.SetParent(canvasGo.transform, false);
            var multiRect = multiPanel.GetComponent<RectTransform>();
            multiRect.anchorMin = new Vector2(1f, 0.5f);
            multiRect.anchorMax = new Vector2(1f, 0.5f);
            multiRect.pivot = new Vector2(1f, 0.5f);
            multiRect.anchoredPosition = new Vector2(-32f, 0f);
            multiRect.sizeDelta = new Vector2(380f, 500f);
            var multiPanelImage = multiPanel.GetComponent<Image>();
            multiPanelImage.color = new Color(0.025f, 0.04f, 0.08f, 0.84f);
            multiPanelImage.raycastTarget = false;
            var vlg = multiPanel.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            var roomInput = CreateInputField(multiPanel.transform, "RoomNameInput", "Nombre o código de sala");
            roomInput.textComponent.color = Color.white;
            var hostBtn = CreateTextButton(multiPanel.transform, "Crear Sala (Host)", new Vector2(300f, 55f));
            var joinBtn = CreateTextButton(multiPanel.transform, "Unirse a Sala", new Vector2(300f, 55f));
            var mapDropdown = CreateDropdown(multiPanel.transform, "MapDropdown");
            var readyBtn = CreateTextButton(multiPanel.transform, "Confirmar", new Vector2(300f, 65f));
            var statusText = CreateText(multiPanel.transform, "StatusText", "Desconectado", Vector2.zero, 22);

            var ctrlGo = new GameObject("CharacterSelectController");
            var ctrl = ctrlGo.AddComponent<CharacterSelectController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("previewSpawnPoint").objectReferenceValue = spawnPoint.transform;

            var prefabsProp = so.FindProperty("characterPrefabs");
            prefabsProp.arraySize = charPrefabs.Length;
            for (int i = 0; i < charPrefabs.Length; i++)
                prefabsProp.GetArrayElementAtIndex(i).objectReferenceValue = charPrefabs[i];

            var btnsProp = so.FindProperty("characterButtons");
            btnsProp.arraySize = charButtons.Length;
            for (int i = 0; i < charButtons.Length; i++)
                btnsProp.GetArrayElementAtIndex(i).objectReferenceValue = charButtons[i];

            so.FindProperty("selectedCharacterText").objectReferenceValue = selectedText;
            so.FindProperty("soloPanel").objectReferenceValue = soloPanel;
            so.FindProperty("soloPlayButton").objectReferenceValue = soloBtn;
            so.FindProperty("multiplayerPanel").objectReferenceValue = multiPanel;
            so.FindProperty("roomNameInput").objectReferenceValue = roomInput;
            so.FindProperty("hostButton").objectReferenceValue = hostBtn;
            so.FindProperty("joinButton").objectReferenceValue = joinBtn;
            so.FindProperty("readyStartButton").objectReferenceValue = readyBtn;
            so.FindProperty("mapDropdown").objectReferenceValue = mapDropdown;
            so.FindProperty("multiplayerStatusText").objectReferenceValue = statusText;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static void SetupSampleScene(GameObject[] charPrefabs)
        {
            string scenePath = "Assets/Scenes/SampleScene.unity";
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (go != null && PrefabUtility.IsPrefabAssetMissing(go))
                {
                    Debug.Log($"[ColorFunFlowSetupEditor] Removing missing prefab instance: {go.name}");
                    Object.DestroyImmediate(go);
                }
            }

            var spawner = Object.FindFirstObjectByType<GameCharacterSpawner>();
            if (spawner == null)
            {
                var go = new GameObject("GameCharacterSpawner");
                spawner = go.AddComponent<GameCharacterSpawner>();
            }

            var so = new SerializedObject(spawner);
            var prefabsProp = so.FindProperty("characterPrefabs");
            prefabsProp.arraySize = charPrefabs.Length;
            for (int i = 0; i < charPrefabs.Length; i++)
                prefabsProp.GetArrayElementAtIndex(i).objectReferenceValue = charPrefabs[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            SetupGameplayMusic();
            SetupPodiumHudReferences();
            EditorSceneManager.SaveScene(scene);
        }

        private static void SetupPodiumHudReferences()
        {
            GameHUD hud = Object.FindFirstObjectByType<GameHUD>();
            if (hud == null)
            {
                Debug.LogWarning("[ColorFunFlowSetupEditor] No se encontró GameHUD en SampleScene.");
                return;
            }

            GameManagerNetworked gameManager = Object.FindFirstObjectByType<GameManagerNetworked>();
            GameObject podiumPanel = FindSceneGameObject("PodiumPanel");
            Text winnerText = FindSceneComponent<Text>("WinnerText");
            Button rematchButton = FindSceneComponent<Button>("RematchButton");
            Button returnButton = FindSceneComponent<Button>("LobbyButton");
            ParticleSystem victoryParticles = FindSceneComponent<ParticleSystem>("Neon_Confetti");

            SerializedObject hudObject = new SerializedObject(hud);
            AssignReference(hudObject, "gameManager", gameManager);
            AssignReference(hudObject, "podiumPanelRoot", podiumPanel);
            AssignReference(hudObject, "winnerText", winnerText);
            AssignReference(hudObject, "rematchButton", rematchButton);
            AssignReference(hudObject, "returnToLobbyButton", returnButton);
            AssignReference(hudObject, "victoryParticles", victoryParticles);
            hudObject.ApplyModifiedPropertiesWithoutUndo();

            if (podiumPanel == null || winnerText == null ||
                rematchButton == null || returnButton == null)
            {
                Debug.LogWarning("[ColorFunFlowSetupEditor] Faltan referencias del PodiumPanel en SampleScene.");
            }
            if (victoryParticles != null)
            {
                ParticleSystem.MainModule main = victoryParticles.main;
                main.playOnAwake = false;
                main.loop = false;
                victoryParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                victoryParticles.transform.SetParent(null, true);
                victoryParticles.gameObject.SetActive(true);
                EditorUtility.SetDirty(victoryParticles);
            }

            EditorUtility.SetDirty(hud);
        }

        private static GameObject FindSceneGameObject(string objectName)
        {
            Transform[] transforms =
                Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null && transforms[i].gameObject.name == objectName)
                    return transforms[i].gameObject;
            }

            return null;
        }

        private static T FindSceneComponent<T>(string objectName) where T : Component
        {
            T[] components =
                Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] != null && components[i].gameObject.name == objectName)
                    return components[i];
            }

            return null;
        }

        private static void AssignReference(SerializedObject serializedObject, string propertyName, Object value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null && value != null)
                property.objectReferenceValue = value;
        }

        private static void SetupGameplayMusic()
        {
            const string clipPath =
                "Assets/Sounds/I Saw Mommy Kissing Santa Claus (8-Bit Version) - 8 Bit Universe.mp3";
            AudioClip musicClip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
            if (musicClip == null)
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] No se encontró la música: {clipPath}");
                return;
            }

            GameManagerNetworked gameManager = Object.FindFirstObjectByType<GameManagerNetworked>();
            if (gameManager == null)
            {
                Debug.LogWarning("[ColorFunFlowSetupEditor] No se encontró GameManagerNetworked en SampleScene.");
                return;
            }

            AudioSource source = gameManager.GetComponent<AudioSource>();
            if (source == null)
                source = gameManager.gameObject.AddComponent<AudioSource>();

            source.clip = musicClip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0.4f;
            source.Stop();

            SerializedObject managerObject = new SerializedObject(gameManager);
            SerializedProperty musicProperty = managerObject.FindProperty("gameplayMusic");
            if (musicProperty == null)
            {
                Debug.LogError("[ColorFunFlowSetupEditor] No se encontró el campo gameplayMusic en GameManagerNetworked.");
                return;
            }

            musicProperty.objectReferenceValue = source;
            managerObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(source);
            EditorUtility.SetDirty(gameManager);
        }

        private static void SetupBuildSettings()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/Scenes/MainMenu.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/CharacterSelect.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/SampleScene.unity", true)
            };
        }

        private static Button CreateTextButton(Transform parent, string label, Vector2 size)
        {
            var go = new GameObject(label + "Btn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = size;
            go.GetComponent<Image>().color = new Color(0.2f, 0.5f, 0.9f, 1f);

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.sizeDelta = Vector2.zero;

            var txt = txtGo.GetComponent<Text>();
            txt.text = label;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.fontSize = 22;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.raycastTarget = false;

            return go.GetComponent<Button>();
        }

        private static Text CreateText(Transform parent, string name, string content, Vector2 pos, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchoredPosition = pos;
            rect.sizeDelta = new Vector2(400f, 60f);

            var txt = go.GetComponent<Text>();
            txt.text = content;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.fontSize = fontSize;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.raycastTarget = false;
            return txt;
        }

        private static InputField CreateInputField(Transform parent, string name, string placeholder)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(300f, 50f);
            go.GetComponent<Image>().color = Color.white;

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.sizeDelta = new Vector2(-20f, -10f);

            var txt = txtGo.GetComponent<Text>();
            txt.color = Color.black;
            txt.fontSize = 20;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var placeholderGo = new GameObject("Placeholder", typeof(RectTransform), typeof(Text));
            placeholderGo.transform.SetParent(go.transform, false);
            var placeholderRect = placeholderGo.GetComponent<RectTransform>();
            placeholderRect.anchorMin = Vector2.zero;
            placeholderRect.anchorMax = Vector2.one;
            placeholderRect.sizeDelta = new Vector2(-20f, -10f);
            var placeholderText = placeholderGo.GetComponent<Text>();
            placeholderText.text = placeholder;
            placeholderText.color = new Color(0.55f, 0.6f, 0.7f, 1f);
            placeholderText.fontSize = 20;
            placeholderText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            placeholderText.raycastTarget = false;

            var input = go.GetComponent<InputField>();
            input.textComponent = txt;
            input.placeholder = placeholderText;
            input.text = string.Empty;
            return input;
        }

        private static Dropdown CreateDropdown(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Dropdown));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(300f, 50f);
            go.GetComponent<Image>().color = Color.white;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            var lRect = labelGo.GetComponent<RectTransform>();
            lRect.anchorMin = Vector2.zero;
            lRect.anchorMax = Vector2.one;
            lRect.sizeDelta = new Vector2(-20f, 0f);
            var lTxt = labelGo.GetComponent<Text>();
            lTxt.color = Color.black;
            lTxt.fontSize = 20;
            lTxt.alignment = TextAnchor.MiddleLeft;
            lTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var dd = go.GetComponent<Dropdown>();
            dd.captionText = lTxt;
            return dd;
        }
    }
}
