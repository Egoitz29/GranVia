using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Las piezas de un FBX de Resources, listas para que <see cref="PrestigeStage"/> las pinte una a una sin sacarlas a la escena. Se quedan
    /// separadas porque el menú mueve cada una por su cuenta (y porque en la compilación las mallas de las armas no se pueden leer para juntarlas).
    /// </summary>
    internal sealed class PrestigeModel
    {
        internal sealed class Piece
        {
            public string Name;
            public Mesh Mesh;
            public Matrix4x4 Place; // De la malla al modelo.
            public Vector3 Pivot; // El origen de la pieza, en el modelo: sobre él gira.
            public Vector3 Center; // El centro de lo que ocupa, en el modelo.
            public int[] Tones; // El color de cada submalla (PrestigeStage.ToneOf).
            public bool[] Empty; // Las submallas sin ninguna cara: el material está puesto, pero no lo usa nadie.
        }

        public Piece[] Pieces { get; private set; }

        /// <summary>
        /// Las piezas de Resources/<paramref name="path"/> que pasen por <paramref name="keep"/>. El color de cada submalla sale del nombre de su
        /// material, con <paramref name="toneOf"/>.
        /// </summary>
        public static PrestigeModel Load(string path, Predicate<string> keep, Func<string, int> toneOf)
        {
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogError($"{nameof(PrestigeModel)}: falta Resources/{path}.fbx.");
                return new PrestigeModel { Pieces = Array.Empty<Piece>() };
            }

            var pieces = new List<Piece>();
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null || (keep != null && !keep(renderer.name)))
                {
                    continue;
                }

                Matrix4x4 place = renderer.transform.localToWorldMatrix; // Con su raíz: un FBX de una sola malla la lleva en ella, girada.
                var empty = new bool[filter.sharedMesh.subMeshCount];
                for (int i = 0; i < empty.Length; i++)
                {
                    empty[i] = filter.sharedMesh.GetIndexCount(i) == 0;
                }

                pieces.Add(new Piece
                {
                    Name = renderer.name,
                    Mesh = filter.sharedMesh,
                    Place = place,
                    Pivot = place.MultiplyPoint3x4(Vector3.zero),
                    Center = place.MultiplyPoint3x4(filter.sharedMesh.bounds.center),
                    Empty = empty,
                    Tones = Array.ConvertAll(renderer.sharedMaterials, material => toneOf(material != null ? material.name : "Steel")),
                });
            }

            return new PrestigeModel { Pieces = pieces.ToArray() };
        }
    }
}
