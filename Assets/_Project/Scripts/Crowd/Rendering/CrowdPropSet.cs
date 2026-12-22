using System;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Los objetos que lleva la gente en las acciones (<see cref="CrowdAction"/>): móviles, cafés, bolsas, guitarras...
    /// Se dibujan con el peatón, como una malla más suya: su sitio en cada fotograma va en la textura de huesos, en unas
    /// columnas de más (ver CrowdCameoBaker), así que siguen a la mano sin que nadie los mueva.
    /// Lo genera Tools > Gran Vía > Preparar las acciones de la gente.
    /// </summary>
    public sealed class CrowdPropSet : ScriptableObject
    {
        /// <summary>Un objeto suelto, para cuando se le cae: sus modelos y si está en el suelo (la funda, la peana).</summary>
        [Serializable]
        public sealed class Piece
        {
            public string name;
            public Mesh[] models;
            public bool grounded;
        }

        /// <summary>Dónde está un objeto en cada fotograma de una acción, respecto a los pies del peatón.</summary>
        [Serializable]
        public sealed class Track
        {
            public int action;
            public int piece;
            public Matrix4x4[] frames;
        }

        [SerializeField] private Material material;
        [SerializeField] private Texture2D colors;

        [Tooltip("Mallas con todo lo que se lleva a la vez en una acción; una por modelo.")]
        [SerializeField] private Mesh[] held = new Mesh[0];

        [Tooltip("Por acción, su primera malla y cuántas hay (0 = no lleva nada).")]
        [SerializeField] private Vector2Int[] ranges = new Vector2Int[0];
        [SerializeField] private Piece[] pieces = new Piece[0];
        [SerializeField] private Track[] tracks = new Track[0];

        public Material Material => material;
        public Texture2D Colors => colors;
        public Mesh[] Held => held;
        public Piece[] Pieces => pieces;
        public Track[] Tracks => tracks;
        public bool IsValid => material != null && ranges.Length == CrowdActionTable.Count;

        /// <summary>Las mallas de una acción (contando desde <see cref="CrowdActionTable.First"/>): la primera y cuántas.</summary>
        public Vector2Int Range(int action) => ranges[action];

#if UNITY_EDITOR
        public void EditorAssign(Material propMaterial, Texture2D palette, Mesh[] heldMeshes, Vector2Int[] actionRanges, Piece[] loose, Track[] motion)
        {
            material = propMaterial;
            colors = palette;
            held = heldMeshes;
            ranges = actionRanges;
            pieces = loose;
            tracks = motion;
        }
#endif
    }
}
