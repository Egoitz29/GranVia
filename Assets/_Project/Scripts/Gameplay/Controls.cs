using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Todo lo que el jugador puede pedir, venga del teclado y el ratón o del mando: aquí está el reparto de botones, y el
    /// resto del juego pregunta por la acción y no por la tecla. Manda lo último que se ha tocado (<see cref="PadActive"/>):
    /// con el mando se esconde el puntero y los letreros enseñan sus botones (<see cref="Hint"/>).
    ///
    /// Jugando: palanca izquierda andar (pulsarla, correr), derecha mirar, RT atacar, LT sombra, LB rueda de armas, RB granada,
    /// X recargar, B guadaña errante, cruceta las habilidades, Y el árbol y Start la pausa. En los menús: palanca o cruceta,
    /// A aceptar y B volver.
    /// </summary>
    public static class Controls
    {
        // Mirar con la palanca: grados por segundo a fondo. En vertical menos, que hay menos que recorrer.
        private const float LookYaw = 210f;
        private const float LookPitch = 130f;

        /// <summary>En los menús: a partir de cuánto cuenta la palanca y a cuánto hay que soltarla.</summary>
        private const float StickOn = 0.6f;
        private const float StickOff = 0.4f;
        private const float RepeatDelay = 0.4f;
        private const float RepeatInterval = 0.13f;

        private static bool _running;
        private static int _lostFrame = -1;

        // La palanca y la cruceta como flechas, una vez por fotograma.
        private static int _stepFrame = -10;
        private static Vector2Int _held;
        private static Vector2Int _step;
        private static float _nextStep;

        private static readonly Dictionary<string, string> Hints = new Dictionary<string, string>();
        private static bool _hintsPlayStation;

        // ------------------------------------------------------------ Qué se está usando

        /// <summary>Lo último que se ha tocado es el mando.</summary>
        public static bool PadActive { get; private set; }

        /// <summary>El mando que se estaba usando se ha desconectado en este fotograma: hay que parar el juego.</summary>
        public static bool PadLost => Time.frameCount - _lostFrame <= 1;

        private static bool PlayStation => Gamepad.current is DualShockGamepad;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Begin()
        {
            PadActive = false;
            _running = false;
            _lostFrame = -1;
            _stepFrame = -10;
            Hints.Clear();
            InputSystem.onAfterUpdate -= Watch;
            InputSystem.onAfterUpdate += Watch;
            InputSystem.onDeviceChange -= OnDeviceChange;
            InputSystem.onDeviceChange += OnDeviceChange;
        }

        private static void Watch()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            Gamepad pad = Gamepad.current;
            if (pad != null && Touched(pad))
            {
                PadActive = true;
            }
            else if (PadActive && MouseOrKeyboardTouched())
            {
                PadActive = false;
                if (Cursor.lockState == CursorLockMode.None && !GameFlow.Busy)
                {
                    Cursor.visible = true;
                }
            }

            if (PadActive && Cursor.lockState == CursorLockMode.None && Cursor.visible)
            {
                Cursor.visible = false;
            }

            if (pad == null || pad.leftStick.ReadValue().magnitude < 0.3f)
            {
                _running = false; // Al pararse se deja de correr.
            }
            else if (pad.leftStickButton.wasPressedThisFrame)
            {
                _running = !_running;
            }

            Rumble.Tick();
        }

        private static bool Touched(Gamepad pad)
        {
            if (pad.leftStick.ReadValue().sqrMagnitude > 0.1f || pad.rightStick.ReadValue().sqrMagnitude > 0.1f
                || pad.leftTrigger.isPressed || pad.rightTrigger.isPressed)
            {
                return true;
            }

            return pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.buttonWest.isPressed || pad.buttonNorth.isPressed
                   || pad.leftShoulder.isPressed || pad.rightShoulder.isPressed || pad.startButton.isPressed || pad.selectButton.isPressed
                   || pad.leftStickButton.isPressed || pad.rightStickButton.isPressed || pad.dpad.ReadValue() != Vector2.zero;
        }

        private static bool MouseOrKeyboardTouched()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            return (keyboard != null && keyboard.anyKey.isPressed)
                   || (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 4f || mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed));
        }

        private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (device is Gamepad && PadActive && (change == InputDeviceChange.Disconnected || change == InputDeviceChange.Removed))
            {
                PadActive = false;
                _lostFrame = Time.frameCount;
                if (Cursor.lockState == CursorLockMode.None && !GameFlow.Busy)
                {
                    Cursor.visible = true;
                }
            }
        }

        // ------------------------------------------------------------ Jugando

        /// <summary>
        /// El mando, si lo que se pulse es para el juego. En los menús los mismos botones son otra cosa, y tampoco cuenta el
        /// fotograma en que se cierra uno: el botón que lo cierra no hace nada más.
        /// </summary>
        private static Gamepad Playing => GameInput.MenuOpen || GameInput.MenuJustClosed ? null : Gamepad.current;

        private static bool Down(ButtonControl button) => button != null && button.wasPressedThisFrame;

        private static bool Holding(ButtonControl button) => button != null && button.isPressed;

        public static bool AttackPressed => Down(Mouse.current?.leftButton) || Down(Playing?.rightTrigger);
        public static bool AttackHeld => Holding(Mouse.current?.leftButton) || Holding(Playing?.rightTrigger);
        public static bool ShadowPressed => Down(Mouse.current?.rightButton) || Down(Playing?.leftTrigger);
        public static bool ReloadPressed => Down(Keyboard.current?.rKey) || Down(Playing?.buttonWest);
        public static bool GrenadePressed => Down(Keyboard.current?.gKey) || Down(Playing?.rightShoulder);
        public static bool ScythePressed => Down(Keyboard.current?.qKey) || Down(Playing?.buttonEast);
        public static bool ScytheHeld => Holding(Keyboard.current?.qKey) || Holding(Playing?.buttonEast);
        public static bool WheelPressed => Down(Keyboard.current?.eKey) || Down(Mouse.current?.middleButton) || Down(Playing?.leftShoulder);
        public static bool WheelHeld => Holding(Keyboard.current?.eKey) || Holding(Mouse.current?.middleButton) || Holding(Playing?.leftShoulder);
        public static bool BreathPressed => Down(Keyboard.current?.cKey) || Down(Playing?.dpad.up);
        public static bool DancePressed => Down(Keyboard.current?.vKey) || Down(Playing?.dpad.right);
        public static bool WavePressed => Down(Keyboard.current?.xKey) || Down(Playing?.dpad.down);
        public static bool HourPressed => Down(Keyboard.current?.zKey) || Down(Playing?.dpad.left);

        /// <summary>Paseando por la ciudad vacía: volver a empezar.</summary>
        public static bool RestartPressed => Down(Keyboard.current?.enterKey) || Down(Playing?.selectButton);

        public static bool RunHeld => Holding(Keyboard.current?.shiftKey) || _running;

        /// <summary>Hacia dónde se anda, de 0 a 1: con la palanca se puede ir despacio.</summary>
        public static Vector2 Move
        {
            get
            {
                Keyboard keyboard = Keyboard.current;
                var keys = keyboard != null
                    ? new Vector2((keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f), (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f))
                    : Vector2.zero;
                Gamepad pad = Playing;
                return Vector2.ClampMagnitude(pad != null ? keys + pad.leftStick.ReadValue() : keys, 1f);
            }
        }

        /// <summary>Lo que gira la vista el mando en este fotograma, en grados. Al cuadrado: fino cerca del centro y rápido a fondo.</summary>
        public static Vector2 PadLook
        {
            get
            {
                Gamepad pad = Playing;
                if (pad == null)
                {
                    return Vector2.zero;
                }

                Vector2 stick = pad.rightStick.ReadValue();
                return stick * stick.magnitude * new Vector2(LookYaw, GameSettings.InvertPad ? -LookPitch : LookPitch) * (GameSettings.PadSensitivity * Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            }
        }

        /// <summary>Cuánto se inclina la palanca de mirar, de 0 a 1.</summary>
        public static float LookStick => Playing != null ? Mathf.Clamp01(Playing.rightStick.ReadValue().magnitude) : 0f;

        /// <summary>Hacia dónde señala la palanca derecha en la rueda de armas; con la izquierda se sigue andando.</summary>
        public static Vector2 WheelStick
        {
            get
            {
                Gamepad pad = Playing;
                return pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
            }
        }

        /// <summary>En la rueda, pasar de arma dentro de la zona (-1, 0 o 1).</summary>
        public static int WheelStep
        {
            get
            {
                Gamepad pad = Playing;
                return pad == null ? 0 : (Down(pad.dpad.right) || Down(pad.dpad.down) ? 1 : 0) - (Down(pad.dpad.left) || Down(pad.dpad.up) ? 1 : 0);
            }
        }

        // ------------------------------------------------------------ Menús

        public static bool TreePressed => Down(Keyboard.current?.tabKey) || Down(Gamepad.current?.buttonNorth);
        public static bool PausePressed => Down(Keyboard.current?.escapeKey) || Down(Gamepad.current?.startButton);
        public static bool BackPressed => Down(Keyboard.current?.escapeKey) || PadBack;
        public static bool PadBack => Down(Gamepad.current?.buttonEast);
        public static bool PadAccept => Down(Gamepad.current?.buttonSouth);
        public static bool PadAcceptHeld => Holding(Gamepad.current?.buttonSouth);

        /// <summary>En el menú del árbol: pasar de pestaña.</summary>
        public static bool TabPressed => Down(Keyboard.current?.pKey) || Down(Gamepad.current?.leftShoulder) || Down(Gamepad.current?.rightShoulder);

        /// <summary>En el árbol: centrar la vista, moverla y acercarla.</summary>
        public static bool PadCenter => Down(Gamepad.current?.buttonWest);
        public static Vector2 PadPan => Gamepad.current != null ? Gamepad.current.rightStick.ReadValue() : Vector2.zero;
        public static float PadZoom => Gamepad.current != null ? Gamepad.current.rightTrigger.ReadValue() - Gamepad.current.leftTrigger.ReadValue() : 0f;

        /// <summary>Intro o A. Alt+Intro es de Unity: cambia entre ventana y pantalla completa.</summary>
        public static bool AcceptPressed
        {
            get
            {
                Keyboard keyboard = Keyboard.current;
                return (keyboard != null && !keyboard.altKey.isPressed && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)) || PadAccept;
            }
        }

        /// <summary>Una fila hacia abajo (1) o hacia arriba (-1), con las flechas, W y S, la cruceta o la palanca.</summary>
        public static int StepDown
        {
            get
            {
                Keyboard keyboard = Keyboard.current;
                int keys = keyboard != null ? Step(keyboard.downArrowKey, keyboard.sKey) - Step(keyboard.upArrowKey, keyboard.wKey) : 0;
                return keys != 0 ? keys : -PadStep.y;
            }
        }

        /// <summary>Un paso a la derecha (1) o a la izquierda (-1).</summary>
        public static int StepRight
        {
            get
            {
                Keyboard keyboard = Keyboard.current;
                int keys = keyboard != null ? Step(keyboard.rightArrowKey, keyboard.dKey) - Step(keyboard.leftArrowKey, keyboard.aKey) : 0;
                return keys != 0 ? keys : PadStep.x;
            }
        }

        /// <summary>Hacia qué lado se mantiene pulsado (para las barras de los ajustes).</summary>
        public static int HeldRight
        {
            get
            {
                Keyboard keyboard = Keyboard.current;
                int keys = keyboard != null
                    ? (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed ? 1 : 0) - (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed ? 1 : 0)
                    : 0;
                ReadSteps();
                return keys != 0 ? keys : _held.x;
            }
        }

        private static int Step(KeyControl a, KeyControl b) => a.wasPressedThisFrame || b.wasPressedThisFrame ? 1 : 0;

        /// <summary>La cruceta o la palanca del mando como flechas (Y hacia arriba): al inclinarla y, si se mantiene, repitiendo.</summary>
        public static Vector2Int PadStep
        {
            get
            {
                ReadSteps();
                return _step;
            }
        }

        private static void ReadSteps()
        {
            if (_stepFrame == Time.frameCount)
            {
                return;
            }

            // Si nadie preguntaba, el menú se acaba de abrir: la palanca que ya venía inclinada, de andar, no mueve nada.
            bool resuming = Time.frameCount - _stepFrame <= 2;
            _stepFrame = Time.frameCount;
            _step = Vector2Int.zero;
            Gamepad pad = Gamepad.current;
            if (pad == null)
            {
                _held = Vector2Int.zero;
                return;
            }

            Vector2 value = pad.dpad.ReadValue();
            if (value == Vector2.zero)
            {
                value = pad.leftStick.ReadValue();
            }

            Vector2Int now = Direction(value, _held);
            float time = Time.unscaledTime;
            if (now != _held || !resuming)
            {
                _held = now;
                _step = resuming ? now : Vector2Int.zero;
                _nextStep = time + RepeatDelay;
            }
            else if (now != Vector2Int.zero && time >= _nextStep)
            {
                _step = now;
                _nextStep = time + RepeatInterval;
            }
        }

        /// <summary>Solo el eje que manda, para que una palanca algo torcida no cambie a la vez de fila y de valor.</summary>
        private static Vector2Int Direction(Vector2 value, Vector2Int before)
        {
            float limit = before == Vector2Int.zero ? StickOn : StickOff;
            float x = Mathf.Abs(value.x), y = Mathf.Abs(value.y);
            if (Mathf.Max(x, y) < limit)
            {
                return Vector2Int.zero;
            }

            return x > y ? new Vector2Int(value.x > 0f ? 1 : -1, 0) : new Vector2Int(0, value.y > 0f ? 1 : -1);
        }

        // ------------------------------------------------------------ Letreros

        /// <summary>Lo que solo se dice con el teclado (« (C)»): con el mando ya lo enseñan las fichas de las habilidades.</summary>
        internal static string KeyOnly(string text) => PadActive ? string.Empty : text;

        /// <summary>Un letrero escrito para el teclado («[E] armas») con los botones del mando, si es lo que se está usando.</summary>
        public static string Hint(string text)
        {
            if (!PadActive || string.IsNullOrEmpty(text))
            {
                return text;
            }

            if (_hintsPlayStation != PlayStation)
            {
                _hintsPlayStation = PlayStation;
                Hints.Clear();
            }

            if (!Hints.TryGetValue(text, out string shown))
            {
                shown = text.Replace("[Clic]", $"[{Attack}]").Replace(Loc.T("[Clic]", "[Click]"), $"[{Attack}]").Replace("[E]", $"[{Wheel}]").Replace("[R]", $"[{Name("X", "Cuadrado", "Square")}]")
                    .Replace("[Tab]", $"[{Tree}]").Replace("[Esc]", $"[{Pause}]").Replace("[WASD]", Loc.T("[Palanca izq.]", "[Left stick]"))
                    .Replace("[Shift]", PlayStation ? "[L3]" : Loc.T("[Pulsarla]", "[Press it]")).Replace("[Intro]", $"[{Select}]").Replace(Loc.T("[Intro]", "[Enter]"), $"[{Select}]");
                shown = Regex.Replace(shown, @"([Tt]ecla|[Kk]ey|[Tt]ouche|Taste|按键|[Кк]лавиша|キー|키|[Kk]lawisz) G", GrenadeKey);
                shown = Regex.Replace(shown, @"([Tt]ecla|[Kk]ey|[Tt]ouche|Taste|按键|[Кк]лавиша|キー|키|[Kk]lawisz) \d", Wheel);
                if (Hints.Count > 200)
                {
                    Hints.Clear();
                }

                Hints[text] = shown;
            }

            return shown;
        }

        private static string Name(string xbox, string spanish, string english) => PlayStation ? Loc.T(spanish, english) : xbox;

        internal static string Attack => PlayStation ? "R2" : "RT";
        internal static string Wheel => PlayStation ? "L1" : "LB";
        private static string Select => PlayStation ? "Share" : "View";
        internal static string Pause => PlayStation ? "Options" : "Start";
        public static string Tree => Name("Y", "Triángulo", "Triangle");
        public static string Accept => PlayStation ? "X" : "A";
        public static string Return => Name("B", "Círculo", "Circle");
        public static string Center => Name("X", "Cuadrado", "Square");
        public static string Zoom => PlayStation ? "L2 / R2" : "LT / RT";
        internal static string GrenadeKey => PlayStation ? "R1" : "RB";
        internal static string ScytheKey => PlayStation ? "O" : "B";
        internal static string ShadowKey => PlayStation ? "L2" : "LT";
    }
}
