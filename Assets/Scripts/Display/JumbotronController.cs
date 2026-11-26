using System.Collections;
using UnityEngine;
using ColorFun.Grid;
using ColorFun.Networking;

namespace ColorFun.Display
{
    /// <summary>
    /// Controlador de la Pantalla Gigante / Jumbotron en el fondo de la arena.
    /// Muestra el color seguro anunciado con iluminación emisiva,
    /// el nombre del color en letras gigantes, la cuenta regresiva en vivo
    /// y alertas visuales de peligro durante The Collapse.
    /// </summary>
    public class JumbotronController : MonoBehaviour
    {
        [Header("Render References")]
        [SerializeField] private MeshRenderer screenRenderer;
        [SerializeField] private TextMesh titleTextMesh;
        [SerializeField] private TextMesh colorTextMesh;
        [SerializeField] private TextMesh timerTextMesh;

        [Header("State Tracking")]
        private TileGridNetworked _grid;
        private GameManagerNetworked _gm;
        private Transform _textRoot;
        private Material _screenMaterialInstance;
        private Coroutine _pulseRoutine;

        private void Awake()
        {
            SetupScreenComponents();
        }

        private void Start()
        {
            FindReferences();
        }

        private void Update()
        {
            if (_grid == null || _gm == null)
            {
                FindReferences();
            }

            UpdateDisplay();
        }

        private void FindReferences()
        {
            if (_grid == null) _grid = FindAnyObjectByType<TileGridNetworked>();
            if (_gm == null) _gm = FindAnyObjectByType<GameManagerNetworked>();

            if (_grid != null)
            {
                _grid.OnSafeColorAnnounced -= HandleSafeColorAnnounced;
                _grid.OnSafeColorAnnounced += HandleSafeColorAnnounced;
            }
        }

        private void OnDestroy()
        {
            if (_grid != null)
            {
                _grid.OnSafeColorAnnounced -= HandleSafeColorAnnounced;
            }
        }

        private void SetupScreenComponents()
        {
            _textRoot = transform.name == "BoardScreen" && transform.parent != null
                ? transform.parent
                : transform;

            if (screenRenderer == null)
            {
                screenRenderer = GetComponent<MeshRenderer>();
                if (screenRenderer == null)
                {
                    var childScreen = transform.Find("BoardScreen");
                    if (childScreen != null) screenRenderer = childScreen.GetComponent<MeshRenderer>();
                }
            }

            if (screenRenderer != null)
            {
                // Instancia única de material Lit con emisión habilitada
                Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _screenMaterialInstance = new Material(litShader);
                _screenMaterialInstance.color = new Color(0.08f, 0.08f, 0.12f);
                _screenMaterialInstance.EnableKeyword("_EMISSION");
                _screenMaterialInstance.SetColor("_EmissionColor", Color.black);
                screenRenderer.material = _screenMaterialInstance;
            }

            // Crear o configurar los TextMeshes si no existen
            if (titleTextMesh == null)
            {
                titleTextMesh = Create3DText("TitleText", new Vector3(0, 1.35f, -0.52f), 48, Color.white, 0.22f);
                titleTextMesh.text = "COLOR SEGURO";
            }

            if (colorTextMesh == null)
            {
                colorTextMesh = Create3DText("ColorNameText", new Vector3(0, 0.15f, -0.52f), 72, Color.yellow, 0.38f);
                colorTextMesh.text = "PREPARANDO...";
            }

            if (timerTextMesh == null)
            {
                timerTextMesh = Create3DText("TimerText", new Vector3(0, -1.25f, -0.52f), 56, Color.white, 0.28f);
                timerTextMesh.text = "";
            }
        }

