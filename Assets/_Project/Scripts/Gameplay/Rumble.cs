using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La vibración del mando. Casi toda sale sola de lo que ya mueve la vista (<see cref="FirstPersonPlayer.AddRecoil"/> y
    /// <see cref="FirstPersonPlayer.AddShake"/>), así que un arma nueva vibra sin hacer nada; lo que no la mueve pide su golpe
    /// con <see cref="Pulse"/>. Solo si se está usando el mando, y nunca con un menú abierto.
    /// </summary>
    internal static class Rumble
    {
        /// <summary>Uno de los dos motores: el golpe más fuerte manda y se va apagando.</summary>
        private struct Motor
        {
            private float _from, _start, _seconds;

            public float Now
            {
                get
                {
                    float left = _seconds > 0f ? 1f - (Time.unscaledTime - _start) / _seconds : 0f;
                    return _from * Mathf.Sqrt(Mathf.Clamp01(left)); // Aguanta y cae al final: en línea recta apenas se nota.
                }
            }

            public void Hit(float strength, float seconds)
            {
                if (strength >= Now)
                {
                    _from = strength;
                    _start = Time.unscaledTime;
                    _seconds = seconds;
                }
            }
        }

        private static Motor _low;
        private static Motor _high;
        private static Gamepad _pad; // El que está vibrando, para pararlo aunque se cambie de mando.
        private static float _sentLow;
        private static float _sentHigh;
        private static bool _sample;

        /// <summary>Lo que se le ha mandado al mando.</summary>
        internal static Vector2 Sent => new Vector2(_sentLow, _sentHigh);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Begin()
        {
            _low = _high = default;
            _pad = null;
            _sentLow = _sentHigh = 0f;
            _sample = false;
            Application.quitting -= Stop;
            Application.quitting += Stop;
            Application.focusChanged -= OnFocus;
            Application.focusChanged += OnFocus;
        }

        /// <summary>Un golpe que se apaga: el motor grave (<paramref name="low"/>) y el agudo (<paramref name="high"/>), de 0 a 1.</summary>
        public static void Pulse(float low, float high, float seconds)
        {
            if (Controls.PadActive && GameSettings.Vibration)
            {
                _low.Hit(Mathf.Clamp01(low), seconds);
                _high.Hit(Mathf.Clamp01(high), seconds);
            }
        }

        /// <summary>Un retroceso de esos grados.</summary>
        public static void Recoil(float degrees)
        {
            float strength = 0.2f + 0.35f * degrees;
            Pulse(0.4f * strength, strength, 0.09f);
        }

        /// <summary>Una sacudida de la vista: con 1, una explosión cerca.</summary>
        public static void Shake(float amount) => Pulse(amount, 0.5f * amount, 0.15f + 0.35f * amount);

        /// <summary>Mientras se llame en cada fotograma (la motosierra en marcha).</summary>
        public static void Hold(float level) => Pulse(1.1f * level, 0.7f * level, 0.1f);

        /// <summary>Para el ajuste: una muestra, que sí suena con el menú abierto.</summary>
        public static void Sample()
        {
            _sample = true;
            Pulse(0.5f, 0.6f, 0.3f);
        }

        /// <summary>Una vez por fotograma, desde <see cref="Controls"/>.</summary>
        internal static void Tick()
        {
            bool still = !_sample && (GameInput.MenuOpen || GameFlow.Busy);
            if (still || !Controls.PadActive || !GameSettings.Vibration)
            {
                Stop();
                return;
            }

            Gamepad pad = Gamepad.current;
            if (pad != _pad)
            {
                Send(0f, 0f);
                _pad = pad;
            }

            float low = _low.Now, high = _high.Now;
            _sample &= low > 0f || high > 0f;
            bool off = low <= 0f && high <= 0f && (_sentLow > 0f || _sentHigh > 0f);
            if (off || Mathf.Abs(low - _sentLow) > 0.02f || Mathf.Abs(high - _sentHigh) > 0.02f)
            {
                Send(low, high);
            }
        }

        private static void OnFocus(bool focused)
        {
            if (!focused)
            {
                Stop();
            }
        }

        private static void Stop()
        {
            _low = _high = default;
            _sample = false;
            if (_sentLow > 0f || _sentHigh > 0f)
            {
                Send(0f, 0f);
            }
        }

        private static void Send(float low, float high)
        {
            _sentLow = low;
            _sentHigh = high;
            if (_pad != null && _pad.added)
            {
                _pad.SetMotorSpeeds(low, high);
            }
        }
    }
}
