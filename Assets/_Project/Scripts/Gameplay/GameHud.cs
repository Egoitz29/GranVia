using System.Globalization;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// HUD (T4), arriba a la izquierda, sobre una pincelada de tinta:
    ///  - almas disponibles en un medallón de hueso, con un "+N" dorado que aparece al ganarlas y se desvanece,
    ///  - segados y % de ciudad apagada, con la esfera del día (mañana, tarde, ocaso y noche) debajo.
    /// Se dibuja como el árbol de mejoras (<see cref="HudPainter"/>). Se oculta en la cámara libre de
    /// depuración. Se crea sola al cargar la escena.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        /// <summary>Segundos que se siguen sumando ganancias en el mismo "+N".</summary>
        private const float GainWindow = 0.6f;

        /// <summary>Segundos que tarda el "+N" en desvanecerse tras la última ganancia.</summary>
        private const float GainFadeTime = 1.2f;

        private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

        private SoulBank _bank;
        private SoulCollectFx _fx;
        private bool _listeningToBank;
        private FirstPersonPlayer _player;
        private double _recentGain;
        private float _lastGainTime = float.NegativeInfinity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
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

        /// <summary>Fracción de la ciudad apagada (0 = todos vivos, 1 = no queda nadie), o -1 si aún no hay multitud.</summary>
        public static float CityFadedFraction()
        {
            if (!CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Spawned <= 0)
            {
                return -1f;
            }

            return Mathf.Clamp01((float)population.Dead / population.Spawned);
        }

        /// <summary>Número corto en español: 1.234, 12.345, 1,23 M, 4,5 mil M...</summary>
        public static string FormatAmount(double value)
        {
            value = System.Math.Floor(value);
            if (value < 1e6)
            {
                return value.ToString("N0", Spanish);
            }

            string[] suffixes = { "M", "mil M", "B", "mil B", "T" };
            double scaled = value / 1e6;
            int index = 0;
            while (scaled >= 1000 && index < suffixes.Length - 1)
            {
                scaled /= 1000;
                index++;
            }

            string format = scaled < 10 ? "0.00" : scaled < 100 ? "0.0" : "0";
            return scaled.ToString(format, Spanish) + " " + suffixes[index];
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
            string souls = FormatAmount(shownSouls);
            float bump = _fx != null ? _fx.Bump : 0f; // Al llegar un alma el número da un salto y destella.
            float faded = Mathf.Clamp01((float)population.Dead / population.Spawned);

            var medal = new Vector2(70f, 70f) * u;
            float medalSize = 86f * u * (1f + 0.07f * bump * bump);
            float textX = 126f * u;
            var skull = new Vector2(46f, 150f) * u;
            var dialFrom = new Vector2(36f, 182f) * u;
            float dialLength = 286f * u;

            if (!HudPainter.Begin())
            {
                return;
            }

            // Respaldo: una mancha de tinta que se lee sobre la calle soleada, más densa bajo cada fila de texto.
            HudPainter.InkBacking(new Vector2(170f, 108f) * u, new Vector2(560f, 330f) * u, 1f, Vector2.zero);
            HudPainter.Glow(new Vector2(200f, 60f) * u, new Vector2(380f, 130f) * u, HudPainter.WithAlpha(HudPainter.Ink, 0.35f));
            HudPainter.Glow(new Vector2(185f, 165f) * u, new Vector2(420f, 92f) * u, HudPainter.WithAlpha(HudPainter.Ink, 0.4f));

            // Medallón del alma, como la calavera del árbol.
            HudPainter.Glow(medal + new Vector2(0f, 6f * u), Vector2.one * medalSize * 1.75f, HudPainter.WithAlpha(HudPainter.Ink, 0.6f));
            if (bump > 0f)
            {
                HudPainter.Glow(medal, Vector2.one * medalSize * (1.9f + 0.7f * bump), HudPainter.WithAlpha(HudPainter.Gold, 0.4f * bump), 1f);
            }

            HudPainter.Sprite(TreeSprite.RuneRing, medal, medalSize * 1.32f, HudPainter.WithAlpha(HudPainter.Bone, 0.22f), Time.unscaledTime * 5f);
            HudPainter.Medal(medal, medalSize, HudPainter.MedalFace, HudPainter.WithAlpha(HudPainter.Gold, 0.9f));
            HudPainter.Glyph(UpgradeGlyph.Soul, medal, medalSize * 0.56f, Color.Lerp(HudPainter.Gold, HudPainter.BoneWarm, bump));

            HudPainter.Glyph(UpgradeGlyph.Skull, skull, 24f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.85f));
            DrawDial(dialFrom, dialLength, faded, u);
            HudPainter.End();

            // Número de almas (con su salto), en oro: es lo que importa (guía, «Interfaz»).
            float numberSize = 46f;
            Vector2 numberExtent = HudPainter.Measure(souls, numberSize, FontStyle.Bold);
            var numberRect = new Rect(textX, 26f * u, numberExtent.x + 8f * u, 56f * u);
            Matrix4x4 straight = GUI.matrix;
            if (bump > 0f)
            {
                float jump = 1f + 0.2f * bump * bump;
                GUIUtility.ScaleAroundPivot(new Vector2(jump, jump), new Vector2(textX, numberRect.center.y));
            }

            HudPainter.Text(numberRect, souls, numberSize, TextAnchor.MiddleLeft, Color.Lerp(HudPainter.BoneWarm, Color.white, 0.6f * bump), FontStyle.Bold, 1.3f);
            GUI.matrix = straight;
            HudPainter.Text(new Rect(textX + 3f * u, 82f * u, 300f * u, 22f * u), GameFonts.Spaced("ALMAS"), 12f, TextAnchor.MiddleLeft,
                HudPainter.WithAlpha(HudPainter.Gold, 0.9f), FontStyle.Bold, 1.2f);

            float sinceGain = Time.time - _lastGainTime;
            if (_recentGain > 0 && sinceGain < GainFadeTime)
            {
                // Sube un poco mientras se desvanece.
                float t = sinceGain / GainFadeTime;
                HudPainter.Text(new Rect(textX + numberExtent.x * (1f + 0.2f * bump * bump) + 16f * u, 36f * u - 10f * u * t, 260f * u, 34f * u),
                    "+" + FormatAmount(_recentGain), 27f, TextAnchor.MiddleLeft, HudPainter.WithAlpha(HudPainter.Gold, 1f - t * t), FontStyle.Bold, 1.3f);
            }

            // Segados y cuánto de la ciudad se ha apagado (lo que mueve el día hacia la medianoche).
            string dead = population.Dead == 1 ? "1 segado" : $"{population.Dead.ToString("N0", Spanish)} segados";
            HudPainter.Text(new Rect(skull.x + 20f * u, skull.y - 13f * u, 260f * u, 26f * u), dead, 20f, TextAnchor.MiddleLeft,
                HudPainter.Bone, FontStyle.Normal, 1.3f);
            HudPainter.Text(new Rect(dialFrom.x + dialLength - 200f * u, skull.y - 12f * u, 200f * u, 24f * u), FormatPercent(faded), 16f,
                TextAnchor.MiddleRight, HudPainter.WithAlpha(HudPainter.Bone, 0.75f), FontStyle.Italic, 1.3f);
        }

        /// <summary>Colores de las cuatro etapas del día a la medianoche: mañana, tarde, ocaso y noche.</summary>
        private static readonly Color[] DialColors =
        {
            new Color(0.93f, 0.85f, 0.66f), // Hueso cálido: mañana.
            new Color(0.90f, 0.71f, 0.36f), // Oro: tarde.
            new Color(1f, 0.38f, 0.18f), // Brasa: ocaso.
            new Color(0.68f, 0.54f, 1f), // Sombra lila: noche.
        };

        /// <summary>
        /// La esfera del día: cuatro tramos (mañana, tarde, ocaso y noche), encendidos hasta donde ha llegado la
        /// Muerte, y un rombo que marca el punto aunque aún no se haya apagado casi nada. Al final, la luna.
        /// </summary>
        private static void DrawDial(Vector2 from, float length, float faded, float u)
        {
            float gap = 4f * u;
            float width = 4f * u;
            float segment = (length - 3f * gap) / 4f;
            HudPainter.Line(from - new Vector2(2f * u, 0f), from + new Vector2(length + 2f * u, 0f), width + 5f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.7f));
            for (int i = 0; i < 4; i++)
            {
                float start = from.x + i * (segment + gap);
                float lit = Mathf.Clamp01(faded * 4f - i);
                Color color = DialColors[i];
                HudPainter.Line(new Vector2(start, from.y), new Vector2(start + segment, from.y), width, HudPainter.WithAlpha(color, 0.34f));
                if (lit > 0f)
                {
                    HudPainter.Line(new Vector2(start, from.y), new Vector2(start + segment * lit, from.y), width, color);
                }
            }

            int stage = Mathf.Min(3, Mathf.FloorToInt(faded * 4f));
            float inStage = Mathf.Clamp01(faded * 4f - stage);
            var tip = new Vector2(from.x + stage * (segment + gap) + segment * inStage, from.y);
            Color tipColor = DialColors[stage];
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 3f);
            HudPainter.Glow(tip, Vector2.one * 34f * u, HudPainter.WithAlpha(tipColor, 0.45f * pulse), 1f);
            HudPainter.Sprite(TreeSprite.DiamondFace, tip, 15f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.85f));
            HudPainter.Sprite(TreeSprite.DiamondFace, tip, 10f * u, Color.Lerp(tipColor, Color.white, 0.3f));

            var moon = new Vector2(from.x + length + 18f * u, from.y);
            HudPainter.Glow(moon, Vector2.one * 30f * u, HudPainter.WithAlpha(DialColors[3], 0.2f + 0.5f * faded), 1f);
            HudPainter.Glyph(UpgradeGlyph.Moon, moon, 20f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.45f + 0.5f * faded));
        }

        /// <summary>«0,07 %», «3,4 %», «58 %».</summary>
        private static string FormatPercent(float fraction)
        {
            float percent = fraction * 100f;
            string format = percent < 1f ? "0.00" : percent < 10f ? "0.0" : "0";
            return percent.ToString(format, Spanish) + " %";
        }
    }
}
