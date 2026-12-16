using GranVia.Crowd;
using GranVia.Gameplay.Upgrades.Tree;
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
            float u = HudPainter.Unit;
            float black = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_time - 0.3f) / 2.2f));
            float alpha = Mathf.Min(Mathf.Clamp01(_time / 1.2f), Mathf.Clamp01((Duration - _time) / 1.5f));
            float second = alpha * Mathf.Clamp01((_time - 1.2f) / 0.8f);
            float third = alpha * Mathf.Clamp01((_time - 2.2f) / 0.8f);
            float middle = 0.5f * Screen.width;
            float y = Screen.height * 0.24f;
            float grow = 1f + 0.05f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_time / 3f))); // El título se asienta despacio.
            float titleWidth = HudPainter.Measure("GRAN VÍA", 112f, FontStyle.Bold).x;

            if (HudPainter.Begin())
            {
                // La calle sale de la tinta, no del negro.
                HudPainter.Fill(new Rect(0f, 0f, Screen.width, Screen.height), HudPainter.WithAlpha(HudPainter.Ink, black));
                var center = new Vector2(middle, y + 120f * u);
                HudPainter.Glow(center, new Vector2(titleWidth * 2.2f + 300f * u, 620f * u), HudPainter.WithAlpha(HudPainter.Ink, 0.75f * alpha));
                HudPainter.Glow(new Vector2(middle, y + 226f * u), new Vector2(titleWidth * 1.6f + 200f * u, 140f * u), HudPainter.WithAlpha(HudPainter.Ink, 0.45f * third));
                HudPainter.Sprite(TreeSprite.RuneRing, new Vector2(middle, y + 70f * u), 520f * u * grow, HudPainter.WithAlpha(HudPainter.Bone, 0.12f * alpha), _time * 3f);
                HudPainter.Sprite(TreeSprite.RuneRing, new Vector2(middle, y + 70f * u), 430f * u * grow, HudPainter.WithAlpha(HudPainter.Bone, 0.07f * alpha), -_time * 5f);
                HudPainter.Ornament(new Vector2(middle, y + 150f * u), 230f * u, HudPainter.WithAlpha(HudPainter.Gold, 0.55f * second));
                HudPainter.End();
            }

            Matrix4x4 straight = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(grow, grow), new Vector2(middle, y + 70f * u));
            HudPainter.Text(new Rect(0f, y, Screen.width, 140f * u), "GRAN VÍA", 112f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.BoneWarm, alpha), FontStyle.Bold, 1.4f);
            GUI.matrix = straight;
            HudPainter.Text(new Rect(0f, y + 164f * u, Screen.width, 36f * u), GameFonts.Spaced("ERES LA MUERTE"), 27f, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Gold, second), FontStyle.Bold);
            HudPainter.Text(new Rect(0f, y + 214f * u, Screen.width, 32f * u), _line, 24f, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, 0.95f * third), FontStyle.Italic);
        }
    }
}
