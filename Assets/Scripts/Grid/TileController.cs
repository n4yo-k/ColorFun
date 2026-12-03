using System.Collections;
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

        [Header("Collapse Animation Tuning")]
        [SerializeField] private float fallDuration = 0.45f;
        [SerializeField] private float fallDepth = 6.5f;
        [SerializeField] private float fallTiltDegrees = 22f;

        public int TileIndex { get; private set; }
        public TileColorType CurrentColor { get; private set; }
        public bool IsPhysicallyActive { get; private set; } = true;
        public bool IsWarningActive { get; private set; }
        public bool IsSlimeActive { get; private set; }

        private TileColorVisual[] _palette;
        private Material _warningMaterial;
        private Material _slimeMaterial;
        private MaterialPropertyBlock _propBlock;

        private Vector3 _restLocalPosition;
        private Quaternion _restLocalRotation;
        private float _shakeSeed;
        private Coroutine _collapseCoroutine;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            if (tileRenderer == null) tileRenderer = GetComponentInChildren<MeshRenderer>();
            if (tileCollider == null) tileCollider = GetComponent<Collider>();

            _propBlock = new MaterialPropertyBlock();
            _restLocalPosition = transform.localPosition;
            _restLocalRotation = transform.localRotation;

            if (slimeOverlayVisual != null) slimeOverlayVisual.SetActive(false);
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

            if (slimeOverlayVisual != null) slimeOverlayVisual.SetActive(false);
            if (tileCollider != null) tileCollider.enabled = false;

            if (_collapseCoroutine != null) StopCoroutine(_collapseCoroutine);
            if (gameObject.activeInHierarchy)
            {
                _collapseCoroutine = StartCoroutine(CollapseFallRoutine());
            }
            else if (tileRenderer != null)
            {
                tileRenderer.enabled = false;
            }
        }

        private IEnumerator CollapseFallRoutine()
        {
            Vector3 startPos = _restLocalPosition;
            Vector3 endPos = startPos - Vector3.up * fallDepth;
            Quaternion startRot = _restLocalRotation;
            Quaternion endRot = startRot * Quaternion.Euler(
                ((TileIndex % 2 == 0) ? 1f : -1f) * fallTiltDegrees,
                0f,
                ((TileIndex % 3 == 0) ? 1f : -1f) * fallTiltDegrees * 0.7f
            );

            float elapsed = 0f;
            while (elapsed < fallDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / fallDuration);
                float eased = t * t;

                transform.localPosition = Vector3.LerpUnclamped(startPos, endPos, eased);
                transform.localRotation = Quaternion.SlerpUnclamped(startRot, endRot, eased);
                yield return null;
            }

            if (tileRenderer != null) tileRenderer.enabled = false;
            _collapseCoroutine = null;
        }

        public void RestoreImmediate()
        {
            if (_collapseCoroutine != null)
            {
                StopCoroutine(_collapseCoroutine);
                _collapseCoroutine = null;
            }

            IsPhysicallyActive = true;
            IsWarningActive = false;
            IsSlimeActive = false;

            transform.localPosition = _restLocalPosition;
            transform.localRotation = _restLocalRotation;

            if (slimeOverlayVisual != null) slimeOverlayVisual.SetActive(false);
            if (tileCollider != null) tileCollider.enabled = true;
            if (tileRenderer != null) tileRenderer.enabled = true;

            RefreshVisualMaterial();
        }
    }
}
