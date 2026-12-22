#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;

namespace GranVia.Core.DevTools
{
    /// <summary>
    /// Solo en el editor. Lo crea el grabador de vídeo (GranVia.EditorTools.GameplayRecorder) mientras graba:
    /// avisa al acabar cada fotograma, cuando la vista Game ya tiene todo pintado, HUD incluido.
    /// Está en un ensamblado de juego porque Unity no hace correr componentes de un ensamblado de editor en Play.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class RecorderFrameDriver : MonoBehaviour
    {
        /// <summary>Lo pone el grabador.</summary>
        public static Action EndOfFrame;

        private IEnumerator Start()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                EndOfFrame?.Invoke();
            }
        }
    }
}
#endif
