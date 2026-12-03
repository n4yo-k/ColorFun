using UnityEngine;
using ColorFun.Core;
using ColorFun.Grid;
using ColorFun.Networking;

namespace ColorFun.Display
{
    /// <summary>
    /// Controlador modular de la Pantalla Gigante / Jumbotron en la arena.
    /// Lee el estado [Networked] de GameManagerNetworked y TileGridNetworked sin lógica de juego acoplada.
    /// </summary>
    public class JumbotronController : MonoBehaviour
    {
        [Header("Modular Screen References")]
        [SerializeField] private MeshRenderer screenRenderer;
        [SerializeField] private TextMesh titleTextMesh;
        [SerializeField] private TextMesh colorTextMesh;
        [SerializeField] private TextMesh timerTextMesh;

        private TileGridNetworked _grid;
        private GameManagerNetworked _gm;
        private MaterialPropertyBlock _propBlock;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _propBlock = new MaterialPropertyBlock();
            if (screenRenderer == null) screenRenderer = GetComponentInChildren<MeshRenderer>();
        }

        private void Start()
        {
            BindReferences();
        }

        private void OnDestroy()
        {
            if (_grid != null) _grid.OnSafeColorAnnounced -= HandleSafeColorAnnounced;
        }

        private void BindReferences()
        {
            if (_grid == null)
            {
                _grid = FindAnyObjectByType<TileGridNetworked>();
                if (_grid != null) _grid.OnSafeColorAnnounced += HandleSafeColorAnnounced;
            }
            if (_gm == null) _gm = GameManagerNetworked.Instance ?? FindAnyObjectByType<GameManagerNetworked>();
        }

        private void Update()
        {
            if (_grid == null || _gm == null) BindReferences();
            if (_gm == null) return;

            MatchState state = _gm.CurrentState;
            float remaining = _gm.GetRemainingStateTime();

            switch (state)
            {
                case MatchState.WaitingForPlayers:
                    SetText(titleTextMesh, "COLORFUN BATTLE", Color.white);
                    SetText(colorTextMesh, "SALA DE ESPERA", Color.cyan);
                    SetText(timerTextMesh, $"{_gm.ConnectedPlayersCount} Jugadores", Color.white);
                    SetScreenColor(new Color(0.08f, 0.12f, 0.22f), 0.4f);
                    break;

                case MatchState.Telegraphing:
                    SetText(titleTextMesh, "¡COLOR SEGURO!", Color.white);
                    if (_grid != null)
                    {
                        SetText(colorTextMesh, _grid.SafeColor.ToDisplayName(), Color.white);
                        SetScreenColor(_grid.SafeColor.ToColor(), 1.5f);
                    }
                    SetText(timerTextMesh, $"Prepárate: {remaining:0.0}s", Color.white);
                    break;

                case MatchState.Scramble:
                    SetText(titleTextMesh, "¡CORRE AL COLOR!", Color.white);
                    if (_grid != null)
                    {
                        SetText(colorTextMesh, _grid.SafeColor.ToDisplayName(), Color.white);
                        SetScreenColor(_grid.SafeColor.ToColor(), 1.6f);
                    }
                    SetText(timerTextMesh, $"{remaining:0.0}s", remaining <= 1.5f ? Color.red : Color.yellow);
                    break;

                case MatchState.Collapse:
                    if (_gm.IsPreCollapseWarning)
                    {
                        SetText(titleTextMesh, "⚠️ ¡TEMBLOR! ⚠️", Color.yellow);
                        SetText(colorTextMesh, "¡SUJÉTATE!", Color.white);
                        SetText(timerTextMesh, "COLAPSO INMINENTE", Color.red);
                    }
                    else
                    {
                        SetText(titleTextMesh, "💥 ¡THE COLLAPSE! 💥", Color.red);
                        SetText(colorTextMesh, "¡BALDOSAS CAÍDAS!", Color.white);
                        SetText(timerTextMesh, $"Ronda {_gm.CurrentRoundNumber}", Color.white);
                    }
                    break;

                case MatchState.GameOver:
                    SetText(titleTextMesh, "🏆 ¡PARTIDA FINALIZADA! 🏆", Color.yellow);
                    SetText(colorTextMesh, $"Ganador: {_gm.WinnerName}", Color.white);
                    SetText(timerTextMesh, "Podio", Color.cyan);
                    SetScreenColor(new Color(0.95f, 0.78f, 0.15f), 1.4f);
                    break;
            }
        }

        private void HandleSafeColorAnnounced(TileColorType safeColor)
        {
            SetScreenColor(safeColor.ToColor(), 1.6f);
        }

        private void SetScreenColor(Color color, float emissionMultiplier)
        {
            if (screenRenderer == null) return;
            if (_propBlock == null) _propBlock = new MaterialPropertyBlock();

            screenRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorId, color * 0.35f);
            _propBlock.SetColor(EmissionColorId, color * emissionMultiplier);
            screenRenderer.SetPropertyBlock(_propBlock);
        }

        private void SetText(TextMesh mesh, string value, Color color)
        {
            if (mesh == null) return;
            mesh.text = value;
            mesh.color = color;
        }
    }
}
