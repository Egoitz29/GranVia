using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Va junto al AudioListener y evita que la mezcla final se recorte cuando suena todo a la vez. Por debajo de
    /// <see cref="Threshold"/> no toca nada; por encima baja el volumen del conjunto lo justo para no pasar de <see cref="Ceiling"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MixLimiter : MonoBehaviour
    {
        private const float Threshold = 0.8f;
        private const float Ceiling = 0.99f;

        /// <summary>Lo que tarda en soltar después de un golpe. Más corto, raspa; más largo, el fondo se hunde.</summary>
        private const float ReleaseSeconds = 0.08f;

        /// <summary>Tope para una muestra rota: sin él, un infinito dejaría la mezcla muda para siempre.</summary>
        private const float Broken = 1000f;

        // Solo los usa el hilo de audio, menos _release, que se calcula antes de empezar.
        private float _release;
        private float _level;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            // Cada escena trae su AudioListener.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Attach();

        private static void Attach()
        {
            AudioListener listener = FindAnyObjectByType<AudioListener>();
            if (listener != null && listener.GetComponent<MixLimiter>() == null)
            {
                listener.gameObject.AddComponent<MixLimiter>();
            }
        }

        private void Awake()
        {
            _release = Mathf.Exp(-1f / (ReleaseSeconds * Mathf.Max(AudioSettings.outputSampleRate, 8000)));
        }

        /// <summary>Hilo de audio: aquí no se puede leer nada de Unity ni reservar memoria.</summary>
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float level = _level;
            for (int i = 0; i + channels <= data.Length; i += channels)
            {
                float peak = 0f;
                for (int c = 0; c < channels; c++)
                {
                    float size = Math.Abs(data[i + c]);
                    if (size > peak)
                    {
                        peak = size;
                    }
                }

                // Sube de golpe, para que ningún pico se escape, y baja poco a poco.
                level = Math.Max(Math.Min(peak, Broken), level * _release);
                if (level <= Threshold)
                {
                    level = 0f;
                    continue;
                }

                // El mismo factor en todos los canales, para no mover el sonido de sitio.
                float gain = Soften(level) / level;
                for (int c = 0; c < channels; c++)
                {
                    data[i + c] *= gain;
                }
            }

            _level = level;
        }

        /// <summary>Sale del umbral sin escalón y se acerca al techo sin pasarlo.</summary>
        private static float Soften(float level)
        {
            const float room = Ceiling - Threshold;
            return Threshold + room * (1f - (float)Math.Exp((Threshold - level) / room));
        }
    }
}
