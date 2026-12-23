using System.Collections.Generic;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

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
        private const float RowSize = 27f;
        private const float TitleSize = 60f;
        private const float InfoSize = 21f;
        private const float InfoLine = 30f;

        /// <summary>Donde van las flechas, medido desde la derecha de la fila.</summary>
        private const float ControlWidth = 340f;

        // Las filas: la calidad, los ajustes (en el orden de GraphicsOption) y volver.
        private const int Quality = 0;
        private const int First = 1;
        private static readonly int Back = First + GraphicsOptions.Entries.Length;
        private static readonly int RowCount = Back + 1;

        private static readonly Color Resting = Color.Lerp(HudPainter.BoneDim, HudPainter.Bone, 0.6f);

        private readonly float[] _highlight = new float[RowCount];
        private readonly List<string> _lines = new List<string>();
        private string _info;
        private int _infoHeight;
        private int _selected;
        private int _pressed = -1;
        private Vector2 _lastPointer;

        public bool IsOpen { get; private set; }

        private static TreeAudio Audio => UpgradeTreeMenu.Instance != null ? UpgradeTreeMenu.Instance.Audio : null;

        public void Open()
        {
            IsOpen = true;
            _selected = Quality;
            _pressed = -1;
            _lastPointer = Pointer(Mouse.current);
        }

        private void Close()
        {
            IsOpen = false;
            GameSettings.Flush();
            Audio?.Hover();
        }

        // ------------------------------------------------------------ Teclado y ratón

        /// <summary>Al volver con Esc o «Volver», <see cref="IsOpen"/> pasa a false.</summary>
        public void Tick(Keyboard keyboard, Mouse mouse)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            for (int i = 0; i < RowCount; i++)
            {
                _highlight[i] = Mathf.MoveTowards(_highlight[i], i == _selected ? 1f : 0f, dt * 10f);
            }

            if (keyboard != null)
            {
                TickKeyboard(keyboard);
            }

            if (IsOpen && mouse != null)
            {
                TickMouse(mouse);
            }
        }

        private void TickKeyboard(Keyboard keyboard)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }

            // Alt+Intro es de Unity: cambia entre ventana y pantalla completa.
            if (!keyboard.altKey.isPressed && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
            {
                Activate(_selected);
                return;
            }

            int step = Pressed(keyboard.downArrowKey, keyboard.sKey) - Pressed(keyboard.upArrowKey, keyboard.wKey);
            if (step != 0)
            {
                Select((_selected + step + RowCount) % RowCount);
            }

            int side = Pressed(keyboard.rightArrowKey, keyboard.dKey) - Pressed(keyboard.leftArrowKey, keyboard.aKey);
            if (side != 0)
            {
                Change(_selected, side);
            }
        }

        private static int Pressed(KeyControl a, KeyControl b) => a.wasPressedThisFrame || b.wasPressedThisFrame ? 1 : 0;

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
            if (row != Back && Next(row, side) >= 0)
            {
                Set(row, Next(row, side));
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
                "Changes everything below at once, except the FPS limit. «Full» is the game as it was meant to look; if it runs slowly, go down one level and try. All of them play exactly the same: the same crowd and the same deaths.");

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
            foreach (string word in info.Split(' '))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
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

        // ------------------------------------------------------------ Dibujo

        private static float Top => Screen.height * 0.5f - 425f * HudPainter.Unit;

        /// <summary>Donde acaban los ajustes y empieza lo que explica el elegido.</summary>
        private static float InfoTop => Top + (128f + Back * RowStep) * HudPainter.Unit;

        private static Rect RowRect(int row)
        {
            float u = HudPainter.Unit;
            float width = Mathf.Min(RowWidth * u, Screen.width - 80f * u);
            float y = row == Back ? InfoTop + 5f * InfoLine * u : Top + (118f + row * RowStep) * u;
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
            Rect info = RowRect(Quality);
            List<string> lines = InfoLines(_selected, info.width);
            GraphicsOptions.Entry entry = _selected >= First && _selected < Back ? GraphicsOptions.Entries[_selected - First] : null;
            bool helps = entry != null && entry.Gpu + entry.Cpu > 0;
            var help = new Rect(info.x, InfoTop + 3.6f * InfoLine * u, 0.5f * info.width, InfoLine * u);
            if (HudPainter.Begin())
            {
                HudPainter.Ornament(new Vector2(middle, Top + 92f * u), 190f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.4f * alpha));
                for (int i = 0; i < RowCount; i++)
                {
                    DrawShapes(i, alpha, u);
                }

                if (helps)
                {
                    DrawHelp(help, entry.Gpu, alpha, u);
                    DrawHelp(new Rect(help.xMax, help.y, help.width, help.height), entry.Cpu, alpha, u);
                }

                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, Top - 10f * u, Screen.width, 90f * u), Loc.T("Gráficos", "Graphics"), TitleSize, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);
            for (int i = 0; i < RowCount; i++)
            {
                Color color = HudPainter.WithAlpha(Color.Lerp(Resting, HudPainter.BoneWarm, _highlight[i]), alpha);
                HudPainter.Text(RowRect(i), Label(i), RowSize, i == Back ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, color);
                if (i != Back)
                {
                    HudPainter.Text(Control(i), Value(i), RowSize, TextAnchor.MiddleCenter, color);
                }
            }

            Color faint = HudPainter.WithAlpha(HudPainter.Bone, 0.85f * alpha);
            for (int i = 0; i < lines.Count; i++)
            {
                HudPainter.Text(new Rect(info.x, InfoTop + i * InfoLine * u, info.width, InfoLine * u), lines[i], InfoSize, TextAnchor.MiddleLeft, faint);
            }

            if (helps)
            {
                HudPainter.Text(help, Loc.T("Alivia la tarjeta gráfica", "Eases the graphics card"), InfoSize, TextAnchor.MiddleLeft, faint);
                HudPainter.Text(new Rect(help.xMax, help.y, help.width, help.height), Loc.T("Alivia el procesador", "Eases the processor"), InfoSize, TextAnchor.MiddleLeft, faint);
            }
        }

        /// <summary>Tres rombos: los encendidos dicen cuánto ayuda.</summary>
        private static void DrawHelp(Rect rect, int amount, float alpha, float u)
        {
            for (int i = 0; i < 3; i++)
            {
                Color color = HudPainter.WithAlpha(i < amount ? HudPainter.Violet : HudPainter.BoneDim, (i < amount ? 1f : 0.35f) * alpha);
                HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(rect.x + (270f + i * 20f) * u, rect.center.y), 14f * u, color);
            }
        }

        private void DrawShapes(int row, float alpha, float u)
        {
            // La elegida, entre dos rombos violeta, como en los ajustes.
            Rect rect = RowRect(row);
            float lit = _highlight[row];
            float reach = (22f + 8f * lit) * u;
            float half = row == Back ? 0.5f * HudPainter.Measure(Label(row), RowSize).x : 0.5f * rect.width;
            Color mark = HudPainter.WithAlpha(HudPainter.Violet, 0.95f * lit * alpha);
            HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(rect.center.x - half - reach, rect.center.y), 12f * u, mark);
            HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(rect.center.x + half + reach, rect.center.y), 12f * u, mark);
            if (row == Back)
            {
                return;
            }

            Rect control = Control(row);
            Arrow(new Vector2(control.xMin + 14f * u, control.center.y), -1, row, lit, alpha, u);
            Arrow(new Vector2(control.xMax - 14f * u, control.center.y), 1, row, lit, alpha, u);
        }

        /// <summary>Una flecha de la fila, apagada si por ese lado no hay más.</summary>
        private static void Arrow(Vector2 center, int side, int row, float lit, float alpha, float u)
        {
            float strength = Next(row, side) >= 0 ? Mathf.Lerp(0.55f, 1f, lit) : 0.15f;
            Color color = HudPainter.WithAlpha(Color.Lerp(Resting, HudPainter.BoneWarm, lit), strength * alpha);
            Vector2 tip = center + new Vector2(4f * side, 0f) * u;
            HudPainter.Line(center + new Vector2(-4f * side, -8f) * u, tip, 2f * u, color);
            HudPainter.Line(center + new Vector2(-4f * side, 8f) * u, tip, 2f * u, color);
        }
    }
}
