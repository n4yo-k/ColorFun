using UnityEngine;

namespace ColorFun.Player
{
    /// <summary>
    /// Manejador cosmético y visual del personaje.
    /// Vincula las apariencias de los 8 jugadores definidos en Assets/Design (Player 01 a 08),
    /// configurando proporciones Chibi-Gothic (cabezas grandes, ojos expresivos) y paletas características.
    /// </summary>
    public class PlayerAppearance : MonoBehaviour
    {
        [System.Serializable]
        public struct CharacterDesignProfile
        {
            public string characterName;
            public Color primaryColor;
            public Color secondaryColor;
            public Color eyeColor;
            public float headScaleMultiplier;
            public Texture2D portraitTexture;
        }

        [Header("Mesh Hierarchy")]
        [SerializeField] private Transform headTransform;
        [SerializeField] private Transform bodyTransform;
        [SerializeField] private MeshRenderer bodyRenderer;
        [SerializeField] private MeshRenderer headRenderer;
        [SerializeField] private MeshRenderer leftEyeRenderer;
        [SerializeField] private MeshRenderer rightEyeRenderer;

        [Header("Preset Profiles (8 Jugadores)")]
        [SerializeField] private CharacterDesignProfile[] characterProfiles;

        private MaterialPropertyBlock _propBlock;
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorProp = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _propBlock = new MaterialPropertyBlock();
            BindVisualHierarchy();
            if (characterProfiles == null || characterProfiles.Length < 8)
            {
                InitializeDefaultChibiGothicProfiles();
            }
            ApplyProfile(0);
        }

        private void BindVisualHierarchy()
        {
            Transform visuals = transform.Find("LiveVisuals");
            if (visuals == null) visuals = transform;

            if (headTransform == null) headTransform = visuals.Find("Head");
            if (bodyTransform == null) bodyTransform = visuals.Find("Body");
            if (bodyRenderer == null && bodyTransform != null) bodyRenderer = bodyTransform.GetComponent<MeshRenderer>();
            if (headRenderer == null && headTransform != null) headRenderer = headTransform.GetComponent<MeshRenderer>();

            if (headTransform != null)
            {
                Transform leftEye = headTransform.Find("EyeLeft");
                Transform rightEye = headTransform.Find("EyeRight");
                if (leftEyeRenderer == null && leftEye != null) leftEyeRenderer = leftEye.GetComponent<MeshRenderer>();
                if (rightEyeRenderer == null && rightEye != null) rightEyeRenderer = rightEye.GetComponent<MeshRenderer>();
            }
        }

        public void ApplyProfile(int playerIndex)
        {
            if (characterProfiles == null || characterProfiles.Length == 0) return;
            int idx = Mathf.Clamp(playerIndex, 0, characterProfiles.Length - 1);
            var p = characterProfiles[idx];

            if (headTransform != null)
            {
                headTransform.localScale = Vector3.one * p.headScaleMultiplier;
            }

            if (bodyRenderer != null)
            {
                bodyRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorProp, p.primaryColor);
                bodyRenderer.SetPropertyBlock(_propBlock);
            }

            if (headRenderer != null)
            {
                headRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorProp, p.secondaryColor);
                headRenderer.SetPropertyBlock(_propBlock);
            }

            if (leftEyeRenderer != null)
            {
                leftEyeRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorProp, p.eyeColor);
                _propBlock.SetColor(EmissionColorProp, p.eyeColor * 1.5f);
                leftEyeRenderer.SetPropertyBlock(_propBlock);
            }

            if (rightEyeRenderer != null)
            {
                rightEyeRenderer.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorProp, p.eyeColor);
                _propBlock.SetColor(EmissionColorProp, p.eyeColor * 1.5f);
                rightEyeRenderer.SetPropertyBlock(_propBlock);
            }
        }

        private void InitializeDefaultChibiGothicProfiles()
        {
            characterProfiles = new CharacterDesignProfile[8]
            {
                new CharacterDesignProfile
                {
                    characterName = "Player 01 - Scarlet Imp",
                    primaryColor = new Color(0.92f, 0.18f, 0.22f),
                    secondaryColor = new Color(0.35f, 0.10f, 0.15f),
                    eyeColor = new Color(1.0f, 0.95f, 0.40f),
                    headScaleMultiplier = 1.35f
                },
                new CharacterDesignProfile
                {
                    characterName = "Player 02 - Toxic Slime",
                    primaryColor = new Color(0.20f, 0.95f, 0.35f),
                    secondaryColor = new Color(0.12f, 0.35f, 0.18f),
                    eyeColor = new Color(0.85f, 1.0f, 0.20f),
                    headScaleMultiplier = 1.40f
                },
                new CharacterDesignProfile
                {
                    characterName = "Player 03 - Abyssal Shade",
                    primaryColor = new Color(0.55f, 0.15f, 0.85f),
                    secondaryColor = new Color(0.15f, 0.10f, 0.25f),
                    eyeColor = new Color(0.40f, 0.95f, 1.0f),
                    headScaleMultiplier = 1.38f
                },
                new CharacterDesignProfile
                {
                    characterName = "Player 04 - Solar Horn",
                    primaryColor = new Color(0.98f, 0.80f, 0.10f),
                    secondaryColor = new Color(0.45f, 0.35f, 0.05f),
                    eyeColor = new Color(1.0f, 0.35f, 0.10f),
                    headScaleMultiplier = 1.35f
                },
                new CharacterDesignProfile
                {
                    characterName = "Player 05 - Glacial Wisp",
                    primaryColor = new Color(0.35f, 0.85f, 0.98f),
                    secondaryColor = new Color(0.12f, 0.30f, 0.45f),
                    eyeColor = new Color(0.95f, 0.45f, 0.85f),
                    headScaleMultiplier = 1.42f
                },
                new CharacterDesignProfile
                {
                    characterName = "Player 06 - Bubblegum Skull",
                    primaryColor = new Color(0.95f, 0.35f, 0.75f),
                    secondaryColor = new Color(0.38f, 0.12f, 0.28f),
                    eyeColor = new Color(0.20f, 0.95f, 0.95f),
                    headScaleMultiplier = 1.35f
                },
                new CharacterDesignProfile
                {
                    characterName = "Player 07 - Pumpkin Ghoul",
                    primaryColor = new Color(0.98f, 0.48f, 0.12f),
                    secondaryColor = new Color(0.32f, 0.15f, 0.05f),
                    eyeColor = new Color(0.95f, 0.98f, 0.20f),
                    headScaleMultiplier = 1.36f
                },
                new CharacterDesignProfile
                {
                    characterName = "Player 08 - Cobalt Knight",
                    primaryColor = new Color(0.15f, 0.38f, 0.95f),
                    secondaryColor = new Color(0.08f, 0.15f, 0.35f),
                    eyeColor = new Color(1.0f, 0.85f, 0.25f),
                    headScaleMultiplier = 1.35f
                }
            };
        }
    }
}
