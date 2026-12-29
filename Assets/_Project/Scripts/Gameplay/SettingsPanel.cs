using System.Collections.Generic;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La pantalla de ajustes (<see cref="GameSettings"/>), sin saber quién la abre: el menú de pausa y el de inicio. Quien la use llama a
    /// <see cref="Open"/>, a <see cref="Tick"/> en cada Update mientras <see cref="IsOpen"/> y a <see cref="Draw"/> en OnGUI
    /// (solo en Repaint), con su propio fondo detrás. No depende del tiempo del juego: vale con él parado.
    /// Con el ratón, o con las flechas (o WASD) e Intro; Esc vuelve.
    /// </summary>
    internal sealed class SettingsPanel
    {
        private const float RowStep = 58f;
        private const float RowHeight = 52f;
        private const float RowWidth = 860f;

        /// <summary>Donde van la barra o las flechas, medido desde la derecha de la fila.</summary>
        private const float ControlWidth = 380f;
        private const float BarLength = 256f;

        /// <summary>Al mantener una flecha: lo que espera y cada cuánto repite.</summary>
        private const float RepeatDelay = 0.35f;
        private const float RepeatInterval = 0.045f;

        private enum Row
        {
            Volume,
            Sensitivity,
            Pad,
            FieldOfView,
            Screen,
            Resolution,
            Graphics,
            Language,
            Fps,
            Blood,
            PadSensitivity,
            InvertPad,
            AimHelp,
            Vibration,
            Back,
        }

        private static readonly Row[] MainRows =
        {
            Row.Volume, Row.Sensitivity, Row.Pad, Row.FieldOfView, Row.Screen, Row.Resolution, Row.Graphics, Row.Language, Row.Fps, Row.Blood, Row.Back,
        };

        private static readonly Row[] PadRows = { Row.PadSensitivity, Row.InvertPad, Row.AimHelp, Row.Vibration, Row.Back };

        private readonly Row[] _rows; // La última es siempre «Volver».
        private readonly float[] _highlight;
        private readonly SettingsPanel _pad; // La página del mando. Ella no tiene otra dentro.
        private readonly GraphicsPanel _graphics = new GraphicsPanel();
        private List<Vector2Int> _sizes = new List<Vector2Int>();
        private bool _sizesFullscreen;
        private Vector2Int _wantedSize; // SetResolution tarda un frame: hasta entonces, la pedida.
        private int _wantedUntil;
        private int _selected;
        private int _pressed = -1;
        private int _dragged = -1;
        private bool _held; // El ratón sigue apretado sobre la fila que pulsó.
        private int _deniedRow;
        private float _denied; // 1 al pedir más de lo que hay, y se apaga: la fila tiembla en rojo.
        private Vector2 _lastPointer;
        private Vector2Int _lastScreen;
        private float _ignoreHoverUntil;
        private float _nextRepeat;
        private float _nextSample;

        public bool IsOpen { get; private set; }

        public SettingsPanel()
            : this(MainRows)
        {
            _pad = new SettingsPanel(PadRows);
        }

        private SettingsPanel(Row[] rows)
        {
            _rows = rows;
            _highlight = new float[rows.Length];
        }

        private int RowCount => _rows.Length;

        private static TreeAudio Audio => UpgradeTreeMenu.Instance != null ? UpgradeTreeMenu.Instance.Audio : MainMenu.Instance != null ? MainMenu.Instance.Audio : null;

        public void Open()
        {
            IsOpen = true;
            _selected = 0;
            _pressed = _dragged = -1;
            _held = false;
            _denied = 0f;
            _lastPointer = Pointer(Mouse.current);
            _lastScreen = new Vector2Int(Screen.width, Screen.height);
            RefreshSizes();
        }

        private void Close()
        {
            IsOpen = false;
            GameSettings.Flush();
            Audio?.Close();
        }

        /// <summary>Ratón y teclado. Al volver con Esc o «Volver», <see cref="IsOpen"/> pasa a false.</summary>
        public void Tick(Mouse mouse)
        {
            if (_graphics.IsOpen)
            {
                _graphics.Tick(mouse);
                _lastPointer = Pointer(mouse);
                return;
            }

            if (_pad != null && _pad.IsOpen)
            {
                _pad.Tick(mouse);
                _lastPointer = Pointer(mouse);
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            for (int i = 0; i < RowCount; i++)
            {
                _highlight[i] = Mathf.MoveTowards(_highlight[i], i == _selected ? 1f : 0f, dt * MenuStyle.HoverRate);
            }

            _denied = Mathf.MoveTowards(_denied, 0f, dt * MenuStyle.DeniedRate);
            _held = false;

            if (_sizesFullscreen != GameSettings.Fullscreen)
            {
                RefreshSizes(); // También si se ha cambiado con Alt+Intro.
            }

            TickKeyboard();

            if (IsOpen && mouse != null)
            {
                TickMouse(mouse);
            }
        }

        // ------------------------------------------------------------ Teclado

        private void TickKeyboard()
        {
            if (Controls.BackPressed)
            {
                Close();
                return;
            }

            if (Controls.AcceptPressed)
            {
                Activate(_rows[_selected]);
                return;
            }

            int step = Controls.StepDown;
            if (step != 0)
            {
                Select((_selected + step + RowCount) % RowCount);
            }

            var row = _rows[_selected];
            int pressed = Controls.StepRight;
            int held = Controls.HeldRight;
            if (pressed != 0)
            {
                _nextRepeat = Time.unscaledTime + RepeatDelay;
                Change(row, pressed, false);
            }
            else if (held != 0 && IsSlider(row) && Time.unscaledTime >= _nextRepeat)
            {
                _nextRepeat = Time.unscaledTime + RepeatInterval;
                Change(row, held, false);
            }
        }

        // ------------------------------------------------------------ Ratón

        private void TickMouse(Mouse mouse)
        {
            Vector2 pointer = Pointer(mouse);
            if (_dragged >= 0)
            {
                // Mientras se arrastra la barra, el puntero puede salirse de la fila.
                if (mouse.leftButton.isPressed)
                {
                    _held = true;
                    Slide(_rows[_dragged], pointer);
                }
                else
                {
                    _dragged = -1;
                }

                _lastPointer = pointer;
                return;
            }

            int hover = -1;
            for (int i = 0; i < RowCount; i++)
            {
                hover = RowRect(i).Contains(pointer) ? i : hover;
            }

            // Al cambiar de resolución las filas se mueven bajo el ratón: que no elijan otra.
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (screen != _lastScreen)
            {
                _lastScreen = screen;
                _ignoreHoverUntil = Time.unscaledTime + 0.3f;
            }

            // Un ratón quieto no le quita la selección al teclado.
            if (hover >= 0 && Time.unscaledTime >= _ignoreHoverUntil && (pointer - _lastPointer).sqrMagnitude > 1f)
            {
                Select(hover);
            }

            _lastPointer = pointer;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _pressed = hover;
                if (hover >= 0)
                {
                    Select(hover);
                    if (IsSlider(_rows[hover]) && Grab(hover).Contains(pointer))
                    {
                        _dragged = hover;
                        Slide(_rows[hover], pointer);
                    }
                }
            }

            _held = _pressed >= 0 && hover == _pressed && mouse.leftButton.isPressed;
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                bool chosen = hover >= 0 && hover == _pressed;
                _pressed = -1;
                if (!chosen || IsSlider(_rows[hover]))
                {
                    return;
                }

                if (_rows[hover] == Row.Back)
                {
                    Close();
                }
                else if (Control(hover).Contains(pointer))
                {
                    Change(_rows[hover], pointer.x < Control(hover).center.x ? -1 : 1, IsToggle(_rows[hover]));
                }
                else
                {
                    Activate(_rows[hover]);
                }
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

        // ------------------------------------------------------------ Cambiar valores

        private static bool IsSlider(Row row) => row == Row.Volume || row == Row.Sensitivity || row == Row.PadSensitivity || row == Row.FieldOfView;

        /// <summary>Solo tiene dos valores: cualquier flecha pasa al otro.</summary>
        private static bool IsToggle(Row row) => row == Row.Screen || row == Row.Language || row == Row.Fps || row == Row.Blood || row == Row.InvertPad || row == Row.AimHelp || row == Row.Vibration;

        private void Select(int row)
        {
            if (row != _selected)
            {
                _selected = row;
                Audio?.Hover();
            }
        }

        /// <summary>Intro, o un clic en el nombre.</summary>
        private void Activate(Row row)
        {
            if (row == Row.Back)
            {
                Close();
            }
            else if (!IsSlider(row))
            {
                Change(row, 1, true);
            }
        }

        /// <summary>Un paso a un lado. Con <paramref name="around"/>, del último se pasa al primero.</summary>
        private void Change(Row row, int step, bool around)
        {
            switch (row)
            {
                case Row.Volume:
                    SetSlider(row, Mathf.Round(GameSettings.Volume * 20f + step) / 20f);
                    return;

                case Row.Sensitivity:
                    SetSlider(row, Mathf.Round(GameSettings.Sensitivity * 20f + step) / 20f);
                    return;

                case Row.PadSensitivity:
                    SetSlider(row, Mathf.Round(GameSettings.PadSensitivity * 20f + step) / 20f);
                    return;

                case Row.FieldOfView:
                    SetSlider(row, GameSettings.FieldOfView + step);
                    return;

                case Row.Screen:
                    GameSettings.Fullscreen = !GameSettings.Fullscreen;
                    break;

                case Row.Resolution:
                    if (!ChangeSize(step, around))
                    {
                        _deniedRow = _selected;
                        _denied = 1f;
                        return;
                    }

                    break;

                case Row.Graphics:
                    _held = false;
                    _graphics.Open();
                    Audio?.Open();
                    return;

                case Row.Pad:
                    _held = false;
                    _pad.Open();
                    Audio?.Open();
                    return;

                case Row.InvertPad:
                    GameSettings.InvertPad = !GameSettings.InvertPad;
                    break;

                case Row.AimHelp:
                    GameSettings.AimHelp = !GameSettings.AimHelp;
                    break;

                case Row.Vibration:
                    GameSettings.Vibration = !GameSettings.Vibration;
                    Rumble.Sample();
                    break;

                case Row.Language:
                    Loc.Toggle(step);
                    break;

                case Row.Fps:
                    GameSettings.ShowFps = !GameSettings.ShowFps;
                    break;

                case Row.Blood:
                    GameSettings.Blood = !GameSettings.Blood;
                    break;

                default:
                    return;
            }

            Audio?.Hover();
        }

        /// <summary>El valor que marca el puntero sobre la barra.</summary>
        private void Slide(Row row, Vector2 pointer)
        {
            Rect bar = Bar(_dragged);
            float t = Mathf.InverseLerp(bar.xMin, bar.xMax, pointer.x);
            switch (row)
            {
                case Row.Volume:
                    SetSlider(row, Mathf.Round(t * 20f) / 20f);
                    break;

                case Row.Sensitivity:
                case Row.PadSensitivity:
                    SetSlider(row, Mathf.Round(Mathf.Lerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, t) * 20f) / 20f);
                    break;

                default:
                    SetSlider(row, Mathf.Round(Mathf.Lerp(GameSettings.MinFieldOfView, GameSettings.MaxFieldOfView, t)));
                    break;
            }
        }

        private void SetSlider(Row row, float value)
        {
            float before = Fraction(row);
            switch (row)
            {
                case Row.Volume:
                    GameSettings.Volume = value;
                    break;

                case Row.Sensitivity:
                    GameSettings.Sensitivity = value;
                    break;

                case Row.PadSensitivity:
                    GameSettings.PadSensitivity = value;
                    break;

                default:
                    GameSettings.FieldOfView = Mathf.RoundToInt(value);
                    break;
            }

            if (Mathf.Approximately(before, Fraction(row)) || Time.unscaledTime < _nextSample)
            {
                return;
            }

            // El sonido del juego está parado: una campanada dice cómo de alto queda.
            _nextSample = Time.unscaledTime + (row == Row.Volume ? 0.16f : 0.05f);
            if (row == Row.Volume)
            {
                Audio?.Buy(0);
            }
            else
            {
                Audio?.Hover();
            }
        }

        private static float Fraction(Row row) => row switch
        {
            Row.Volume => GameSettings.Volume,
            Row.Sensitivity => Mathf.InverseLerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, GameSettings.Sensitivity),
            Row.PadSensitivity => Mathf.InverseLerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, GameSettings.PadSensitivity),
            _ => Mathf.InverseLerp(GameSettings.MinFieldOfView, GameSettings.MaxFieldOfView, GameSettings.FieldOfView),
        };

        // ------------------------------------------------------------ Resolución

        private void RefreshSizes()
        {
            _sizesFullscreen = GameSettings.Fullscreen;
            _sizes = GameSettings.ScreenSizes(_sizesFullscreen);
            _wantedUntil = 0;
        }

        private Vector2Int CurrentSize => Time.frameCount <= _wantedUntil ? _wantedSize : GameSettings.ScreenSize;

        /// <summary>La siguiente más pequeña o más grande, aunque la de ahora no esté en la lista.</summary>
        private int NextSize(int step)
        {
            Vector2Int now = CurrentSize;
            int index = _sizes.IndexOf(now);
            if (index >= 0)
            {
                index += step;
                return index < _sizes.Count ? index : -1;
            }

            return step > 0
                ? _sizes.FindIndex(size => size.x > now.x || (size.x == now.x && size.y > now.y))
                : _sizes.FindLastIndex(size => size.x < now.x || (size.x == now.x && size.y < now.y));
        }

        private bool ChangeSize(int step, bool around)
        {
            int next = NextSize(step);
            if (next < 0 && around && _sizes.Count > 1)
            {
                next = step > 0 ? 0 : _sizes.Count - 1;
            }

            if (next < 0)
            {
                return false;
            }

            _wantedSize = _sizes[next];
            _wantedUntil = Time.frameCount + 3;
            GameSettings.ScreenSize = _wantedSize;
            return true;
        }

        // ------------------------------------------------------------ Dibujo

        /// <summary>El título y las filas, centrados en la pantalla.</summary>
        private float Top => Screen.height * 0.5f - (118f + 0.5f * (RowCount - 1) * RowStep) * HudPainter.Unit;

        private Rect RowRect(int row)
        {
            float u = HudPainter.Unit;
            float width = Mathf.Min(RowWidth * u, Screen.width - 80f * u);
            float gap = _rows[row] == Row.Back ? 26f : 0f;
            return new Rect(0.5f * (Screen.width - width), Top + (132f + row * RowStep + gap) * u, width, RowHeight * u);
        }

        private Rect Control(int row)
        {
            Rect rect = RowRect(row);
            float width = ControlWidth * HudPainter.Unit;
            return new Rect(rect.xMax - width, rect.y, width, rect.height);
        }

        private Rect Bar(int row)
        {
            Rect control = Control(row);
            return new Rect(control.x + 14f * HudPainter.Unit, control.center.y, BarLength * HudPainter.Unit, 0f);
        }

        /// <summary>Donde se puede coger la barra.</summary>
        private Rect Grab(int row)
        {
            Rect control = Control(row);
            Rect bar = Bar(row);
            float margin = 14f * HudPainter.Unit;
            return new Rect(bar.x - margin, control.y, bar.width + 2f * margin, control.height);
        }

        private static string Label(Row row) => row switch
        {
            Row.Volume => Loc.T("Volumen general", "Master volume"),
            Row.Sensitivity => Loc.T("Sensibilidad del ratón", "Mouse sensitivity"),
            Row.Pad => Loc.T("Mando", "Controller"),
            Row.PadSensitivity => Loc.T("Sensibilidad", "Sensitivity"),
            Row.InvertPad => Loc.T("Invertir la vista en vertical", "Invert vertical look"),
            Row.AimHelp => Loc.T("Ayuda al apuntar", "Aim assist"),
            Row.Vibration => Loc.T("Vibración", "Vibration"),
            Row.FieldOfView => Loc.T("Campo de visión", "Field of view"),
            Row.Screen => Loc.T("Pantalla", "Display"),
            Row.Resolution => Loc.T("Resolución", "Resolution"),
            Row.Graphics => Loc.T("Gráficos", "Graphics"),
            Row.Language => Loc.T("Idioma", "Language"),
            Row.Fps => Loc.T("Mostrar FPS", "Show FPS"),
            Row.Blood => Loc.T("Sangre", "Blood"),
            _ => Loc.T("Volver", "Back"),
        };

        private string Value(Row row)
        {
            switch (row)
            {
                case Row.Volume:
                    return $"{Mathf.RoundToInt(GameSettings.Volume * 100f)} %";
                case Row.Sensitivity:
                    return $"{Mathf.RoundToInt(GameSettings.Sensitivity * 100f)} %";

                case Row.PadSensitivity:
                    return $"{Mathf.RoundToInt(GameSettings.PadSensitivity * 100f)} %";
                case Row.FieldOfView:
                    return $"{GameSettings.FieldOfView}°";
                case Row.Screen:
                    return GameSettings.Fullscreen ? Loc.T("Completa", "Fullscreen") : Loc.T("Ventana", "Windowed");
                case Row.Resolution:
                    return $"{CurrentSize.x} × {CurrentSize.y}";
                case Row.Graphics:
                    return GraphicsPanel.QualityName;
                case Row.Language:
                    return Loc.LanguageName;
                case Row.Fps:
                    return YesNo(GameSettings.ShowFps);
                case Row.Blood:
                    return YesNo(GameSettings.Blood);
                case Row.InvertPad:
                    return YesNo(GameSettings.InvertPad);
                case Row.AimHelp:
                    return YesNo(GameSettings.AimHelp);
                case Row.Vibration:
                    return YesNo(GameSettings.Vibration);
                default:
                    return string.Empty;
            }
        }

        private static string YesNo(bool on) => on ? Loc.T("Sí", "Yes") : Loc.T("No", "No");

        /// <summary>Lo dibuja encima de lo que haya. En OnGUI, solo en Repaint.</summary>
        public void Draw(float alpha)
        {
            if (alpha <= 0f)
            {
                return;
            }

            if (_graphics.IsOpen)
            {
                _graphics.Draw(alpha);
                return;
            }

            if (_pad != null && _pad.IsOpen)
            {
                _pad.Draw(alpha);
                return;
            }

            float u = HudPainter.Unit;
            float middle = 0.5f * Screen.width;
            if (HudPainter.Begin())
            {
                HudPainter.Ornament(new Vector2(middle, Top + (35f + MenuStyle.OrnamentDrop) * u), 190f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.4f * alpha));
                for (int i = 0; i < RowCount; i++)
                {
                    DrawShapes(i, alpha, u);
                }

                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, Top - 10f * u, Screen.width, 90f * u), _pad != null ? Loc.T("Ajustes", "Settings") : Loc.T("Mando", "Controller"), MenuStyle.TitleSize, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);
            for (int i = 0; i < RowCount; i++)
            {
                var row = _rows[i];
                float lit = _highlight[i];
                MenuStyle.Text(MenuStyle.Inside(RowRect(i)), Label(row), row == Row.Back ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, lit, alpha, FontStyle.Bold);
                if (IsSlider(row))
                {
                    MenuStyle.Text(MenuStyle.Inside(Control(i)), Value(row), TextAnchor.MiddleRight, lit, alpha);
                }
                else if (row != Row.Back)
                {
                    MenuStyle.Text(Control(i), Value(row), TextAnchor.MiddleCenter, lit, alpha);
                }
            }
        }

        private void DrawShapes(int i, float alpha, float u)
        {
            var row = _rows[i];
            float lit = _highlight[i];
            MenuStyle.Plate(RowRect(i), lit, _held && i == (_dragged >= 0 ? _dragged : _pressed), i == _deniedRow ? _denied : 0f, alpha);
            if (row == Row.Back)
            {
                return;
            }

            if (IsSlider(row))
            {
                Rect bar = Bar(i);
                HudPainter.Bar(bar.position, bar.width, Fraction(row), 3.2f * u, Color.Lerp(HudPainter.Violet, Color.Lerp(HudPainter.VioletDeep, HudPainter.PenInk, 0.35f), lit), Mathf.Lerp(0.85f, 1f, lit) * alpha);
                return;
            }

            Rect control = Control(i);
            MenuStyle.Arrow(control, -1, lit, ArrowAlpha(row, -1, lit) * alpha);
            MenuStyle.Arrow(control, 1, lit, ArrowAlpha(row, 1, lit) * alpha);
        }

        /// <summary>Apagada si por ese lado no hay más. Los gráficos y el mando solo tienen la de entrar en su página.</summary>
        private float ArrowAlpha(Row row, int side, float lit) =>
            (row == Row.Graphics || row == Row.Pad) && side < 0 ? 0f :
            row == Row.Resolution && NextSize(side) < 0 ? 0.15f : Mathf.Lerp(0.55f, 1f, lit);
    }
}
