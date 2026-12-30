using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Apunta cómo va la partida de quien prueba el juego, para que luego mande el archivo: un CSV por mapa en la carpeta
    /// «Pruebas» de los datos del juego, con una línea por minuto, por compra, al acabar y al salir. No envía nada: el
    /// jugador abre la carpeta desde el menú de inicio (<see cref="OpenFolder"/>) y lo manda él. Antes se le pide permiso
    /// (<see cref="PlaytestConsent"/>); sin él no se apunta nada.
    ///
    /// Solo en la versión para probadores, con GRANVIA_PRUEBAS (menú GranVia > Pruebas). En el editor, solo en las capturas,
    /// en Temp/GranViaCapture/Pruebas.
    ///
    /// Las sesiones se añaden al mismo archivo; cada una empieza con una línea «inicio». Los minutos son de reloj, con el
    /// árbol y sin la pausa. No se apunta nada personal: ni nombres ni rutas, solo un código al azar para distinguir archivos.
    /// </summary>
    [DefaultExecutionOrder(90)] // Después de SaveGame: al salir, lo último ya está contado.
    public sealed class PlaytestLog : MonoBehaviour
    {
        private const string IdKey = "Pruebas.Codigo";
        private const string ConsentKey = "Pruebas.Permiso"; // 1, sí; -1, no; sin poner, no se ha preguntado.
        private const string Header = "tipo;fecha;minuto;minutos partida;minutos árbol;minutos pausa;muertos;ganadas;almas;arma;cuervos;charco;fps;peor ms;por arma (muertos/segundos);niveles;detalle\n";

        /// <summary>Un tirón o el ordenador suspendido no cuentan como tiempo de juego.</summary>
        private const float MaxStep = 1f;

        private readonly Dictionary<WeaponId, (int Kills, float Seconds)> _byWeapon = new Dictionary<WeaponId, (int, float)>();
        private readonly Dictionary<string, int> _levels = new Dictionary<string, int>();
        private UpgradeSystem _upgrades;
        private string _path;
        private bool _started;
        private bool _closed;
        private bool _over;
        private float _seconds, _treeSeconds, _pauseSeconds, _runSeconds;
        private float _nextMinute = 60f;
        private int _frames;
        private float _frameSeconds, _worstFrame;
        private int _dead, _crows, _shadow;
        private double _earned, _souls;
        private WeaponId _weapon;

        /// <summary>Esta versión apunta las partidas.</summary>
        public static bool Active
        {
            get
            {
#if UNITY_EDITOR
                return DevCapture.Active;
#elif GRANVIA_PRUEBAS
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>El jugador ha dicho que sí. En las capturas no se le pregunta a nadie.</summary>
        public static bool Allowed => Active && (DevCapture.Active || PlayerPrefs.GetInt(ConsentKey, 0) > 0);

        /// <summary>Falta preguntarle (<see cref="PlaytestConsent"/>).</summary>
        public static bool MustAsk => Active && !DevCapture.Active && PlayerPrefs.GetInt(ConsentKey, 0) == 0;

        public static void Answer(bool yes)
        {
            if (!DevCapture.Active)
            {
                PlayerPrefs.SetInt(ConsentKey, yes ? 1 : -1);
                PlayerPrefs.Save();
            }
        }

        private static string Folder => Path.Combine(DevCapture.Active ? Path.GetFullPath(DevCapture.Folder) : SaveFiles.Folder, "Pruebas");

        /// <summary>Abre la carpeta de los archivos, para que el jugador los mande.</summary>
        public static void OpenFolder()
        {
            Directory.CreateDirectory(Folder);
            Application.OpenURL(new Uri(Folder).AbsoluteUri);
        }

        internal static void CreateInstance()
        {
            if (Active && !Laboratorio.Active && FindAnyObjectByType<PlaytestLog>() == null)
            {
                new GameObject(nameof(PlaytestLog)).AddComponent<PlaytestLog>();
            }
        }

        private void OnApplicationQuit() => Close();

        private void OnDestroy()
        {
            Close(); // Al volver al menú de inicio.
            if (_upgrades != null)
            {
                _upgrades.Changed -= OnUpgradesChanged;
            }
        }

        private void Update()
        {
            // Detrás del menú de inicio la partida se ve, pero no se juega.
            if (_closed || !Allowed || GameInput.AtMenu || GameFlow.Busy || SaveGame.Instance == null || !SaveGame.Instance.Loaded
                || SoulBank.Instance == null || UpgradeSystem.Instance == null
                || !CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Spawned <= 0)
            {
                return;
            }

            if (!_started)
            {
                Begin(population);
                return;
            }

            Measure(population.Dead);
            bool over = GameEnding.Instance != null && GameEnding.Instance.IsOver;
            if (over && !_over)
            {
                Write("fin", string.Empty);
            }

            _over = over;
            if (_seconds >= _nextMinute)
            {
                _nextMinute += 60f;
                Write("minuto", string.Empty);
                _frames = 0;
                _frameSeconds = 0f;
                _worstFrame = 0f;
            }
        }

        private void Begin(CrowdPopulation population)
        {
            _started = true;
            _upgrades = UpgradeSystem.Instance;
            _upgrades.Changed += OnUpgradesChanged;
            ReadLevels(null);
            Sample(population.Dead);
            _path = Path.Combine(Folder, $"prueba_{GameMap.Current.Scene}_{PlayerCode()}.csv");
            Write("inicio", $"versión {Application.version}{(Demo.Active ? " demo" : string.Empty)}, {population.Spawned} personas, idioma {Loc.LanguageCode}, "
                + $"{Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}, {SystemInfo.systemMemorySize} MB, {SystemInfo.operatingSystem}");
        }

        private void Measure(int dead)
        {
            float dt = Time.unscaledDeltaTime;
            float counted = Mathf.Min(dt, MaxStep);
            if (GameInput.Paused)
            {
                _pauseSeconds += counted;
                return;
            }

            _seconds += counted;
            _frames++;
            _frameSeconds += dt;
            _worstFrame = Mathf.Max(_worstFrame, dt);

            int lastDead = _dead, lastAlone = _crows + _shadow;
            WeaponId weapon = _weapon;
            Sample(dead);
            if (UpgradeTreeMenu.Instance != null && UpgradeTreeMenu.Instance.IsOpen)
            {
                _treeSeconds += counted;
                counted = 0f; // Mirando el árbol no se usa el arma.
            }

            // Lo que cae sin contar cuervos ni charco va al arma que lleva puesta. Al empezar de cero las cuentas bajan.
            int kills = Mathf.Max(0, dead - lastDead - Mathf.Max(0, _crows + _shadow - lastAlone));
            _byWeapon.TryGetValue(weapon, out (int Kills, float Seconds) sum);
            _byWeapon[weapon] = (sum.Kills + kills, sum.Seconds + counted);
            if (dead < lastDead)
            {
                Write("de cero", $"antes, {lastDead} muertos");
            }
        }

        /// <summary>Se queda con los valores de ahora: al cerrar, los objetos que los tienen pueden no estar ya.</summary>
        private void Sample(int dead)
        {
            _dead = dead;
            _crows = CityLife.HuntKills;
            _shadow = ShadowPower.Instance != null ? ShadowPower.Instance.Kills : 0;
            _earned = SoulBank.Instance.TotalEarned;
            _souls = SoulBank.Instance.Souls;
            _weapon = Arsenal.Instance != null ? Arsenal.Instance.Current : WeaponId.None;
            _runSeconds = GameEnding.Instance != null ? GameEnding.Instance.CaptureStats().runSeconds : 0f;
        }

        private void OnUpgradesChanged()
        {
            if (_closed || SoulBank.Instance == null)
            {
                return;
            }

            var bought = new StringBuilder();
            ReadLevels(bought);
            if (bought.Length > 0)
            {
                _souls = SoulBank.Instance.Souls;
                Write("compra", bought.ToString().TrimEnd());
            }
        }

        /// <summary>Los niveles de ahora; en <paramref name="changes"/>, los que han cambiado.</summary>
        private void ReadLevels(StringBuilder changes)
        {
            foreach (UpgradeDefinition upgrade in _upgrades.Catalog.Upgrades)
            {
                int level = _upgrades.GetLevel(upgrade);
                _levels.TryGetValue(upgrade.Id, out int before);
                if (level != before)
                {
                    _levels[upgrade.Id] = level;
                    changes?.Append(upgrade.Id).Append('=').Append(level).Append(' ');
                }
            }
        }

        private void Close()
        {
            if (_started && !_closed)
            {
                Write("salir", string.Empty);
            }

            _closed = true;
        }

        private void Write(string kind, string detail)
        {
            var weapons = new StringBuilder();
            foreach (KeyValuePair<WeaponId, (int Kills, float Seconds)> entry in _byWeapon)
            {
                weapons.Append(string.Format(CultureInfo.InvariantCulture, "{0}={1}/{2:0} ", entry.Key, entry.Value.Kills, entry.Value.Seconds));
            }

            var levels = new StringBuilder();
            foreach (KeyValuePair<string, int> entry in _levels)
            {
                if (entry.Value > 0)
                {
                    levels.Append(entry.Key).Append('=').Append(entry.Value).Append(' ');
                }
            }

            string line = string.Format(CultureInfo.InvariantCulture,
                "{0};{1:yyyy-MM-dd HH:mm:ss};{2:0.00};{3:0.00};{4:0.00};{5:0.00};{6};{7:0};{8:0};{9};{10};{11};{12:0};{13:0};{14};{15};{16}\n",
                kind, DateTime.Now, _seconds / 60f, _runSeconds / 60f, _treeSeconds / 60f, _pauseSeconds / 60f, _dead, _earned, _souls, _weapon,
                _crows, _shadow, _frameSeconds > 0f ? _frames / _frameSeconds : 0f, _worstFrame * 1000f, weapons, levels, detail.Replace(';', ','));
            try
            {
                Directory.CreateDirectory(Folder);
                if (!File.Exists(_path))
                {
                    File.WriteAllText(_path, Header, new UTF8Encoding(true)); // Con la marca, Excel lee bien las tildes.
                }

                File.AppendAllText(_path, line);
            }
            catch (Exception exception)
            {
                // Sin sitio en el disco o con el archivo abierto en otro programa: se pierde la línea y el juego sigue.
                Debug.LogWarning($"PlaytestLog: no se pudo apuntar en {_path}: {exception.Message}");
            }
        }

        /// <summary>Un código al azar, siempre el mismo en este ordenador, para que no se pisen los archivos de varias personas.</summary>
        private static string PlayerCode()
        {
            if (DevCapture.Active)
            {
                return "editor";
            }

            string code = PlayerPrefs.GetString(IdKey, string.Empty);
            if (code.Length == 0)
            {
                code = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant();
                PlayerPrefs.SetString(IdKey, code);
                PlayerPrefs.Save();
            }

            return code;
        }
    }
}
