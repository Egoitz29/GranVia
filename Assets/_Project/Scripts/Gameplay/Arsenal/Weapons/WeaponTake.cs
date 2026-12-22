using System;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Una toma de un arma hecha en Blender, fotograma a fotograma: lo que se mueve cada pieza desde su reposo, que es como
    /// queda en el último. No se edita aquí: la escribe Tools/Blender/tomas_&lt;arma&gt;.py (exportar) en
    /// Resources/Arsenal/&lt;Arma&gt;/&lt;Arma&gt;&lt;Toma&gt;.asset. La reproduce <see cref="WeaponTakes"/>.
    /// </summary>
    public sealed class WeaponTake : ScriptableObject
    {
        /// <summary>Un instante con nombre (los marcadores del .blend): cuándo suena o pasa algo.</summary>
        [Serializable]
        public struct Moment
        {
            public string name;
            public float time;
        }

        /// <summary>
        /// El movimiento de una pieza: gira <see cref="turns"/> alrededor del origen y se desplaza <see cref="moves"/>. Sin
        /// <see cref="parent"/>, en el espacio en el que está colocada; con él, respecto a esa otra pieza y en los ejes del arma
        /// en reposo (sin <see cref="moves"/>, solo gira en su articulación). Vacíos: no se mueve.
        /// </summary>
        [Serializable]
        public sealed class Track
        {
            public string part;
            public string parent;
            public Quaternion[] turns;
            public Vector3[] moves;
        }

        [Min(1f)] public float sampleRate = 60f;
        public Moment[] moments = Array.Empty<Moment>();
        public Track[] tracks = Array.Empty<Track>();
    }
}
