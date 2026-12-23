using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Rayos contra la malla de un muñeco tal como está ahora, no contra sus colliders: por dónde entra de verdad la hoja
    /// del <see cref="Knife"/>.
    /// </summary>
    internal static class SkinRaycast
    {
        private sealed class Source
        {
            public int VertexCount;
            public BoneWeight[] Weights;
            public int[] Triangles;
        }

        private static readonly Dictionary<Mesh, Source> Sources = new Dictionary<Mesh, Source>();
        private static Mesh _baked;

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

            // La postura de ahora, en metros, con el origen y el giro del renderer (BakeMesh sin escala: ya sale en metros).
            _baked ??= new Mesh { name = "Cuerpo para el rayo" };
            skin.BakeMesh(_baked, false);
            Vector3[] posed = _baked.vertices;
            if (posed.Length != source.VertexCount)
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
                if (weights.Length == mesh.vertexCount)
                {
                    source = new Source { VertexCount = mesh.vertexCount, Weights = weights, Triangles = mesh.triangles };
                }
            }

            Sources[mesh] = source;
            return source;
        }
    }
}
