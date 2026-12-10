using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ColorFun.Core;

namespace ColorFun.UI
{
    public class CharacterSelectController : MonoBehaviour
    {
        private const float PreviewCharacterHeight = 2.2f;
        private const float PreviewPlatformTopY = 0.12f;

        [Header("3D Character Display")]
        [SerializeField] private Transform previewSpawnPoint;
        [SerializeField] private GameObject[] characterPrefabs;

        [Header("Character Selection UI")]
        [SerializeField] private Button[] characterButtons;
        [SerializeField] private Text selectedCharacterText;

        [Header("Solo Mode UI")]
        [SerializeField] private GameObject soloPanel;
        [SerializeField] private Button soloPlayButton;

        [Header("Multiplayer Mode UI")]
        [SerializeField] private GameObject multiplayerPanel;
        [SerializeField] private InputField roomNameInput;
        [SerializeField] private Button hostButton;
        [SerializeField] private Button joinButton;
        [SerializeField] private Button readyStartButton;
        [SerializeField] private Dropdown mapDropdown;
        [SerializeField] private Text multiplayerStatusText;

        [SerializeField] private int sampleSceneBuildIndex = 2;

        private GameObject _currentPreview;
        private GameObject _previewPlatform;
        private GameObject[] _currentCharacterPrefabs;
        private readonly List<Material> _previewMaterials = new List<Material>();
        private Text _selectedMapLabel;
        private bool _pendingRoomHost;
        private static string _pendingConnectionStatus;

        public static void ReportConnectionFailure(string message)
        {
            _pendingConnectionStatus = message;
        }

        private void Start()
        {
            bool isMultiplayer = GameSessionConfig.IsMultiplayer;

            if (soloPanel != null) soloPanel.SetActive(!isMultiplayer);
            if (multiplayerPanel != null) multiplayerPanel.SetActive(isMultiplayer);
            if (characterButtons == null)
                characterButtons = new Button[0];

            BuildCharacterRoster();
            ConfigureCharacterButtons();
            ConfigurePreviewStage();
            ConfigureLobbyLayout();
            ConfigureMapSelection();

            for (int i = 0; i < characterButtons.Length; i++)
            {
                int index = i;
                if (characterButtons[i] != null)
                    characterButtons[i].onClick.AddListener(() => SelectCharacter(index));
            }

            if (soloPlayButton != null)
            {
                soloPlayButton.interactable = true;
                soloPlayButton.onClick.AddListener(OnSoloPlayClicked);
            }

            if (hostButton != null)
                hostButton.onClick.AddListener(() => ShowRoomConfirmation(true));
            if (joinButton != null)
                joinButton.onClick.AddListener(() => ShowRoomConfirmation(false));
            if (readyStartButton != null)
            {
                readyStartButton.interactable = true;
                readyStartButton.gameObject.SetActive(false);
                readyStartButton.onClick.AddListener(ConfirmRoomAndStart);
            }
            if (roomNameInput != null)
            {
                roomNameInput.text = string.Empty;
                roomNameInput.gameObject.SetActive(false);
            }

            int defaultCharacterIndex = ResolveAvailableCharacterIndex(GameSessionConfig.SelectedCharacterIndex);
            if (defaultCharacterIndex >= 0)
                SelectCharacter(defaultCharacterIndex);
            else
                Debug.LogError("[CharacterSelectController] Asigna al menos un prefab vigente (Aqua, Denia, Mel o PR).", this);

            if (!string.IsNullOrEmpty(_pendingConnectionStatus))
            {
                if (multiplayerStatusText != null)
                    multiplayerStatusText.text = _pendingConnectionStatus;
                _pendingConnectionStatus = null;
            }
        }

        private void OnDestroy()
        {
            if (_previewPlatform != null) Destroy(_previewPlatform);
            for (int i = 0; i < _previewMaterials.Count; i++)
            {
                if (_previewMaterials[i] != null) Destroy(_previewMaterials[i]);
            }
        }

