using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace GranVia.EditorTools
{
    /// <summary>
    /// La mano y las armas de la Muerte llevan contorno de tinta (casco invertido de GranVia/City/Prop). En las aristas
    /// vivas los vértices están partidos y, inflados cada uno por su normal, el casco se abriría en grietas. Aquí se
    /// guarda en la tangente la normal suavizada por posición (w = 2, la marca que mira el shader): el casco se infla
    /// con ella y queda cerrado. Las mallas con piel también la mueven, porque Unity deforma las tangentes.
    /// Solo para los modelos de Resources/DeathArm y Resources/Arsenal (Tools/Blender/create_death_arm.py y
    /// create_arsenal.py); el resto de la paleta (EstiloModelImporter) no lleva contorno.
    /// </summary>
    internal sealed class ContornoModelImporter : AssetPostprocessor
    {
        private static readonly string[] Folders =
        {
            "Assets/_Project/Resources/DeathArm/",
            "Assets/_Project/Resources/Arsenal/",
        };

        public override uint GetVersion() => 1;

        // Después de EstiloModelImporter (orden 0), que quita las tangentes al importar.
        public override int GetPostprocessOrder() => 10;

        private void OnPostprocessModel(GameObject root)
        {
            if (!InFolders(assetPath))
            {
                return;
            }

            var done = new HashSet<Mesh>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null && done.Add(filter.sharedMesh))
                {
                    StoreSmoothNormals(filter.sharedMesh);
                }
            }

            foreach (SkinnedMeshRenderer skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skinned.sharedMesh != null && done.Add(skinned.sharedMesh))
                {
                    StoreSmoothNormals(skinned.sharedMesh);
                }
            }
        }

        private static bool InFolders(string path)
        {
            foreach (string folder in Folders)
            {
                if (path.StartsWith(folder, System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Normal media (ponderada por el ángulo de cada cara) de todos los vértices en la misma posición.</summary>
        private static void StoreSmoothNormals(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            if (vertices.Length == 0 || triangles.Length == 0)
            {
                return;
            }

            var groups = new Dictionary<Vector3Int, Vector3>();
            var keys = new Vector3Int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i] * 20000f; // 0,05 mm
                keys[i] = new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
            }

            Vector3[] normals = mesh.normals;
            bool hasNormals = normals.Length == vertices.Length;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                // Que la normal de la cara mire hacia el mismo lado que las de sus vértices.
                float side = 1f;
                if (hasNormals)
                {
                    Vector3 cross = Vector3.Cross(vertices[triangles[t + 1]] - vertices[triangles[t]], vertices[triangles[t + 2]] - vertices[triangles[t]]);
                    side = Vector3.Dot(cross, normals[triangles[t]] + normals[triangles[t + 1]] + normals[triangles[t + 2]]) < 0f ? -1f : 1f;
                }

                for (int k = 0; k < 3; k++)
                {
                    int a = triangles[t + k], b = triangles[t + (k + 1) % 3], c = triangles[t + (k + 2) % 3];
                    Vector3 ab = vertices[b] - vertices[a], ac = vertices[c] - vertices[a];
                    Vector3 face = Vector3.Cross(ab, ac);
                    if (face.sqrMagnitude < 1e-20f)
                    {
                        continue;
                    }

                    float angle = Vector3.Angle(ab, ac) * Mathf.Deg2Rad;
                    groups.TryGetValue(keys[a], out Vector3 sum);
                    groups[keys[a]] = sum + face.normalized * (angle * side);
                }
            }

            var tangents = new Vector4[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 n = groups.TryGetValue(keys[i], out Vector3 sum) && sum.sqrMagnitude > 1e-12f ? sum.normalized
                    : hasNormals ? normals[i] : Vector3.up;
                tangents[i] = new Vector4(n.x, n.y, n.z, 2f);
            }

            mesh.tangents = tangents;
        }
    }
}
