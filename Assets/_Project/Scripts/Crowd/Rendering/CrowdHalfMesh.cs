using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Media malla de un cuerpo partido de arriba abajo (la motosierra): la malla entera recortada por el plano que lo
    /// divide en izquierda y derecha (el que pasa por la columna, en la pose de reposo), con los mismos huesos. El cuerpo
    /// partido son dos muñecos, cada uno con su mitad (ver <see cref="CrowdRagdoll.Halve"/>).
    /// <para>Los triángulos que cruzan el plano se recortan justo en él, así que la ropa y la piel acaban rectas. El
    /// hueco se cierra con una tapa: desde cada vértice del borde hasta el punto de la columna más cercano (de la cadera
    /// a la coronilla), así que la sección, larga y con entrantes (cuello, barbilla), queda cubierta sin abanicos que se
    /// salgan. El shader la pinta como la de un miembro (<c>_CROWD_CAPS</c>): el hueso por la columna y la carne
    /// alrededor, con la franja de la ropa por fuera. Cada prenda lleva la suya, escalonadas un milímetro para
    /// que no se peleen entre ellas (ver <see cref="AddCap"/>).</para>
    /// La tinta de la Muerte se abre desde el corte (UV3.x: lo lejos que está cada vértice del plano).
    /// Las mallas se guardan por cuerpo y lado: salen hechas de la carga (ver <see cref="Prebuild"/>). Las dibujan también los cadáveres (ver
    /// <see cref="CrowdCutMesh"/>).
    /// </summary>
    internal static class CrowdHalfMesh
    {
        /// <summary>Corrimiento de la UV0.x de las tapas de un miembro (ver CrowdCutMesh).</summary>
        private const float CapOffset = 4f;

        private const float Epsilon = 1e-6f;

        private static readonly Dictionary<(Mesh, int), Mesh> Cache = new Dictionary<(Mesh, int), Mesh>();

        public static bool IsHalfMesh(Mesh mesh)
        {
            if (mesh == null)
            {
                return false;
            }

            foreach (Mesh half in Cache.Values)
            {
                if (half == mesh)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Destruye todas las medias mallas, al acabar la partida (ver <see cref="CrowdCutMesh.Clear"/>).</summary>
        public static void Clear()
        {
            foreach (Mesh half in Cache.Values)
            {
                if (half != null)
                {
                    Object.DestroyImmediate(half);
                }
            }

            Cache.Clear();
            Planes.Clear();
            Heads.Clear();
        }

        /// <param name="side">1: la mitad derecha del cuerpo; -1: la izquierda.</param>
        public static Mesh Get(Mesh source, Transform[] bones, CrowdSkeleton skeleton, Vector3 forwardInMesh, int side)
        {
            if (source == null || side == 0)
            {
                return null;
            }

            side = side > 0 ? 1 : -1;
            if (Cache.TryGetValue((source, side), out Mesh cached) && cached != null)
            {
                return cached;
            }

            CrowdCutMesh.SourceData data = CrowdCutMesh.Source(source);
            Built built = data != null ? Compute(data, new Spine(bones, skeleton), forwardInMesh, side) : null;
            return built != null ? Finish(source, data, built, side) : null;
        }

        /// <summary>Medias mallas que <see cref="Prebuild"/> hace a la vez: lo calculado ocupa mucho hasta que se crea la suya.</summary>
        private const int PrebuildBatch = 64;

        /// <summary>
        /// Hace ya las dos mitades de esos cuerpos, entre todos los núcleos. Para la carga de la partida: si no, cada silueta
        /// esperaba a que la partieran por primera vez, en mitad de la matanza.
        /// </summary>
        public static void Prebuild(List<Mesh> bodies, Transform[] bones, CrowdSkeleton skeleton, Vector3 forwardInMesh)
        {
            var spine = new Spine(bones, skeleton);
            var missing = new List<(Mesh Source, CrowdCutMesh.SourceData Data, int Side)>();
            foreach (Mesh body in bodies)
            {
                CrowdCutMesh.SourceData data = body != null ? CrowdCutMesh.Source(body) : null;
                for (int side = -1; side <= 1 && data != null; side += 2)
                {
                    if (!Cache.TryGetValue((body, side), out Mesh cached) || cached == null)
                    {
                        missing.Add((body, data, side));
                    }
                }
            }

            for (int start = 0; start < missing.Count; start += PrebuildBatch)
            {
                int first = start;
                var built = new Built[Mathf.Min(PrebuildBatch, missing.Count - first)];
                System.Threading.Tasks.Parallel.For(0, built.Length, i =>
                {
                    built[i] = Compute(missing[first + i].Data, spine, forwardInMesh, missing[first + i].Side);
                });

                for (int i = 0; i < built.Length; i++)
                {
                    if (built[i] != null)
                    {
                        Finish(missing[first + i].Source, missing[first + i].Data, built[i], missing[first + i].Side);
                    }
                }
            }
        }

        /// <summary>Los huesos de la columna, por su índice en la malla. Los mismos en todos los cuerpos; se miran en el hilo principal.</summary>
        private sealed class Spine
        {
            /// <summary>De la cadera a la cabeza.</summary>
            public readonly List<int> Chain = new List<int>();
            public readonly int BoneCount;
            public readonly int Head;
            public readonly int HeadTop;

            public Spine(Transform[] bones, CrowdSkeleton skeleton)
            {
                int IndexOf(Transform bone) => bone != null ? System.Array.IndexOf(bones, bone) : -1;
                void AddBone(Transform bone)
                {
                    int index = IndexOf(bone);
                    if (index >= 0 && !Chain.Contains(index))
                    {
                        Chain.Add(index);
                    }
                }

                BoneCount = bones.Length;
                Head = IndexOf(skeleton.Head);
                HeadTop = IndexOf(skeleton.HeadTop);
                if (skeleton.Hips == null)
                {
                    return; // Sin columna no hay mitades.
                }

                Transform chest = skeleton.Child[(int)CutJoint.Waist];
                AddBone(skeleton.Hips);
                AddBone(chest != null ? chest.parent : null);
                AddBone(chest);
                AddBone(skeleton.Neck);
                AddBone(skeleton.Head);
            }
        }

        /// <summary>La media malla aún sin crear: sale de <see cref="Compute"/>, en cualquier hilo.</summary>
        private sealed class Built
        {
            public List<Vector3> Vertices;
            public List<Vector3> Normals;
            public List<Vector4> Tangents;
            public List<Color32> Colors;
            public List<Vector4>[] Uvs;
            public BoneWeight[] Weights;
            public List<int>[] SubMeshes;
            public (Vector3 Point, Vector3 Keep, Vector3 Chest, int ChestBone) Plane;
            public (Vector3 Center, float Radius, float Height)? Head;
        }

        /// <summary>Crea la malla y la guarda (hilo principal).</summary>
        private static Mesh Finish(Mesh source, CrowdCutMesh.SourceData data, Built built, int side)
        {
            var mesh = new Mesh { name = data.Name + (side > 0 ? " (mitad derecha)" : " (mitad izquierda)"), hideFlags = HideFlags.DontSave };
            if (built.Vertices.Count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(built.Vertices);
            if (built.Normals != null) mesh.SetNormals(built.Normals);
            if (built.Tangents != null) mesh.SetTangents(built.Tangents);
            if (built.Colors != null) mesh.SetColors(built.Colors);
            for (int c = 0; c < built.Uvs.Length; c++)
            {
                if (built.Uvs[c] != null)
                {
                    mesh.SetUVs(c, built.Uvs[c]);
                }
            }

            mesh.bindposes = data.Bindposes;
            mesh.boneWeights = built.Weights;
            mesh.subMeshCount = built.SubMeshes.Length;
            for (int s = 0; s < built.SubMeshes.Length; s++)
            {
                mesh.SetTriangles(built.SubMeshes[s], s, false);
            }

            mesh.bounds = data.Bounds;
            Planes[mesh] = built.Plane;
            if (built.Head.HasValue)
            {
                Heads[mesh] = built.Head.Value;
            }

            Cache[(source, side)] = mesh;
            return mesh;
        }

        /// <summary>El corte en sí: solo cuentas sobre datos ya leídos, sin tocar objetos de Unity (vale en cualquier hilo).</summary>
        private static Built Compute(CrowdCutMesh.SourceData source, Spine rig, Vector3 forwardInMesh, int side)
        {
            BoneWeight[] weights = source.Weights;
            Matrix4x4[] bindposes = source.Bindposes;
            if (bindposes.Length != rig.BoneCount)
            {
                return null;
            }

            Vector3 BonePoint(int bone) => bindposes[bone].inverse.MultiplyPoint3x4(Vector3.zero);

            // ---- La columna, en el espacio de la malla: de la cadera a la coronilla.
            List<int> chainBones = rig.Chain;
            if (chainBones.Count < 3)
            {
                return null;
            }

            var spine = new List<Vector3>();
            var spineBone = new List<int>();
            foreach (int bone in chainBones)
            {
                spine.Add(BonePoint(bone));
                spineBone.Add(bone);
            }

            int headTop = rig.HeadTop;
            Vector3 last = spine[spine.Count - 1];
            Vector3 beforeLast = spine[spine.Count - 2];
            spine.Add(headTop >= 0 ? BonePoint(headTop) : last + (last - beforeLast) * 1.6f);
            spineBone.Add(spineBone[spineBone.Count - 1]); // La coronilla va con la cabeza.

            Vector3 up = (spine[spine.Count - 1] - spine[0]).normalized;
            Vector3 front = Vector3.ProjectOnPlane(forwardInMesh, up);
            if (up.sqrMagnitude < 0.5f || front.sqrMagnitude < 1e-8f)
            {
                return null;
            }

            front.Normalize();
            Vector3 right = Vector3.Cross(up, front);
            Vector3 keep = right * side; // Hacia la mitad que se queda.
            float height = Vector3.Distance(spine[0], spine[spine.Count - 1]);

            // Un pelo hacia la mitad que se queda: la malla es simétrica y tiene vértices justo en el medio; así ninguno cae
            // en el plano y todos los bordes del corte salen de aristas recortadas.
            Vector3 point = spine[0] + keep * (height * 2e-4f);
            for (int i = 0; i < spine.Count; i++)
            {
                spine[i] -= keep * Vector3.Dot(spine[i] - point, keep); // En el plano del corte.
            }

            // ---- La malla de origen.
            Vector3[] vertices = source.Vertices;
            Vector3[] normals = source.Normals;
            Vector4[] tangents = source.Tangents;
            Color32[] colors = source.Colors;
            bool hasNormals = normals.Length == vertices.Length;
            bool hasTangents = tangents.Length == vertices.Length;
            bool hasColors = colors.Length == vertices.Length;
            List<Vector4>[] uvs = source.Uvs;

            RangeInt skinRange = source.Skin;
            bool IsSkin(int v) => skinRange.length == 0 || (v >= skinRange.start && v < skinRange.end);
            float Distance(int v) => Vector3.Dot(vertices[v] - point, keep);

            // Los vértices repetidos por las costuras cuentan como uno (misma posición): el corte cae igual en los dos.
            int[] welded = source.Welded;

            // ---- La malla de salida.
            var outVertices = new List<Vector3>(vertices.Length);
            var outNormals = new List<Vector3>();
            var outTangents = new List<Vector4>();
            var outColors = new List<Color32>();
            var outUvs = new List<Vector4>[8];
            for (int c = 0; c < outUvs.Length; c++)
            {
                // La UV1 siempre: la llevan las tapas; la UV3 también: la distancia al corte, para la tinta.
                outUvs[c] = uvs[c] != null || c == 1 || c == 3 ? new List<Vector4>() : null;
            }

            var outWeights = new List<BoneWeight>();
            var outSkin = new List<bool>();
            var copies = new Dictionary<int, int>();
            var edgeVertices = new Dictionary<long, int>();
            var rim = new List<(int From, int To, int SubMesh)>();
            var subMeshes = new List<int>[source.Triangles.Length];

            Vector4 Uv(int channel, int v) => uvs[channel] != null ? uvs[channel][v] : Vector4.zero;

            void AddInk(float distance)
            {
                List<Vector4> ink = outUvs[3];
                ink[ink.Count - 1] = new Vector4(Mathf.Max(distance, 0f), 0f, 0f, 0f);
            }

            int Copy(int v)
            {
                if (copies.TryGetValue(v, out int index))
                {
                    return index;
                }

                index = outVertices.Count;
                copies[v] = index;
                outVertices.Add(vertices[v]);
                if (hasNormals) outNormals.Add(normals[v]);
                if (hasTangents) outTangents.Add(tangents[v]);
                if (hasColors) outColors.Add(colors[v]);
                for (int c = 0; c < outUvs.Length; c++)
                {
                    outUvs[c]?.Add(Uv(c, v));
                }

                AddInk(Distance(v));
                outWeights.Add(weights[v]);
                outSkin.Add(IsSkin(v));
                return index;
            }

            // Donde la arista cruza el plano: uno por arista, calculado siempre en el mismo orden (por posición).
            int EdgeVertex(int from, int to)
            {
                bool forward = welded[from] < welded[to] || (welded[from] == welded[to] && from < to);
                int low = forward ? from : to;
                int high = forward ? to : from;
                long key = (long)low * vertices.Length + high;
                if (edgeVertices.TryGetValue(key, out int index))
                {
                    return index;
                }

                float lowDistance = Distance(low);
                float highDistance = Distance(high);
                float t = Mathf.Clamp01(lowDistance / (lowDistance - highDistance));
                index = outVertices.Count;
                edgeVertices[key] = index;
                Vector3 position = Vector3.Lerp(vertices[low], vertices[high], t);
                outVertices.Add(position - keep * Vector3.Dot(position - point, keep)); // Justo en el plano.
                if (hasNormals) outNormals.Add(Vector3.Lerp(normals[low], normals[high], t).normalized);
                if (hasTangents) outTangents.Add(Vector4.Lerp(tangents[low], tangents[high], t));
                if (hasColors) outColors.Add(Color32.Lerp(colors[low], colors[high], t));
                for (int c = 0; c < outUvs.Length; c++)
                {
                    outUvs[c]?.Add(Vector4.Lerp(Uv(c, low), Uv(c, high), t));
                }

                AddInk(0f);
                outWeights.Add(weights[t < 0.5f ? low : high]);
                outSkin.Add(IsSkin(low) && IsSkin(high));
                return index;
            }

            System.Span<int> corners = stackalloc int[3];
            System.Span<int> polygon = stackalloc int[4];
            System.Span<bool> onCut = stackalloc bool[4];
            for (int s = 0; s < source.Triangles.Length; s++)
            {
                int[] triangles = source.Triangles[s];
                var outTriangles = new List<int>(triangles.Length / 2 + 64);
                subMeshes[s] = outTriangles;
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    corners[0] = triangles[t];
                    corners[1] = triangles[t + 1];
                    corners[2] = triangles[t + 2];
                    float d0 = Distance(corners[0]);
                    float d1 = Distance(corners[1]);
                    float d2 = Distance(corners[2]);
                    float most = Mathf.Max(d0, Mathf.Max(d1, d2));
                    float least = Mathf.Min(d0, Mathf.Min(d1, d2));
                    if (most <= Epsilon)
                    {
                        continue; // Entero en la otra mitad.
                    }

                    if (least >= -Epsilon)
                    {
                        outTriangles.Add(Copy(corners[0]));
                        outTriangles.Add(Copy(corners[1]));
                        outTriangles.Add(Copy(corners[2]));
                        continue;
                    }

                    // Cruza el plano: se queda con su parte, recta en el plano.
                    int count = 0;
                    for (int i = 0; i < 3; i++)
                    {
                        int from = corners[i];
                        int to = corners[(i + 1) % 3];
                        float fromDistance = Distance(from);
                        float toDistance = Distance(to);
                        if (fromDistance >= 0f)
                        {
                            onCut[count] = false;
                            polygon[count++] = Copy(from);
                        }

                        if ((fromDistance > 0f && toDistance < 0f) || (fromDistance < 0f && toDistance > 0f))
                        {
                            onCut[count] = true;
                            polygon[count++] = EdgeVertex(from, to);
                        }
                    }

                    for (int i = 1; i + 1 < count; i++)
                    {
                        outTriangles.Add(polygon[0]);
                        outTriangles.Add(polygon[i]);
                        outTriangles.Add(polygon[i + 1]);
                    }

                    // El tramo del borde del corte: entre los dos vértices nuevos, en el sentido del triángulo.
                    for (int i = 0; i < count; i++)
                    {
                        int next = (i + 1) % count;
                        if (onCut[i] && onCut[next])
                        {
                            rim.Add((polygon[i], polygon[next], s));
                        }
                    }
                }
            }

            AddCap(rim, spine, spineBone, keep, up, front, height, outVertices, outNormals, outTangents, outColors, outUvs,
                outWeights, outSkin, subMeshes, hasNormals, hasTangents, hasColors);

            return new Built
            {
                Vertices = outVertices,
                Normals = hasNormals ? outNormals : null,
                Tangents = hasTangents ? outTangents : null,
                Colors = hasColors ? outColors : null,
                Uvs = outUvs,
                Weights = outWeights.ToArray(),
                SubMeshes = subMeshes,
                Plane = (point, keep, spine[2], spineBone[2]),
                Head = rig.Head >= 0
                    ? HeadShape(outVertices, outWeights, outSkin, bindposes[rig.Head], rig.Head, point, keep)
                    : ((Vector3, float, float)?)null,
            };
        }

        /// <summary>La media cabeza de cada media malla, en el espacio de su hueso: una cápsula a lo largo del hueso (su eje Y).</summary>
        private static readonly Dictionary<Mesh, (Vector3 Center, float Radius, float Height)> Heads =
            new Dictionary<Mesh, (Vector3, float, float)>();

        /// <summary>Qué parte del ancho de la media cabeza es el radio: menos que entera, para que apenas salga por el corte.</summary>
        private const float HeadRound = 0.8f;

        private static (Vector3 Center, float Radius, float Height) HeadShape(List<Vector3> vertices, List<BoneWeight> weights,
            List<bool> skin, Matrix4x4 toBone, int headBone, Vector3 point, Vector3 keep)
        {
            Vector3 side = toBone.MultiplyVector(keep).normalized;
            Vector3 cut = toBone.MultiplyPoint3x4(point);
            Vector3 low = Vector3.positiveInfinity;
            Vector3 high = Vector3.negativeInfinity;
            float width = 0f;
            for (int v = 0; v < weights.Count; v++)
            {
                if (!skin[v] || weights[v].boneIndex0 != headBone || weights[v].weight0 < 0.5f)
                {
                    continue;
                }

                Vector3 p = toBone.MultiplyPoint3x4(vertices[v]);
                low = Vector3.Min(low, p);
                high = Vector3.Max(high, p);
                width = Mathf.Max(width, Vector3.Dot(p - cut, side));
            }

            if (width <= 0f)
            {
                return default;
            }

            Vector3 middle = (low + high) * 0.5f;
            float radius = width * HeadRound;
            Vector3 center = middle + side * (width - radius - Vector3.Dot(middle - cut, side)); // Por fuera, justo hasta la oreja.
            return (center, radius, high.y - low.y);
        }

        /// <summary>Cápsula que ocupa la media cabeza (ver <see cref="Heads"/>). False si no es una media malla con cabeza.</summary>
        public static bool TryGetHead(Mesh half, out Vector3 center, out float radius, out float height)
        {
            center = Vector3.zero;
            radius = height = 0f;
            if (half == null || !Heads.TryGetValue(half, out var shape) || shape.Radius <= 0f)
            {
                return false;
            }

            (center, radius, height) = shape;
            return true;
        }

        /// <summary>El plano del corte de cada media malla (en el espacio de la malla) y un punto del pecho con su hueso.</summary>
        private static readonly Dictionary<Mesh, (Vector3 Point, Vector3 Keep, Vector3 Chest, int ChestBone)> Planes =
            new Dictionary<Mesh, (Vector3, Vector3, Vector3, int)>();

        /// <summary>
        /// Dónde queda la sección de una media malla: un punto suyo a la altura del pecho y la normal hacia la mitad que
        /// falta, en el espacio de la malla, con el hueso que los mueve. False si la malla no es una media malla.
        /// </summary>
        public static bool TryGetSection(Mesh half, out Vector3 point, out Vector3 outward, out int bone)
        {
            point = outward = Vector3.zero;
            bone = -1;
            if (half == null || !Planes.TryGetValue(half, out var plane))
            {
                return false;
            }

            point = plane.Chest;
            outward = -plane.Keep;
            bone = plane.ChestBone;
            return true;
        }

        /// <summary>Lo que se mete hacia dentro cada tapa respecto a la que tiene delante, en partes del alto del tronco: algo más
        /// de un milímetro, lo justo para que no parpadeen y no se note.</summary>
        private const float LayerStep = 0.0014f;

        /// <summary>En cuántas partes se divide cada tramo de la columna: los puntos de la tapa caen siempre en una de ellas.</summary>
        private const int SpineMarks = 64;

        private struct Outline
        {
            public List<(int From, int To, int SubMesh)> Edges;
            public List<Vector2> Points;
            public Rect Bounds;
            public float Area;

            /// <summary>0: la piel; 1: una prenda con el cuerpo dentro; 2: maciza (pelo, bufanda, botones).</summary>
            public int Kind;
            public int Layer;
        }

        /// <summary>
        /// Cierra el corte, un contorno por prenda. Los que tienen la columna dentro (el tronco, la cabeza) son cuerpo: cada
        /// tramo del borde (a → b) se une con los puntos de la columna más cercanos a sus dos extremos. Los demás son macizos y se
        /// rellenan de su color sin salirse de su contorno. Donde se pisan dos, cada uno va un poco por detrás del anterior:
        /// la piel, delante; luego la ropa, de la más grande a la más pequeña, y al final lo macizo, así que un botón o un
        /// mechón asoma solo por fuera. Los del borde llevan sus huesos; los de la columna, los dos huesos del tramo en el
        /// que caen, así que la tapa se dobla con el cuerpo.
        /// </summary>
        private static void AddCap(List<(int From, int To, int SubMesh)> rim, List<Vector3> spine, List<int> spineBone,
            Vector3 keep, Vector3 up, Vector3 front, float height,
            List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents, List<Color32> colors, List<Vector4>[] uvs,
            List<BoneWeight> weights, List<bool> skin, List<int>[] subMeshes, bool hasNormals, bool hasTangents, bool hasColors)
        {
            Vector3 normal = -keep;
            Vector3 origin = spine[0];

            Vector2 Flat(Vector3 p) => new Vector2(Vector3.Dot(p - origin, front), Vector3.Dot(p - origin, up));

            // El punto de la columna más cercano a p, como marca: SpineMarks por tramo.
            int Closest(Vector3 p)
            {
                float best = float.MaxValue;
                int result = 0;
                for (int i = 0; i + 1 < spine.Count; i++)
                {
                    Vector3 a = spine[i];
                    Vector3 segment = spine[i + 1] - a;
                    float t = Mathf.Clamp01(Vector3.Dot(p - a, segment) / Mathf.Max(segment.sqrMagnitude, 1e-12f));
                    Vector3 candidate = a + segment * t;
                    float distance = (candidate - p).sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        result = i * SpineMarks + Mathf.RoundToInt(t * SpineMarks);
                    }
                }

                return result;
            }

            // Dónde está una marca de la columna, y los huesos que la mueven.
            Vector3 OnSpine(int mark, out BoneWeight bone)
            {
                int i = Mathf.Min(mark / SpineMarks, spine.Count - 2);
                float t = (mark - i * SpineMarks) / (float)SpineMarks;
                int lower = spineBone[i];
                int upper = spineBone[i + 1];
                bone = lower == upper
                    ? new BoneWeight { boneIndex0 = lower, weight0 = 1f }
                    : new BoneWeight { boneIndex0 = lower, weight0 = 1f - t, boneIndex1 = upper, weight1 = t };
                return Vector3.Lerp(spine[i], spine[i + 1], t);
            }

            // Hacia dónde queda el borde visto desde la columna, en el plano del corte (para la sección: a 1 del centro).
            Vector2 Section(Vector3 p, Vector3 center)
            {
                Vector3 offset = p - center;
                var q = new Vector2(Vector3.Dot(offset, front), Vector3.Dot(offset, up));
                return q.sqrMagnitude > 1e-12f ? q.normalized : Vector2.zero;
            }

            List<Outline> outlines = Outlines(rim, vertices, skin, uvs, Flat, spine);
            for (int o = 0; o < outlines.Count; o++)
            {
                Outline outline = outlines[o];
                for (int other = 0; other < o; other++)
                {
                    if (outlines[other].Layer >= outline.Layer && outlines[other].Bounds.Overlaps(outline.Bounds))
                    {
                        outline.Layer = outlines[other].Layer + 1;
                    }
                }

                outlines[o] = outline;
                Vector3 shift = keep * (height * LayerStep * outline.Layer);

                void Add(Vector3 position, int from, bool rimVertex, Vector2 section, float cloth, BoneWeight weight)
                {
                    vertices.Add(position + shift);
                    if (hasNormals) normals.Add(normal);
                    if (hasTangents) tangents.Add(tangents[from]);
                    if (hasColors) colors.Add(colors[from]);
                    for (int c = 0; c < uvs.Length; c++)
                    {
                        if (uvs[c] == null)
                        {
                            continue;
                        }

                        uvs[c].Add(c == 0 ? new Vector4(CapOffset + section.x, section.y, 0f, 0f)
                            : c == 1 ? new Vector4(rimVertex ? 1f : 0f, cloth, 0f, 0f)
                            : c == 3 ? Vector4.zero
                            : uvs[c][from]);
                    }

                    weights.Add(weight);
                    skin.Add(true);
                }

                if (outline.Kind == 2)
                {
                    int first = vertices.Count;
                    foreach ((int from, int _, int _) in outline.Edges)
                    {
                        Add(vertices[from], from, true, Vector2.zero, uvs[0] == null ? 0f : 1f + Mathf.Clamp01(uvs[0][from].x), weights[from]);
                    }

                    var filled = new List<int>();
                    CrowdCapShapes.Triangulate(outline.Points, filled);
                    List<int> solid = subMeshes[outline.Edges[0].SubMesh];
                    for (int i = 0; i + 2 < filled.Count; i += 3)
                    {
                        solid.Add(first + filled[i]); // Al revés que el borde, como abajo.
                        solid.Add(first + filled[i + 2]);
                        solid.Add(first + filled[i + 1]);
                    }

                    continue;
                }

                // Todas las marcas que toca este contorno, y las articulaciones. Cada tramo pasa por las que tenga en medio: si el
                // de delante y el de detrás se apoyaran en puntos distintos, al doblarse el cuerpo se abriría una rendija entre ellos.
                var marks = new SortedSet<int>();
                for (int i = 0; i < spine.Count; i++)
                {
                    marks.Add(i * SpineMarks);
                }

                foreach ((int a, int _, int _) in outline.Edges)
                {
                    marks.Add(Closest(vertices[a]));
                }

                var stops = new List<int>(marks);
                foreach ((int a, int b, int subMesh) in outline.Edges)
                {
                    // Si el borde es ropa, la tapa lleva su prenda en la UV1 (1 + su columna del atlas): el shader pinta de
                    // ese color la franja de fuera.
                    float cloth = outline.Kind == 0 || uvs[0] == null ? 0f : 1f + Mathf.Clamp01(uvs[0][a].x);
                    int stopA = stops.BinarySearch(Closest(vertices[a]));
                    int stopB = stops.BinarySearch(Closest(vertices[b]));
                    int start = vertices.Count;
                    Add(vertices[a], a, true, Section(vertices[a], OnSpine(stops[stopA], out _)), cloth, weights[a]); // start
                    Add(vertices[b], b, true, Section(vertices[b], OnSpine(stops[stopB], out _)), cloth, weights[b]); // start + 1

                    // De la columna, desde la altura de a hasta la de b: start + 2 en adelante.
                    int direction = stopB >= stopA ? 1 : -1;
                    int count = Mathf.Abs(stopB - stopA) + 1;
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 center = OnSpine(stops[stopA + i * direction], out BoneWeight bone);
                        Add(center, a, false, Vector2.zero, cloth, bone);
                    }

                    // Al revés que el borde (a → b) de los triángulos de esta mitad: la cara mira hacia la que falta.
                    List<int> triangles = subMeshes[subMesh];
                    triangles.Add(start + 2);
                    triangles.Add(start + 1);
                    triangles.Add(start);
                    for (int i = 0; i + 1 < count; i++)
                    {
                        triangles.Add(start + 2 + i);
                        triangles.Add(start + 3 + i);
                        triangles.Add(start + 1);
                    }
                }
            }
        }

        /// <summary>
        /// Encadena los tramos del borde en contornos cerrados, ordenados de delante atrás. Los que no se cierran son de
        /// láminas sin grosor (una corbata, un ribete): no tienen nada dentro que tapar.
        /// </summary>
        private static List<Outline> Outlines(List<(int From, int To, int SubMesh)> rim, List<Vector3> vertices, List<bool> skin,
            List<Vector4>[] uvs, System.Func<Vector3, Vector2> flat, List<Vector3> spine)
        {
            // Los vértices repetidos por las caras planas caen justo en el mismo sitio (ver EdgeVertex).
            var startingAt = new Dictionary<Vector3, List<int>>();
            for (int e = 0; e < rim.Count; e++)
            {
                Vector3 from = vertices[rim[e].From];
                if (from == vertices[rim[e].To])
                {
                    continue;
                }

                if (!startingAt.TryGetValue(from, out List<int> list))
                {
                    startingAt[from] = list = new List<int>(1);
                }

                list.Add(e);
            }

            var outlines = new List<Outline>();
            var used = new bool[rim.Count];
            for (int first = 0; first < rim.Count; first++)
            {
                if (used[first] || vertices[rim[first].From] == vertices[rim[first].To])
                {
                    continue;
                }

                var edges = new List<(int From, int To, int SubMesh)>();
                int current = first;
                bool closed = false;
                while (current >= 0)
                {
                    used[current] = true;
                    edges.Add(rim[current]);
                    Vector3 end = vertices[rim[current].To];
                    if (end.Equals(vertices[rim[first].From]))
                    {
                        closed = true;
                        break;
                    }

                    current = startingAt.TryGetValue(end, out List<int> next) ? next.Find(e => !used[e]) : -1;
                    current = current >= 0 && !used[current] ? current : -1;
                }

                if (!closed || edges.Count < 3)
                {
                    continue;
                }

                var points = edges.ConvertAll(edge => flat(vertices[edge.From]));
                bool hasSpine = false;
                for (int i = 0; i + 1 < spine.Count && !hasSpine; i++)
                {
                    for (int k = 0; k <= 4 && !hasSpine; k++)
                    {
                        hasSpine = CrowdCapShapes.Contains(points, flat(Vector3.Lerp(spine[i], spine[i + 1], k / 4f)));
                    }
                }

                int v = edges[0].From;
                bool isSkin = edges.TrueForAll(edge => skin[edge.From]);
                outlines.Add(new Outline
                {
                    Edges = edges,
                    Points = points,
                    Bounds = CrowdCapShapes.Bounds(points),
                    Area = Mathf.Abs(CrowdCapShapes.SignedArea(points)),
                    Kind = !hasSpine ? 2 : isSkin ? 0 : uvs[0] == null || CrowdCapShapes.HasBody(uvs[0][v].x) ? 1 : 2,
                });
            }

            outlines.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : b.Area.CompareTo(a.Area));
            return outlines;
        }
    }
}
