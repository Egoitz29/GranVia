using System.Globalization;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// HUD (T4), arriba a la izquierda, sobre una pincelada de tinta:
    ///  - almas disponibles en un medallón de hueso, con un "+N" dorado que aparece al ganarlas y se desvanece,
    ///  - vivos / población,
    ///  - % de la ciudad apagada (muertos / población) con una barra y el reloj de la torre.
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
            int minutes = Mathf.Min(Mathf.FloorToInt(faded * 720f), 720); // La hora de la torre: de mediodía a medianoche.

            var medal = new Vector2(70f, 70f) * u;
            float medalSize = 86f * u * (1f + 0.07f * bump * bump);
            float textX = 126f * u;
            var crowdIcon = new Vector2(48f, 151f) * u;
            var hourIcon = new Vector2(48f, 184f) * u;
            var clock = new Vector2(372f, 172f) * u;

            if (!HudPainter.Begin())
            {
                return;
            }

            HudPainter.InkBacking(new Vector2(190f, 118f) * u, new Vector2(620f, 340f) * u, 0.85f, Vector2.zero);

            // Medallón del alma, como la calavera del árbol.
            HudPainter.Glow(medal + new Vector2(0f, 6f * u), Vector2.one * medalSize * 1.75f, HudPainter.WithAlpha(HudPainter.Ink, 0.6f));
            if (bump > 0f)
            {
                HudPainter.Glow(medal, Vector2.one * medalSize * (1.9f + 0.7f * bump), HudPainter.WithAlpha(HudPainter.Gold, 0.4f * bump), 1f);
            }

            HudPainter.Sprite(TreeSprite.RuneRing, medal, medalSize * 1.32f, HudPainter.WithAlpha(HudPainter.Bone, 0.22f), Time.unscaledTime * 5f);
            HudPainter.Medal(medal, medalSize, HudPainter.MedalFace, HudPainter.WithAlpha(HudPainter.Bone, 0.88f));
            HudPainter.Glyph(UpgradeGlyph.Soul, medal, medalSize * 0.56f, Color.Lerp(HudPainter.Bone, HudPainter.BoneWarm, bump));

            // Filas: gente y hora.
            HudPainter.Glyph(UpgradeGlyph.Crowd, crowdIcon, 28f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.8f));
            HudPainter.Glyph(UpgradeGlyph.Hourglass, hourIcon, 26f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.8f));
            HudPainter.Bar(new Vector2(36f * u, 218f * u), 272f * u, faded, 3.2f * u, HudPainter.Gold, 1f);
            DrawClock(clock, 76f * u, minutes, faded);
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

            HudPainter.Text(numberRect, souls, numberSize, TextAnchor.MiddleLeft, Color.Lerp(HudPainter.Bone, Color.white, 0.6f * bump), FontStyle.Bold);
            GUI.matrix = straight;
            HudPainter.Text(new Rect(textX + 2f * u, 82f * u, 300f * u, 24f * u), "almas", 18f, TextAnchor.MiddleLeft,
                HudPainter.WithAlpha(HudPainter.Bone, 0.7f), FontStyle.Italic);

            float sinceGain = Time.time - _lastGainTime;
            if (_recentGain > 0 && sinceGain < GainFadeTime)
            {
                // Sube un poco mientras se desvanece.
                float t = sinceGain / GainFadeTime;
                HudPainter.Text(new Rect(textX + numberExtent.x * (1f + 0.2f * bump * bump) + 16f * u, 36f * u - 10f * u * t, 260f * u, 34f * u),
                    "+" + FormatAmount(_recentGain), 27f, TextAnchor.MiddleLeft, HudPainter.WithAlpha(HudPainter.Gold, 1f - t * t), FontStyle.Bold);
            }

            HudPainter.Text(new Rect(crowdIcon.x + 24f * u, crowdIcon.y - 13f * u, 300f * u, 26f * u),
                $"Vivos  {population.Alive.ToString("N0", Spanish)} / {population.Spawned.ToString("N0", Spanish)}",
                19f, TextAnchor.MiddleLeft, HudPainter.Bone);
            HudPainter.Text(new Rect(hourIcon.x + 24f * u, hourIcon.y - 13f * u, 300f * u, 26f * u),
                $"Ciudad apagada  {(100f * faded).ToString("0.0", Spanish)} %", 19f, TextAnchor.MiddleLeft, HudPainter.Bone);
            HudPainter.Text(new Rect(clock.x - 60f * u, clock.y + 40f * u, 120f * u, 24f * u), $"{(12 + minutes / 60) % 24:00}:{minutes % 60:00}",
                18f, TextAnchor.MiddleCenter, HudPainter.Gold, FontStyle.Bold);
        }

        /// <summary>El reloj de la torre: esfera de hueso que se apaga con la ciudad, marcas y agujas de tinta.</summary>
        private static void DrawClock(Vector2 center, float size, int minutes, float faded)
        {
            float u = HudPainter.Unit;
            HudPainter.Glow(center + new Vector2(0f, 5f * u), Vector2.one * size * 1.7f, HudPainter.WithAlpha(HudPainter.Ink, 0.55f));
            Color face = Color.Lerp(HudPainter.Bone, HudPainter.BoneDim, 0.6f * faded);
            HudPainter.Medal(center, size, face, HudPainter.WithAlpha(HudPainter.OldGold, 0.95f));
            Color ink = HudPainter.PenInk;
            for (int i = 0; i < 12; i++)
            {
                float angle = i * 30f * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
                bool major = i % 3 == 0;
                HudPainter.Line(center + direction * size * (major ? 0.27f : 0.31f), center + direction * size * 0.37f,
                    (major ? 2.4f : 1.4f) * u, HudPainter.WithAlpha(ink, major ? 0.85f : 0.55f));
            }

            float hours = minutes / 60f;
            float hourAngle = hours % 12f / 12f * 2f * Mathf.PI;
            float minuteAngle = minutes % 60 / 60f * 2f * Mathf.PI;
            HudPainter.Line(center, center + new Vector2(Mathf.Sin(hourAngle), -Mathf.Cos(hourAngle)) * size * 0.2f, 3.4f * u, ink);
            HudPainter.Line(center, center + new Vector2(Mathf.Sin(minuteAngle), -Mathf.Cos(minuteAngle)) * size * 0.3f, 2.2f * u, ink);
            HudPainter.Sprite(TreeSprite.Medallion, center, 7f * u, HudPainter.RedInk);
        }
    }
}
