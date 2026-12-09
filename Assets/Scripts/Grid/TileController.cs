using System.Collections.Generic;
using UnityEngine;
using ColorFun.Core;

namespace ColorFun.Grid
{
    /// <summary>
    /// Controlador modular de cada baldosa del tablero 8x8.
    /// Gestiona el temblor de advertencia (0.8s), cambio de material/emisión, caída animada y visual de Slime.
    /// </summary>
    public class TileController : MonoBehaviour
    {
        [Header("Modular Component References")]
        [SerializeField] private MeshRenderer tileRenderer;
        [SerializeField] private Collider tileCollider;
        [SerializeField] private GameObject slimeOverlayVisual;

        [Header("Warning Juice Tuning (0.8s previos al colapso)")]
        [SerializeField] private float shakeAmplitudeX = 0.08f;
        [SerializeField] private float shakeAmplitudeY = 0.06f;
        [SerializeField] private float shakeFrequency = 48f;
        [SerializeField] private Color warningEmissionColor = new Color(1.0f, 0.25f, 0.05f) * 2.2f;
        [SerializeField] private Color slimeFallbackColor = new Color(0.20f, 0.90f, 0.25f);

        public int TileIndex { get; private set; }
        public TileColorType CurrentColor { get; private set; }
        public bool IsPhysicallyActive { get; private set; } = true;
        public bool IsWarningActive { get; private set; }
        public bool IsSlimeActive { get; private set; }
        public bool IsLavaOverheatWarningActive { get; private set; }
        public bool IsIceSurfaceActive { get; private set; }

        private TileColorVisual[] _palette;
        private Material _warningMaterial;
        private Material _slimeMaterial;
        private MaterialPropertyBlock _propBlock;
        private MaterialPropertyBlock _rimPropBlock;
        private MeshRenderer _rimRenderer;
        private Color _lavaOverheatEmissionColor = new Color(3.5f, 0.12f, 0.015f, 1f);

        private Vector3 _restLocalPosition;
        private Quaternion _restLocalRotation;
        private float _shakeSeed;

        private static Mesh _hexBodyMesh;
        private static Mesh _hexRimMesh;
        private static Material _hexBodyMaterial;
        private static Material _hexRimMaterial;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private void Awake()
        {
            if (tileRenderer == null) tileRenderer = GetComponentInChildren<MeshRenderer>();
            if (tileCollider == null) tileCollider = GetComponent<Collider>();

            _propBlock = new MaterialPropertyBlock();
            _restLocalPosition = transform.localPosition;
            _restLocalRotation = transform.localRotation;

            CreateHexVisual();
            if (slimeOverlayVisual != null) slimeOverlayVisual.SetActive(false);
        }

        private void CreateHexVisual()
        {
            Material tileMaterial = tileRenderer != null ? tileRenderer.sharedMaterial : null;
            MeshRenderer[] originalRenderers = GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < originalRenderers.Length; i++)
            {
                originalRenderers[i].enabled = false;
            }

            if (_hexBodyMesh == null) _hexBodyMesh = CreateBeveledHexMesh();
            if (_hexRimMesh == null) _hexRimMesh = CreateHexRimMesh();
            if (_hexBodyMaterial == null) _hexBodyMaterial = CreateBodyMaterial(tileMaterial);
            if (_hexRimMaterial == null) _hexRimMaterial = CreateRimMaterial();

            GameObject visual = new GameObject("HexTileVisual");
            visual.transform.SetParent(transform, false);
            Vector3 scale = transform.lossyScale;
            visual.transform.localScale = new Vector3(
                1f / Mathf.Max(Mathf.Abs(scale.x), 0.0001f),
                1f / Mathf.Max(Mathf.Abs(scale.y), 0.0001f),
                1f / Mathf.Max(Mathf.Abs(scale.z), 0.0001f));

            MeshFilter bodyFilter = visual.AddComponent<MeshFilter>();
            bodyFilter.sharedMesh = _hexBodyMesh;
            tileRenderer = visual.AddComponent<MeshRenderer>();
            tileRenderer.sharedMaterial = _hexBodyMaterial;

