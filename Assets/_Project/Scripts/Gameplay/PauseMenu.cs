using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Menú de pausa: Esc para el juego (tiempo y sonido) y deja la calle desenfocada detrás, como el árbol de
    /// mejoras. Con el ratón, o con las flechas (o W y S) e Intro; Esc vuelve al juego. Dentro lleva los ajustes
    /// (<see cref="SettingsPanel"/>).
    /// Se crea solo al cargar la escena.
    /// </summary>
    [DefaultExecutionOrder(5)] // Antes que el árbol: el Esc que lo cierra a él no abre la pausa en el mismo frame.
    public sealed class PauseMenu : MonoBehaviour
    {
        private const float RowStep = 64f;
        private const float RowHeight = 56f;
        private const float RowWidth = 420f;
        private static readonly Color Backdrop = new Color(0.022f, 0.018f, 0.022f); // El fondo del árbol.

        private enum Row
        {
            Resume,
            Settings,
            Controls,
            Menu,
            Quit,
        }

        private static readonly Row[] Rows = { Row.Resume, Row.Settings, Row.Controls, Row.Menu, Row.Quit };

        private readonly float[] _highlight = new float[Rows.Length];
        private readonly SettingsPanel _settings = new SettingsPanel();
        private readonly ControlsPanel _controls = new ControlsPanel();
        private bool _controlsLast; // Cuál de las dos páginas se ha abierto: al cerrarla aún se está apagando.
        private float _settingsAmount; // 0 el menú, 1 los ajustes o los controles: uno se va antes de que llegue el otro.
        private TreeBackdrop _backdrop;
        private FirstPersonPlayer _player;
        private bool _open;
        private float _amount;
        private float _timeScale = 1f;
        private int _selected;
        private int _pressed = -1;
        private bool _held; // El ratón sigue apretado sobre la fila que pulsó.
        private Vector2 _lastPointer;

        public static PauseMenu Instance { get; private set; }

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<PauseMenu>() == null)
            {
                new GameObject(nameof(PauseMenu)).AddComponent<PauseMenu>();
            }
        }

        private void Awake()
        {
            Instance = this;
            _backdrop = new TreeBackdrop(gameObject);
        }

        private void OnDestroy()
        {
            if (_open)
            {
                GameInput.SetPaused(false);
                GameInput.MenuOpen = false;
                AudioListener.pause = false;
                Time.timeScale = 1f;
            }

            if (Instance == this)
            {
                Instance = null;
            }

            _backdrop?.Dispose();
        }

        private void Update()
        {
            if (GameFlow.Busy)
            {
                // Volviendo al menú de inicio: se queda como está hasta que la escena se vaya.
            }
            else if (_settings.IsOpen)
            {
                _settings.Tick(Mouse.current);
                _lastPointer = Pointer(Mouse.current); // Al volver, el ratón quieto no cambia lo elegido.
            }
            else if (_controls.IsOpen)
            {
                _controls.Tick(Mouse.current);
                _lastPointer = Pointer(Mouse.current);
            }
            else if (_open)
            {
                Navigate(Mouse.current);
            }
            else if ((Controls.PausePressed || Controls.PadLost) && CanOpen())
            {
                SetOpen(true);
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _amount = Mathf.MoveTowards(_amount, _open ? 1f : 0f, dt / MenuStyle.FadeSeconds(_open));
            bool page = _settings.IsOpen || _controls.IsOpen;
            _settingsAmount = Mathf.MoveTowards(_settingsAmount, page ? 1f : 0f, dt / MenuStyle.FadeSeconds(page));
            _backdrop.SetAmount(Mathf.SmoothStep(0f, 1f, _amount));
            for (int i = 0; i < _highlight.Length; i++)
            {
                _highlight[i] = Mathf.MoveTowards(_highlight[i], i == _selected ? 1f : 0f, dt * MenuStyle.HoverRate);
            }
        }

        private bool CanOpen()
        {
            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            return _player != null && _player.isActiveAndEnabled && _player.IsFirstPerson
                   && !GameInput.MenuOpen && !GameInput.WheelOpen && !GameInput.Cinematic;
        }

        // ------------------------------------------------------------ Abrir y cerrar

        private void SetOpen(bool open)
        {
            _open = open;
            GameInput.SetPaused(open);
            GameInput.MenuOpen = open;
            AudioListener.pause = open;
            if (open)
            {
                _timeScale = Time.timeScale; // La rueda de armas cerrándose o el laboratorio pueden tenerlo cambiado.
                Time.timeScale = 0f;
                _selected = 0;
                _pressed = -1;
                _held = false;
                _lastPointer = Pointer(Mouse.current);
                UpgradeTreeMenu.Instance?.Audio?.Open();
            }
            else
            {
                Time.timeScale = _timeScale;
                UpgradeTreeMenu.Instance?.Audio?.Close();
            }

            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = open;
        }

        /// <summary>Se cierra para dejar paso al menú de inicio, con la calle en marcha detrás. El ratón sigue suelto.</summary>
        internal void GiveWayToMenu()
        {
            if (_open)
            {
                _open = false;
                GameInput.SetPaused(false);
                AudioListener.pause = false;
                Time.timeScale = _timeScale;
            }
        }

        private void Choose(Row row)
        {
            switch (row)
            {
                case Row.Resume:
                    SetOpen(false);
                    break;

                case Row.Settings:
                    _pressed = -1;
                    _held = false;
                    _settings.Open();
                    _controlsLast = false;
                    UpgradeTreeMenu.Instance?.Audio?.Open();
                    break;

                case Row.Controls:
                    _pressed = -1;
                    _held = false;
                    _controls.Open();
                    _controlsLast = true;
                    UpgradeTreeMenu.Instance?.Audio?.Open();
                    break;

                case Row.Menu:
                    UpgradeTreeMenu.Instance?.Audio?.Close();
                    GameFlow.ReturnToMenu();
                    break;

                case Row.Quit:
                    // Al cerrarse, SaveGame guarda la partida.
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                    break;
            }
        }

        // ------------------------------------------------------------ Ratón y teclado

        private void Navigate(Mouse mouse)
        {
            if (Controls.BackPressed || Controls.PausePressed)
            {
                SetOpen(false);
                return;
            }

            if (Controls.AcceptPressed)
            {
                Choose(Rows[_selected]);
                return;
            }

            int step = Controls.StepDown;
            if (step != 0)
            {
                Select((_selected + step + Rows.Length) % Rows.Length);
            }

            if (mouse == null)
            {
                return;
            }

            Vector2 pointer = Pointer(mouse);
            int hover = -1;
            for (int i = 0; i < Rows.Length; i++)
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

            // Al soltar y no al pulsar: si no, el mismo clic dispararía al volver al juego.
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                bool chosen = hover >= 0 && hover == _pressed;
                _pressed = -1;
                if (chosen)
                {
                    Choose(Rows[hover]);
                }
            }
        }

        private void Select(int row)
        {
            if (row != _selected)
            {
                _selected = row;
                UpgradeTreeMenu.Instance?.Audio?.Hover();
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

        // ------------------------------------------------------------ Dibujo

        private static float TitleY => Screen.height * 0.5f - 222f * HudPainter.Unit;

        private static Rect RowRect(int row)
        {
            float u = HudPainter.Unit;
            return new Rect(0.5f * (Screen.width - RowWidth * u), TitleY + (104f + row * RowStep) * u, RowWidth * u, RowHeight * u);
        }

        private static string Label(Row row) => row switch
        {
            Row.Resume => Loc.T("Continuar", "Resume"),
            Row.Settings => Loc.T("Ajustes", "Settings"),
            Row.Controls => Loc.T("Controles", "Controls"),
            Row.Menu => Loc.T("Volver al menú", "Main menu"),
            _ => Loc.T("Salir del juego", "Quit game"),
        };

        private void OnGUI()
        {
            GUI.depth = -20; // Por encima del HUD y de lo demás.
            if (_amount <= 0f || Event.current.type != EventType.Repaint)
            {
                return;
            }

            float u = HudPainter.Unit;
            float alpha = Mathf.SmoothStep(0f, 1f, _amount);
            if (HudPainter.Begin())
            {
                var screen = new Rect(0f, 0f, Screen.width, Screen.height);
                HudPainter.Fill(screen, HudPainter.WithAlpha(Backdrop, 0.6f * alpha));
                HudPainter.Sprite(TreeSprite.Vignette, screen.center, screen.size * 1.05f, HudPainter.WithAlpha(Color.black, 0.8f * alpha));
                HudPainter.End();
            }

            float shown = alpha * Mathf.SmoothStep(0f, 1f, 2f * _settingsAmount - 1f);
            if (_controlsLast)
            {
                _controls.Draw(shown);
            }
            else
            {
                _settings.Draw(shown);
            }

            DrawMenu(alpha * Mathf.SmoothStep(0f, 1f, 1f - 2f * _settingsAmount), u);
        }

        private void DrawMenu(float alpha, float u)
        {
            if (alpha <= 0f)
            {
                return;
            }

            float middle = 0.5f * Screen.width;
            if (HudPainter.Begin())
            {
                HudPainter.Ornament(new Vector2(middle, TitleY + MenuStyle.OrnamentDrop * u), 190f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.4f * alpha));
                for (int i = 0; i < Rows.Length; i++)
                {
                    MenuStyle.Plate(RowRect(i), _highlight[i], _held && i == _pressed, 0f, alpha);
                }

                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, TitleY - 50f * u, Screen.width, 100f * u), Loc.T("Pausa", "Paused"), MenuStyle.TitleSize, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);
            for (int i = 0; i < Rows.Length; i++)
            {
                MenuStyle.Text(RowRect(i), Label(Rows[i]), TextAnchor.MiddleCenter, _highlight[i], alpha, FontStyle.Bold);
            }

            if (!Laboratorio.Active)
            {
                Rect last = RowRect(Rows.Length - 1);
                HudPainter.Text(new Rect(0f, last.yMax + 22f * u, Screen.width, 28f * u), Loc.T("La partida se guarda al salir", "Your game is saved when you quit"),
                    19f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.BoneDim, 0.8f * alpha), FontStyle.Italic);
            }
        }
    }

    /// <summary>
    /// El estilo de los menús (pausa, <see cref="SettingsPanel"/> y <see cref="GraphicsPanel"/>), en un solo sitio: el del árbol
    /// de mejoras y la columna de habilidades (<see cref="AbilityHud"/>). La fila es su ficha, apagada en reposo y de hueso
    /// con filo violeta la elegida; crece al pasar el ratón, se hunde al pulsar y tiembla en rojo si no se puede.
    /// </summary>
    internal static class MenuStyle
    {
        public const float TitleSize = 64f;
        public const float RowSize = 28f;

        /// <summary>Del centro del título al filete de debajo.</summary>
        public const float OrnamentDrop = 62f;

        /// <summary>Margen del texto dentro de la fila.</summary>
        public const float Padding = 22f;

        /// <summary>Lo que se enciende por segundo la fila elegida (como los nodos del árbol).</summary>
        public const float HoverRate = 9f;

        /// <summary>Lo que se apaga por segundo el rojo de «no se puede» (como en las habilidades).</summary>
        public const float DeniedRate = 3f;

        // La ficha no llena su celda del atlas: lo que sobra alrededor, en proporción a la esquina.
        private const float Corner = 22f;
        private const float SourceCorner = 40f;
        private const float CellMargin = 0.09f * TreeAtlasPainter.Cell / SourceCorner * Corner;

        /// <summary>Segundos de abrir y de cerrar, los del árbol.</summary>
        public static float FadeSeconds(bool opening) => opening ? 0.22f : 0.16f;

        /// <summary>Entre Begin y End. <paramref name="lit"/>, lo elegida que está (0..1); <paramref name="denied"/>, lo rojo que queda (0..1).</summary>
        public static void Plate(Rect row, float lit, bool pressed, float denied, float alpha)
        {
            float u = HudPainter.Unit;
            float grow = 3f * lit - (pressed ? 4f : 0f);
            float shake = 4f * denied * Mathf.Sin(Time.unscaledTime * 55f) * u;
            float x = (CellMargin + grow) * u, y = (CellMargin + 0.4f * grow) * u;
            var plate = new Rect(row.x - x + shake, row.y - y, row.width + 2f * x, row.height + 2f * y);
            if (lit > 0f)
            {
                HudPainter.Glow(plate.center, new Vector2(plate.width * 1.12f, plate.height * 2f), HudPainter.WithAlpha(HudPainter.Violet, 0.2f * lit * alpha), 1f);
            }

            Color face = Color.Lerp(HudPainter.DarkFace, HudPainter.Bone, lit);
            Color edge = Color.Lerp(Color.Lerp(HudPainter.Bone, HudPainter.Violet, lit), HudPainter.Crimson, denied);
            HudPainter.NineSlice(TreeSprite.TileFace, plate, SourceCorner, Corner * u, HudPainter.WithAlpha(face, Mathf.Lerp(0.8f, 1f, lit) * alpha));
            HudPainter.NineSlice(TreeSprite.TileBorder, plate, SourceCorner, Corner * u, HudPainter.WithAlpha(edge, Mathf.Max(Mathf.Lerp(0.3f, 0.95f, lit), denied) * alpha));
        }

        /// <summary>Lo que va sobre la ficha: hueso en la apagada y tinta de pluma en la elegida.</summary>
        public static Color Mark(float lit) => Color.Lerp(HudPainter.Bone, HudPainter.PenInk, lit);

        /// <summary>El texto de una fila, después de End. Sobre el hueso, sin sombra.</summary>
        public static void Text(Rect rect, string text, TextAnchor anchor, float lit, float alpha, FontStyle font = FontStyle.Normal) =>
            HudPainter.Text(rect, text, RowSize, anchor, HudPainter.WithAlpha(Mark(lit), Mathf.Lerp(0.9f, 1f, lit) * alpha), font, lit < 0.5f ? 1f : 0f);

        /// <summary>El hueco de los textos dentro de la fila.</summary>
        public static Rect Inside(Rect row)
        {
            float padding = Padding * HudPainter.Unit;
            return new Rect(row.x + padding, row.y, row.width - 2f * padding, row.height);
        }

        /// <summary>La flecha de un lado (-1 izquierda, 1 derecha) de la zona donde se cambia el valor.</summary>
        public static void Arrow(Rect control, int side, float lit, float strength)
        {
            float u = HudPainter.Unit;
            var center = new Vector2(side < 0 ? control.xMin + Padding * u : control.xMax - Padding * u, control.center.y);
            Color color = HudPainter.WithAlpha(Mark(lit), strength);
            Vector2 tip = center + new Vector2(4f * side, 0f) * u;
            HudPainter.Line(center + new Vector2(-4f * side, -8f) * u, tip, 2.4f * u, color);
            HudPainter.Line(center + new Vector2(-4f * side, 8f) * u, tip, 2.4f * u, color);
        }
    }
}
