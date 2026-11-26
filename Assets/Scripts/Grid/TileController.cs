using System.Collections;
using UnityEngine;
using ColorFun.Player;

namespace ColorFun.Grid
{
    /// <summary>
    /// Manejador de la baldosa individual: colisiones, render, animación de colapso,
    /// trampas y superficies especiales (Hielo, Trampolín, Malla Electrificada, Slime).
    /// </summary>
    public class TileController : MonoBehaviour
    {
        [Header("Components")]
        [SerializeField] private MeshRenderer meshRenderer;
        [SerializeField] private Collider tileCollider;

        [Header("State")]
        public int TileIndex { get; private set; }
        public TileColorType CurrentColor { get; private set; }
        public TileSurfaceType SurfaceType { get; private set; } = TileSurfaceType.Normal;
        public bool IsPhysicallyActive { get; private set; } = true;
        public bool IsOverriddenSafe { get; private set; } = false;
        public bool HasFakeHologram { get; private set; } = false;
        public bool HasSlimePuddle { get; private set; } = false;
        public bool IsElectricActive { get; private set; } = false;

        private Vector3 _originalPosition;
        private Quaternion _originalRotation;
        private MeshRenderer _baseRenderer;
        private MaterialPropertyBlock _propBlock;
        private Coroutine _flickerRoutine;
        private Coroutine _collapseRoutine;
        private Coroutine _electricRoutine;
        private Coroutine _squashRoutine;
        private Coroutine _slimeRoutine;
        private bool _isSafeHighlighted;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorProp = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _baseRenderer = GetComponent<MeshRenderer>();
            if (tileCollider == null) tileCollider = GetComponent<Collider>();

            _originalPosition = transform.position;
            _originalRotation = transform.rotation;
            _propBlock = new MaterialPropertyBlock();
            CreateColoredFace();
            ApplyBaseFrameVisual();
        }

        public void Initialize(int index)
        {
            TileIndex = index;
            _originalPosition = transform.position;
            _originalRotation = transform.rotation;
        }

        public void SetColor(TileColorType colorType, Material customMat = null)
        {
            CurrentColor = colorType;
            if (customMat != null && meshRenderer != null)
            {
                meshRenderer.sharedMaterial = customMat;
            }
            else if (meshRenderer != null)
            {
                if (_propBlock == null) _propBlock = new MaterialPropertyBlock();
                meshRenderer.GetPropertyBlock(_propBlock);
                Color c = colorType.ToColor();
                _propBlock.SetColor(BaseColorProp, c);
                _propBlock.SetColor("_Color", c);
                _propBlock.SetColor(EmissionColorProp, c * (_isSafeHighlighted ? 0.95f : 0.16f));
                meshRenderer.SetPropertyBlock(_propBlock);
            }
        }

        public void SetSafeHighlight(bool highlighted)
        {
            if (_isSafeHighlighted == highlighted) return;
            _isSafeHighlighted = highlighted;
            ResetVisualEmission();
        }

        private void CreateColoredFace()
        {
            Transform face = transform.Find("TileFace");
            if (face == null)
            {
                GameObject faceObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                faceObject.name = "TileFace";
                faceObject.transform.SetParent(transform, false);
                faceObject.transform.localPosition = new Vector3(0f, 0.52f, 0f);
                faceObject.transform.localScale = new Vector3(0.92f, 0.16f, 0.92f);
                Destroy(faceObject.GetComponent<Collider>());
                face = faceObject.transform;
            }

            meshRenderer = face.GetComponent<MeshRenderer>();
            if (meshRenderer != null && _baseRenderer != null)
            {
                meshRenderer.sharedMaterial = _baseRenderer.sharedMaterial;
            }
        }