        public void SelectCharacter(int index)
        {
            int resolvedIndex = ResolveAvailableCharacterIndex(index);
            if (resolvedIndex < 0)
            {
                return;
            }

            GameSessionConfig.SelectedCharacterIndex = resolvedIndex;

            if (_currentPreview != null)
                Destroy(_currentPreview);

            if (previewSpawnPoint != null)
            {
                CharacterController characterController =
                    _currentCharacterPrefabs[resolvedIndex].GetComponent<CharacterController>();
                float previewHeightOffset = characterController != null
                    ? characterController.height * 0.5f - characterController.center.y
                    : 0f;
                _currentPreview = Instantiate(_currentCharacterPrefabs[resolvedIndex],
                    previewSpawnPoint.position + Vector3.up * previewHeightOffset,
                    previewSpawnPoint.rotation);

                EnsurePreviewVisible(_currentPreview);
                NetworkObjectCleanup.RemovePreviewNetworkObject(_currentPreview);
                Animator animator = _currentPreview.GetComponentInChildren<Animator>();
                PlayIdle(animator);
            }

            string characterName = GameSessionConfig.CharacterNames[resolvedIndex];
            if (selectedCharacterText != null)
                selectedCharacterText.text = $"{characterName}  ·  SELECCIONADO";

            for (int i = 0; i < characterButtons.Length; i++)
            {
                if (characterButtons[i] == null) continue;
                Image image = characterButtons[i].targetGraphic as Image;
                if (image != null)
                    image.color = i == resolvedIndex
                        ? new Color(0.12f, 0.72f, 0.88f, 1f)
                        : _currentCharacterPrefabs[i] != null
                            ? new Color(0.16f, 0.22f, 0.34f, 0.92f)
                            : new Color(0.12f, 0.14f, 0.2f, 0.72f);
            }
        }

        private static void EnsurePreviewVisible(GameObject preview)
        {
            Transform[] transforms = preview.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (!transforms[i].gameObject.activeSelf)
                    transforms[i].gameObject.SetActive(true);
            }

            Renderer[] renderers = preview.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = default;
            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].enabled = true;
                renderers[i].forceRenderingOff = false;
                if (!hasBounds)
                {
                    bounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }

            if (renderers.Length == 0)
            {
                Debug.LogError($"[CharacterSelectController] {preview.name} has no renderers to display.", preview);
                return;
            }

            if (!hasBounds || bounds.size.y <= 0.001f) return;

            preview.transform.localScale *= PreviewCharacterHeight / bounds.size.y;

            hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                if (!hasBounds)
                {
                    bounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }

