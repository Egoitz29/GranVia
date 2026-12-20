#if UNITY_EDITOR
using System;
using UnityEngine;

namespace GranVia.Core.DevTools
{
    /// <summary>
    /// Solo en el editor. Lo pone el grabador de vídeo junto al AudioListener mientras graba: copia la mezcla
    /// final del sonido (sin tocarla) para añadirla al vídeo. Se llama desde el hilo de audio.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class RecorderAudioTap : MonoBehaviour
    {
        /// <summary>Lo pone el grabador.</summary>
        public static Action<float[], int> Audio;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            Audio?.Invoke(data, channels);
        }
    }
}
#endif
