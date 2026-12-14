using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.EditorTools.Animation
{
    /// <summary>
    /// Reducción de polígonos de la malla VAT. Con decenas de miles de peatones en pantalla cada
    /// triángulo cuenta, pero la malla tiene que seguir pareciendo una persona al andar.
    ///
    /// 1. Suelda los vértices duplicados en las costuras de UV (misma posición y mismo hueso): la
    ///    malla VAT no usa texturas, y sin soldar quedarían aristas duras y grietas en las costuras.
    /// 2. Agrupa los vértices en una rejilla 3D. Cada grupo pasa a ser un vértice cuya posición, en
    ///    cada fotograma, es la media de sus miembros (<see cref="Result.Members"/>): con un único
    ///    representativo salían pinchos y la malla se veía rota.
    ///
    /// La clave de agrupamiento es el hueso dominante (por nombre, común a todas las mallas del
    /// personaje), así que:
    ///  - nunca se fusionan partes cercanas que se mueven distinto (la mano y el muslo, una pierna y otra),
    ///    algo que sí hace el generador de Mesh LOD de Unity y que estira la malla al animarla;
    ///  - la ropa y el cuerpo que hay debajo se fusionan, en vez de simplificarse por separado y
    ///    atravesarse (agujeros y manchas oscuras).
    /// </summary>
    public static class VatMeshSimplifier
    {
        private const float MinCellFraction = 0.0005f;
        private const float MaxCellFraction = 0.12f;
        private const int SearchIterations = 16;

        public readonly struct Result
        {
            /// <summary>Para cada vértice nuevo, los vértices originales que promedia.</summary>
            public readonly int[][] Members;
            public readonly int[] Triangles;

            public Result(int[][] members, int[] triangles)
            {
                Members = members;
                Triangles = triangles;
            }

            public int VertexCount => Members.Length;
            public int TriangleCount => Triangles.Length / 3;

            /// <summary>Posiciones de los vértices nuevos en un fotograma: media de sus miembros.</summary>
            public Vector3[] Gather(Vector3[] source)
            {
                var result = new Vector3[Members.Length];
                for (int i = 0; i < Members.Length; i++)
                {
                    Vector3 sum = Vector3.zero;
                    foreach (int member in Members[i])
                    {
                        sum += source[member];
                    }

                    result[i] = sum / Members[i].Length;
                }

                return result;
            }
        }

        /// <summary>
        /// Simplifica a lo sumo a <paramref name="targetTriangles"/> triángulos. <paramref name="clusterKeys"/>
        /// identifica el hueso dominante de cada vértice: solo se agrupan vértices con la misma clave.
        /// </summary>
        public static Result Simplify(Vector3[] positions, int[] triangles, int[] clusterKeys, int targetTriangles)
        {
            float size = SizeOf(positions);
            Result welded = Cluster(positions, triangles, clusterKeys, size * 1e-5f);
            if (welded.TriangleCount <= targetTriangles)
            {
                return welded;
            }

            // Búsqueda binaria del tamaño de celda que deja el máximo de triángulos sin pasarse.
            float low = size * MinCellFraction;
            float high = size * MaxCellFraction;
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

        private static float SizeOf(Vector3[] positions)
        {
            var bounds = new Bounds(positions.Length > 0 ? positions[0] : Vector3.zero, Vector3.zero);
            foreach (Vector3 p in positions)
            {
                bounds.Encapsulate(p);
            }

            return Mathf.Max(bounds.size.magnitude, 1e-4f);
        }

        private static Result Cluster(Vector3[] positions, int[] triangles, int[] clusterKeys, float cellSize)
        {
            var clusters = new Dictionary<(long, long, long, int), int>();
            var members = new List<List<int>>();
            var remap = new int[positions.Length];
            double inverseCellSize = 1.0 / cellSize;

            // Solo cuentan los vértices que usa algún triángulo: los de piel tapada por la ropa
            // (ya quitados) no deben entrar en la media de su grupo, o tirarían de la ropa hacia dentro.
            var used = new bool[positions.Length];
            foreach (int index in triangles)
            {
                used[index] = true;
            }

            for (int v = 0; v < positions.Length; v++)
            {
                if (!used[v])
                {
                    continue;
                }

                Vector3 p = positions[v];
                var key = ((long)Math.Floor(p.x * inverseCellSize), (long)Math.Floor(p.y * inverseCellSize),
                    (long)Math.Floor(p.z * inverseCellSize), clusterKeys[v]);
                if (!clusters.TryGetValue(key, out int cluster))
                {
                    cluster = members.Count;
                    clusters.Add(key, cluster);
                    members.Add(new List<int>());
                }

                members[cluster].Add(v);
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

            return Compact(members, newTriangles);
        }

        /// <summary>Elimina los grupos que han quedado sin triángulos y renumera.</summary>
        private static Result Compact(List<List<int>> members, List<int> triangles)
        {
            var newIndex = new int[members.Count];
            for (int i = 0; i < newIndex.Length; i++)
            {
                newIndex[i] = -1;
            }

            var used = new List<int[]>();
            var compactTriangles = new int[triangles.Count];
            for (int i = 0; i < triangles.Count; i++)
            {
                int cluster = triangles[i];
                if (newIndex[cluster] < 0)
                {
                    newIndex[cluster] = used.Count;
                    used.Add(members[cluster].ToArray());
                }

                compactTriangles[i] = newIndex[cluster];
            }

            return new Result(used.ToArray(), compactTriangles);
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
    }
}