            if (hasBounds)
                preview.transform.position += Vector3.up * (PreviewPlatformTopY - bounds.min.y);
        }

        private void BuildCharacterRoster()
        {
            _currentCharacterPrefabs = new GameObject[GameSessionConfig.CharacterNames.Length];
            if (characterPrefabs != null)
            {
                for (int i = 0; i < characterPrefabs.Length; i++)
                {
                    GameObject prefab = characterPrefabs[i];
                    if (prefab == null) continue;

                    int characterIndex = GameSessionConfig.FindCharacterIndex(prefab.name);
                    if (characterIndex >= 0 && _currentCharacterPrefabs[characterIndex] == null)
                        _currentCharacterPrefabs[characterIndex] = prefab;
                }
            }

            for (int i = 0; i < _currentCharacterPrefabs.Length; i++)
            {
                if (_currentCharacterPrefabs[i] == null)
                    Debug.LogWarning($"Falta asignar el prefab de {GameSessionConfig.CharacterNames[i]} en CharacterSelectController.", this);
            }
        }

        private void ConfigureCharacterButtons()
        {
            var activeButtons = new List<Button>();
            for (int i = 0; characterButtons != null && i < characterButtons.Length; i++)
            {
                if (characterButtons[i] != null && activeButtons.Count < GameSessionConfig.CharacterNames.Length)
                    activeButtons.Add(characterButtons[i]);
                else if (characterButtons[i] != null)
                    characterButtons[i].gameObject.SetActive(false);
            }
            characterButtons = activeButtons.ToArray();

            for (int i = 0; i < characterButtons.Length; i++)
            {
                Button button = characterButtons[i];
                button.gameObject.name = $"{GameSessionConfig.CharacterNames[i]}Btn";
                button.interactable = _currentCharacterPrefabs[i] != null;

                Text label = button.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = GameSessionConfig.CharacterNames[i];
                    label.raycastTarget = false;
                }

                Image image = button.targetGraphic as Image;
                if (image != null)
                {
                    image.sprite = null;
                    image.color = _currentCharacterPrefabs[i] != null
                        ? new Color(0.16f, 0.22f, 0.34f, 0.92f)
                        : new Color(0.12f, 0.14f, 0.2f, 0.72f);
                    image.raycastTarget = true;
                }
            }
        }

        private int ResolveAvailableCharacterIndex(int requestedIndex)
        {
            if (_currentCharacterPrefabs == null || _currentCharacterPrefabs.Length == 0)
                return -1;

            int normalizedIndex = GameSessionConfig.NormalizeCharacterIndex(requestedIndex);
            if (_currentCharacterPrefabs[normalizedIndex] != null)
                return normalizedIndex;

            int defaultIndex = GameSessionConfig.DefaultCharacterIndex;
            if (_currentCharacterPrefabs[defaultIndex] != null)
                return defaultIndex;

            for (int i = 0; i < _currentCharacterPrefabs.Length; i++)
            {
                if (_currentCharacterPrefabs[i] != null) return i;
            }

            return -1;
        }

        private void ConfigurePreviewStage()
        {
            if (previewSpawnPoint == null)
            {
                GameObject spawn = new GameObject("PreviewSpawnPoint");
                previewSpawnPoint = spawn.transform;
                previewSpawnPoint.SetPositionAndRotation(new Vector3(0f, 0.05f, 0f),
                    Quaternion.Euler(0f, 180f, 0f));
            }

            GameObject platformRoot = GameObject.Find("CharacterPreviewPlatform");
            if (platformRoot == null)
            {
                platformRoot = new GameObject("CharacterPreviewPlatform");
                CreatePreviewPedestal(platformRoot.transform);
            }
            _previewPlatform = platformRoot;

            previewSpawnPoint.position = new Vector3(0f, 0.12f, 0f);
            Camera previewCamera = Camera.main;
            if (previewCamera != null)
            {
                previewCamera.transform.position = new Vector3(0f, 1.55f, -6f);
                previewCamera.transform.LookAt(new Vector3(0f, 1f, 0f));
                previewCamera.fieldOfView = 42f;
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = new Color(0.025f, 0.035f, 0.08f);
            }

            ConfigurePreviewLighting(platformRoot.transform);
        }

        private void CreatePreviewPedestal(Transform parent)
        {
            CreatePlatformDisc(parent, "PedestalBase", 1.92f, 0.2f, -0.08f,
                new Color(0.045f, 0.055f, 0.09f), Color.black, out Material baseMaterial);
            CreatePlatformDisc(parent, "PedestalRim", 1.76f, 0.08f, 0.02f,
                new Color(0.035f, 0.38f, 0.54f), new Color(0.02f, 0.28f, 0.42f), out Material rimMaterial);
            CreatePlatformDisc(parent, "PedestalTop", 1.58f, 0.1f, 0.07f,
                new Color(0.075f, 0.09f, 0.15f), new Color(0.015f, 0.035f, 0.07f), out Material topMaterial);
            if (baseMaterial != null) _previewMaterials.Add(baseMaterial);
            if (rimMaterial != null) _previewMaterials.Add(rimMaterial);
            if (topMaterial != null) _previewMaterials.Add(topMaterial);
            CreateGroundRing(parent);
        }

        private static void CreatePlatformDisc(Transform parent, string name, float diameter,
            float height, float y, Color baseColor, Color emission, out Material material)
        {
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = name;
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = new Vector3(0f, y, 0f);
            disc.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
            Collider collider = disc.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError($"No se encontró un shader compatible para {name}.");
                material = null;
                return;
            }

            material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", emission);
                material.EnableKeyword("_EMISSION");
            }
            disc.GetComponent<Renderer>().sharedMaterial = material;
        }

        private void CreateGroundRing(Transform parent)
        {
            GameObject ringObject = new GameObject("PedestalGlowRing");
            ringObject.transform.SetParent(parent, false);
            LineRenderer ring = ringObject.AddComponent<LineRenderer>();
            const int segments = 96;
            ring.positionCount = segments;
            ring.loop = true;
            ring.useWorldSpace = false;
            ring.alignment = LineAlignment.View;
            ring.widthMultiplier = 0.018f;
            ring.numCornerVertices = 4;
            ring.numCapVertices = 2;
            ring.startColor = new Color(0.08f, 0.55f, 0.72f, 1f);
            ring.endColor = ring.startColor;

            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * 2.05f, -0.13f, Mathf.Sin(angle) * 2.05f));
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                Material ringMaterial = new Material(shader);
                if (ringMaterial.HasProperty("_BaseColor"))
                    ringMaterial.SetColor("_BaseColor", ring.startColor);
                if (ringMaterial.HasProperty("_Color"))
                    ringMaterial.SetColor("_Color", ring.startColor);
                ring.sharedMaterial = ringMaterial;
                _previewMaterials.Add(ringMaterial);
            }
        }

        private static void ConfigurePreviewLighting(Transform parent)
        {
            Light[] sceneLights = FindObjectsByType<Light>();
            Light keyLight = null;
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i].type == LightType.Directional)
                {
                    keyLight = sceneLights[i];
                    break;
                }
            }

            if (keyLight == null)
            {
                GameObject keyObject = new GameObject("PreviewKeyLight");
                keyObject.transform.SetParent(parent, false);
                keyLight = keyObject.AddComponent<Light>();
                keyLight.type = LightType.Directional;
            }
            keyLight.color = new Color(1f, 0.91f, 0.8f);
            keyLight.intensity = 1.2f;
            keyLight.transform.rotation = Quaternion.Euler(38f, -28f, 0f);
            keyLight.shadows = LightShadows.Soft;

            CreateFillLight(parent, "PreviewFillLight",
                new Vector3(-2.2f, 1.7f, -1.2f), new Color(0.25f, 0.72f, 1f), 3f, 6f);
            CreateFillLight(parent, "PreviewRimLight",
                new Vector3(1.7f, 1.8f, 1.1f), new Color(0.55f, 0.4f, 1f), 3.5f, 5f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.12f, 0.15f, 0.24f);
            RenderSettings.ambientEquatorColor = new Color(0.055f, 0.07f, 0.12f);
            RenderSettings.ambientGroundColor = new Color(0.025f, 0.03f, 0.055f);
            RenderSettings.ambientIntensity = 0.8f;
            RenderSettings.fog = false;
        }

        private static void CreateFillLight(Transform parent, string name, Vector3 position,
            Color color, float intensity, float range)
        {
            GameObject lightObject = new GameObject(name);
            lightObject.transform.SetParent(parent, false);
            lightObject.transform.localPosition = position;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        private void ConfigureLobbyLayout()
        {
            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            RectTransform characterRow = characterButtons != null && characterButtons.Length > 0
                && characterButtons[0] != null
                ? characterButtons[0].transform.parent as RectTransform
                : null;
            if (characterRow != null)
            {
                SetAnchoredRect(characterRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(1040f, 96f));
                StylePanel(characterRow.gameObject, new Color(0.025f, 0.04f, 0.08f, 0.72f));

                HorizontalLayoutGroup layout = characterRow.GetComponent<HorizontalLayoutGroup>();
                if (layout != null)
                {
                    layout.spacing = 14f;
                    layout.childAlignment = TextAnchor.MiddleCenter;
                    layout.childControlWidth = false;
                    layout.childControlHeight = false;
                    layout.childForceExpandWidth = false;
                    layout.childForceExpandHeight = false;
                }
            }

            if (selectedCharacterText != null)
            {
                GameObject nameCard = GameObject.Find("SelectedCharacterCard");
                if (nameCard == null)
                {
                    nameCard = new GameObject("SelectedCharacterCard", typeof(RectTransform), typeof(Image));
                    nameCard.transform.SetParent(canvas.transform, false);
                }
                RectTransform cardRect = nameCard.GetComponent<RectTransform>();
                SetAnchoredRect(cardRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(560f, 72f));
                StylePanel(nameCard, new Color(0.025f, 0.04f, 0.08f, 0.78f));

                if (selectedCharacterText.transform.parent != nameCard.transform)
                    selectedCharacterText.transform.SetParent(nameCard.transform, false);
                RectTransform textRect = selectedCharacterText.rectTransform;
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = new Vector2(16f, 0f);
                textRect.offsetMax = new Vector2(-16f, 0f);
                selectedCharacterText.fontSize = 32;
                selectedCharacterText.fontStyle = FontStyle.Bold;
                selectedCharacterText.alignment = TextAnchor.MiddleCenter;
                selectedCharacterText.color = Color.white;
                selectedCharacterText.raycastTarget = false;
            }

            if (multiplayerPanel != null)
            {
                RectTransform panelRect = multiplayerPanel.GetComponent<RectTransform>();
                if (panelRect != null)
                    SetAnchoredRect(panelRect, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                        new Vector2(1f, 0.5f), new Vector2(-32f, 0f), new Vector2(380f, 500f));
                StylePanel(multiplayerPanel, new Color(0.025f, 0.04f, 0.08f, 0.84f));
                VerticalLayoutGroup layout = multiplayerPanel.GetComponent<VerticalLayoutGroup>();
                if (layout != null)
                {
                    layout.spacing = 12f;
                    layout.childAlignment = TextAnchor.UpperCenter;
                    layout.childControlWidth = false;
                    layout.childControlHeight = false;
                    layout.childForceExpandWidth = false;
                    layout.childForceExpandHeight = false;
                }
                StylePanelText(multiplayerStatusText, 18);
                if (multiplayerStatusText != null)
                    multiplayerStatusText.rectTransform.sizeDelta = new Vector2(320f, 70f);
                if (roomNameInput != null)
                {
                    Image inputImage = roomNameInput.GetComponent<Image>();
                    if (inputImage != null) inputImage.color = new Color(0.08f, 0.11f, 0.18f, 1f);
                    if (roomNameInput.textComponent != null)
                        roomNameInput.textComponent.color = Color.white;
                    Text placeholder = roomNameInput.placeholder as Text;
                    if (placeholder != null) placeholder.color = new Color(0.75f, 0.8f, 0.9f, 0.72f);
                }
            }

            if (soloPanel != null)
            {
                RectTransform panelRect = soloPanel.GetComponent<RectTransform>();
                if (panelRect != null)
                    SetAnchoredRect(panelRect, new Vector2(1f, 0f), new Vector2(1f, 0f),
                        new Vector2(1f, 0f), new Vector2(-32f, 220f), new Vector2(300f, 104f));
                StylePanel(soloPanel, new Color(0.025f, 0.04f, 0.08f, 0.78f));

                if (soloPlayButton != null)
                {
                    RectTransform buttonRect = soloPlayButton.GetComponent<RectTransform>();
                    SetAnchoredRect(buttonRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                        new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(252f, 68f));
                }
            }

            for (int i = 0; i < characterButtons.Length; i++)
            {
                Button button = characterButtons[i];
                if (button == null) continue;

                Graphic[] graphics = button.GetComponentsInChildren<Graphic>(true);
                for (int j = 0; j < graphics.Length; j++)
                    graphics[j].raycastTarget = graphics[j] == button.targetGraphic;
            }
        }

        private static void SetAnchoredRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void StylePanel(GameObject panel, Color color)
        {
            Image image = panel.GetComponent<Image>();
            if (image == null) image = panel.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static void StylePanelText(Text text, int fontSize)
        {
            if (text == null) return;
            text.fontSize = fontSize;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
        }

        private static void PlayIdle(Animator animator)
        {
            if (animator == null) return;

            animator.enabled = true;
            animator.applyRootMotion = false;
            RuntimeAnimatorController controller = animator.runtimeAnimatorController;
            if (controller != null)
            {
                AnimationClip[] clips = controller.animationClips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null && clips[i].name.IndexOf("Idle", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        clips[i].wrapMode = WrapMode.Loop;
                }
            }
            animator.Rebind();
            if (animator.HasState(0, Animator.StringToHash("Idle")))
                animator.Play("Idle", 0, 0f);
            animator.Update(0f);
        }

        private void ConfigureMapSelection()
        {
            GameSessionConfig.SelectedMapIndex = Mathf.Clamp(GameSessionConfig.SelectedMapIndex,
                0, GameSessionConfig.MapNames.Length - 1);
            if (mapDropdown != null)
                mapDropdown.gameObject.SetActive(false);

            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            GameObject row = new GameObject("MapSelection", typeof(RectTransform), typeof(Image));
            row.transform.SetParent(canvas.transform, false);
            RectTransform rowRect = row.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0.5f, 0f);
            rowRect.anchorMax = new Vector2(0.5f, 0f);
            rowRect.pivot = new Vector2(0.5f, 0f);
            rowRect.anchoredPosition = new Vector2(0f, 140f);
            rowRect.sizeDelta = new Vector2(560f, 56f);
            Image rowImage = row.GetComponent<Image>();
            rowImage.color = new Color(0.035f, 0.055f, 0.11f, 0.9f);
            rowImage.raycastTarget = false;

            Button previous = CreateMapArrow(row.transform, "PreviousMap", "<", 0f);
            Button next = CreateMapArrow(row.transform, "NextMap", ">", 1f);
            previous.onClick.AddListener(() => ChangeSelectedMap(-1));
            next.onClick.AddListener(() => ChangeSelectedMap(1));
            _selectedMapLabel = CreateMapLabel(row.transform);
            RefreshSelectedMapLabel();
        }

        private static Button CreateMapArrow(Transform parent, string name, string caption, float horizontalAnchor)
        {
            GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(horizontalAnchor, 0.5f);
            rect.anchorMax = new Vector2(horizontalAnchor, 0.5f);
            rect.pivot = new Vector2(horizontalAnchor, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(56f, 48f);
            Image image = buttonObject.GetComponent<Image>();
            image.color = new Color(0.12f, 0.72f, 0.88f, 1f);

            GameObject textObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(buttonObject.transform, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.sizeDelta = Vector2.zero;
            Text text = textObject.GetComponent<Text>();
            text.text = caption;
            text.alignment = TextAnchor.MiddleCenter;
            text.fontSize = 26;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.color = Color.white;
            text.raycastTarget = false;
            return buttonObject.GetComponent<Button>();
        }

        private static Text CreateMapLabel(Transform parent)
        {
            GameObject labelObject = new GameObject("SelectedMapName", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(parent, false);
            RectTransform rect = labelObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.offsetMin = new Vector2(64f, 0f);
            rect.offsetMax = new Vector2(-64f, 0f);
            Text label = labelObject.GetComponent<Text>();
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = 22;
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }

        private void ChangeSelectedMap(int direction)
        {
            int mapCount = GameSessionConfig.MapNames.Length;
            GameSessionConfig.SelectedMapIndex =
                (GameSessionConfig.SelectedMapIndex + direction + mapCount) % mapCount;
            RefreshSelectedMapLabel();
        }

        private void RefreshSelectedMapLabel()
        {
            if (_selectedMapLabel != null)
                _selectedMapLabel.text = $"MAPA  {GameSessionConfig.MapNames[GameSessionConfig.SelectedMapIndex]}";
        }

        private void OnSoloPlayClicked()
        {
            int characterIndex = ResolveAvailableCharacterIndex(GameSessionConfig.SelectedCharacterIndex);
            if (characterIndex < 0)
            {
                Debug.LogError("[CharacterSelectController] No hay prefabs vigentes asignados para iniciar Solo.", this);
                return;
            }

            GameSessionConfig.SelectedCharacterIndex = characterIndex;
            GameSessionConfig.IsMultiplayer = false;
            GameSessionConfig.IsHost = true;
            SceneManager.LoadScene(sampleSceneBuildIndex);
        }

        private void ShowRoomConfirmation(bool host)
        {
            if (roomNameInput == null || readyStartButton == null)
            {
                if (multiplayerStatusText != null)
                    multiplayerStatusText.text = "Falta asignar el campo de sala o el botón de confirmación.";
                return;
            }

            _pendingRoomHost = host;
            _pendingConnectionStatus = null;
            roomNameInput.gameObject.SetActive(true);
            readyStartButton.gameObject.SetActive(true);
            SetButtonLabel(readyStartButton, host ? "Crear" : "Unirse");
            if (multiplayerStatusText != null)
                multiplayerStatusText.text = host
                    ? "Escribe el nombre de la sala y confirma para crearla."
                    : "Escribe el nombre o código de la sala y confirma para unirte.";
            roomNameInput.ActivateInputField();
        }

        private static void SetButtonLabel(Button button, string label)
        {
            Text buttonText = button.GetComponentInChildren<Text>(true);
            if (buttonText != null)
                buttonText.text = label;
        }

        private void ConfirmRoomAndStart()
        {
            int characterIndex = ResolveAvailableCharacterIndex(GameSessionConfig.SelectedCharacterIndex);
            if (characterIndex < 0)
            {
                Debug.LogError("[CharacterSelectController] No hay prefabs vigentes asignados para iniciar Multijugador.", this);
                return;
            }

            string roomName = roomNameInput != null ? roomNameInput.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(roomName))
            {
                if (multiplayerStatusText != null)
                    multiplayerStatusText.text = "Escribe un nombre de sala antes de confirmar.";
                if (roomNameInput != null)
                    roomNameInput.ActivateInputField();
                return;
            }

            GameSessionConfig.SelectedCharacterIndex = characterIndex;
            GameSessionConfig.IsMultiplayer = true;
            GameSessionConfig.IsHost = _pendingRoomHost;
            GameSessionConfig.RoomName = roomName;

            if (multiplayerStatusText != null)
                multiplayerStatusText.text = _pendingRoomHost
                    ? $"Creando sala \"{roomName}\"..."
                    : $"Buscando sala \"{roomName}\"...";

            if (hostButton != null) hostButton.interactable = false;
            if (joinButton != null) joinButton.interactable = false;
            if (readyStartButton != null) readyStartButton.interactable = false;
            SceneManager.LoadScene(sampleSceneBuildIndex);
        }
    }

    internal static class NetworkObjectCleanup
    {
        public static void RemovePreviewNetworkObject(GameObject preview)
        {
            Fusion.NetworkBehaviour[] networkBehaviours =
                preview.GetComponentsInChildren<Fusion.NetworkBehaviour>(true);
            for (int i = 0; i < networkBehaviours.Length; i++)
                networkBehaviours[i].enabled = false;

            Fusion.NetworkObject[] networkObjects =
                preview.GetComponentsInChildren<Fusion.NetworkObject>(true);
            for (int i = 0; i < networkObjects.Length; i++)
            {
                if (networkObjects[i] != null)
                    Object.Destroy(networkObjects[i]);
            }
        }
    }
}
