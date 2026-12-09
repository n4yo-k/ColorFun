using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using ColorFun.Player;

namespace ColorFun.Editor
{
    public static class ColorFunGiaCharacterSetupEditor
    {
        private const string GiaFolder = "Assets/3dDesign/Characters/Gia";
        private const string GiDollFbxPath = GiaFolder + "/GiDoll.fbx";
        private const string WalkFbxPath = GiaFolder + "/Maria WProp J J Ong@Catwalk Walk Forward.fbx";
        private const string ControllerPath = GiaFolder + "/GiaAnimatorController.controller";
        private const string VisualChildName = "GiDoll_Visuals";

        [MenuItem("ColorFun/Characters/1. Create Gia Animator Controller")]
        public static AnimatorController CreateGiaAnimatorController()
        {
            EnsureWalkClipLoops();

            AnimationClip walkClip = LoadWalkClip();
            if (walkClip == null)
            {
                Debug.LogError($"[ColorFun] No se encontró el clip 'Catwalk Walk' en: {WalkFbxPath}");
                return null;
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }
            else
            {
                // Limpiar parámetros y estados previos para regenerar limpio
                foreach (var param in controller.parameters.ToArray())
                {
                    controller.RemoveParameter(param);
                }

                var sm = controller.layers[0].stateMachine;
                foreach (var state in sm.states.ToArray())
                {
                    sm.RemoveState(state.state);
                }
            }

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);

            AnimatorStateMachine rootStateMachine = controller.layers[0].stateMachine;
            AnimatorState idleState = rootStateMachine.AddState("Idle");
            idleState.motion = null;
            rootStateMachine.defaultState = idleState;

            AnimatorState walkState = rootStateMachine.AddState("Walk");
            walkState.motion = walkClip;

            AnimatorStateTransition toWalk = idleState.AddTransition(walkState);
            toWalk.hasExitTime = false;
            toWalk.duration = 0.1f;
            toWalk.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            AnimatorStateTransition toIdle = walkState.AddTransition(idleState);
            toIdle.hasExitTime = false;
            toIdle.duration = 0.1f;
            toIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[ColorFun] GiaAnimatorController creado/actualizado en: {ControllerPath}");
            return controller;
        }