        private void ApplyBaseFrameVisual()
        {
            if (_baseRenderer == null) return;

            Color frameColor = new Color(0.025f, 0.04f, 0.09f);
            _baseRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorProp, frameColor);
            _propBlock.SetColor("_Color", frameColor);
            _propBlock.SetColor(EmissionColorProp, new Color(0.015f, 0.07f, 0.12f));
            _baseRenderer.SetPropertyBlock(_propBlock);
        }

        /// <summary>
        /// Asigna una mecánica de superficie especial a la baldosa (Hielo, Trampolín, Malla Electrificada, etc.)
        /// </summary>
        public void SetSurfaceType(TileSurfaceType surface)
        {
            SurfaceType = surface;

            if (_electricRoutine != null)
            {
                StopCoroutine(_electricRoutine);
                _electricRoutine = null;
                IsElectricActive = false;
            }

            switch (surface)
            {
                case TileSurfaceType.Ice:
                    ApplyIceVisual();
                    break;

                case TileSurfaceType.Trampoline:
                    ApplyTrampolineVisual();
                    break;

                case TileSurfaceType.ElectricGrid:
                    if (gameObject.activeInHierarchy)
                    {
                        _electricRoutine = StartCoroutine(ElectricGridCycleRoutine());
                    }
                    break;

                case TileSurfaceType.Slime:
                    ApplySlimeVisual();
                    break;

                case TileSurfaceType.Normal:
                default:
                    ResetVisualEmission();
                    break;
            }
        }

        private void ApplyIceVisual()
        {
            SetFrameAccent(TileColorType.Blue.ToColor(), 1.2f);
        }

        private void ApplyTrampolineVisual()
        {
            SetFrameAccent(TileColorType.Yellow.ToColor(), 1.4f);
        }

        private void ApplySlimeVisual()
        {
            SetFrameAccent(TileColorType.Green.ToColor(), 1.3f);
        }

        private void SetFrameAccent(Color color, float intensity)
        {
            if (_baseRenderer == null) return;

            _baseRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(EmissionColorProp, color * intensity);
            _baseRenderer.SetPropertyBlock(_propBlock);
        }

        private IEnumerator ElectricGridCycleRoutine()
        {
            while (SurfaceType == TileSurfaceType.ElectricGrid)
            {
                // 1. Fase Segura (2.2s): Malla apagada / verde oscuro
                IsElectricActive = false;
                SetTileEmissionColor(new Color(0.05f, 0.35f, 0.10f));
                yield return new WaitForSeconds(2.2f);

                // 2. Fase de Advertencia (1.0s): Parpadeo amarillo
                for (int i = 0; i < 5; i++)
                {
                    SetTileEmissionColor(TileColorType.Yellow.ToColor() * 2.0f);
                    yield return new WaitForSeconds(0.1f);
                    SetTileEmissionColor(Color.black);
                    yield return new WaitForSeconds(0.1f);
                }

                // 3. Fase Activa Letal (1.5s): Rojo fulgurante electrizante
                IsElectricActive = true;
                SetTileEmissionColor(TileColorType.Red.ToColor() * 3.5f);
                yield return new WaitForSeconds(1.5f);
            }
        }

        private void SetTileEmissionColor(Color emColor)
        {
            if (_baseRenderer == null) return;
            _baseRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(EmissionColorProp, emColor);
            _baseRenderer.SetPropertyBlock(_propBlock);
        }

        private void OnCollisionStay(Collision collision)
        {
            HandlePlayerInteraction(collision.gameObject);
        }

        private void OnTriggerStay(Collider other)
        {
            HandlePlayerInteraction(other.gameObject);
        }

        private void HandlePlayerInteraction(GameObject obj)
        {
            if (!IsPhysicallyActive) return;
            var player = obj.GetComponentInParent<PlayerNetworkController>();
            if (player == null || !player.IsAlive) return;

            switch (SurfaceType)
            {
                case TileSurfaceType.Ice:
                    player.SetSurfaceModifiers(onIce: true, onSlime: false);
                    break;

                case TileSurfaceType.Slime:
                    player.SetSurfaceModifiers(onIce: false, onSlime: true);
                    break;

                case TileSurfaceType.Trampoline:
                    if (_squashRoutine == null && gameObject.activeInHierarchy)
                    {
                        _squashRoutine = StartCoroutine(BounceSquashRoutine());
                    }
                    player.ApplyVerticalImpulse(18.5f);
                    break;

                case TileSurfaceType.ElectricGrid:
                    if (IsElectricActive)
                    {
                        // Electrocución violenta con knockback disparado
                        Vector3 shockDir = (Vector3.up * 1.4f + Random.insideUnitSphere * 0.8f).normalized;
                        player.ApplyExternalImpulse(shockDir * 24.0f);
                    }
                    break;

                case TileSurfaceType.Normal:
                default:
                    if (HasSlimePuddle)
                    {
                        player.SetSurfaceModifiers(onIce: false, onSlime: true);
                    }
                    else
                    {
                        player.SetSurfaceModifiers(onIce: false, onSlime: false);
                    }
                    break;
            }
        }

        private void OnCollisionExit(Collision collision)
        {
            ClearPlayerSurfaceModifiers(collision.gameObject);
        }

        private void OnTriggerExit(Collider other)
        {
            ClearPlayerSurfaceModifiers(other.gameObject);
        }

        private void ClearPlayerSurfaceModifiers(GameObject obj)
        {
            var player = obj.GetComponentInParent<PlayerNetworkController>();
            if (player != null && player.IsAlive)
            {
                player.SetSurfaceModifiers(onIce: false, onSlime: false);
            }
        }

        private IEnumerator BounceSquashRoutine()
        {
            Vector3 originalScale = transform.localScale;
            transform.localScale = new Vector3(originalScale.x * 1.1f, originalScale.y * 0.4f, originalScale.z * 1.1f);
            yield return new WaitForSeconds(0.12f);
            transform.localScale = originalScale;
            _squashRoutine = null;
        }

        public void SetFlickering(bool flickering)
        {
            if (flickering)
            {
                if (_flickerRoutine == null && gameObject.activeInHierarchy)
                {
                    _flickerRoutine = StartCoroutine(FlickerRoutine());
                }
            }
            else
            {
                if (_flickerRoutine != null)
                {
                    StopCoroutine(_flickerRoutine);
                    _flickerRoutine = null;
                }
                ResetVisualEmission();
            }
        }

        private IEnumerator FlickerRoutine()
        {
            float rate = 0.08f;
            bool high = false;
            while (true)
            {
                high = !high;
                meshRenderer.GetPropertyBlock(_propBlock);
                Color baseC = CurrentColor.ToColor();
                Color emC = high ? baseC * 2.2f : Color.black;
                _propBlock.SetColor(EmissionColorProp, emC);
                meshRenderer.SetPropertyBlock(_propBlock);

                // Pequeña vibración en eje Y
                transform.position = _originalPosition + new Vector3(0, high ? 0.06f : -0.06f, 0);

                yield return new WaitForSeconds(rate);
            }
        }

        public void TriggerCollapse()
        {
            Collapse();
        }

        public void Collapse()
        {
            if (IsOverriddenSafe) return; // Si fue hackeada con TileOverrideHack, no cae

            if (_flickerRoutine != null)
            {
                StopCoroutine(_flickerRoutine);
                _flickerRoutine = null;
            }

            IsPhysicallyActive = false;
            if (tileCollider != null) tileCollider.enabled = false;

            if (_collapseRoutine != null) StopCoroutine(_collapseRoutine);
            if (gameObject.activeInHierarchy)
            {
                _collapseRoutine = StartCoroutine(CollapseRoutine());
            }
            else
            {
                if (meshRenderer != null) meshRenderer.enabled = false;
                if (_baseRenderer != null) _baseRenderer.enabled = false;
            }
        }

        private IEnumerator CollapseRoutine()
        {
            IsPhysicallyActive = false;

            // Desactiva colisión física inmediata para caída limpia
            if (tileCollider != null) tileCollider.enabled = false;

            // Animación de caída y desintegración
            float elapsed = 0f;
            float duration = 0.65f;
            Vector3 startPos = transform.position;
            Vector3 targetPos = startPos - Vector3.up * 8.0f;
            Quaternion startRot = transform.rotation;
            Quaternion targetRot = startRot * Quaternion.Euler(Random.Range(-45f, 45f), Random.Range(-45f, 45f), 0);

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                transform.position = Vector3.Lerp(startPos, targetPos, t * t);
                transform.rotation = Quaternion.Slerp(startRot, targetRot, t);
                yield return null;
            }

            if (meshRenderer != null) meshRenderer.enabled = false;
            if (_baseRenderer != null) _baseRenderer.enabled = false;
            _collapseRoutine = null;
        }

        public void RestoreTile()
        {
            bool hadSlimePuddle = HasSlimePuddle;
            if (_collapseRoutine != null) StopCoroutine(_collapseRoutine);
            if (_flickerRoutine != null) StopCoroutine(_flickerRoutine);
            if (_slimeRoutine != null) StopCoroutine(_slimeRoutine);
            _slimeRoutine = null;

            transform.position = _originalPosition;
            transform.rotation = _originalRotation;

            if (tileCollider != null) tileCollider.enabled = true;
            if (meshRenderer != null) meshRenderer.enabled = true;
            if (_baseRenderer != null) _baseRenderer.enabled = true;

            IsPhysicallyActive = true;
            IsOverriddenSafe = false;
            HasFakeHologram = false;
            HasSlimePuddle = false;
            if (hadSlimePuddle && SurfaceType == TileSurfaceType.Normal)
            {
                SetColor(CurrentColor);
            }
            ResetVisualEmission();
        }

        public void ApplyTileOverrideHack(float duration)
        {
            StartCoroutine(TileOverrideRoutine(duration));
        }

        private IEnumerator TileOverrideRoutine(float duration)
        {
            IsOverriddenSafe = true;
            meshRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(EmissionColorProp, TileColorType.Blue.ToColor() * 2.5f);
            meshRenderer.SetPropertyBlock(_propBlock);

            yield return new WaitForSeconds(duration);

            IsOverriddenSafe = false;
            ResetVisualEmission();
        }

        public void ApplyFakeHologram(TileColorType fakeColor, float duration)
        {
            StartCoroutine(FakeHologramRoutine(fakeColor, duration));
        }

        private IEnumerator FakeHologramRoutine(TileColorType fakeColor, float duration)
        {
            HasFakeHologram = true;
            TileColorType realColor = CurrentColor;
            SetColor(fakeColor);

            yield return new WaitForSeconds(duration);

            HasFakeHologram = false;
            SetColor(realColor);
        }

        public void SetSlimePuddle(bool active, float duration = 8f)
        {
            if (_slimeRoutine != null)
            {
                StopCoroutine(_slimeRoutine);
                _slimeRoutine = null;
            }

            HasSlimePuddle = active;
            if (active)
            {
                ApplySlimeVisual();
                if (gameObject.activeInHierarchy)
                {
                    _slimeRoutine = StartCoroutine(SlimePuddleRoutine(duration));
                }
            }
            else if (SurfaceType == TileSurfaceType.Normal)
            {
                SetColor(CurrentColor);
            }
        }

        private IEnumerator SlimePuddleRoutine(float duration)
        {
            yield return new WaitForSeconds(duration);
            HasSlimePuddle = false;
            _slimeRoutine = null;
            if (SurfaceType == TileSurfaceType.Normal)
            {
                SetColor(CurrentColor);
            }
        }

        private void ResetVisualEmission()
        {
            transform.position = _originalPosition;
            if (meshRenderer == null) return;

            meshRenderer.GetPropertyBlock(_propBlock);
            Color tileColor = CurrentColor.ToColor();
            _propBlock.SetColor(BaseColorProp, tileColor);
            _propBlock.SetColor("_Color", tileColor);
            _propBlock.SetColor(EmissionColorProp, tileColor * (_isSafeHighlighted ? 0.32f : 0.16f));
            meshRenderer.SetPropertyBlock(_propBlock);

            if (SurfaceType == TileSurfaceType.ElectricGrid && _electricRoutine != null)
            {
                return;
            }

            if (HasSlimePuddle || SurfaceType == TileSurfaceType.Slime)
            {
                ApplySlimeVisual();
            }
            else if (SurfaceType == TileSurfaceType.Ice)
            {
                ApplyIceVisual();
            }
            else if (SurfaceType == TileSurfaceType.Trampoline)
            {
                ApplyTrampolineVisual();
            }
            else
            {
                SetFrameAccent(new Color(0.015f, 0.07f, 0.12f), 1f);
            }
        }

        private void OnDestroy()
        {
            if (_baseRenderer != null)
            {
                _baseRenderer.SetPropertyBlock(null);
            }
        }
    }
}
