using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Una mancha calcada del propio cuerpo: los triángulos de la malla del muñeco que caen cerca de un punto, partidos en
    /// trocitos y recortados con forma irregular, en una malla aparte que va con los mismos huesos. Así la mancha se pega a
    /// la ropa y la piel tal como están (pliegues, hombros, costados) y se dobla con el cuerpo al caer. Facetada, como todo.
    /// Submalla 0: la rendija de la puñalada (oscura); submalla 1: la sangre de alrededor.
    /// </summary>
    internal static class SkinDecal
    {
        /// <summary>Trozos por lado al partir cada triángulo del cuerpo (6 → 36 trocitos).</summary>
        private const int Split = 6;

        /// <summary>Lo que se separa la mancha de la piel (en unidades de la malla), para que no se pelee con ella.</summary>
        private const float Lift = 0.004f;

        private sealed class Source
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public BoneWeight[] Weights;
            public int[] Triangles;
        }

        private static readonly Dictionary<Mesh, Source> Sources = new Dictionary<Mesh, Source>();
        private static readonly Dictionary<int, float> Blend = new Dictionary<int, float>();
        private static Mesh _baked;

        /// <param name="skin">El cuerpo (con su postura de ahora).</param>
        /// <param name="point">Donde entró la hoja (mundo).</param>
        /// <param name="normal">Hacia fuera del cuerpo en ese punto (mundo).</param>
        /// <param name="radius">Radio medio de la mancha (m).</param>
        /// <param name="surface">El punto de la piel más cercano a <paramref name="point"/> (mundo).</param>
        /// <returns>La malla de la mancha, o null si no se puede (malla sin leer o nada cerca).</returns>
        public static Mesh Build(SkinnedMeshRenderer skin, Vector3 point, Vector3 normal, float radius, out Vector3 surface)
        {
            surface = point;
            Mesh mesh = skin.sharedMesh;
            Source source = Load(mesh);
            if (source == null)
            {
                return null;
            }

            // La postura de ahora, en metros, con el origen y el giro del renderer (BakeMesh sin escala: ya sale en metros).
            _baked ??= new Mesh { name = "Cuerpo para la mancha" };
            skin.BakeMesh(_baked, false);
            Vector3[] posed = _baked.vertices;
            if (posed.Length != source.Vertices.Length)
            {
                return null;
            }

            Quaternion toLocal = Quaternion.Inverse(skin.transform.rotation);
            Vector3 center = toLocal * (point - skin.transform.position);
            Vector3 up = (toLocal * normal).normalized;
            Vector3 across = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            across = Quaternion.AngleAxis(Random.Range(0f, 180f), up) * across; // La rendija, girada al azar.
            Vector3 along = Vector3.Cross(up, across);
            Vector3 down = toLocal * Vector3.down;
            var down2 = new Vector2(Vector3.Dot(down, across), Vector3.Dot(down, along));
            down2 = down2.sqrMagnitude > 1e-4f ? down2.normalized : Vector2.zero;

            // Borde irregular: un radio por cada décimo de vuelta, y más largo hacia abajo (se escurre).
            var edge = new float[10];
            for (int i = 0; i < edge.Length; i++)
            {
                edge[i] = radius * Random.Range(0.7f, 1.15f);
            }

            var vertices = new List<Vector3>();
            var weights = new List<BoneWeight>();
            var slit = new List<int>();
            var stain = new List<int>();
            float closest = float.MaxValue;
            float reach = radius * 2.2f;
            int[] tris = source.Triangles;
            var bary = new Vector3[3];
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                Vector3 pa = posed[a], pb = posed[b], pc = posed[c];
                Vector3 middle = (pa + pb + pc) / 3f;
                if ((middle - center).sqrMagnitude > reach * reach)
                {
                    continue;
                }

                Vector3 face = Vector3.Cross(pb - pa, pc - pa);
                if (face.sqrMagnitude < 1e-12f || Vector3.Dot(face.normalized, up) < 0.15f)
                {
                    continue; // De espaldas: el otro lado del brazo o del cuerpo.
                }

                for (int i = 0; i < Split; i++)
                {
                    for (int j = 0; j < Split - i; j++)
                    {
                        // Dos trocitos por celda (el segundo no existe en la diagonal).
                        for (int flip = 0; flip < (j < Split - i - 1 ? 2 : 1); flip++)
                        {
                            if (flip == 0)
                            {
                                bary[0] = Bary(i, j);
                                bary[1] = Bary(i + 1, j);
                                bary[2] = Bary(i, j + 1);
                            }
                            else
                            {
                                bary[0] = Bary(i + 1, j);
                                bary[1] = Bary(i + 1, j + 1);
                                bary[2] = Bary(i, j + 1);
                            }

                            Vector3 k = (bary[0] + bary[1] + bary[2]) / 3f;
                            Vector3 piece = pa * k.x + pb * k.y + pc * k.z - center;
                            float height = Vector3.Dot(piece, up);
                            if (Mathf.Abs(height) > radius)
                            {
                                continue;
                            }

                            var flat = new Vector2(Vector3.Dot(piece, across), Vector3.Dot(piece, along));
                            float distance = flat.magnitude;
                            float angle = Mathf.Repeat(Mathf.Atan2(flat.y, flat.x) / (2f * Mathf.PI), 1f) * edge.Length;
                            int e0 = (int)angle % edge.Length;
                            float limit = Mathf.Lerp(edge[e0], edge[(e0 + 1) % edge.Length], angle - Mathf.Floor(angle));
                            if (distance > 1e-4f && down2 != Vector2.zero)
                            {
                                float drip = Mathf.Max(0f, Vector2.Dot(flat / distance, down2));
                                limit *= 1f + 0.9f * drip * drip;
                            }

                            if (distance > limit)
                            {
                                continue;
                            }

                            float slitX = flat.x / (radius * 0.42f), slitY = flat.y / (radius * 0.13f);
                            List<int> into = slitX * slitX + slitY * slitY < 1f ? slit : stain;
                            if (distance < closest)
                            {
                                closest = distance;
                                surface = skin.transform.position + skin.transform.rotation * (piece + center);
                            }

                            int first = vertices.Count;
                            for (int v = 0; v < 3; v++)
                            {
                                Vector3 w = bary[v];
                                Vector3 normalHere = (source.Normals[a] * w.x + source.Normals[b] * w.y + source.Normals[c] * w.z).normalized;
                                vertices.Add(source.Vertices[a] * w.x + source.Vertices[b] * w.y + source.Vertices[c] * w.z + normalHere * (into == slit ? Lift * 1.5f : Lift));
                                weights.Add(Mix(source.Weights[a], source.Weights[b], source.Weights[c], w));
                                into.Add(first + v);
                            }
                        }
                    }
                }
            }

            if (stain.Count + slit.Count == 0)
            {
                return null;
            }

            var decal = new Mesh { name = "Mancha de la puñalada", subMeshCount = 2 };
            decal.SetVertices(vertices);
            decal.boneWeights = weights.ToArray();
            decal.bindposes = mesh.bindposes;
            decal.SetTriangles(slit, 0);
            decal.SetTriangles(stain, 1);
            decal.RecalculateNormals(); // Cada trocito con sus vértices: caras planas.
            decal.RecalculateBounds();
            return decal;
        }

        /// <summary>
        /// Por dónde entra una hoja en el cuerpo tal como está ahora: el primer triángulo de la malla que cruza el rayo.
        /// </summary>
        /// <param name="bone">El hueso que más manda en ese punto.</param>
        public static bool Raycast(SkinnedMeshRenderer skin, Vector3 origin, Vector3 direction, ref float distance, out Vector3 point, out Vector3 normal, out Transform bone)
        {
            point = normal = default;
            bone = null;
            Source source = Load(skin.sharedMesh);
            if (source == null)
            {
                return false;
            }

            _baked ??= new Mesh { name = "Cuerpo para la mancha" };
            skin.BakeMesh(_baked, false);
            Vector3[] posed = _baked.vertices;
            if (posed.Length != source.Vertices.Length)
            {
                return false;
            }

            Quaternion toLocal = Quaternion.Inverse(skin.transform.rotation);
            Vector3 from = toLocal * (origin - skin.transform.position);
            Vector3 ray = (toLocal * direction).normalized;
            int[] tris = source.Triangles;
            int nearest = -1;
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = posed[tris[t]], ab = posed[tris[t + 1]] - a, ac = posed[tris[t + 2]] - a;
                Vector3 p = Vector3.Cross(ray, ac);
                float det = Vector3.Dot(ab, p);
                if (Mathf.Abs(det) < 1e-9f)
                {
                    continue;
                }

                Vector3 s = from - a;
                float u = Vector3.Dot(s, p) / det;
                Vector3 q = Vector3.Cross(s, ab);
                float v = Vector3.Dot(ray, q) / det;
                float along = Vector3.Dot(ac, q) / det;
                if (u < 0f || v < 0f || u + v > 1f || along < 0f || along >= distance)
                {
                    continue;
                }

                distance = along;
                nearest = t;
                normal = Vector3.Cross(ab, ac);
            }

            if (nearest < 0)
            {
                return false;
            }

            point = origin + direction.normalized * distance;
            normal = (skin.transform.rotation * normal).normalized;
            if (Vector3.Dot(normal, direction) > 0f)
            {
                normal = -normal;
            }

            int index = source.Weights[tris[nearest]].boneIndex0;
            Transform[] bones = skin.bones;
            bone = index < bones.Length ? bones[index] : null;
            return bone != null;
        }

        /// <summary>Punto (i, j) de la rejilla del triángulo, en coordenadas baricéntricas.</summary>
        private static Vector3 Bary(int i, int j)
        {
            float u = (float)i / Split, v = (float)j / Split;
            return new Vector3(1f - u - v, u, v);
        }

        /// <summary>Los huesos de los tres vértices, mezclados y recortados a los cuatro que más pesan.</summary>
        private static BoneWeight Mix(BoneWeight a, BoneWeight b, BoneWeight c, Vector3 w)
        {
            Blend.Clear();
            Add(a, w.x);
            Add(b, w.y);
            Add(c, w.z);
            var best = new (int bone, float weight)[4];
            foreach (KeyValuePair<int, float> pair in Blend)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (pair.Value > best[i].weight)
                    {
                        for (int k = 3; k > i; k--)
                        {
                            best[k] = best[k - 1];
                        }

                        best[i] = (pair.Key, pair.Value);
                        break;
                    }
                }
            }

            float total = Mathf.Max(best[0].weight + best[1].weight + best[2].weight + best[3].weight, 1e-6f);
            return new BoneWeight
            {
                boneIndex0 = best[0].bone, weight0 = best[0].weight / total,
                boneIndex1 = best[1].bone, weight1 = best[1].weight / total,
                boneIndex2 = best[2].bone, weight2 = best[2].weight / total,
                boneIndex3 = best[3].bone, weight3 = best[3].weight / total,
            };
        }

        private static void Add(BoneWeight weight, float share)
        {
            AddOne(weight.boneIndex0, weight.weight0 * share);
            AddOne(weight.boneIndex1, weight.weight1 * share);
            AddOne(weight.boneIndex2, weight.weight2 * share);
            AddOne(weight.boneIndex3, weight.weight3 * share);
        }

        private static void AddOne(int bone, float weight)
        {
            if (weight > 0f)
            {
                Blend[bone] = Blend.TryGetValue(bone, out float before) ? before + weight : weight;
            }
        }

        /// <summary>Lo que hace falta de la malla del cuerpo, leído una vez por malla.</summary>
        private static Source Load(Mesh mesh)
        {
            if (mesh == null)
            {
                return null;
            }

            if (Sources.TryGetValue(mesh, out Source source))
            {
                return source;
            }

            if (Sources.Count > 48)
            {
                Sources.Clear(); // Las de los cuerpos cortados o en trozos se crean al momento: que no se acumulen.
            }

            source = null;
            if (mesh.isReadable)
            {
                BoneWeight[] weights = mesh.boneWeights;
                Vector3[] normals = mesh.normals;
                if (weights.Length == mesh.vertexCount && normals.Length == mesh.vertexCount)
                {
                    source = new Source { Vertices = mesh.vertices, Normals = normals, Weights = weights, Triangles = mesh.triangles };
                }
            }

            Sources[mesh] = source;
            return source;
        }
    }
}
