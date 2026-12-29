using System.Collections.Generic;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La página de gráficos de los ajustes (<see cref="SettingsPanel"/>): una calidad hecha para elegir de golpe y, debajo,
    /// cada ajuste (<see cref="GraphicsOptions"/>) con lo que hace y a qué parte del PC ayuda. Todo se aplica al momento.
    /// Se maneja como los ajustes: con el ratón, o con las flechas (o WASD) e Intro; Esc vuelve. La flecha izquierda pide
    /// siempre menos al PC.
    /// </summary>
    internal sealed class GraphicsPanel
    {
        private const float RowStep = 50f;
        private const float RowHeight = 46f;
        private const float RowWidth = 860f;
        private const float InfoSize = 21f;
        private const float InfoLine = 30f;

        /// <summary>El pergamino de lo que explica cada ajuste: tres renglones y lo que alivia, o cuatro renglones.</summary>
        private const float InfoHeight = 5f * InfoLine + 8f;
        private const float InfoPadding = 14f;

        /// <summary>Donde van las flechas, medido desde la derecha de la fila.</summary>
        private const float ControlWidth = 340f;

        // Las filas: la calidad, los ajustes (en el orden de GraphicsOption) y volver.
        private const int Quality = 0;
        private const int First = 1;
        private static readonly int Back = First + GraphicsOptions.Entries.Length;
        private static readonly int RowCount = Back + 1;

        private readonly float[] _highlight = new float[RowCount];
        private readonly List<string> _lines = new List<string>();
        private string _info;
        private int _infoHeight;
        private int _selected;
        private int _pressed = -1;
        private bool _held; // El ratón sigue apretado sobre la fila que pulsó.
        private int _deniedRow;
        private float _denied; // 1 al pedir más de lo que hay, y se apaga: la fila tiembla en rojo.
        private Vector2 _lastPointer;

        public bool IsOpen { get; private set; }

        private static TreeAudio Audio => UpgradeTreeMenu.Instance != null ? UpgradeTreeMenu.Instance.Audio : null;

        public void Open()
        {
            IsOpen = true;
            _selected = Quality;
            _pressed = -1;
            _held = false;
            _denied = 0f;
            _lastPointer = Pointer(Mouse.current);
        }

        private void Close()
        {
            IsOpen = false;
            GameSettings.Flush();
            Audio?.Close();
        }

        // ------------------------------------------------------------ Teclado y ratón

        /// <summary>Al volver con Esc o «Volver», <see cref="IsOpen"/> pasa a false.</summary>
        public void Tick(Mouse mouse)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            for (int i = 0; i < RowCount; i++)
            {
                _highlight[i] = Mathf.MoveTowards(_highlight[i], i == _selected ? 1f : 0f, dt * MenuStyle.HoverRate);
            }

            _denied = Mathf.MoveTowards(_denied, 0f, dt * MenuStyle.DeniedRate);
            _held = false;

            TickKeyboard();

            if (IsOpen && mouse != null)
            {
                TickMouse(mouse);
            }
        }

        private void TickKeyboard()
        {
            if (Controls.BackPressed)
            {
                Close();
                return;
            }

            if (Controls.AcceptPressed)
            {
                Activate(_selected);
                return;
            }

            int step = Controls.StepDown;
            if (step != 0)
            {
                Select((_selected + step + RowCount) % RowCount);
            }

            int side = Controls.StepRight;
            if (side != 0)
            {
                Change(_selected, side);
            }
        }

        private void TickMouse(Mouse mouse)
        {
            Vector2 pointer = Pointer(mouse);
            int hover = -1;
            for (int i = 0; i < RowCount; i++)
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
                if (chosen && hover != Back && Control(hover).Contains(pointer))
                {
                    Select(hover);
                    Change(hover, pointer.x < Control(hover).center.x ? -1 : 1);
                }
                else if (chosen)
                {
                    Select(hover);
                    Activate(hover);
                }
            }
        }

        private static Vector2 Pointer(Mouse mouse)
        {
            Vector2 raw = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            return new Vector2(raw.x, Screen.height - raw.y);
        }

        // ------------------------------------------------------------ Cambiar valores

        private void Select(int row)
        {
            if (row != _selected)
            {
                _selected = row;
                Audio?.Hover();
            }
        }

        /// <summary>Intro, o un clic en el nombre: el siguiente, y del último se pasa al primero.</summary>
        private void Activate(int row)
        {
            if (row == Back)
            {
                Close();
            }
            else
            {
                Set(row, Mathf.Max(Next(row, -1), 0));
            }
        }

        /// <summary>Un paso a la izquierda (menos trabajo para el PC) o a la derecha.</summary>
        private void Change(int row, int side)
        {
            if (row == Back)
            {
                return;
            }

            if (Next(row, side) >= 0)
            {
                Set(row, Next(row, side));
            }
            else
            {
                _deniedRow = row;
                _denied = 1f;
            }
        }

        /// <summary>El nivel al que lleva una flecha (0 es el juego tal como está pensado), o -1 si por ese lado no hay más.</summary>
        private static int Next(int row, int side)
        {
            if (row != Quality)
            {
                var option = (GraphicsOption)(row - First);
                int level = GraphicsOptions.LevelOf(option) - side;
                return level < GraphicsOptions.Entries[(int)option].Levels.Length ? level : -1;
            }

            // Desde una combinación propia, a la derecha está la completa, y a la izquierda, la media.
            GraphicsOptions.Preset preset = GraphicsOptions.Current;
            int next = preset != GraphicsOptions.Preset.Custom ? (int)preset - side : side > 0 ? 0 : 1;
            return next < (int)GraphicsOptions.Preset.Custom ? next : -1;
        }

        private static void Set(int row, int level)
        {
            if (row == Quality)
            {
                GraphicsOptions.Use((GraphicsOptions.Preset)level);
            }
            else
            {
                GraphicsOptions.Set((GraphicsOption)(row - First), level);
            }

            Audio?.Hover();
        }

        // ------------------------------------------------------------ Textos

        /// <summary>El nombre de la calidad que hay puesta.</summary>
        public static string QualityName => GraphicsOptions.Current switch
        {
            GraphicsOptions.Preset.Full => Loc.T("Completa", "Full"),
            GraphicsOptions.Preset.Medium => Loc.T("Media", "Medium"),
            GraphicsOptions.Preset.Low => Loc.T("Baja", "Low"),
            GraphicsOptions.Preset.Minimum => Loc.T("Mínima", "Minimum"),
            _ => Loc.T("A tu gusto", "Custom"),
        };

        private static string Label(int row) =>
            row == Quality ? Loc.T("Calidad", "Quality")
            : row == Back ? Loc.T("Volver", "Back")
            : GraphicsOptions.Entries[row - First].Name;

        private static string Value(int row) =>
            row == Quality ? QualityName
            : row == Back ? string.Empty
            : GraphicsOptions.Entries[row - First].Levels[GraphicsOptions.LevelOf((GraphicsOption)(row - First))].Name;

        private static string Info(int row) =>
            row == Back ? string.Empty
            : row != Quality ? GraphicsOptions.Entries[row - First].Info
            : Loc.T(
                "Cambia de golpe todo lo de abajo, menos el límite de FPS. «Completa» es el juego tal como está pensado; si te va lento, baja un nivel y prueba. Se juega exactamente igual en todas: la misma gente y los mismos muertos.",
                "Changes everything below at once, except the FPS limit. “Full” is the game as it was meant to look; if it runs slowly, go down one level and try. All of them play exactly the same: the same crowd and the same deaths.");

        /// <summary>El texto de la fila elegida, partido en renglones que quepan.</summary>
        private List<string> InfoLines(int row, float width)
        {
            string info = Info(row);
            if (info == _info && _infoHeight == Screen.height)
            {
                return _lines;
            }

            _info = info;
            _infoHeight = Screen.height;
            _lines.Clear();
            string line = string.Empty;
            foreach (string piece in Pieces(info))
            {
                string word = piece.TrimStart(' ');
                string longer = line.Length == 0 ? word : line + piece;
                if (line.Length > 0 && HudPainter.Measure(longer, InfoSize).x > width)
                {
                    _lines.Add(line);
                    longer = word;
                }

                line = longer;
            }

            _lines.Add(line);
            return _lines;
        }

        /// <summary>El texto en los trozos por los que se puede partir: por palabras (con su espacio delante) y, en chino y japonés, letra a letra, sin dejar un signo al empezar renglón.</summary>
        private static IEnumerable<string> Pieces(string text)
        {
            int start = 0;
            for (int i = 1; i < text.Length; i++)
            {
                bool loose = Loose(text[i]) || Loose(text[i - 1]);
                if (text[i] == ' ' || (loose && "“（「".IndexOf(text[i - 1]) < 0 && "，。；：、？！”）」ーぁぃぅぇぉっゃゅょァィゥェォッャュョ".IndexOf(text[i]) < 0))
                {
                    yield return text.Substring(start, i - start);
                    start = i;
                }
            }

            yield return text.Substring(start);
        }

        /// <summary>Letra china o japonesa, que se puede separar de la siguiente. El coreano (desde U+AC00) sí lleva espacios.</summary>
        private static bool Loose(char letter) => letter >= '\u2E80' && (letter < '\uAC00' || letter > '\uD7A3');

        // ------------------------------------------------------------ Dibujo

        private static float Top => Screen.height * 0.5f - 425f * HudPainter.Unit;

        /// <summary>Donde acaban los ajustes y empieza lo que explica el elegido.</summary>
        private static float InfoTop => Top + (128f + Back * RowStep) * HudPainter.Unit;

        private static Rect RowRect(int row)
        {
            float u = HudPainter.Unit;
            float width = Mathf.Min(RowWidth * u, Screen.width - 80f * u);
            float y = row == Back ? InfoTop + InfoHeight * u + 12f * u : Top + (118f + row * RowStep) * u;
            return new Rect(0.5f * (Screen.width - width), y, width, RowHeight * u);
        }

        private static Rect Control(int row)
        {
            Rect rect = RowRect(row);
            float width = ControlWidth * HudPainter.Unit;
            return new Rect(rect.xMax - width, rect.y, width, rect.height);
        }

        /// <summary>Lo dibuja encima de lo que haya. En OnGUI, solo en Repaint.</summary>
        public void Draw(float alpha)
        {
            if (alpha <= 0f)
            {
                return;
            }

            float u = HudPainter.Unit;
            float middle = 0.5f * Screen.width;
            Rect rows = RowRect(Quality);
            var sheet = new Rect(rows.x, InfoTop, rows.width, InfoHeight * u);
            Rect info = MenuStyle.Inside(sheet);
            List<string> lines = InfoLines(_selected, info.width);
            GraphicsOptions.Entry entry = _selected >= First && _selected < Back ? GraphicsOptions.Entries[_selected - First] : null;
            bool helps = entry != null && entry.Gpu + entry.Cpu > 0;
            var help = new Rect(info.x, sheet.yMax - (InfoPadding + InfoLine) * u, 0.5f * info.width, InfoLine * u);
            if (HudPainter.Begin())
            {
                HudPainter.Ornament(new Vector2(middle, Top + (35f + MenuStyle.OrnamentDrop) * u), 190f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.4f * alpha));
                for (int i = 0; i < RowCount; i++)
                {
                    DrawShapes(i, alpha);
                }

                if (_selected != Back)
                {
                    // El mismo pergamino con el que el árbol explica cada mejora.
                    HudPainter.Glow(sheet.center + new Vector2(0f, 8f * u), new Vector2(sheet.width * 1.12f, sheet.height * 1.35f), HudPainter.WithAlpha(HudPainter.Ink, 0.6f * alpha));
                    HudPainter.NineSlice(TreeSprite.Parchment, sheet, 26f, 20f * u, HudPainter.WithAlpha(HudPainter.Parchment, alpha));
                }

                if (helps)
                {
                    DrawHelp(help, entry.Gpu, alpha, u);
                    DrawHelp(new Rect(help.xMax, help.y, help.width, help.height), entry.Cpu, alpha, u);
                }

                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, Top - 10f * u, Screen.width, 90f * u), Loc.T("Gráficos", "Graphics"), MenuStyle.TitleSize, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);
            for (int i = 0; i < RowCount; i++)
            {
                float lit = _highlight[i];
                MenuStyle.Text(MenuStyle.Inside(RowRect(i)), Label(i), i == Back ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, lit, alpha, FontStyle.Bold);
                if (i != Back)
                {
                    MenuStyle.Text(Control(i), Value(i), TextAnchor.MiddleCenter, lit, alpha);
                }
            }

            Color faint = HudPainter.WithAlpha(HudPainter.PenInk, 0.95f * alpha);
            for (int i = 0; i < lines.Count; i++)
            {
                HudPainter.Text(new Rect(info.x, sheet.y + (InfoPadding + i * InfoLine) * u, info.width, InfoLine * u), lines[i], InfoSize, TextAnchor.MiddleLeft, faint, shadow: 0f);
            }

            if (helps)
            {
                HudPainter.Text(help, Loc.T("Alivia la tarjeta gráfica", "Eases the graphics card"), InfoSize, TextAnchor.MiddleLeft, faint, shadow: 0f);
                HudPainter.Text(new Rect(help.xMax, help.y, help.width, help.height), Loc.T("Alivia el procesador", "Eases the processor"), InfoSize, TextAnchor.MiddleLeft, faint, shadow: 0f);
            }
        }

        /// <summary>Tres rombos: los encendidos dicen cuánto ayuda.</summary>
        private static void DrawHelp(Rect rect, int amount, float alpha, float u)
        {
            for (int i = 0; i < 3; i++)
            {
                Color color = HudPainter.WithAlpha(i < amount ? HudPainter.VioletDeep : HudPainter.PenInk, (i < amount ? 1f : 0.2f) * alpha);
                HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(rect.x + (270f + i * 20f) * u, rect.center.y), 14f * u, color);
            }
        }

        private void DrawShapes(int row, float alpha)
        {
            float lit = _highlight[row];
            MenuStyle.Plate(RowRect(row), lit, _held && row == _pressed, row == _deniedRow ? _denied : 0f, alpha);
            if (row != Back)
            {
                MenuStyle.Arrow(Control(row), -1, lit, ArrowAlpha(row, -1, lit) * alpha);
                MenuStyle.Arrow(Control(row), 1, lit, ArrowAlpha(row, 1, lit) * alpha);
            }
        }

        /// <summary>Apagada si por ese lado no hay más.</summary>
        private static float ArrowAlpha(int row, int side, float lit) => Next(row, side) >= 0 ? Mathf.Lerp(0.55f, 1f, lit) : 0.15f;
    }
}
