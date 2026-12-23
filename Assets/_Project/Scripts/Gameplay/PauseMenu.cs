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
        private const float FadeSeconds = 0.18f;
        private const float RowStep = 64f;
        private const float RowHeight = 56f;
        private const float RowWidth = 420f;
        private const float TitleSize = 76f;
        private const float RowSize = 36f;
        private static readonly Color Backdrop = new Color(0.022f, 0.018f, 0.022f); // El fondo del árbol.

        private enum Row
        {
            Resume,
            Settings,
            Quit,
        }

        private static readonly Row[] Rows = { Row.Resume, Row.Settings, Row.Quit };

        private readonly float[] _highlight = new float[Rows.Length];
        private readonly SettingsPanel _settings = new SettingsPanel();
        private float _settingsAmount; // 0 el menú, 1 los ajustes: uno se va antes de que llegue el otro.
        private TreeBackdrop _backdrop;
        private FirstPersonPlayer _player;
        private bool _open;
        private float _amount;
        private float _timeScale = 1f;
        private int _selected;
        private int _pressed = -1;
        private Vector2 _lastPointer;

        public static PauseMenu Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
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
            Keyboard keyboard = Keyboard.current;
            if (_settings.IsOpen)
            {
                _settings.Tick(keyboard, Mouse.current);
                _lastPointer = Pointer(Mouse.current); // Al volver, el ratón quieto no cambia lo elegido.
            }
            else if (_open)
            {
                Navigate(keyboard, Mouse.current);
            }
            else if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && CanOpen())
            {
                SetOpen(true);
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _amount = Mathf.MoveTowards(_amount, _open ? 1f : 0f, dt / FadeSeconds);
            _settingsAmount = Mathf.MoveTowards(_settingsAmount, _settings.IsOpen ? 1f : 0f, dt / FadeSeconds);
            _backdrop.SetAmount(Mathf.SmoothStep(0f, 1f, _amount));
            for (int i = 0; i < _highlight.Length; i++)
            {
                _highlight[i] = Mathf.MoveTowards(_highlight[i], i == _selected ? 1f : 0f, dt * 10f);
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

        private void Choose(Row row)
        {
            switch (row)
            {
                case Row.Resume:
                    SetOpen(false);
                    break;

                case Row.Settings:
                    _pressed = -1;
                    _settings.Open();
                    UpgradeTreeMenu.Instance?.Audio?.Hover();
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

        private void Navigate(Keyboard keyboard, Mouse mouse)
        {
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    SetOpen(false);
                    return;
                }

                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    Choose(Rows[_selected]);
                    return;
                }

                int step = (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame ? 1 : 0)
                           - (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame ? 1 : 0);
                if (step != 0)
                {
                    Select((_selected + step + Rows.Length) % Rows.Length);
                }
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

        private static float TitleY => Screen.height * 0.5f - 160f * HudPainter.Unit;

        private static Rect RowRect(int row)
        {
            float u = HudPainter.Unit;
            return new Rect(0.5f * (Screen.width - RowWidth * u), TitleY + (104f + row * RowStep) * u, RowWidth * u, RowHeight * u);
        }

        private static string Label(Row row) => row switch
        {
            Row.Resume => Loc.T("Continuar", "Resume"),
            Row.Settings => Loc.T("Ajustes", "Settings"),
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

            _settings.Draw(alpha * Mathf.SmoothStep(0f, 1f, 2f * _settingsAmount - 1f));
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
                HudPainter.Ornament(new Vector2(middle, TitleY + 66f * u), 190f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.4f * alpha));
                for (int i = 0; i < Rows.Length; i++)
                {
                    // La elegida, entre dos rombos violeta.
                    Rect row = RowRect(i);
                    float half = 0.5f * HudPainter.Measure(Label(Rows[i]), RowSize).x + (22f + 8f * _highlight[i]) * u;
                    Color mark = HudPainter.WithAlpha(HudPainter.Violet, 0.95f * _highlight[i] * alpha);
                    HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(middle - half, row.center.y), 13f * u, mark);
                    HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(middle + half, row.center.y), 13f * u, mark);
                }

                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, TitleY - 50f * u, Screen.width, 100f * u), Loc.T("Pausa", "Paused"), TitleSize, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);
            for (int i = 0; i < Rows.Length; i++)
            {
                HudPainter.Text(RowRect(i), Label(Rows[i]), RowSize, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(Color.Lerp(HudPainter.BoneDim, HudPainter.BoneWarm, _highlight[i]), alpha));
            }

            if (!Laboratorio.Active)
            {
                Rect last = RowRect(Rows.Length - 1);
                HudPainter.Text(new Rect(0f, last.yMax + 22f * u, Screen.width, 28f * u), Loc.T("La partida se guarda al salir", "Your game is saved when you quit"),
                    19f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.BoneDim, 0.8f * alpha), FontStyle.Italic);
            }
        }
    }
}
