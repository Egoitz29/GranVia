using System.Globalization;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// HUD (T4), arriba a la izquierda, sobre una pincelada de tinta:
    ///  - almas disponibles en un medallón de hueso, con un "+N" dorado que aparece al ganarlas y se desvanece,
    ///  - muertos / población, con una barra de progreso; con el último 1 %, cuántos quedan y a qué distancia está el más cercano.
    /// Se dibuja como el árbol de mejoras (<see cref="HudPainter"/>). Se oculta en la cámara libre de
    /// depuración. Se crea sola al cargar la escena.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        /// <summary>Segundos que se siguen sumando ganancias en el mismo "+N".</summary>
        private const float GainWindow = 0.6f;

        /// <summary>Segundos que tarda el "+N" en desvanecerse tras la última ganancia.</summary>
        private const float GainFadeTime = 1.2f;

        /// <summary>El violeta de la letra pequeña del marcador (también <see cref="AbilityHud"/> y <see cref="ArsenalHud"/>): más claro, para leerse a pleno sol.</summary>
        internal static readonly Color TextViolet = Color.Lerp(HudPainter.Violet, Color.white, 0.42f);

        /// <summary>Sombra de los textos del marcador: el doble que en los menús, que llevan fondo. No cuesta más: son las mismas capas.</summary>
        internal const float TextShadow = 2f;

        private static CultureInfo Culture => Loc.Culture;

        private static readonly string[] EnglishSuffixes = { "M", "B", "T", "Qa", "Qi" };
        private static readonly string[] FrenchSuffixes = { "M", "Md", "Bn", "Brd", "Tn" };
        private static readonly string[] GermanSuffixes = { "Mio.", "Mrd.", "Bio.", "Brd.", "Trio." };
        private static readonly string[] PortugueseSuffixes = { "mi", "bi", "tri", "quatri", "quinti" };
        private static readonly string[] RussianSuffixes = { "млн", "млрд", "трлн", "квадрлн", "квинтлн" };
        private static readonly string[] PolishSuffixes = { "mln", "mld", "bln", "bld", "trln" };

        private static string[] Suffixes() => Loc.Language switch
        {
            GameLanguage.Spanish => SpanishSuffixes,
            GameLanguage.French => FrenchSuffixes,
            GameLanguage.German => GermanSuffixes,
            GameLanguage.BrazilianPortuguese => PortugueseSuffixes,
            GameLanguage.Russian => RussianSuffixes,
            GameLanguage.Polish => PolishSuffixes,
            _ => EnglishSuffixes,
        };
        private static readonly string[] SpanishSuffixes = { "M", "mil M", "B", "mil B", "T" };

        private static readonly string[] ChineseMyriads = { "万", "亿", "兆" };
        private static readonly string[] JapaneseMyriads = { "万", "億", "兆", "京" };
        private static readonly string[] KoreanMyriads = { "만", "억", "조", "경" };

        /// <summary>Los que cuentan de diez mil en diez mil; null en los demás idiomas.</summary>
        private static string[] Myriads() => Loc.Language switch
        {
            GameLanguage.SimplifiedChinese => ChineseMyriads,
            GameLanguage.Japanese => JapaneseMyriads,
            GameLanguage.Korean => KoreanMyriads,
            _ => null,
        };

        private SoulBank _bank;
        private SoulCollectFx _fx;
        private bool _listeningToBank;
        private FirstPersonPlayer _player;
        private double _recentGain;
        private float _lastGainTime = float.NegativeInfinity;

        // Los textos del HUD solo se rehacen cuando cambia lo que dicen: antes se formateaban en cada Repaint (basura por frame).
        private readonly AmountText _soulsText = new AmountText(string.Empty);
        private readonly AmountText _gainText = new AmountText("+");
        private string _deadText;
        private int _deadShown = -1;
        private int _spawnedShown = -1;
        private GameLanguage _deadLanguage;

        /// <summary>Con esta parte de la gente viva, o menos, se dice cuántos quedan y a cuánto está el más cercano.</summary>
        private const float LastFraction = 0.01f;

        /// <summary>Segundos entre una búsqueda del más cercano y la siguiente.</summary>
        private const float NearestEvery = 0.5f;

        private readonly System.Collections.Generic.List<CrowdCommands.NearAgent> _last = new System.Collections.Generic.List<CrowdCommands.NearAgent>();
        private float _nextNearest;
        private string _lastText; // Nulo si aún quedan muchos, o nadie.
        private int _lastLeft;
        private int _lastMeters;
        private GameLanguage _lastLanguage;

        /// <summary><see cref="FormatAmount"/> con un prefijo, guardado mientras no cambien la cifra (redondeada) ni el idioma.</summary>
        private sealed class AmountText
        {
            private readonly string _prefix;
            private string _text;
            private double _shown = double.NaN;
            private GameLanguage _language;

            public AmountText(string prefix) => _prefix = prefix;

            public string Get(double value)
            {
                double floor = System.Math.Floor(value);
                if (_text == null || floor != _shown || _language != Loc.Language)
                {
                    _shown = floor;
                    _language = Loc.Language;
                    _text = _prefix + FormatAmount(floor);
                }

                return _text;
            }
        }

        private string DeadLine(int dead, int spawned)
        {
            if (_deadText == null || dead != _deadShown || spawned != _spawnedShown || _deadLanguage != Loc.Language)
            {
                _deadShown = dead;
                _spawnedShown = spawned;
                _deadLanguage = Loc.Language;
                _deadText = $"{Loc.T("Muertos", "Dead")}  {dead.ToString("N0", Culture)} / {spawned.ToString("N0", Culture)}";
            }

            return _deadText;
        }

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<GameHud>() != null)
            {
                return;
            }

            new GameObject(nameof(GameHud)).AddComponent<GameHud>();
        }

        private void OnDisable()
        {
            if (_bank != null && _listeningToBank)
            {
                _bank.SoulsGained -= OnSoulsGained;
            }

            if (_fx != null)
            {
                _fx.Collected -= OnSoulsGained;
            }

            _bank = null;
            _fx = null;
            _listeningToBank = false;
        }

        private void Update()
        {
            // Con el efecto de recoger almas, el "+N" sale cuando llegan a la mano, no al morir.
            if (_fx == null && SoulCollectFx.Instance != null)
            {
                _fx = SoulCollectFx.Instance;
                _fx.Collected += OnSoulsGained;
            }

            if (_bank == null && SoulBank.Instance != null)
            {
                _bank = SoulBank.Instance;
                if (_fx == null)
                {
                    _bank.SoulsGained += OnSoulsGained;
                    _listeningToBank = true;
                }
            }

            if (_fx != null && _listeningToBank)
            {
                _bank.SoulsGained -= OnSoulsGained;
                _listeningToBank = false;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            FindLast();
        }

        /// <summary>Los últimos vivos: cuántos quedan y a cuántos metros está el más cercano. La distancia baja al ir hacia él.</summary>
        private void FindLast()
        {
            if (Time.time < _nextNearest)
            {
                return;
            }

            _nextNearest = Time.time + NearestEvery;
            if (_player == null || !CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Alive <= 0
                || population.Alive > population.Spawned * LastFraction
                || CrowdCommands.CollectNearestAgents(_player.transform.position, 5000f, _last) == 0)
            {
                _lastText = null;
                return;
            }

            int left = _last.Count;
            int meters = Mathf.Max(1, Mathf.RoundToInt(Mathf.Sqrt(_last[0].DistanceSq)));
            if (_lastText != null && left == _lastLeft && meters == _lastMeters && _lastLanguage == Loc.Language)
            {
                return;
            }

            _lastLeft = left;
            _lastMeters = meters;
            _lastLanguage = Loc.Language;
            _lastText = left == 1
                ? Loc.F($"Queda uno, a {meters} m", $"One left, {meters} m away")
                : Loc.F($"Quedan {left}, el más cercano a {meters} m", $"{left} left, the nearest {meters} m away");
        }

        private void OnSoulsGained(double amount)
        {
            // Varias muertes seguidas (una siega en área) se suman en un solo "+N".
            if (Time.time - _lastGainTime > GainWindow)
            {
                _recentGain = 0;
            }

            _recentGain += amount;
            _lastGainTime = Time.time;
        }

        /// <summary>Fracción de la ciudad apagada (0 = todos vivos, 1 = no queda nadie; en la demo, se ha llegado a su meta), o -1 si aún no hay multitud.</summary>
        public static float CityFadedFraction()
        {
            if (!CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Spawned <= 0)
            {
                return -1f;
            }

            return Mathf.Clamp01((float)population.Dead / Demo.Goal(population.Spawned));
        }

        /// <summary>Número corto: 1.234, 12.345, 1,23 M, 4,5 mil M... En chino, japonés y coreano, por decenas de millar (万) y cientos de millón (亿).</summary>
        public static string FormatAmount(double value)
        {
            value = System.Math.Floor(value);
            if (value < 1e6)
            {
                return value.ToString("N0", Culture);
            }

            string[] myriads = Myriads();
            if (myriads != null)
            {
                int step = 0;
                double amount = value / 1e4;
                while (amount >= 1e4 && step < myriads.Length - 1)
                {
                    amount /= 1e4;
                    step++;
                }

                return amount.ToString(step == 0 || amount >= 100 ? "N0" : "N2", Culture) + myriads[step];
            }

            string[] suffixes = Suffixes();
            double scaled = value / 1e6;
            int index = 0;
            while (scaled >= 1000 && index < suffixes.Length - 1)
            {
                scaled /= 1000;
                index++;
            }

            string format = scaled < 10 ? "0.00" : scaled < 100 ? "0.0" : "0";
            return scaled.ToString(format, Culture) + " " + suffixes[index];
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (_player != null && !_player.IsFirstPerson)
            {
                return; // En la cámara libre manda la interfaz de depuración.
            }

            if (GameInput.MenuOpen)
            {
                return; // El árbol de mejoras lleva su propio contador de almas.
            }

            if (!CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Spawned <= 0)
            {
                return;
            }

            float u = HudPainter.Unit;
            double shownSouls = _fx != null ? _fx.ShownSouls : _bank != null ? _bank.Souls : 0;
            string souls = _soulsText.Get(shownSouls);
            float bump = _fx != null ? _fx.Bump : 0f; // Al llegar un alma el número da un salto y destella.
            int goal = Demo.Goal(population.Spawned);
            float faded = Mathf.Clamp01((float)population.Dead / goal);

            var medal = new Vector2(70f, 70f) * u;
            float medalSize = 86f * u * (1f + 0.07f * bump * bump);
            float textX = 126f * u;
            var crowdIcon = new Vector2(54f, 151f) * u; // Su borde y el de la barra, a la altura del de las fichas de las habilidades.

            if (!HudPainter.Begin())
            {
                return;
            }

            HudPainter.InkBacking(new Vector2(165f, 106f) * u, new Vector2(480f, 290f) * u, 1.25f, Vector2.zero);

            // Medallón del alma, como la calavera del árbol.
            HudPainter.Glow(medal + new Vector2(0f, 6f * u), Vector2.one * medalSize * 1.75f, HudPainter.WithAlpha(HudPainter.Ink, 0.6f));
            if (bump > 0f)
            {
                HudPainter.Glow(medal, Vector2.one * medalSize * (1.9f + 0.7f * bump), HudPainter.WithAlpha(HudPainter.VioletDeep, 0.55f * bump), 0.35f);
            }

            HudPainter.Sprite(TreeSprite.RuneRing, medal, medalSize * 1.32f, HudPainter.WithAlpha(HudPainter.Bone, 0.22f), Time.unscaledTime * 5f);
            HudPainter.Medal(medal, medalSize, HudPainter.MedalFace, HudPainter.WithAlpha(HudPainter.Bone, 0.88f));
            HudPainter.Glyph(UpgradeGlyph.Soul, medal, medalSize * 0.56f, Color.Lerp(HudPainter.Bone, HudPainter.Violet, bump));

            // Fila: muertos, con la barra de progreso debajo (muertos / población).
            HudPainter.Glyph(UpgradeGlyph.Skull, crowdIcon, 26f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.8f));
            HudPainter.Bar(new Vector2(41f * u, 184f * u), 267f * u, faded, 3.2f * u, HudPainter.Violet, 1f);
            HudPainter.End();

            // Número de almas (con su salto).
            float numberSize = 46f;
            Vector2 numberExtent = HudPainter.Measure(souls, numberSize, FontStyle.Bold);
            var numberRect = new Rect(textX, 26f * u, numberExtent.x + 8f * u, 56f * u);
            Matrix4x4 straight = GUI.matrix;
            if (bump > 0f)
            {
                float jump = 1f + 0.2f * bump * bump;
                GUIUtility.ScaleAroundPivot(new Vector2(jump, jump), new Vector2(textX, numberRect.center.y));
            }

            HudPainter.Text(numberRect, souls, numberSize, TextAnchor.MiddleLeft, Color.Lerp(HudPainter.Bone, TextViolet, 0.8f * bump), FontStyle.Bold, TextShadow);
            GUI.matrix = straight;
            HudPainter.Text(new Rect(textX + 2f * u, 82f * u, 300f * u, 24f * u), Loc.T("Almas", "Souls"), 20f, TextAnchor.MiddleLeft,
                TextViolet, FontStyle.Bold, TextShadow); // Como el nombre de una habilidad.

            float sinceGain = Time.time - _lastGainTime;
            if (_recentGain > 0 && sinceGain < GainFadeTime)
            {
                // Sube un poco mientras se desvanece.
                float t = sinceGain / GainFadeTime;
                HudPainter.Text(new Rect(textX + numberExtent.x * (1f + 0.2f * bump * bump) + 16f * u, 36f * u - 10f * u * t, 260f * u, 34f * u),
                    _gainText.Get(_recentGain), 27f, TextAnchor.MiddleLeft, HudPainter.WithAlpha(TextViolet, 1f - t * t), FontStyle.Bold, TextShadow);
            }

            HudPainter.Text(new Rect(crowdIcon.x + 24f * u, crowdIcon.y - 13f * u, 300f * u, 26f * u),
                DeadLine(population.Dead, goal),
                20f, TextAnchor.MiddleLeft, HudPainter.Bone, FontStyle.Bold, TextShadow);
            if (_lastText != null && population.Alive > 0)
            {
                HudPainter.Text(new Rect(41f * u, 192f * u, 360f * u, 24f * u), _lastText, 18f, TextAnchor.MiddleLeft, TextViolet, FontStyle.Bold, TextShadow);
            }
        }
    }
}
