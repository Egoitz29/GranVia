using System.Globalization;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// HUD (T4), arriba a la izquierda:
    ///  - almas disponibles, con un "+N" que aparece al ganarlas y se desvanece,
    ///  - vivos / población,
    ///  - % de la ciudad apagada (muertos / población) con una barra.
    /// Se oculta en la cámara libre de depuración. Se crea sola al cargar la escena.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        private const float Margin = 18f;
        private const float BarWidth = 220f;
        private const float BarHeight = 4f;

        /// <summary>Segundos que se siguen sumando ganancias en el mismo "+N".</summary>
        private const float GainWindow = 0.6f;

        /// <summary>Segundos que tarda el "+N" en desvanecerse tras la última ganancia.</summary>
        private const float GainFadeTime = 1.2f;

        private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");
        private static readonly Color SoulColor = new Color(0.82f, 0.9f, 1f);
        private static readonly Color DimText = new Color(1f, 1f, 1f, 0.75f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.6f);

        private SoulBank _bank;
        private SoulCollectFx _fx;
        private bool _listeningToBank;
        private FirstPersonPlayer _player;
        private double _recentGain;
        private float _lastGainTime = float.NegativeInfinity;
        private GUIStyle _titleStyle;
        private GUIStyle _soulsStyle;
        private GUIStyle _gainStyle;
        private GUIStyle _lineStyle;
        private Texture2D _backing;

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

            EnsureStyles();
            Matrix4x4 unscaled = GUI.matrix;
            float scale = Mathf.Max(1f, Screen.height / 900f); // Que en pantallas grandes no se quede diminuto.
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float y = Margin;
            DrawBacking();

            // Almas.
            DrawLabel(new Rect(Margin, y, 300f, 20f), "ALMAS", _titleStyle, DimText);
            y += 18f;
            double shownSouls = _fx != null ? _fx.ShownSouls : _bank != null ? _bank.Souls : 0;
            string souls = FormatAmount(shownSouls);

            // Al llegar un alma el número da un salto y destella.
            float bump = _fx != null ? _fx.Bump : 0f;
            float soulsHeight = _soulsStyle.CalcSize(new GUIContent(souls)).y;
            Matrix4x4 previousMatrix = GUI.matrix;
            if (bump > 0f)
            {
                float jump = 1f + 0.22f * bump * bump;
                var pivot = new Vector3(Margin, y + 0.5f * soulsHeight, 0f);
                GUI.matrix = previousMatrix * Matrix4x4.Translate(pivot) * Matrix4x4.Scale(new Vector3(jump, jump, 1f)) * Matrix4x4.Translate(-pivot);
            }

            DrawLabel(new Rect(Margin, y, 300f, 44f), souls, _soulsStyle, Color.Lerp(SoulColor, Color.white, bump));
            GUI.matrix = previousMatrix;

            float sinceGain = Time.time - _lastGainTime;
            if (_recentGain > 0 && sinceGain < GainFadeTime)
            {
                float soulsWidth = _soulsStyle.CalcSize(new GUIContent(souls)).x;
                Color gainColor = SoulColor;
                gainColor.a = 1f - sinceGain / GainFadeTime;
                // Sube un poco mientras se desvanece.
                float rise = 8f * sinceGain / GainFadeTime;
                DrawLabel(new Rect(Margin + soulsWidth + 10f, y + 12f - rise, 200f, 28f),
                    "+" + FormatAmount(_recentGain), _gainStyle, gainColor);
            }

            y += 48f;

            // Vivos.
            DrawLabel(new Rect(Margin, y, 400f, 22f),
                $"Vivos  {population.Alive.ToString("N0", Spanish)} / {population.Spawned.ToString("N0", Spanish)}",
                _lineStyle, Color.white);
            y += 26f;

            // Ciudad apagada.
            float faded = Mathf.Clamp01((float)population.Dead / population.Spawned);
            DrawLabel(new Rect(Margin, y, 400f, 22f),
                $"Ciudad apagada  {(100f * faded).ToString("0.0", Spanish)} %",
                _lineStyle, Color.white);
            // La hora de la torre: de las doce del mediodía a medianoche.
            int minutes = Mathf.Min(Mathf.FloorToInt(faded * 720f), 720);
            DrawLabel(new Rect(Margin + BarWidth + 10f, y + 9f, 60f, 22f), $"{(12 + minutes / 60) % 24:00}:{minutes % 60:00}", _lineStyle, SoulColor);
            y += 26f;

            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.2f);
            GUI.DrawTexture(new Rect(Margin, y, BarWidth, BarHeight), Texture2D.whiteTexture);
            GUI.color = SoulColor;
            GUI.DrawTexture(new Rect(Margin, y, BarWidth * faded, BarHeight), Texture2D.whiteTexture);
            GUI.color = previous;
            GUI.matrix = unscaled;
        }

        /// <summary>Sombra suave en la esquina: sobre las fachadas claras el marcador no se leía.</summary>
        private void DrawBacking()
        {
            if (_backing == null)
            {
                const int Size = 64;
                _backing = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color32[Size * Size];
                for (int py = 0; py < Size; py++)
                {
                    for (int px = 0; px < Size; px++)
                    {
                        // La fila 0 de la textura es la de abajo: lo oscuro va arriba a la izquierda.
                        float dx = px / (Size - 1f);
                        float dy = 1f - py / (Size - 1f);
                        float falloff = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                        pixels[py * Size + px] = new Color32(8, 10, 18, (byte)(255f * falloff * falloff * (3f - 2f * falloff)));
                    }
                }

                _backing.SetPixels32(pixels);
                _backing.Apply(false, true);
            }

            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.72f);
            GUI.DrawTexture(new Rect(0f, 0f, 470f, 250f), _backing);
            GUI.color = previous;
        }

        private void OnDestroy()
        {
            Destroy(_backing);
        }

        private void EnsureStyles()
        {
            if (_titleStyle != null)
            {
                return;
            }

            _titleStyle = new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, fontSize = 13, fontStyle = FontStyle.Bold };
            _soulsStyle = new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, fontSize = 36, fontStyle = FontStyle.Bold };
            _gainStyle = new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, fontSize = 20, fontStyle = FontStyle.Bold };
            _lineStyle = new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, fontSize = 16 };
        }

        /// <summary>Texto con una sombra suave detrás, para leerse sobre el cielo y sobre la calle.</summary>
        private static void DrawLabel(Rect rect, string text, GUIStyle style, Color color)
        {
            Color shadow = ShadowColor;
            shadow.a *= color.a;
            style.normal.textColor = shadow;
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, style);
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }
    }
}
