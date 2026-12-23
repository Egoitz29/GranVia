using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Contador de FPS arriba, en el centro. Se enciende y se apaga en los ajustes (<see cref="GameSettings.ShowFps"/>; tecla O en
    /// las versiones de prueba). Muestra los FPS medios del último medio segundo; en las de prueba, también el tiempo de
    /// frame y el peor frame del intervalo.
    /// </summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        private const float Interval = 0.5f;

        private bool _visible;
        private float _elapsed;
        private int _frames;
        private float _worst;
        private string _text = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<FpsCounter>() == null)
            {
                var go = new GameObject(nameof(FpsCounter));
                DontDestroyOnLoad(go);
                go.AddComponent<FpsCounter>();
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (GameInput.DevKeys && keyboard != null && keyboard.oKey.wasPressedThisFrame)
            {
                GameSettings.ShowFps = !GameSettings.ShowFps;
            }

            if (_visible != GameSettings.ShowFps)
            {
                _visible = GameSettings.ShowFps;
                _elapsed = 0f;
                _frames = 0;
                _worst = 0f;
                _text = "-- FPS";
            }

            if (!_visible)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _elapsed += dt;
            _frames++;
            _worst = Mathf.Max(_worst, dt);
            if (_elapsed >= Interval)
            {
                float fps = _frames / _elapsed;
                _text = GameInput.DevKeys
                    ? $"{fps:0} FPS   {_elapsed / _frames * 1000f:0.0} ms   {Loc.T("peor", "worst")} {_worst * 1000f:0.0} ms"
                    : $"{fps:0} FPS";
                _elapsed = 0f;
                _frames = 0;
                _worst = 0f;
            }
        }

        private void OnGUI()
        {
            GUI.depth = -30; // Por encima también del menú de pausa: al encenderlo en los ajustes se ve ya.
            if (!_visible || Event.current.type != EventType.Repaint)
            {
                return;
            }

            float u = HudPainter.Unit;
            HudPainter.Text(new Rect(0f, 10f * u, Screen.width, 26f * u), _text, 19f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, 0.85f));
        }
    }
}
