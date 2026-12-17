using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Genera una cápsula low-poly con el pivote en los pies (y = 0), apuntando hacia +Y.
    /// Con el pivote en los pies, colocar al agente sobre el relieve es tan simple como
    /// usar la altura del suelo como posición.
    /// </summary>
    public static class CapsuleMeshFactory
    {
        public static Mesh Create(float radius, float height, int segments, int hemisphereRings)
        {
            segments = Mathf.Max(3, segments);
            hemisphereRings = Mathf.Max(1, hemisphereRings);
            height = Mathf.Max(height, 2f * radius);

            float bottomCenterY = radius;
            float topCenterY = height - radius;

            // Perfil de la cápsula (de abajo arriba): anillos de la semiesfera inferior hasta el
            // ecuador, y de la superior desde el ecuador. El tramo cilíndrico une ambos ecuadores.
            var ringAngles = new List<float>();
            var ringCenters = new List<float>();
            for (int i = 1; i <= hemisphereRings; i++)
            {
                ringAngles.Add(-90f + 90f * i / hemisphereRings);
                ringCenters.Add(bottomCenterY);
            }

            for (int i = 0; i < hemisphereRings; i++)
            {
                ringAngles.Add(90f * i / hemisphereRings);
                ringCenters.Add(topCenterY);
            }

            int ringCount = ringAngles.Count;
            var vertices = new List<Vector3>(ringCount * segments + 2);
            var normals = new List<Vector3>(vertices.Capacity);

            vertices.Add(Vector3.zero);
            normals.Add(Vector3.down);

            for (int ring = 0; ring < ringCount; ring++)
            {
                float latitude = ringAngles[ring] * Mathf.Deg2Rad;
                float ringRadius = Mathf.Cos(latitude);
                float ringNormalY = Mathf.Sin(latitude);

                for (int s = 0; s < segments; s++)
                {
                    float longitude = 2f * Mathf.PI * s / segments;
                    var normal = new Vector3(Mathf.Cos(longitude) * ringRadius, ringNormalY, Mathf.Sin(longitude) * ringRadius);
                    vertices.Add(new Vector3(0f, ringCenters[ring], 0f) + normal * radius);
                    normals.Add(normal);
                }
            }

            int topPole = vertices.Count;
            vertices.Add(new Vector3(0f, height, 0f));
            normals.Add(Vector3.up);

            var triangles = new List<int>();
            int RingVertex(int ring, int segment) => 1 + ring * segments + segment % segments;

            // Abanico inferior.
            for (int s = 0; s < segments; s++)
            {
                triangles.Add(0);
                triangles.Add(RingVertex(0, s));
                triangles.Add(RingVertex(0, s + 1));
            }

            // Bandas laterales (incluido el cilindro entre ecuadores).
            for (int ring = 0; ring < ringCount - 1; ring++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int lower = RingVertex(ring, s);
                    int lowerNext = RingVertex(ring, s + 1);
                    int upper = RingVertex(ring + 1, s);
                    int upperNext = RingVertex(ring + 1, s + 1);

                    triangles.Add(lower);
                    triangles.Add(upper);
                    triangles.Add(upperNext);

                    triangles.Add(lower);
                    triangles.Add(upperNext);
                    triangles.Add(lowerNext);
                }
            }

            // Abanico superior.
            int lastRing = ringCount - 1;
            for (int s = 0; s < segments; s++)
            {
                triangles.Add(RingVertex(lastRing, s));
                triangles.Add(topPole);
                triangles.Add(RingVertex(lastRing, s + 1));
            }

            var mesh = new Mesh { name = "CrowdAgentCapsule" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
