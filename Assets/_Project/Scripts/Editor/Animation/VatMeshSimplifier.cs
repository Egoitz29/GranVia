using System.Collections.Generic;
using UnityEngine;

namespace GranVia.EditorTools.Animation
{
    /// <summary>
    /// Reducción de polígonos por agrupamiento de vértices (vertex clustering): los vértices que
    /// caen en la misma celda de una rejilla 3D se fusionan en uno representativo. Es simple,
    /// robusta y encaja con el estilo low-poly; con decenas de miles de peatones en pantalla
    /// cada triángulo cuenta.
    ///
    /// La clave de agrupamiento incluye el hueso dominante de cada vértice, para no fusionar
    /// partes cercanas que se mueven distinto (p. ej. la mano y el muslo) y deformarían la animación.
    /// </summary>
    public static class VatMeshSimplifier
    {
        private const float MinCellSize = 0.002f;
        private const float MaxCellSize = 0.3f;
        private const int SearchIterations = 14;

        public readonly struct Result
        {
            /// <summary>Para cada vértice nuevo, el índice del vértice original que lo representa.</summary>
            public readonly int[] RepresentativeVertices;
            public readonly int[] Triangles;

            public Result(int[] representativeVertices, int[] triangles)
            {
                RepresentativeVertices = representativeVertices;
                Triangles = triangles;
            }

            public int TriangleCount => Triangles.Length / 3;
        }

        /// <summary>
        /// Busca el tamaño de celda que deja el máximo de triángulos sin superar <paramref name="targetTriangles"/>.
        /// </summary>
        public static Result Simplify(Vector3[] positions, int[] triangles, int[] clusterKeys, int targetTriangles)
        {
            if (triangles.Length / 3 <= targetTriangles)
            {
                return Identity(positions.Length, triangles);
            }

            float low = MinCellSize;
            float high = MaxCellSize;
            Result best = Cluster(positions, triangles, clusterKeys, high);

            for (int i = 0; i < SearchIterations; i++)
            {
                float cellSize = 0.5f * (low + high);
                Result candidate = Cluster(positions, triangles, clusterKeys, cellSize);
                if (candidate.TriangleCount > targetTriangles)
                {
                    low = cellSize;
                }
                else
                {
                    best = candidate;
                    high = cellSize;
                }
            }

            return best;
        }

        private static Result Cluster(Vector3[] positions, int[] triangles, int[] clusterKeys, float cellSize)
        {
            var clusters = new Dictionary<(int, int, int, int), int>();
            var representatives = new List<int>();
            var remap = new int[positions.Length];
            float inverseCellSize = 1f / cellSize;

            for (int v = 0; v < positions.Length; v++)
            {
                Vector3 p = positions[v] * inverseCellSize;
                var key = (Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), Mathf.FloorToInt(p.z), clusterKeys[v]);
                if (!clusters.TryGetValue(key, out int cluster))
                {
                    cluster = representatives.Count;
                    clusters.Add(key, cluster);
                    representatives.Add(v);
                }

                remap[v] = cluster;
            }

            var newTriangles = new List<int>(triangles.Length);
            var seen = new HashSet<(int, int, int)>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = remap[triangles[t]];
                int b = remap[triangles[t + 1]];
                int c = remap[triangles[t + 2]];
                if (a == b || b == c || a == c)
                {
                    continue; // Triángulo degenerado tras la fusión.
                }

                if (!seen.Add(CanonicalOrder(a, b, c)))
                {
                    continue; // Duplicado con el mismo sentido de giro.
                }

                newTriangles.Add(a);
                newTriangles.Add(b);
                newTriangles.Add(c);
            }

            return Compact(representatives, newTriangles);
        }

        /// <summary>Elimina vértices que han quedado sin triángulos.</summary>
        private static Result Compact(List<int> representatives, List<int> triangles)
        {
            var newIndex = new int[representatives.Count];
            for (int i = 0; i < newIndex.Length; i++)
            {
                newIndex[i] = -1;
            }

            var usedRepresentatives = new List<int>();
            var compactTriangles = new int[triangles.Count];
            for (int i = 0; i < triangles.Count; i++)
            {
                int cluster = triangles[i];
                if (newIndex[cluster] < 0)
                {
                    newIndex[cluster] = usedRepresentatives.Count;
                    usedRepresentatives.Add(representatives[cluster]);
                }

                compactTriangles[i] = newIndex[cluster];
            }

            return new Result(usedRepresentatives.ToArray(), compactTriangles);
        }

        /// <summary>Rota el triángulo para empezar por el índice menor, conservando el sentido de giro.</summary>
        private static (int, int, int) CanonicalOrder(int a, int b, int c)
        {
            if (a <= b && a <= c)
            {
                return (a, b, c);
            }

            return b <= c ? (b, c, a) : (c, a, b);
        }

        private static Result Identity(int vertexCount, int[] triangles)
        {
            var representatives = new int[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                representatives[i] = i;
            }

            return new Result(representatives, (int[])triangles.Clone());
        }
    }
}