        private TextMesh Create3DText(string name, Vector3 localPos, int fontSize, Color color, float characterSize)
        {
            Transform existing = _textRoot.Find(name);
            if (existing != null)
            {
                var tm = existing.GetComponent<TextMesh>();
                if (tm != null) return tm;
            }

            GameObject go = new GameObject(name);
            go.transform.SetParent(_textRoot, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;

            var textMesh = go.AddComponent<TextMesh>();
            textMesh.text = "";
            textMesh.fontSize = fontSize;
            textMesh.characterSize = characterSize;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.color = color;
            textMesh.fontStyle = FontStyle.Bold;

            var rend = go.GetComponent<MeshRenderer>();
            if (rend != null && textMesh.font != null)
            {
                rend.material = textMesh.font.material;
            }

            return textMesh;
        }

        public void HandleSafeColorAnnounced(TileColorType safeColor)
        {
            SetSafeColorVisual(safeColor);
        }

        public void SetSafeColorVisual(TileColorType safeColor)
        {
            Color c = safeColor.ToColor();

            if (_screenMaterialInstance != null)
            {
                _screenMaterialInstance.color = c * 0.35f;
                _screenMaterialInstance.SetColor("_BaseColor", c * 0.35f);
                _screenMaterialInstance.SetColor("_EmissionColor", c * 1.6f);
            }

            if (titleTextMesh != null)
            {
                titleTextMesh.text = "¡COLOR SEGURO!";
                titleTextMesh.color = Color.white;
            }

            if (colorTextMesh != null)
            {
                colorTextMesh.text = safeColor.ToDisplayName();
                colorTextMesh.color = Color.white;
            }
        }

        private void UpdateDisplay()
        {
            if (_gm == null) return;

            var state = _gm.CurrentRoundState;
            float timer = _gm.RoundTimer;

            switch (state)
            {
                case RoundMicroLoopState.Idle:
                    if (titleTextMesh != null) titleTextMesh.text = "COLORFUN BATTLE";
                    if (colorTextMesh != null) { colorTextMesh.text = "ESPERANDO JUGADORES"; colorTextMesh.color = Color.gray; }
                    if (timerTextMesh != null) timerTextMesh.text = "Presiona Play";
                    break;

                case RoundMicroLoopState.Telegraphing:
                    if (titleTextMesh != null) titleTextMesh.text = "¡ATENCIÓN! OBJETIVO:";
                    if (_grid != null && colorTextMesh != null)
                    {
                        colorTextMesh.text = _grid.CurrentSafeColor.ToDisplayName();
                        colorTextMesh.color = _grid.CurrentSafeColor.ToColor();
                    }
                    if (timerTextMesh != null)
                    {
                        timerTextMesh.text = $"Preparados: {timer:0.0}s";
                        timerTextMesh.color = Color.white;
                    }
                    break;

                case RoundMicroLoopState.Scramble:
                    if (titleTextMesh != null) titleTextMesh.text = "¡CORRE AL COLOR!";
                    if (_grid != null && colorTextMesh != null)
                    {
                        colorTextMesh.text = _grid.CurrentSafeColor.ToDisplayName();
                        colorTextMesh.color = _grid.CurrentSafeColor.ToColor();
                    }
                    if (timerTextMesh != null)
                    {
                        timerTextMesh.text = $"⏱️ {timer:0.0}s";
                        timerTextMesh.color = timer < 1.5f ? Color.red : Color.yellow;
                    }
                    break;

                case RoundMicroLoopState.WarningFlicker:
                    if (titleTextMesh != null) titleTextMesh.text = "⚠️ ¡COLAPSO INMINENTE! ⚠️";
                    if (timerTextMesh != null)
                    {
                        timerTextMesh.text = "¡ALERTA!";
                        timerTextMesh.color = Color.red;
                    }
                    break;

                case RoundMicroLoopState.Collapse:
                    if (titleTextMesh != null) titleTextMesh.text = "💥 ¡¡ THE COLLAPSE !! 💥";
                    if (colorTextMesh != null) colorTextMesh.text = "¡CAÍDA DE BALDOSAS!";
                    if (timerTextMesh != null)
                    {
                        timerTextMesh.text = "¡HUECOS ABIERTOS!";
                        timerTextMesh.color = Color.red;
                    }
                    break;

                case RoundMicroLoopState.Respiro:
                    if (titleTextMesh != null) titleTextMesh.text = "✅ RESPIRO / REPOSICIÓN";
                    if (colorTextMesh != null) { colorTextMesh.text = "REGENERANDO TABLERO"; colorTextMesh.color = Color.cyan; }
                    if (timerTextMesh != null)
                    {
                        timerTextMesh.text = $"Siguiente Ronda: {timer:0.0}s";
                        timerTextMesh.color = Color.cyan;
                    }
                    break;
            }
        }

        public void PulseAlert(Color alertColor, float duration)
        {
            if (_pulseRoutine != null) StopCoroutine(_pulseRoutine);
            _pulseRoutine = StartCoroutine(PulseAlertRoutine(alertColor, duration));
        }

        private IEnumerator PulseAlertRoutine(Color alertColor, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float pingPong = Mathf.PingPong(elapsed * 6f, 1f);
                if (_screenMaterialInstance != null)
                {
                    _screenMaterialInstance.SetColor("_EmissionColor", Color.Lerp(Color.black, alertColor * 2.5f, pingPong));
                }
                yield return null;
            }
            if (_grid != null) SetSafeColorVisual(_grid.CurrentSafeColor);
            _pulseRoutine = null;
        }
    }
}
