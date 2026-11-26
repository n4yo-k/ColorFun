using System;
using Fusion;
using UnityEngine;
using ColorFun.Hazards;

namespace ColorFun.Biomes
{
    public enum BiomeType : byte
    {
        ToxicAcid = 0,    // Foso de ácido verde corrosivo
        ScorchingLava = 1, // Magma incandescente y ardiente
        CosmicAbyss = 2    // Abismo espacial sin fondo
    }

    /// <summary>
    /// Gestor de biomas y entornos de la arena.
    /// Controla la apariencia, shaders, iluminación y tipo de peligro del foso inferior.
    /// Totalmente sincronizado a través de Photon Fusion 2.
    /// </summary>
    public class BiomeManager : NetworkBehaviour
    {
        public static BiomeManager Instance { get; private set; }

        [Header("Scene References")]
        [SerializeField] private MeshRenderer pitRenderer;
        [SerializeField] private Collider pitCollider;

        [Header("Biome Presets")]
        [SerializeField] private BiomeType defaultBiome = BiomeType.ToxicAcid;

        [Networked] public BiomeType CurrentBiome { get; set; } = BiomeType.ToxicAcid;

        public event Action<BiomeType> OnBiomeChanged;

        private Material _pitMaterialInstance;
        private bool _networkSpawned;
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorProp = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            if (Instance == null) Instance = this;
            EnsurePitReferences();
        }

        private void Start()
        {
            if (!_networkSpawned) ApplyBiomeVisuals(defaultBiome);
        }

        public override void Spawned()
        {
            _networkSpawned = true;
            EnsurePitReferences();
            if (Object.HasStateAuthority)
            {
                SetBiome(defaultBiome);
            }
            else
            {
                ApplyBiomeVisuals(CurrentBiome);
            }
        }

        private void EnsurePitReferences()
        {
            if (pitRenderer == null)
            {
                var pit = GameObject.Find("HazardPit_Acid") ?? GameObject.Find("HazardPit");
                if (pit != null)
                {
                    pitRenderer = pit.GetComponent<MeshRenderer>();
                    pitCollider = pit.GetComponent<Collider>();
                }
            }

            if (pitRenderer != null && _pitMaterialInstance == null)
            {
                _pitMaterialInstance = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                pitRenderer.material = _pitMaterialInstance;
            }
        }

        /// <summary>
        /// Cambia el bioma activo del mapa con autoridad de red.
        /// </summary>
        public void SetBiome(BiomeType biome)
        {
            CurrentBiome = biome;
            ApplyBiomeVisuals(biome);
            OnBiomeChanged?.Invoke(biome);
        }

        public void ApplyBiomeVisuals(BiomeType biome)
        {
            EnsurePitReferences();

            switch (biome)
            {
                case BiomeType.ToxicAcid:
                    SetupAcidBiome();
                    break;

                case BiomeType.ScorchingLava:
                    SetupLavaBiome();
                    break;

                case BiomeType.CosmicAbyss:
                    SetupAbyssBiome();
                    break;
            }
        }

        private void SetupAcidBiome()
        {
            if (_pitMaterialInstance != null)
            {
                Color acidGreen = new Color(0.045f, 0.17f, 0.06f, 1f);
                _pitMaterialInstance.SetColor(BaseColorProp, acidGreen);
                _pitMaterialInstance.EnableKeyword("_EMISSION");
                _pitMaterialInstance.SetColor(EmissionColorProp, new Color(0.1f, 0.55f, 0.14f) * 0.45f);
            }

            if (pitCollider != null)
            {
                SwapHazardComponent<AcidHazard>();
            }

            RenderSettings.ambientLight = new Color(0.25f, 0.38f, 0.25f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.10f, 0.25f, 0.12f);
            RenderSettings.fogDensity = 0.015f;
            SetCameraBackground(new Color(0.018f, 0.035f, 0.055f));
        }

        private void SetupLavaBiome()
        {
            if (_pitMaterialInstance != null)
            {
                Color lavaRed = new Color(1.0f, 0.22f, 0.02f, 1.0f);
                _pitMaterialInstance.SetColor(BaseColorProp, lavaRed);
                _pitMaterialInstance.EnableKeyword("_EMISSION");
                _pitMaterialInstance.SetColor(EmissionColorProp, new Color(1.0f, 0.45f, 0.05f) * 2.8f);
            }

            if (pitCollider != null)
            {
                SwapHazardComponent<LavaHazard>();
            }

            RenderSettings.ambientLight = new Color(0.45f, 0.22f, 0.12f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.35f, 0.10f, 0.02f);
            RenderSettings.fogDensity = 0.02f;
            SetCameraBackground(new Color(0.075f, 0.014f, 0.012f));
        }

        private void SetupAbyssBiome()
        {
            if (_pitMaterialInstance != null)
            {
                Color abyssBlack = new Color(0.04f, 0.02f, 0.08f, 0.95f);
                _pitMaterialInstance.SetColor(BaseColorProp, abyssBlack);
                _pitMaterialInstance.EnableKeyword("_EMISSION");
                _pitMaterialInstance.SetColor(EmissionColorProp, new Color(0.15f, 0.05f, 0.35f) * 0.8f);
            }

            if (pitCollider != null)
            {
                SwapHazardComponent<AbyssHazard>();
            }

            RenderSettings.ambientLight = new Color(0.12f, 0.12f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.05f, 0.02f, 0.10f);
            RenderSettings.fogDensity = 0.025f;
            SetCameraBackground(new Color(0.015f, 0.008f, 0.045f));
        }

        private void SetCameraBackground(Color color)
        {
            Camera biomeCamera = Camera.main;
            if (biomeCamera == null) return;

            biomeCamera.clearFlags = CameraClearFlags.SolidColor;
            biomeCamera.backgroundColor = color;
        }

        private void SwapHazardComponent<T>() where T : HazardBase
        {
            if (pitCollider == null) return;

            var oldHazards = pitCollider.GetComponents<HazardBase>();
            bool hasDesiredHazard = false;
            foreach (var h in oldHazards)
            {
                if (h is T && !hasDesiredHazard)
                {
                    hasDesiredHazard = true;
                }
                else
                {
                    Destroy(h);
                }
            }

            if (!hasDesiredHazard)
            {
                pitCollider.gameObject.AddComponent<T>();
            }
        }

        public override void Render()
        {
            // Clientes locales reconcilian el bioma
            ApplyBiomeVisuals(CurrentBiome);
        }
    }
}
