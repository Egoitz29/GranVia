using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El aviso de la versión para probadores: pide permiso para apuntar la partida (<see cref="PlaytestLog"/>). Sale encima
    /// del menú de inicio la primera vez, y hay que contestar para seguir. Mientras no se diga que sí, no se apunta nada.
    /// Al abrirse no hay nada elegido, para que un Intro de paso no dé el permiso.
    /// </summary>
    internal sealed class PlaytestConsent
    {
        private const int Yes = 0;
        private const int Count = 2;
        private const float RowWidth = 420f;
        private const float RowHeight = 56f;
        private const float RowStep = 68f;

        private readonly float[] _lit = new float[Count];
        private int _selected = -1;
        private int _pressed = -1;
        private bool _held;
        private Vector2 _lastPointer;
        private TreeAudio _audio;

        public bool IsOpen { get; private set; }

        public void Open(TreeAudio audio)
        {
            _audio = audio;
            IsOpen = true;
            _selected = -1;
            _pressed = -1;
            _held = false;
            _lastPointer = Pointer(Mouse.current);
        }

        public void Tick(Mouse mouse)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            for (int i = 0; i < Count; i++)
            {
                _lit[i] = Mathf.MoveTowards(_lit[i], i == _selected ? 1f : 0f, dt * MenuStyle.HoverRate);
            }

            if (Controls.AcceptPressed && _selected >= 0)
            {
                Answer(_selected);
                return;
            }

            int step = Controls.StepDown;
            if (step != 0)
            {
                Select(_selected < 0 ? 0 : (_selected + step + Count) % Count);
            }

            if (mouse == null)
            {
                return;
            }

            Vector2 pointer = Pointer(mouse);
            int hover = -1;
            for (int i = 0; i < Count; i++)
            {
                hover = RowRect(i).Contains(pointer) ? i : hover;
            }

            // Un ratón quieto no le quita la selección al teclado.
            if (hover >= 0 && (pointer - _lastPointer).sqrMagnitude > 1f)
            {
                Select(hover);
            }

            _lastPointer = pointer;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _pressed = hover;
            }

            _held = _pressed >= 0 && hover == _pressed && mouse.leftButton.isPressed;
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                bool chosen = hover >= 0 && hover == _pressed;
                _pressed = -1;
                if (chosen)
                {
                    Answer(hover);
                }
            }
        }

        private void Answer(int row)
        {
            PlaytestLog.Answer(row == Yes);
            IsOpen = false;
            _audio?.Close();
        }

        private void Select(int row)
        {
            if (row != _selected)
            {
                _selected = row;
                _audio?.Hover();
            }
        }

        private static Vector2 Pointer(Mouse mouse)
        {
            if (mouse == null)
            {
                return Vector2.zero;
            }

            Vector2 raw = mouse.position.ReadValue();
            return new Vector2(raw.x, Screen.height - raw.y);
        }

        private static float Y(float design) => 0.5f * Screen.height + (design - 540f) * HudPainter.Unit;

        private static Rect RowRect(int row)
        {
            float u = HudPainter.Unit;
            return new Rect(0.5f * (Screen.width - RowWidth * u), Y(640f + row * RowStep), RowWidth * u, RowHeight * u);
        }

        public void Draw(float alpha)
        {
            if (alpha <= 0f)
            {
                return;
            }

            float u = HudPainter.Unit;
            if (HudPainter.Begin())
            {
                HudPainter.Ornament(new Vector2(0.5f * Screen.width, Y(300f + MenuStyle.OrnamentDrop)), 190f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.4f * alpha));
                for (int i = 0; i < Count; i++)
                {
                    MenuStyle.Plate(RowRect(i), _lit[i], _held && i == _pressed, 0f, alpha);
                }

                HudPainter.End();
            }

            Line(300f, Loc.T("¿Nos ayudas a equilibrar el juego?", "Will you help us balance the game?"), 56f, HudPainter.Bone, alpha, FontStyle.Bold);
            Line(440f, Loc.T("Esta es una versión de prueba. ¿Podemos guardar datos de tu partida?", "This is a test version. Can we record data about your game?"), 30f, HudPainter.Bone, alpha);
            Line(490f, Loc.T("Se apunta cuánto juegas, qué compras, con qué matas y qué ordenador tienes. Tu nombre, no.", "It records how long you play, what you buy, what you kill with and what computer you have. Not your name."), 26f, HudPainter.BoneDim, alpha);
            Line(532f, Loc.T("Se queda en un archivo de tu ordenador. El juego no envía nada: nos lo mandas tú, si quieres.", "It stays in a file on your computer. The game sends nothing: you send it to us, if you want."), 26f, HudPainter.BoneDim, alpha);
            MenuStyle.Text(RowRect(Yes), Loc.T("Sí, guardar mis datos", "Yes, record my data"), TextAnchor.MiddleCenter, _lit[Yes], alpha, FontStyle.Bold);
            MenuStyle.Text(RowRect(Yes + 1), Loc.T("No, gracias", "No, thanks"), TextAnchor.MiddleCenter, _lit[Yes + 1], alpha, FontStyle.Bold);
        }

        private static void Line(float y, string text, float size, Color color, float alpha, FontStyle style = FontStyle.Normal)
        {
            size *= Mathf.Min(1f, 0.92f * Screen.width / Mathf.Max(1f, HudPainter.Measure(text, size, style).x)); // Hay idiomas en los que no cabe.
            HudPainter.Text(new Rect(0f, Y(y) - 50f * HudPainter.Unit, Screen.width, 100f * HudPainter.Unit), text, size, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(color, alpha), style);
        }
    }
}
