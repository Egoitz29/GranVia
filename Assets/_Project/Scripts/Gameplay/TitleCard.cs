using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Portada: al empezar, la calle sale del negro con el título encima mientras ya se puede andar.
    /// En una partida nueva explica en una línea de qué va; en una cargada dice la hora que es.
    /// </summary>
    public sealed class TitleCard : MonoBehaviour
    {
        private const float Duration = 7.5f;

        private float _time = -1f;
        private string _line;
        private GUIStyle _style;

        public static TitleCard Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<TitleCard>() == null)
            {
                new GameObject(nameof(TitleCard)).AddComponent<TitleCard>();
            }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Vuelve a enseñar la portada (otra partida, o las capturas).</summary>
        public void Show()
        {
            _time = 0f;
        }

        private void Update()
        {
            if (_time < 0f)
            {
                // Espera a que la calle esté llena.
                if (!DevCapture.Active && CrowdCommands.TryGetPopulation(out CrowdPopulation population) && population.Spawned > 0)
                {
                    _time = 0f;
                }

                return;
            }

            if (_time < Duration)
            {
                _time += Mathf.Min(Time.unscaledDeltaTime, 0.05f); // Los tirones de la carga no se comen la portada.
                int minutes = Mathf.FloorToInt(Mathf.Max(GameHud.CityFadedFraction(), 0f) * 720f);
                _line = minutes < 5
                    ? "Son las doce del mediodía. A medianoche no quedará nadie."
                    : $"Son las {(12 + minutes / 60) % 24:00}:{minutes % 60:00}. La Lista sigue abierta.";
            }
        }

        private void OnGUI()
        {
            if (_time < 0f || _time >= Duration || GameInput.MenuOpen || Event.current.type != EventType.Repaint)
            {
                return;
            }

            GUI.depth = -50;
            float black = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_time - 0.3f) / 2.2f));
            GUI.color = new Color(0f, 0f, 0f, black);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            _style ??= new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };

            float unit = Screen.height / 900f;
            float alpha = Mathf.Min(Mathf.Clamp01(_time / 1.2f), Mathf.Clamp01((Duration - _time) / 1.5f));
            float y = Screen.height * 0.24f;
            Draw("GRAN VÍA", y, 96f * unit, FontStyle.Bold, new Color(1f, 0.95f, 0.86f, alpha));
            float second = alpha * Mathf.Clamp01((_time - 1.2f) / 0.8f);
            Draw("ERES LA MUERTE", y + 132f * unit, 24f * unit, FontStyle.Bold, new Color(0.95f, 0.80f, 0.55f, second));
            float third = alpha * Mathf.Clamp01((_time - 2.2f) / 0.8f);
            Draw(_line, y + 174f * unit, 21f * unit, FontStyle.Italic, new Color(1f, 1f, 1f, 0.92f * third));
        }

        private void Draw(string text, float y, float size, FontStyle fontStyle, Color color)
        {
            _style.fontSize = Mathf.RoundToInt(size);
            _style.fontStyle = fontStyle;
            var rect = new Rect(0f, y, Screen.width, size * 1.4f);
            float offset = Mathf.Max(1.5f, size * 0.035f);
            _style.normal.textColor = new Color(0f, 0f, 0f, 0.6f * color.a);
            GUI.Label(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), text, _style);
            _style.normal.textColor = color;
            GUI.Label(rect, text, _style);
        }
    }
}
