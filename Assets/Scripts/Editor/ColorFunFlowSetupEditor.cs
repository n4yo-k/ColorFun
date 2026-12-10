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
        private const string UiButtonsDir = "Assets/UI/Buttons";

        [MenuItem("ColorFun/Setup Full Character & Menu Flow")]
        public static void SetupAll()
        {
            EnsureDir("Assets/Prefabs");
            EnsureDir(PrefabsDir);
            EnsureDir(NetPrefabsDir);

            var controller = CreateAnimatorController();
            if (controller == null) return;
            var charPrefabs = CreateCharacterPrefabs(controller);
            if (charPrefabs == null) return;
            var netPlayerPrefab = CreateNetworkPlayerPrefab();
            if (netPlayerPrefab == null) return;

            SetupMainMenuScene();
            CreateCharacterSelectScene(charPrefabs, netPlayerPrefab);
            SetupSampleScene(charPrefabs);
            SetupBuildSettings();

            AssetDatabase.SaveAssets();
            RebuildAndValidatePrefabTable(charPrefabs, netPlayerPrefab);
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
            var charPrefabs = CreateCharacterPrefabs(controller);
            if (charPrefabs == null) return;
            var netPlayerPrefab = CreateNetworkPlayerPrefab();
            if (netPlayerPrefab == null) return;

            CreateCharacterSelectScene(charPrefabs, netPlayerPrefab);
            SetupSampleScene(charPrefabs);

            AssetDatabase.SaveAssets();
            RebuildAndValidatePrefabTable(charPrefabs, netPlayerPrefab);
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

        private static GameObject[] CreateCharacterPrefabs(AnimatorController controller)
        {
            if (controller == null)
            {
                Debug.LogError("[ColorFunFlowSetupEditor] No se pudo crear CharacterBaseController.");
                return null;
            }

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
                if (instance.GetComponent<NetworkObject>() == null)
                    instance.AddComponent<NetworkObject>();
                if (instance.GetComponent<PlayerNetworkController>() == null)
                    instance.AddComponent<PlayerNetworkController>();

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

        private static NetworkObject CreateNetworkPlayerPrefab()
        {
            string path = $"{NetPrefabsDir}/CharacterSelectNetworkPlayer.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null
                && existing.GetComponent<NetworkObject>() != null
                && existing.GetComponent<CharacterSelectNetworkPlayer>() != null)
                return existing.GetComponent<NetworkObject>();

            GameObject prefabContents = existing != null
                ? PrefabUtility.LoadPrefabContents(path)
                : new GameObject("CharacterSelectNetworkPlayer");
            try
            {
                if (prefabContents.GetComponent<NetworkObject>() == null)
                    prefabContents.AddComponent<NetworkObject>();
                if (prefabContents.GetComponent<CharacterSelectNetworkPlayer>() == null)
                    prefabContents.AddComponent<CharacterSelectNetworkPlayer>();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(prefabContents, path);
                return saved != null ? saved.GetComponent<NetworkObject>() : null;
            }
            finally
            {
                if (existing != null)
                    PrefabUtility.UnloadPrefabContents(prefabContents);
                else
                    Object.DestroyImmediate(prefabContents);
            }
        }

        private static void RebuildAndValidatePrefabTable(
            GameObject[] characterPrefabs, NetworkObject characterSelectPrefab)
        {
            NetworkProjectConfigUtilities.RebuildPrefabTable();
            bool allRegistered = true;

            for (int i = 0; i < characterPrefabs.Length; i++)
            {
                string path = AssetDatabase.GetAssetPath(characterPrefabs[i]);
                if (NetworkProjectConfigUtilities.TryGetPrefabId(path, out _)) continue;

                Debug.LogError($"[ColorFunFlowSetupEditor] Fusion no registró el prefab de personaje: {path}");
                allRegistered = false;
            }

            string networkPlayerPath = AssetDatabase.GetAssetPath(characterSelectPrefab.gameObject);
            if (!NetworkProjectConfigUtilities.TryGetPrefabId(networkPlayerPath, out _))
            {
                Debug.LogError($"[ColorFunFlowSetupEditor] Fusion no registró el prefab de selección: {networkPlayerPath}");
                allRegistered = false;
            }

            if (allRegistered)
                Debug.Log("[ColorFunFlowSetupEditor] Fusion registró los cuatro personajes y CharacterSelectNetworkPlayer.");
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

        private static void CreateCharacterSelectScene(GameObject[] charPrefabs, NetworkObject netPlayerPrefab)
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
            EditorSceneManager.SaveScene(scene);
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
