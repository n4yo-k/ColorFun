using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ColorFun.Core;

namespace ColorFun.UI
{
    public class CharacterSelectController : MonoBehaviour
    {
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
        private Material _platformMaterial;
        private Material _platformAccentMaterial;
        private Text _selectedMapLabel;

        private void Start()
        {
            bool isMultiplayer = GameSessionConfig.IsMultiplayer;

            if (soloPanel != null) soloPanel.SetActive(!isMultiplayer);
            if (multiplayerPanel != null) multiplayerPanel.SetActive(isMultiplayer);

            ConfigurePreviewStage();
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
                hostButton.onClick.AddListener(() => ShowFusionUnavailable());
            if (joinButton != null)
                joinButton.onClick.AddListener(() => ShowFusionUnavailable());
            if (readyStartButton != null)
            {
                readyStartButton.interactable = false;
                readyStartButton.onClick.AddListener(() => ShowFusionUnavailable());
            }

            SelectCharacter(Mathf.Clamp(GameSessionConfig.SelectedCharacterIndex, 0,
                Mathf.Max(0, characterPrefabs.Length - 1)));

            if (isMultiplayer)
                ShowFusionUnavailable();
        }

        private void OnDestroy()
        {
            if (_previewPlatform != null) Destroy(_previewPlatform);
            if (_platformMaterial != null) Destroy(_platformMaterial);
            if (_platformAccentMaterial != null) Destroy(_platformAccentMaterial);
        }

        public void SelectCharacter(int index)
        {
            if (characterPrefabs == null || index < 0 || index >= characterPrefabs.Length)
                return;

            if (characterPrefabs[index] == null)
            {
                Debug.LogError($"No hay prefab asignado para el personaje {index}.", this);
                return;
            }

            GameSessionConfig.SelectedCharacterIndex = index;

            if (_currentPreview != null)
                Destroy(_currentPreview);

            if (previewSpawnPoint != null)
            {
                _currentPreview = Instantiate(characterPrefabs[index],
                    previewSpawnPoint.position, previewSpawnPoint.rotation);

                NetworkObjectCleanup.RemovePreviewNetworkObject(_currentPreview);
                Animator animator = _currentPreview.GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    animator.enabled = true;
                    animator.Play("Idle", 0, 0f);
                }
            }

            string characterName = index < GameSessionConfig.CharacterNames.Length
                ? GameSessionConfig.CharacterNames[index]
                : characterPrefabs[index].name;
            if (selectedCharacterText != null)
                selectedCharacterText.text = $"{characterName}  ·  SELECCIONADO";

            for (int i = 0; i < characterButtons.Length; i++)
            {
                if (characterButtons[i] == null) continue;
                Image image = characterButtons[i].targetGraphic as Image;
                if (image != null)
                    image.color = i == index
                        ? new Color(0.12f, 0.72f, 0.88f, 1f)
                        : new Color(0.16f, 0.22f, 0.34f, 0.92f);
            }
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

            GameObject platformRoot = new GameObject("CharacterPreviewPlatform");
            _previewPlatform = platformRoot;
            CreatePlatformDisc(platformRoot.transform, "PlatformAccent", 1.65f, 0.18f,
                new Color(0.08f, 0.75f, 0.92f), new Color(0.02f, 0.4f, 0.8f), out _platformAccentMaterial);
            CreatePlatformDisc(platformRoot.transform, "PlatformTop", 1.48f, 0.2f,
                new Color(0.07f, 0.09f, 0.16f), new Color(0.03f, 0.08f, 0.18f), out _platformMaterial);

            previewSpawnPoint.position = new Vector3(0f, 0.12f, 0f);
            Camera previewCamera = Camera.main;
            if (previewCamera != null)
            {
                previewCamera.transform.position = new Vector3(0f, 1.45f, -4.8f);
                previewCamera.transform.LookAt(new Vector3(0f, 0.95f, 0f));
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = new Color(0.025f, 0.035f, 0.08f);
            }
        }

        private static void CreatePlatformDisc(Transform parent, string name, float diameter,
            float height, Color baseColor, Color emission, out Material material)
        {
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = name;
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = Vector3.zero;
            disc.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
            Collider collider = disc.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            material = new Material(shader);
            material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", emission);
                material.EnableKeyword("_EMISSION");
            }
            disc.GetComponent<Renderer>().sharedMaterial = material;
        }

        private void ConfigureMapSelection()
        {
            GameSessionConfig.SelectedMapIndex = Mathf.Clamp(GameSessionConfig.SelectedMapIndex,
                0, GameSessionConfig.MapNames.Length - 1);
            if (mapDropdown != null)
                mapDropdown.gameObject.SetActive(false);

            Canvas canvas = FindFirstObjectByType<Canvas>();
            if (canvas == null) return;

            GameObject row = new GameObject("MapSelection", typeof(RectTransform), typeof(Image));
            row.transform.SetParent(canvas.transform, false);
            RectTransform rowRect = row.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0.5f, 0f);
            rowRect.anchorMax = new Vector2(0.5f, 0f);
            rowRect.pivot = new Vector2(0.5f, 0f);
            rowRect.anchoredPosition = new Vector2(0f, 125f);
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
            GameSessionConfig.IsMultiplayer = false;
            SceneManager.LoadScene(sampleSceneBuildIndex);
        }

        private void ShowFusionUnavailable()
        {
            if (multiplayerStatusText != null)
                multiplayerStatusText.text =
                    "Photon Fusion 2 no está instalado/configurado en este proyecto. La sesión no se iniciará.";
            Debug.LogError("No se puede iniciar Multijugador: falta integrar Photon Fusion 2 y su NetworkRunner.", this);
        }
    }

    internal static class NetworkObjectCleanup
    {
        public static void RemovePreviewNetworkObject(GameObject preview)
        {
            Fusion.NetworkObject networkObject = preview.GetComponent<Fusion.NetworkObject>();
            if (networkObject != null)
                Object.Destroy(networkObject);
        }
    }
}
