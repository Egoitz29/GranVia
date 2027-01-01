using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los ajustes del jugador (<see cref="SettingsPanel"/>). Son suyos y no de la partida: van en PlayerPrefs, como el idioma
    /// (<see cref="Loc"/>), y valen para todas las partidas y mapas. Se leen antes de cargar la primera escena y cada cambio
    /// se aplica al momento. En el laboratorio y en las capturas se pueden cambiar, pero no se guardan.
    /// </summary>
    public static class GameSettings
    {
        public const float MinSensitivity = 0.2f;
        public const float MaxSensitivity = 3f;
        public const int MinFieldOfView = 70;
        public const int MaxFieldOfView = 110;

        /// <summary>El de siempre: 55 grados en vertical.</summary>
        private const int DefaultFieldOfView = 86;

        private const string Prefix = "GranVia.Ajustes.";
        private const string VolumeKey = Prefix + "Volumen";
        private const string SensitivityKey = Prefix + "Sensibilidad";
        private const string PadSensitivityKey = Prefix + "SensibilidadMando";
        private const string FieldOfViewKey = Prefix + "CampoDeVision";
        private const string ShowFpsKey = Prefix + "MostrarFps";
        private const string AimHelpKey = Prefix + "AyudaApuntar";
        private const string InvertPadKey = Prefix + "InvertirMando";
        private const string VibrationKey = Prefix + "Vibracion";
        private const string BloodKey = Prefix + "Sangre";
        private const string ScreenSizeKey = Prefix + "Pantalla";
        private const string WindowSizeKey = Prefix + "Ventana";

        private static float _volume = 1f;
        private static float _sensitivity = 1f;
        private static float _padSensitivity = 1f;
        private static bool _aimHelp = true;
        private static bool _invertPad;
        private static bool _vibration = true;
        private static int _fieldOfView = DefaultFieldOfView;
        private static bool _showFps;
        private static bool _blood = true;

        /// <summary>Se lanza al cambiar cualquiera (menos la pantalla y el idioma, que tiene el suyo).</summary>
        public static event Action Changed;

        /// <summary>Volumen general, de 0 a 1 tal como se ve en el ajuste.</summary>
        public static float Volume
        {
            get => _volume;
            set
            {
                _volume = Mathf.Clamp01(value);
                ApplyVolume();
                Store(() => PlayerPrefs.SetFloat(VolumeKey, _volume));
            }
        }

        /// <summary>Factor sobre la sensibilidad del ratón (1 = la de siempre).</summary>
        public static float Sensitivity
        {
            get => _sensitivity;
            set
            {
                _sensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
                Store(() => PlayerPrefs.SetFloat(SensitivityKey, _sensitivity));
            }
        }

        /// <summary>Factor sobre lo rápido que gira la vista la palanca del mando.</summary>
        public static float PadSensitivity
        {
            get => _padSensitivity;
            set
            {
                _padSensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
                Store(() => PlayerPrefs.SetFloat(PadSensitivityKey, _padSensitivity));
            }
        }

        /// <summary>Con el mando, la mira va más despacio al pasar por encima de alguien (<see cref="AimAssist"/>).</summary>
        public static bool AimHelp
        {
            get => _aimHelp;
            set
            {
                _aimHelp = value;
                Store(() => PlayerPrefs.SetInt(AimHelpKey, _aimHelp ? 1 : 0));
            }
        }

        /// <summary>Con el mando, la palanca hacia arriba mira hacia abajo.</summary>
        public static bool InvertPad
        {
            get => _invertPad;
            set
            {
                _invertPad = value;
                Store(() => PlayerPrefs.SetInt(InvertPadKey, _invertPad ? 1 : 0));
            }
        }

        /// <summary>La vibración del mando (<see cref="Rumble"/>).</summary>
        public static bool Vibration
        {
            get => _vibration;
            set
            {
                _vibration = value;
                Store(() => PlayerPrefs.SetInt(VibrationKey, _vibration ? 1 : 0));
            }
        }

        /// <summary>Campo de visión en grados, a lo ancho de una pantalla 16:9 (como lo dan los demás juegos).</summary>
        public static int FieldOfView
        {
            get => _fieldOfView;
            set
            {
                _fieldOfView = Mathf.Clamp(value, MinFieldOfView, MaxFieldOfView);
                Store(() => PlayerPrefs.SetInt(FieldOfViewKey, _fieldOfView));
            }
        }

        /// <summary>El mismo campo de visión como lo quiere la cámara: en vertical.</summary>
        public static float VerticalFieldOfView =>
            2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(0.5f * _fieldOfView * Mathf.Deg2Rad) * 9f / 16f);

        public static bool ShowFps
        {
            get => _showFps;
            set
            {
                _showFps = value;
                Store(() => PlayerPrefs.SetInt(ShowFpsKey, _showFps ? 1 : 0));
            }
        }

        public static bool Blood
        {
            get => _blood;
            set
            {
                _blood = value;
                Store(() => PlayerPrefs.SetInt(BloodKey, _blood ? 1 : 0));
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Changed = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            _volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
            _sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, 1f), MinSensitivity, MaxSensitivity);
            _padSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(PadSensitivityKey, 1f), MinSensitivity, MaxSensitivity);
            _aimHelp = PlayerPrefs.GetInt(AimHelpKey, 1) != 0;
            _invertPad = PlayerPrefs.GetInt(InvertPadKey, 0) != 0;
            _vibration = PlayerPrefs.GetInt(VibrationKey, 1) != 0;
            _fieldOfView = Mathf.Clamp(PlayerPrefs.GetInt(FieldOfViewKey, DefaultFieldOfView), MinFieldOfView, MaxFieldOfView);
            _showFps = PlayerPrefs.GetInt(ShowFpsKey, 0) != 0;
            _blood = PlayerPrefs.GetInt(BloodKey, 1) != 0;
            ApplyVolume();
        }

        /// <summary>Escribe en el disco lo que se haya cambiado (al salir de los ajustes; Unity lo hace también al cerrar).</summary>
        public static void Flush() => PlayerPrefs.Save();

        /// <summary>Al cuadrado: así la mitad de la barra suena a la mitad.</summary>
        private static void ApplyVolume() => AudioListener.volume = Silent ? 0f : _volume * _volume;

        /// <summary>Las pruebas automáticas nunca suenan: capturas, modo sin ventana o lo abierto con «-mudo» (copias y compilaciones de prueba).</summary>
        private static bool Silent => DevCapture.Active || Application.isBatchMode || Array.IndexOf(System.Environment.GetCommandLineArgs(), "-mudo") >= 0;

        private static bool Keeps => !Laboratorio.Active && !DevCapture.Active;

        private static void Store(Action write)
        {
            if (Keeps)
            {
                write();
            }

            Changed?.Invoke();
        }

        // ------------------------------------------------------------ Pantalla

        // El modo y la resolución los recuerda Unity entre arranques, también si se cambian con Alt+Intro. Aquí solo se
        // guarda qué tamaño se eligió en cada modo, para volver a él al cambiar. En el editor no hacen nada.

        /// <summary>Pantalla completa (sin bordes) o ventana.</summary>
        public static bool Fullscreen
        {
            get => Screen.fullScreen;
            set
            {
                if (value == Screen.fullScreen)
                {
                    return;
                }

                List<Vector2Int> sizes = ScreenSizes(value);
                Vector2Int size = LoadSize(value);
                if (!sizes.Contains(size))
                {
                    size = value ? Desktop : ComfortableWindow(sizes);
                }

                Apply(size, value);
            }
        }

        public static Vector2Int ScreenSize
        {
            get => new Vector2Int(Screen.width, Screen.height);
            set
            {
                bool fullscreen = Screen.fullScreen;
                Apply(value, fullscreen);
                if (Keeps)
                {
                    string key = fullscreen ? ScreenSizeKey : WindowSizeKey;
                    PlayerPrefs.SetInt(key + "Ancho", value.x);
                    PlayerPrefs.SetInt(key + "Alto", value.y);
                }
            }
        }

        /// <summary>Las resoluciones que se pueden elegir, de menor a mayor. En ventana, las que caben en el escritorio.</summary>
        public static List<Vector2Int> ScreenSizes(bool fullscreen)
        {
            Vector2Int desktop = Desktop;
            var sizes = new List<Vector2Int>();
            void Add(Vector2Int size)
            {
                bool fits = fullscreen ? size.x <= desktop.x && size.y <= desktop.y : size.x < desktop.x && size.y < desktop.y;
                if (fits && !sizes.Contains(size))
                {
                    sizes.Add(size);
                }
            }

            foreach (Resolution resolution in Screen.resolutions)
            {
                if (resolution.width >= 1024 && resolution.height >= 720)
                {
                    Add(new Vector2Int(resolution.width, resolution.height));
                }
            }

            Add(new Vector2Int(1280, 720));
            if (fullscreen)
            {
                Add(desktop);
            }

            sizes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return sizes;
        }

        private static Vector2Int Desktop
        {
            get
            {
                DisplayInfo display = Screen.mainWindowDisplayInfo;
                return display.width > 0 ? new Vector2Int(display.width, display.height) : new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);
            }
        }

        /// <summary>La mayor que deja ver algo de escritorio alrededor.</summary>
        private static Vector2Int ComfortableWindow(List<Vector2Int> sizes)
        {
            Vector2Int desktop = Desktop;
            var best = new Vector2Int(1280, 720);
            foreach (Vector2Int size in sizes)
            {
                if (size.x <= 0.85f * desktop.x && size.y <= 0.85f * desktop.y && size.x * size.y > best.x * best.y)
                {
                    best = size;
                }
            }

            return best;
        }

        private static Vector2Int LoadSize(bool fullscreen)
        {
            string key = fullscreen ? ScreenSizeKey : WindowSizeKey;
            return new Vector2Int(PlayerPrefs.GetInt(key + "Ancho", 0), PlayerPrefs.GetInt(key + "Alto", 0));
        }

        private static void Apply(Vector2Int size, bool fullscreen) =>
            Screen.SetResolution(size.x, size.y, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }
}