        [MenuItem("ColorFun/Characters/2. Setup Player_Local_Chibi with GiDoll")]
        public static void SetupPlayerLocalChibi()
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                controller = CreateGiaAnimatorController();
                if (controller == null) return;
            }

            GameObject giDollPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GiDollFbxPath);
            if (giDollPrefab == null)
            {
                Debug.LogError($"[ColorFun] No se encontró GiDoll.fbx en: {GiDollFbxPath}");
                return;
            }

            Avatar giDollAvatar = LoadGiDollAvatar();
            if (giDollAvatar == null)
            {
                Debug.LogWarning($"[ColorFun] No se encontró GiDollAvatar en {GiDollFbxPath}. Verifica que el Rig esté en Humanoid.");
            }

            GameObject playerObj = GameObject.Find("Player_Local_Chibi");
            if (playerObj == null)
            {
                Debug.LogError("[ColorFun] No se encontró 'Player_Local_Chibi' en la escena activa.");
                return;
            }

            Undo.RegisterFullObjectHierarchyUndo(playerObj, "Setup GiDoll on Player_Local_Chibi");

            // 1. Ocultar malla/cápsula provisional sin tocar CharacterController ni colliders de gameplay
            DisableProvisionalVisuals(playerObj);

            // 2. Reemplazar instancia previa de GiDoll_Visuals si existe
            Transform existingVisual = playerObj.transform.Find(VisualChildName);
            if (existingVisual != null)
            {
                Undo.DestroyObjectImmediate(existingVisual.gameObject);
            }

            GameObject visualInstance = (GameObject)PrefabUtility.InstantiatePrefab(giDollPrefab, playerObj.transform);
            visualInstance.name = VisualChildName;
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.identity;
            visualInstance.transform.localScale = Vector3.one;

            // 3. Ajustar escala para que coincida con la altura del CharacterController (1.6m)
            CharacterController cc = playerObj.GetComponent<CharacterController>();
            float targetHeight = cc != null ? cc.height : 1.6f;
            FitVisualHeightToTarget(visualInstance, targetHeight);

            // 4. Configurar Animator en GiDoll_Visuals
            Animator animator = visualInstance.GetComponent<Animator>();
            if (animator == null)
            {
                animator = visualInstance.AddComponent<Animator>();
            }

            animator.avatar = giDollAvatar;
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            // 5. Asignar referencias en PlayerNetworkController
            PlayerNetworkController pnc = playerObj.GetComponent<PlayerNetworkController>();
            if (pnc != null)
            {
                SerializedObject so = new SerializedObject(pnc);
                SerializedProperty visualsProp = so.FindProperty("liveVisualsRoot");
                if (visualsProp != null) visualsProp.objectReferenceValue = visualInstance;

                SerializedProperty animProp = so.FindProperty("characterAnimator");
                if (animProp != null) animProp.objectReferenceValue = animator;

                so.ApplyModifiedProperties();
            }

            EditorUtility.SetDirty(playerObj);
            EditorSceneManager.MarkSceneDirty(playerObj.scene);

            Debug.Log("[ColorFun] Player_Local_Chibi configurado con GiDoll_Visuals, GiDollAvatar, GiaAnimatorController y NetworkMecanimAnimator.");
        }

        private static void EnsureWalkClipLoops()
        {
            ModelImporter importer = AssetImporter.GetAtPath(WalkFbxPath) as ModelImporter;
            if (importer == null) return;

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
            {
                clips = importer.defaultClipAnimations;
            }

            bool changed = false;
            for (int i = 0; i < clips.Length; i++)
            {
                if (!clips[i].loopTime)
                {
                    clips[i].loopTime = true;
                    changed = true;
                }
            }

            if (changed)
            {
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
        }

        private static AnimationClip LoadWalkClip()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(WalkFbxPath);
            AnimationClip fallback = null;

            foreach (Object asset in assets)
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    if (clip.name.Contains("Catwalk Walk"))
                    {
                        return clip;
                    }
                    if (fallback == null) fallback = clip;
                }
            }

            return fallback;
        }

        private static Avatar LoadGiDollAvatar()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(GiDollFbxPath);
            Avatar fallback = null;

            foreach (Object asset in assets)
            {
                if (asset is Avatar avatar)
                {
                    if (avatar.name == "GiDollAvatar") return avatar;
                    if (fallback == null) fallback = avatar;
                }
            }

            return fallback;
        }

        private static void DisableProvisionalVisuals(GameObject playerObj)
        {
            // Deshabilitar MeshRenderer en el root si tenía una cápsula provisional
            MeshRenderer rootRenderer = playerObj.GetComponent<MeshRenderer>();
            if (rootRenderer != null)
            {
                rootRenderer.enabled = false;
            }

            // Deshabilitar hijos visuales provisionales comunes sin tocar colliders de gameplay
            string[] provisionalNames = { "Visuals", "Capsule", "Model", "Mesh", "Placeholder" };
            foreach (Transform child in playerObj.transform)
            {
                if (child.name == VisualChildName) continue;

                bool isProvisional = provisionalNames.Any(n => child.name.Contains(n));
                if (isProvisional && child.GetComponent<Collider>() == null)
                {
                    child.gameObject.SetActive(false);
                }
            }
        }

        private static void FitVisualHeightToTarget(GameObject visualInstance, float targetHeight)
        {
            Renderer[] renderers = visualInstance.GetComponentsInChildren<Renderer>();
            if (renderers == null || renderers.Length == 0) return;

            Bounds combinedBounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                combinedBounds.Encapsulate(renderers[i].bounds);
            }

            float currentHeight = combinedBounds.size.y;
            if (currentHeight > 0.01f)
            {
                float scaleFactor = targetHeight / currentHeight;
                visualInstance.transform.localScale = Vector3.one * scaleFactor;
            }
        }
    }
}
