using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Crowd
{
    /// <summary>
    /// Un cuerpo desmembrado ya quieto en el suelo, sin física ni huesos: las copias fijas de su malla, los huesos que
    /// asoman por los cortes y lo que llevaba puesto (ver <see cref="CrowdRagdoll.Petrify"/>). Así su ragdoll vuelve al
    /// pool: antes un partido por la guadaña se quedaba el suyo para siempre y, en una partida larga, había cientos.
    /// Es dueño de las mallas y los materiales que lleva: al destruirse, los destruye.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrowdCorpse : MonoBehaviour
    {
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<ShadowCastingMode> _shadowModes = new List<ShadowCastingMode>();
        private bool _shadowless;

        /// <summary>Dónde quedó la cadera: para medir la distancia a la cámara.</summary>
        public Vector3 Center { get; set; }

        /// <summary>Malla o material que es solo suyo: se destruye con él.</summary>
        public void Own(Object asset)
        {
            if (asset != null)
            {
                _owned.Add(asset);
            }
        }

        public void AddRenderer(Renderer piece)
        {
            if (piece == null)
            {
                return;
            }

            _renderers.Add(piece);
            _shadowModes.Add(piece.shadowCastingMode);
            if (_shadowless)
            {
                piece.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>Lejos de la cámara, sin sombra (como los cuerpos quietos, ver <see cref="CrowdRagdoll.HideShadowsFar"/>).</summary>
        public void HideShadows(bool hide)
        {
            if (hide == _shadowless)
            {
                return;
            }

            _shadowless = hide;
            for (int i = 0; i < _renderers.Count; i++)
            {
                if (_renderers[i] != null)
                {
                    _renderers[i].shadowCastingMode = hide ? ShadowCastingMode.Off : _shadowModes[i];
                }
            }
        }

        private void OnDestroy()
        {
            foreach (Object asset in _owned)
            {
                if (asset != null)
                {
                    Destroy(asset);
                }
            }

            _owned.Clear();
        }
    }
}