            MeshCollider hexCollider = visual.AddComponent<MeshCollider>();
            hexCollider.sharedMesh = _hexBodyMesh;
            if (tileCollider != null)
            {
                tileCollider.enabled = false;
                Destroy(tileCollider);
            }
            tileCollider = hexCollider;

            GameObject rim = new GameObject("Emissive_Rim");
            rim.transform.SetParent(visual.transform, false);
            MeshFilter rimFilter = rim.AddComponent<MeshFilter>();
            rimFilter.sharedMesh = _hexRimMesh;
            _rimRenderer = rim.AddComponent<MeshRenderer>();
            _rimRenderer.sharedMaterial = _hexRimMaterial;
        }

        private static Material CreateBodyMaterial(Material source)
        {
            Material material = source != null ? new Material(source) : null;
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    Debug.LogError("[TileController] No se encontró Universal Render Pipeline/Lit para las baldosas.");
                    return null;
                }

                material = new Material(shader);
            }

            material.name = "Runtime Glossy Hex Tile";
            material.enableInstancing = true;
            material.SetFloat("_Smoothness", 0.82f);
            material.EnableKeyword("_EMISSION");
            return material;
        }

        private static Mesh CreateBeveledHexMesh()
        {
            const float radius = 2.1f;
            float[] ringRadii = { radius * 0.91f, radius, radius * 0.95f, radius * 0.89f };
            float[] ringHeights = { 0f, 0.055f, 0.245f, 0.3f };
            List<Vector3> vertices = new List<Vector3>(26);
            List<int> triangles = new List<int>(72);

            for (int ring = 0; ring < ringRadii.Length; ring++)
            {
                for (int corner = 0; corner < 6; corner++)
                {
                    float angle = corner * Mathf.PI / 3f;
                    vertices.Add(new Vector3(
                        Mathf.Sin(angle) * ringRadii[ring],
                        ringHeights[ring],
                        Mathf.Cos(angle) * ringRadii[ring]));
                }
            }

            for (int ring = 0; ring < ringRadii.Length - 1; ring++)
            {
                int lower = ring * 6;
                int upper = (ring + 1) * 6;
                for (int corner = 0; corner < 6; corner++)
                {
                    int next = (corner + 1) % 6;
                    triangles.Add(lower + corner);
                    triangles.Add(lower + next);
                    triangles.Add(upper + next);
                    triangles.Add(lower + corner);
                    triangles.Add(upper + next);
                    triangles.Add(upper + corner);
                }
            }

            int bottomCenter = vertices.Count;
            vertices.Add(new Vector3(0f, 0f, 0f));
            int topCenter = vertices.Count;
            vertices.Add(new Vector3(0f, ringHeights[ringHeights.Length - 1], 0f));
            int topRing = (ringRadii.Length - 1) * 6;
            for (int corner = 0; corner < 6; corner++)
            {
                int next = (corner + 1) % 6;
                triangles.Add(bottomCenter);
                triangles.Add(next);
                triangles.Add(corner);
                triangles.Add(topCenter);
                triangles.Add(topRing + corner);
                triangles.Add(topRing + next);
            }

            Mesh mesh = new Mesh { name = "Beveled Hex Tile" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateHexRimMesh()
        {
            const float outerRadius = 2.02f;
            const float innerRadius = 1.91f;
            const float height = 0.305f;
            Vector3[] vertices = new Vector3[12];
            int[] triangles = new int[36];

            for (int corner = 0; corner < 6; corner++)
            {
                float angle = corner * Mathf.PI / 3f;
                float sin = Mathf.Sin(angle);
                float cos = Mathf.Cos(angle);
                vertices[corner * 2] = new Vector3(sin * outerRadius, height, cos * outerRadius);
                vertices[corner * 2 + 1] = new Vector3(sin * innerRadius, height, cos * innerRadius);
            }

            for (int corner = 0; corner < 6; corner++)
            {
                int next = (corner + 1) % 6;
                int outerA = corner * 2;
                int innerA = outerA + 1;
                int outerB = next * 2;
                int innerB = outerB + 1;
                int triangle = corner * 6;
                triangles[triangle] = outerA;
                triangles[triangle + 1] = outerB;
                triangles[triangle + 2] = innerB;
                triangles[triangle + 3] = outerA;
                triangles[triangle + 4] = innerB;
                triangles[triangle + 5] = innerA;
            }

            Mesh mesh = new Mesh { name = "Hex Tile Emissive Rim" };
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Material CreateRimMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("[TileController] No se encontró Universal Render Pipeline/Lit para el borde hexagonal.");
                return null;
            }

            Material material = new Material(shader)
            {
                name = "Runtime Hex Tile Rim",
                enableInstancing = true
            };
            material.SetColor("_BaseColor", new Color(0.7f, 0.9f, 1f));
            material.SetColor("_EmissionColor", new Color(0.65f, 0.85f, 1.5f));
            material.SetFloat("_Smoothness", 0.82f);
            material.EnableKeyword("_EMISSION");
            return material;
        }

        public void Configure(int index, TileColorVisual[] palette, Material warningMaterial, Material slimeMaterial)
        {
            TileIndex = index;
            _palette = palette;
            _warningMaterial = warningMaterial;
            _slimeMaterial = slimeMaterial;
            _restLocalPosition = transform.localPosition;
            _restLocalRotation = transform.localRotation;
            _shakeSeed = index * 1.37f;
        }

        public void SetColor(TileColorType colorType)
        {
            CurrentColor = colorType;
            RefreshVisualMaterial();
        }

        public void SetWarningState(bool warningActive)
        {
            if (!IsPhysicallyActive) warningActive = false;
            if (IsWarningActive == warningActive) return;

            IsWarningActive = warningActive;

            if (!IsWarningActive)
            {
                transform.localPosition = _restLocalPosition;
            }

            RefreshVisualMaterial();
        }

        public void SetSlimeState(bool slimeActive)
        {
            if (IsSlimeActive == slimeActive) return;
            IsSlimeActive = slimeActive;

            if (slimeOverlayVisual != null)
            {
                slimeOverlayVisual.SetActive(slimeActive);
            }

            RefreshVisualMaterial();
        }

        public void SetIceSurface(bool iceSurfaceActive)
        {
            if (IsIceSurfaceActive == iceSurfaceActive)
            {
                ApplyIceSmoothness();
                return;
            }

            IsIceSurfaceActive = iceSurfaceActive;
            ApplyIceSmoothness();
        }

        public void SetLavaOverheatWarning(bool warningActive, Color emissionColor)
        {
            if (!IsPhysicallyActive) warningActive = false;
            if (IsLavaOverheatWarningActive == warningActive && !warningActive) return;

            IsLavaOverheatWarningActive = warningActive;
            if (!warningActive)
            {
                if (_rimRenderer != null) _rimRenderer.SetPropertyBlock(null);
                return;
            }

            _lavaOverheatEmissionColor = emissionColor;
            if (_rimPropBlock == null) _rimPropBlock = new MaterialPropertyBlock();
            _rimRenderer?.GetPropertyBlock(_rimPropBlock);
            _rimPropBlock.SetColor(EmissionColorId, emissionColor);
            _rimRenderer?.SetPropertyBlock(_rimPropBlock);
        }

        private void RefreshVisualMaterial()
        {
            if (tileRenderer == null) return;

            if (IsWarningActive)
            {
                if (_warningMaterial != null)
                {
                    tileRenderer.sharedMaterial = _warningMaterial;
                    tileRenderer.SetPropertyBlock(null);
                }
                else
                {
                    ApplyPropertyBlockColor(CurrentColor.ToColor(), warningEmissionColor);
                }
                ApplyIceSmoothness();
                return;
            }

            if (IsSlimeActive && slimeOverlayVisual == null)
            {
                if (_slimeMaterial != null)
                {
                    tileRenderer.sharedMaterial = _slimeMaterial;
                    tileRenderer.SetPropertyBlock(null);
                }
                else
                {
                    ApplyPropertyBlockColor(slimeFallbackColor, slimeFallbackColor * 0.65f);
                }
                ApplyIceSmoothness();
                return;
            }

            Color targetColor = CurrentColor.ToColor();
            Material targetMat = null;

            if (_palette != null)
            {
                for (int i = 0; i < _palette.Length; i++)
                {
                    if (_palette[i].colorType == CurrentColor)
                    {
                        targetColor = _palette[i].uiColor.a > 0.01f ? _palette[i].uiColor : CurrentColor.ToColor();
                        targetMat = _palette[i].tileMaterial;
                        break;
                    }
                }
            }

            if (targetMat != null)
            {
                tileRenderer.sharedMaterial = targetMat;
                tileRenderer.SetPropertyBlock(null);
            }
            else
            {
                ApplyPropertyBlockColor(targetColor, targetColor * 0.14f);
            }
            ApplyIceSmoothness();
        }

        private void ApplyIceSmoothness()
        {
            if (tileRenderer == null || tileRenderer.sharedMaterial == null ||
                !tileRenderer.sharedMaterial.HasProperty(SmoothnessId))
            {
                return;
            }

            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();
            tileRenderer.GetPropertyBlock(_propBlock);
            float smoothness = IsIceSurfaceActive
                ? 0.92f
                : tileRenderer.sharedMaterial.GetFloat(SmoothnessId);
            _propBlock.SetFloat(SmoothnessId, smoothness);
            tileRenderer.SetPropertyBlock(_propBlock);
        }

        private void ApplyPropertyBlockColor(Color baseColor, Color emissionColor)
        {
            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();
            tileRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorId, baseColor);
            _propBlock.SetColor(LegacyColorId, baseColor);
            _propBlock.SetColor(EmissionColorId, emissionColor);
            tileRenderer.SetPropertyBlock(_propBlock);
        }

        private void Update()
        {
            if (IsLavaOverheatWarningActive && IsPhysicallyActive && _rimRenderer != null)
            {
                float blink = 0.25f + 0.75f * Mathf.Abs(Mathf.Sin(Time.time * 18f + _shakeSeed));
                if (_rimPropBlock == null) _rimPropBlock = new MaterialPropertyBlock();
                _rimRenderer.GetPropertyBlock(_rimPropBlock);
                _rimPropBlock.SetColor(EmissionColorId,
                    _lavaOverheatEmissionColor * blink);
                _rimRenderer.SetPropertyBlock(_rimPropBlock);
            }

            if (IsWarningActive && IsPhysicallyActive)
            {
                float t = Time.time * shakeFrequency + _shakeSeed;
                float offsetX = Mathf.Sin(t) * shakeAmplitudeX;
                float offsetY = Mathf.Cos(t * 1.3f) * shakeAmplitudeY;
                transform.localPosition = _restLocalPosition + new Vector3(offsetX, offsetY, 0f);
            }
        }

        public void BeginCollapse()
        {
            if (!IsPhysicallyActive) return;

            IsPhysicallyActive = false;
            IsWarningActive = false;
            IsSlimeActive = false;
            IsLavaOverheatWarningActive = false;

            if (slimeOverlayVisual != null) slimeOverlayVisual.SetActive(false);
            if (tileCollider != null) tileCollider.enabled = false;
            if (tileRenderer != null) tileRenderer.enabled = false;
            if (_rimRenderer != null) _rimRenderer.enabled = false;
            if (_rimRenderer != null) _rimRenderer.SetPropertyBlock(null);
        }

        public void RestoreImmediate()
        {
            IsPhysicallyActive = true;
            IsWarningActive = false;
            IsSlimeActive = false;
            IsLavaOverheatWarningActive = false;

            transform.localPosition = _restLocalPosition;
            transform.localRotation = _restLocalRotation;

            if (slimeOverlayVisual != null) slimeOverlayVisual.SetActive(false);
            if (tileCollider != null) tileCollider.enabled = true;
            if (tileRenderer != null) tileRenderer.enabled = true;
            if (_rimRenderer != null) _rimRenderer.enabled = true;
            if (_rimRenderer != null) _rimRenderer.SetPropertyBlock(null);

            RefreshVisualMaterial();
        }
    }
}
