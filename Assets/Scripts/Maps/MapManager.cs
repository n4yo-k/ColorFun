using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;
using ColorFun.Core;

namespace ColorFun.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class MapManager : NetworkBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SkyTintId = Shader.PropertyToID("_SkyTint");
        private static readonly int GroundColorId = Shader.PropertyToID("_GroundColor");

        [Header("Map Data")]
        [SerializeField] private MapThemeData[] mapThemes = new MapThemeData[0];
        [Tooltip("Mismo orden que Map Themes; cada contenedor aloja obstáculos y VFX propios del mapa.")]
        [SerializeField] private GameObject[] mapEnvironmentContainers = new GameObject[0];

        [Header("Scene Visuals")]
        [SerializeField] private Light directionalLight;
        [SerializeField] private Renderer[] stadiumRingRenderers = new Renderer[0];
        [SerializeField] private Renderer[] environmentRenderers = new Renderer[0];
        [SerializeField] private Renderer hazardPitRenderer;
        [SerializeField, Min(0f)] private float ringEmissionMultiplier = 1.4f;

        [Header("Debug")]
        [SerializeField] private bool enableMapHotkeys = true;

        [Networked] public int CurrentMapIndex { get; set; }

        public static MapManager Instance { get; private set; }
        public event Action<MapThemeData> OnMapChanged;

        private ChangeDetector _changeDetector;
        private Material _initialSkybox;
        private Material _runtimeSkybox;
        private Material _runtimeSkyboxSource;
        private int _lastAppliedMapIndex = int.MinValue;
        private MaterialPropertyBlock _propertyBlock;

        public MapThemeData CurrentTheme
        {
            get
            {
                if (mapThemes == null || CurrentMapIndex < 0 || CurrentMapIndex >= mapThemes.Length)
                    return null;
                return mapThemes[CurrentMapIndex];
            }
        }

        public override void Spawned()
        {
            Instance = this;
            _changeDetector = GetChangeDetector(ChangeDetector.Source.SimulationState);
            _propertyBlock = new MaterialPropertyBlock();
            _initialSkybox = RenderSettings.skybox;
            ResolveSceneReferences();
            if (mapThemes == null || mapThemes.Length == 0)
                Debug.LogError("[MapManager] El arreglo Map Themes está vacío. Ejecuta ColorFun/Maps/Setup 10 Sample Maps o asígnalo en el Inspector.", this);
            else if (mapEnvironmentContainers == null || mapEnvironmentContainers.Length != mapThemes.Length)
                Debug.LogWarning("[MapManager] Map Environment Containers debe tener un contenedor por cada Map Theme, en el mismo orden.", this);

            if (Object.HasStateAuthority)
            {
                CurrentMapIndex = -1;
                SelectMap(GameSessionConfig.SelectedMapIndex);
            }

            if (CurrentTheme != null)
                ApplyCurrentMap();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
            if (_runtimeSkybox != null)
            {
                Destroy(_runtimeSkybox);
                _runtimeSkybox = null;
                _runtimeSkyboxSource = null;
            }
        }

        public override void Render()
        {
            if (_changeDetector == null) return;

            foreach (string change in _changeDetector.DetectChanges(this))
            {
                if (change == nameof(CurrentMapIndex))
                    ApplyCurrentMap();
            }
        }

        protected override void Update()
        {
            base.Update();

            if (!enableMapHotkeys || !Application.isPlaying || !(Application.isEditor || Debug.isDebugBuild))
                return;

            for (int i = 0; i < 9; i++)
            {
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i)))
                {
                    RequestDebugMap(i);
                    return;
                }
            }

            if (Input.GetKeyDown(KeyCode.Alpha0))
                RequestDebugMap(9);
        }

        public int SelectRandomMap()
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
            {
                Debug.LogWarning("[MapManager] SelectRandomMap solo puede ejecutarse en State Authority.", this);
                return CurrentMapIndex;
            }

            List<int> candidates = new List<int>();
            if (mapThemes != null)
            {
                for (int i = 0; i < mapThemes.Length; i++)
                {
                    if (mapThemes[i] == null) continue;
                    if (mapThemes.Length > 1 && i == CurrentMapIndex) continue;
                    candidates.Add(i);
                }
            }

            if (candidates.Count == 0 && IsValidMapIndex(CurrentMapIndex))
                candidates.Add(CurrentMapIndex);

            if (candidates.Count == 0)
            {
                Debug.LogError("[MapManager] Asigna al menos un MapThemeData válido en Map Themes.", this);
                return CurrentMapIndex;
            }

            int selectedIndex = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            SetCurrentMap(selectedIndex);
            return selectedIndex;
        }

        public bool SelectMap(int mapIndex)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
            {
                Debug.LogWarning("[MapManager] SelectMap solo puede ejecutarse en State Authority.", this);
                return false;
            }

            if (!IsValidMapIndex(mapIndex))
            {
                Debug.LogError($"[MapManager] Índice de mapa inválido o sin MapThemeData: {mapIndex}.", this);
                return false;
            }

            SetCurrentMap(mapIndex);
            return true;
        }

        public void GetGameplayMultipliers(out float gravityMultiplier, out float frictionMultiplier)
        {
            MapThemeData theme = CurrentTheme;
            gravityMultiplier = theme != null ? Mathf.Max(0f, theme.gravityMultiplier) : 1f;
            frictionMultiplier = theme != null ? Mathf.Max(0f, theme.frictionMultiplier) : 1f;
        }

        private void RequestDebugMap(int index)
        {
            if (Object == null || !Object.IsValid) return;
            if (Object.HasStateAuthority)
                SelectMap(index);
            else
                RPC_RequestDebugMap(index);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestDebugMap(int index)
        {
            if (!(Application.isEditor || Debug.isDebugBuild)) return;
            SelectMap(index);
        }

        private void SetCurrentMap(int mapIndex)
        {
            CurrentMapIndex = mapIndex;
            ApplyCurrentMap();
        }

        private bool IsValidMapIndex(int index)
        {
            return mapThemes != null && index >= 0 && index < mapThemes.Length && mapThemes[index] != null;
        }

        private void ApplyCurrentMap()
        {
            if (!IsValidMapIndex(CurrentMapIndex))
            {
                if (CurrentMapIndex >= 0)
                    Debug.LogError($"[MapManager] No existe MapThemeData para índice {CurrentMapIndex}.", this);
                return;
            }

            if (_lastAppliedMapIndex == CurrentMapIndex) return;
            ResolveSceneReferences();

            MapThemeData theme = mapThemes[CurrentMapIndex];
            ApplyEnvironmentContainers(CurrentMapIndex);
            ApplyLightingAndFog(theme);
            ApplyMaterials(theme);

            _lastAppliedMapIndex = CurrentMapIndex;
            OnMapChanged?.Invoke(theme);

            AudioManager audioManager = FindAnyObjectByType<AudioManager>();
            if (audioManager != null)
                audioManager.PlayMapCue(theme);

            Debug.Log($"[MapManager] Mapa activo: {theme.mapName} ({theme.specialMechanic}).", this);
        }

        private void ApplyEnvironmentContainers(int activeIndex)
        {
            if (mapEnvironmentContainers == null) return;
            for (int i = 0; i < mapEnvironmentContainers.Length; i++)
            {
                GameObject container = mapEnvironmentContainers[i];
                if (container != null && container.activeSelf != (i == activeIndex))
                    container.SetActive(i == activeIndex);
            }
        }

        private void ApplyLightingAndFog(MapThemeData theme)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = theme.skyColor;
            RenderSettings.ambientEquatorColor = Color.Lerp(theme.skyColor, theme.fogColor, 0.45f);
            RenderSettings.ambientGroundColor = theme.fogColor;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = theme.fogColor;
            RenderSettings.fogDensity = Mathf.Max(0f, theme.fogDensity);

            ApplySkybox(theme);

            if (directionalLight != null)
            {
                directionalLight.color = theme.directionalLightColor;
                directionalLight.intensity = theme.directionalLightIntensity;
                RenderSettings.sun = directionalLight;
            }

            DynamicGI.UpdateEnvironment();
        }

        private void ApplySkybox(MapThemeData theme)
        {
            Material source = theme.skyboxMaterial != null ? theme.skyboxMaterial : _initialSkybox;
            if (source == null) source = RenderSettings.skybox;
            if (source == null) return;

            if (_runtimeSkybox == null || _runtimeSkyboxSource != source)
            {
                if (_runtimeSkybox != null) Destroy(_runtimeSkybox);
                _runtimeSkybox = new Material(source)
                {
                    name = $"{theme.mapName}_RuntimeSkybox"
                };
                _runtimeSkyboxSource = source;
            }

            if (_runtimeSkybox.HasProperty(SkyTintId))
                _runtimeSkybox.SetColor(SkyTintId, theme.skyColor);
            if (_runtimeSkybox.HasProperty(GroundColorId))
                _runtimeSkybox.SetColor(GroundColorId, theme.fogColor);
            RenderSettings.skybox = _runtimeSkybox;
        }

        private void ApplyMaterials(MapThemeData theme)
        {
            if (theme.environmentMaterial != null && environmentRenderers != null)
            {
                for (int i = 0; i < environmentRenderers.Length; i++)
                {
                    if (environmentRenderers[i] != null)
                        environmentRenderers[i].sharedMaterial = theme.environmentMaterial;
                }
            }

            if (theme.hazardMaterial != null && hazardPitRenderer != null)
                hazardPitRenderer.sharedMaterial = theme.hazardMaterial;

            if (stadiumRingRenderers == null) return;
            for (int i = 0; i < stadiumRingRenderers.Length; i++)
            {
                Renderer ring = stadiumRingRenderers[i];
                if (ring == null) continue;

                ring.GetPropertyBlock(_propertyBlock);
                if (ring.sharedMaterial != null)
                {
                    if (ring.sharedMaterial.HasProperty(BaseColorId))
                        _propertyBlock.SetColor(BaseColorId, theme.stadiumRingColor);
                    else if (ring.sharedMaterial.HasProperty(LegacyColorId))
                        _propertyBlock.SetColor(LegacyColorId, theme.stadiumRingColor);

                    if (ring.sharedMaterial.HasProperty(EmissionColorId))
                        _propertyBlock.SetColor(EmissionColorId, theme.stadiumRingColor * ringEmissionMultiplier);
                }
                ring.SetPropertyBlock(_propertyBlock);
            }
        }

        private void ResolveSceneReferences()
        {
            if (directionalLight == null)
            {
                Light[] lights = FindObjectsByType<Light>();
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i].type != LightType.Directional) continue;
                    directionalLight = lights[i];
                    break;
                }
            }

            if (hazardPitRenderer == null)
            {
                GameObject hazard = GameObject.Find("HazardPit");
                if (hazard != null) hazardPitRenderer = hazard.GetComponent<Renderer>();
            }

            if (stadiumRingRenderers == null || stadiumRingRenderers.Length == 0)
            {
                Renderer[] renderers = FindObjectsByType<Renderer>();
                List<Renderer> rings = new List<Renderer>();
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null && renderers[i].name.Contains("Stadium_Ring"))
                        rings.Add(renderers[i]);
                }
                stadiumRingRenderers = rings.ToArray();
            }

            if (environmentRenderers == null || environmentRenderers.Length == 0)
                environmentRenderers = stadiumRingRenderers;
        }
    }
}
