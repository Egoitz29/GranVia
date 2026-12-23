using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Contador de FPS en la esquina superior izquierda. Se enciende y se apaga con la tecla O.
    /// Muestra los FPS medios del último medio segundo, el tiempo de frame y el peor frame del intervalo.
    /// </summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        private const float Interval = 0.5f;

        private bool _visible;
        private float _elapsed;
        private int _frames;
        private float _worst;
        private string _text = string.Empty;
        private GUIStyle _style;
        private GUIStyle _shadow;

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
                _visible = !_visible;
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
                float ms = _elapsed / _frames * 1000f;
                _text = $"{fps:0} FPS  {ms:0.0} ms  (peor {_worst * 1000f:0.0} ms)";
                _elapsed = 0f;
                _frames = 0;
                _worst = 0f;
            }
        }

        private void OnGUI()
        {
            if (!_visible)
            {
                return;
            }

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 50), fontStyle = FontStyle.Bold };
                _shadow = new GUIStyle(_style);
                _style.normal.textColor = Color.white;
                _shadow.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
            }

            var rect = new Rect(12f, 10f, 600f, _style.fontSize * 2f);
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), _text, _shadow);
            GUI.Label(rect, _text, _style);
        }
    }
}
