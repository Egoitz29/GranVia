using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Lo que comparten las tapas de los cortes (<see cref="CrowdCutMesh"/> y <see cref="CrowdHalfMesh"/>). Por un mismo corte
    /// asoman varias prendas (chaqueta, cuello, bufanda, pelo, botones), cada una con su contorno. Si todas se tapan en el mismo
    /// plano, se pelean entre ellas y parpadean. Aquí se decide cuáles son cuerpo (carne con su franja de tela) y cuáles
    /// macizas (del color de su prenda), y se rellenan estas sin salirse de su contorno.
    /// Solo cuentas, sin objetos de Unity: vale en cualquier hilo.
    /// </summary>
    internal static class CrowdCapShapes
    {
        /// <summary>Las prendas que llevan el cuerpo dentro: por su corte se ve carne. Las demás (pelo, bufanda, botones...) son macizas.</summary>
        private const int BodyZones = 1 << (int)CrowdLookZone.Skin | 1 << (int)CrowdLookZone.Torso | 1 << (int)CrowdLookZone.TorsoTrim
                                      | 1 << (int)CrowdLookZone.Shirt | 1 << (int)CrowdLookZone.Legs | 1 << (int)CrowdLookZone.Stockings;

        /// <summary>Si esa columna del atlas (0..1) es de una prenda con cuerpo dentro.</summary>
        public static bool HasBody(float atlasColumn)
        {
            int zone = Mathf.Clamp((int)(atlasColumn * CrowdLookPalette.Columns), 0, CrowdLookPalette.Columns - 1);
            return (BodyZones & (1 << zone)) != 0;
        }

        /// <summary>El doble del área con signo: positiva si el contorno gira a izquierdas.</summary>
        public static float SignedArea(List<Vector2> polygon)
        {
            float area = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                area += Cross(polygon[i], polygon[(i + 1) % polygon.Count]);
            }

            return area;
        }

        public static bool Contains(List<Vector2> polygon, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[j];
                if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>Si todo el contorno de <paramref name="inner"/> cae dentro de <paramref name="outer"/>.</summary>
        public static bool Contains(List<Vector2> outer, List<Vector2> inner)
        {
            foreach (Vector2 p in inner)
            {
                if (!Contains(outer, p))
                {
                    return false;
                }
            }

            return true;
        }

        public static Rect Bounds(List<Vector2> polygon)
        {
            Vector2 min = polygon[0];
            Vector2 max = polygon[0];
            foreach (Vector2 p in polygon)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>
        /// Rellena un contorno, aunque tenga entrantes (un mechón, media bufanda), quitándole orejas. Deja en
        /// <paramref name="triangles"/> índices del contorno, girados como él.
        /// </summary>
        public static void Triangulate(List<Vector2> polygon, List<int> triangles)
        {
            triangles.Clear();
            float turn = SignedArea(polygon) >= 0f ? 1f : -1f;
            var left = new List<int>(polygon.Count);
            for (int i = 0; i < polygon.Count; i++)
            {
                left.Add(i);
            }

            while (left.Count > 3)
            {
                int ear = -1;
                float bestTurn = float.MinValue;
                int fallback = 0;
                for (int i = 0; i < left.Count && ear < 0; i++)
                {
                    Vector2 a = polygon[left[(i + left.Count - 1) % left.Count]];
                    Vector2 b = polygon[left[i]];
                    Vector2 c = polygon[left[(i + 1) % left.Count]];
                    float corner = Cross(b - a, c - b) * turn;
                    if (corner > bestTurn)
                    {
                        bestTurn = corner;
                        fallback = i;
                    }

                    if (corner <= 0f)
                    {
                        continue;
                    }

                    bool empty = true;
                    for (int k = 0; k < left.Count && empty; k++)
                    {
                        Vector2 p = polygon[left[k]];
                        empty = p == a || p == b || p == c
                                || Cross(b - a, p - a) * turn < 0f || Cross(c - b, p - b) * turn < 0f || Cross(a - c, p - c) * turn < 0f;
                    }

                    ear = empty ? i : -1;
                }

                ear = ear >= 0 ? ear : fallback; // Un contorno que se cruza consigo mismo: lo menos malo, y siempre acaba.
                triangles.Add(left[(ear + left.Count - 1) % left.Count]);
                triangles.Add(left[ear]);
                triangles.Add(left[(ear + 1) % left.Count]);
                left.RemoveAt(ear);
            }

            triangles.AddRange(left);
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
