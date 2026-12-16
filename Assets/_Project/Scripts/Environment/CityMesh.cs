using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Environment
{
    /// <summary>De qué es cada cara de una fachada. Los mismos números que en Facade.shader.</summary>
    public enum FacadeMaterial
    {
        Wall = 0,
        Stone = 1,
        Iron = 2,
        Roof = 3,
        Window = 4,
        Shop = 5,
        Sign = 6,
        Awning = 7,
        Rail = 8,
        Clock = 9,
        Neon = 10,
        Gold = 11,
    }

    /// <summary>
    /// Un plano vertical donde se construye: u hacia la derecha de quien lo mira, v hacia arriba y
    /// "o" hacia fuera (hacia quien lo mira).
    /// </summary>
    public readonly struct CityFace
    {
        public readonly Vector3 Origin;
        public readonly Vector3 Right;
        public readonly Vector3 Normal;

        public CityFace(Vector3 origin, Vector3 normal)
        {
            Origin = origin;
            Normal = normal;
            Right = Vector3.Cross(normal, Vector3.up);
        }

        public Vector3 At(float u, float v, float o)
        {
            return Origin + Right * u + Vector3.up * v + Normal * o;
        }
    }

    /// <summary>Acumula la geometría de un edificio (todo con el mismo material) y la convierte en malla.</summary>
    public sealed class CityMesh
    {
        private readonly List<Vector3> _vertices = new List<Vector3>(8192);
        private readonly List<Vector3> _normals = new List<Vector3>(8192);
        private readonly List<Vector2> _uv = new List<Vector2>(8192);
        private readonly List<Vector4> _uv1 = new List<Vector4>(8192);
        private readonly List<Color32> _colors = new List<Color32>(8192);
        private readonly List<int> _triangles = new List<int>(16384);

        public int VertexCount => _vertices.Count;

        /// <summary>Superficies de revolución con pocas caras y cada una con su luz (estilo low poly).</summary>
        public bool Faceted { get; set; }

        /// <summary>Color de vértice: tono en lineal (el shader no lo convierte) y material en el alfa.</summary>
        private static Color32 Pack(Color color, FacadeMaterial material)
        {
            Color linear = color.linear;
            return new Color32(
                (byte)(Mathf.Clamp01(linear.r) * 255f), (byte)(Mathf.Clamp01(linear.g) * 255f),
                (byte)(Mathf.Clamp01(linear.b) * 255f), (byte)((int)material * 17));
        }

        /// <summary>Cuadrilátero visto de frente: abajo-izquierda, abajo-derecha, arriba-derecha, arriba-izquierda.</summary>
        public void Quad(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, FacadeMaterial material, Color color,
            Vector2 uvMin, Vector2 uvMax, Vector4 extra = default)
        {
            int start = _vertices.Count;
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            _vertices.Add(d);
            _uv.Add(uvMin);
            _uv.Add(new Vector2(uvMax.x, uvMin.y));
            _uv.Add(uvMax);
            _uv.Add(new Vector2(uvMin.x, uvMax.y));
            Color32 packed = Pack(color, material);
            for (int i = 0; i < 4; i++)
            {
                _normals.Add(normal);
                _uv1.Add(extra);
                _colors.Add(packed);
            }

            _triangles.Add(start);
            _triangles.Add(start + 3);
            _triangles.Add(start + 2);
            _triangles.Add(start);
            _triangles.Add(start + 2);
            _triangles.Add(start + 1);
        }

        /// <summary>Cuadrilátero con la normal sacada de sus vértices (tejados, toldos).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, FacadeMaterial material, Color color)
        {
            Vector3 normal = Vector3.Cross(d - a, c - a);
            if (normal.sqrMagnitude < 1e-8f)
            {
                normal = Vector3.Cross(c - a, b - a);
            }

            var size = new Vector2(Vector3.Distance(a, b), Vector3.Distance(a, d));
            Quad(a, b, c, d, normal.normalized, material, color, Vector2.zero, size);
        }

        /// <summary>Triángulo en el sentido de las agujas visto de frente.</summary>
        public void Triangle(
            Vector3 a, Vector3 b, Vector3 c, Vector3 normal, FacadeMaterial material, Color color, Vector2 uvA, Vector2 uvB, Vector2 uvC)
        {
            int start = _vertices.Count;
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            _uv.Add(uvA);
            _uv.Add(uvB);
            _uv.Add(uvC);
            Color32 packed = Pack(color, material);
            for (int i = 0; i < 3; i++)
            {
                _normals.Add(normal);
                _uv1.Add(Vector4.zero);
                _colors.Add(packed);
                _triangles.Add(start + i);
            }
        }

        /// <summary>Rectángulo paralelo a la cara, a distancia o de ella.</summary>
        public void Panel(
            in CityFace face, float u0, float u1, float v0, float v1, float o, FacadeMaterial material, Color color,
            Vector4 extra = default)
        {
            if (u1 - u0 < 0.001f || v1 - v0 < 0.001f)
            {
                return;
            }

            Panel(face, u0, u1, v0, v1, o, material, color, Vector2.zero, Vector2.one, extra);
        }

        public void Panel(
            in CityFace face, float u0, float u1, float v0, float v1, float o, FacadeMaterial material, Color color,
            Vector2 uvMin, Vector2 uvMax, Vector4 extra = default)
        {
            Quad(face.At(u0, v0, o), face.At(u1, v0, o), face.At(u1, v1, o), face.At(u0, v1, o),
                face.Normal, material, color, uvMin, uvMax, extra);
        }

        /// <summary>Caja pegada a la cara: frente, tapas y costados (la trasera no se ve).</summary>
        public void Box(
            in CityFace face, float u0, float u1, float v0, float v1, float o0, float o1, FacadeMaterial material,
            Color color, bool bottom = true, bool sides = true)
        {
            Panel(face, u0, u1, v0, v1, o1, material, color);
            Quad(face.At(u0, v1, o1), face.At(u1, v1, o1), face.At(u1, v1, o0), face.At(u0, v1, o0),
                Vector3.up, material, color, Vector2.zero, Vector2.one);
            if (bottom)
            {
                Quad(face.At(u0, v0, o0), face.At(u1, v0, o0), face.At(u1, v0, o1), face.At(u0, v0, o1),
                    Vector3.down, material, color, Vector2.zero, Vector2.one);
            }

            if (sides)
            {
                Quad(face.At(u0, v0, o0), face.At(u0, v0, o1), face.At(u0, v1, o1), face.At(u0, v1, o0),
                    -face.Right, material, color, Vector2.zero, Vector2.one);
                Quad(face.At(u1, v0, o1), face.At(u1, v0, o0), face.At(u1, v1, o0), face.At(u1, v1, o1),
                    face.Right, material, color, Vector2.zero, Vector2.one);
            }
        }

        /// <summary>Superficie de revolución (torreones, cúpulas, agujas). Perfil de abajo arriba: x = radio, y = altura.</summary>
        public void Revolve(Vector3 center, Vector2[] profile, int segments, FacadeMaterial material, Color color)
        {
            if (Faceted)
            {
                RevolveFaceted(center, profile, Mathf.Min(segments, 12), material, color);
                return;
            }

            Color32 packed = Pack(color, material);
            for (int p = 0; p < profile.Length - 1; p++)
            {
                Vector2 lower = profile[p];
                Vector2 upper = profile[p + 1];
                Vector2 slope = (upper - lower).normalized;
                var profileNormal = new Vector2(slope.y, -slope.x);
                int start = _vertices.Count;
                for (int s = 0; s <= segments; s++)
                {
                    float angle = s * Mathf.PI * 2f / segments;
                    var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    Vector3 normal = (direction * profileNormal.x + Vector3.up * profileNormal.y).normalized;
                    _vertices.Add(center + direction * lower.x + Vector3.up * lower.y);
                    _vertices.Add(center + direction * upper.x + Vector3.up * upper.y);
                    for (int k = 0; k < 2; k++)
                    {
                        _normals.Add(normal);
                        _uv.Add(new Vector2((float)s / segments, k));
                        _uv1.Add(Vector4.zero);
                        _colors.Add(packed);
                    }
                }

                for (int s = 0; s < segments; s++)
                {
                    int i = start + s * 2;
                    _triangles.Add(i);
                    _triangles.Add(i + 1);
                    _triangles.Add(i + 3);
                    _triangles.Add(i);
                    _triangles.Add(i + 3);
                    _triangles.Add(i + 2);
                }
            }
        }

        private void RevolveFaceted(Vector3 center, Vector2[] profile, int segments, FacadeMaterial material, Color color)
        {
            for (int p = 0; p < profile.Length - 1; p++)
            {
                Vector2 lower = profile[p];
                Vector2 upper = profile[p + 1];
                Vector2 slope = (upper - lower).normalized;
                for (int s = 0; s < segments; s++)
                {
                    Vector3 d0 = Direction(s);
                    Vector3 d1 = Direction(s + 1);
                    Vector3 normal = ((d0 + d1).normalized * slope.y - Vector3.up * slope.x).normalized;

                    // Vista desde fuera, la derecha es hacia los ángulos mayores.
                    Quad(center + d0 * lower.x + Vector3.up * lower.y, center + d1 * lower.x + Vector3.up * lower.y,
                        center + d1 * upper.x + Vector3.up * upper.y, center + d0 * upper.x + Vector3.up * upper.y,
                        normal, material, color, Vector2.zero, Vector2.one);
                }
            }

            Vector3 Direction(int s)
            {
                float angle = s * Mathf.PI * 2f / segments;
                return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh
            {
                name = name,
                indexFormat = _vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uv);
            mesh.SetUVs(1, _uv1);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_triangles, 0, true);
            mesh.UploadMeshData(true);
            return mesh;
        }

        public void Clear()
        {
            _vertices.Clear();
            _normals.Clear();
            _uv.Clear();
            _uv1.Clear();
            _colors.Clear();
            _triangles.Clear();
        }
    }
}
