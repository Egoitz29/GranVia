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

        /// <summary>Pantalla de LED (Times Square): anuncios animados que pinta el shader. uv 0..1; uv1 = (semilla, ancho, alto, programa).</summary>
        Screen = 12,

        /// <summary>Celosía de hierro recortada (Torre Eiffel). uv en metros; uv1.y = lado de la celda, uv1.w = 1 si se ilumina de noche.</summary>
        Lattice = 13,

        /// <summary>Muro cortina o fachada de ventanas en rejilla (rascacielos). uv en metros; uv1 = (semilla, ancho de ventana, alto de planta, 0 cristal / 1 obra).</summary>
        Curtain = 14,

        /// <summary>Seto recortado (jardines de París).</summary>
        Hedge = 15,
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
            if (extra == default)
            {
                extra = DefaultExtra;
            }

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
                _uv1.Add(DefaultExtra);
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

        /// <summary>
        /// Bisel máximo de las cajas (0 = aristas vivas). Con él, cada <see cref="Box"/> achaflana a 45° el
        /// contorno de su frente: el chaflán recoge la luz y da el acabado pulido de la guía de estilo. El
        /// bisel crece con la pieza (24 % del lado menor) hasta este tope.
        /// </summary>
        public float AutoBevel { get; set; }

        /// <summary>Caja pegada a la cara: frente, tapas y costados (la trasera no se ve).</summary>
        public void Box(
            in CityFace face, float u0, float u1, float v0, float v1, float o0, float o1, FacadeMaterial material,
            Color color, bool bottom = true, bool sides = true)
        {
            float smallest = Mathf.Min(Mathf.Min(u1 - u0, v1 - v0), o1 - o0);
            float b = AutoBevel > 0f ? Mathf.Min(Mathf.Clamp(0.24f * smallest, 0.03f, AutoBevel), 0.34f * smallest) : 0f;
            if (b < 0.008f)
            {
                b = 0f;
            }

            // Los bordes sin tapa (apoyados o pegados a otra pieza) no se achaflanan.
            float front = o1 - b;
            float side = sides ? b : 0f;
            float low = bottom ? b : 0f;
            Panel(face, u0 + side, u1 - side, v0 + low, v1 - b, o1, material, color);
            Quad(face.At(u0, v1, front), face.At(u1, v1, front), face.At(u1, v1, o0), face.At(u0, v1, o0),
                Vector3.up, material, color, Vector2.zero, Vector2.one);
            if (bottom)
            {
                Quad(face.At(u0, v0, o0), face.At(u1, v0, o0), face.At(u1, v0, front), face.At(u0, v0, front),
                    Vector3.down, material, color, Vector2.zero, Vector2.one);
            }

            if (sides)
            {
                Quad(face.At(u0, v0, o0), face.At(u0, v0, front), face.At(u0, v1, front), face.At(u0, v1, o0),
                    -face.Right, material, color, Vector2.zero, Vector2.one);
                Quad(face.At(u1, v0, front), face.At(u1, v0, o0), face.At(u1, v1, o0), face.At(u1, v1, front),
                    face.Right, material, color, Vector2.zero, Vector2.one);
            }

            if (b <= 0f)
            {
                return;
            }

            // Chaflanes del frente, cada uno visto desde fuera: abajo-izquierda, abajo-derecha, arriba-derecha, arriba-izquierda.
            const float diagonal = 0.70710678f;
            Quad(face.At(u0 + side, v1 - b, o1), face.At(u1 - side, v1 - b, o1), face.At(u1, v1, front), face.At(u0, v1, front),
                (face.Normal + Vector3.up) * diagonal, material, color, Vector2.zero, Vector2.one);
            if (bottom)
            {
                Quad(face.At(u0, v0, front), face.At(u1, v0, front), face.At(u1 - b, v0 + b, o1), face.At(u0 + b, v0 + b, o1),
                    (face.Normal + Vector3.down) * diagonal, material, color, Vector2.zero, Vector2.one);
            }

            if (sides)
            {
                Quad(face.At(u0, v0, front), face.At(u0 + b, v0 + low, o1), face.At(u0 + b, v1 - b, o1), face.At(u0, v1, front),
                    (face.Normal - face.Right) * diagonal, material, color, Vector2.zero, Vector2.one);
                Quad(face.At(u1 - b, v0 + low, o1), face.At(u1, v0, front), face.At(u1, v1, front), face.At(u1 - b, v1 - b, o1),
                    (face.Normal + face.Right) * diagonal, material, color, Vector2.zero, Vector2.one);
            }
        }

        /// <summary>Superficie de revolución (torreones, cúpulas, agujas). Perfil de abajo arriba: x = radio, y = altura.</summary>
        /// <param name="faceted">Caras planas (cada gajo con su normal): cúpulas y torreones de pocas caras.</param>
        public void Revolve(Vector3 center, Vector2[] profile, int segments, FacadeMaterial material, Color color, bool faceted = false)
        {
            Color32 packed = Pack(color, material);
            for (int p = 0; p < profile.Length - 1; p++)
            {
                Vector2 lower = profile[p];
                Vector2 upper = profile[p + 1];
                Vector2 slope = (upper - lower).normalized;
                var profileNormal = new Vector2(slope.y, -slope.x);
                int start = _vertices.Count;
                if (faceted)
                {
                    for (int s = 0; s < segments; s++)
                    {
                        float a0 = s * Mathf.PI * 2f / segments;
                        float a1 = (s + 1) * Mathf.PI * 2f / segments;
                        float middle = 0.5f * (a0 + a1);
                        var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                        var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                        var dm = new Vector3(Mathf.Cos(middle), 0f, Mathf.Sin(middle));
                        Vector3 normal = (dm * profileNormal.x + Vector3.up * profileNormal.y).normalized;
                        int i = _vertices.Count;
                        _vertices.Add(center + d0 * lower.x + Vector3.up * lower.y);
                        _vertices.Add(center + d0 * upper.x + Vector3.up * upper.y);
                        _vertices.Add(center + d1 * lower.x + Vector3.up * lower.y);
                        _vertices.Add(center + d1 * upper.x + Vector3.up * upper.y);
                        for (int k = 0; k < 4; k++)
                        {
                            _normals.Add(normal);
                            _uv.Add(new Vector2((s + (k >> 1)) / (float)segments, k & 1));
                            _uv1.Add(DefaultExtra);
                            _colors.Add(packed);
                        }

                        _triangles.Add(i);
                        _triangles.Add(i + 1);
                        _triangles.Add(i + 3);
                        _triangles.Add(i);
                        _triangles.Add(i + 3);
                        _triangles.Add(i + 2);
                    }

                    continue;
                }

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
                        _uv1.Add(DefaultExtra);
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

        /// <summary>
        /// Cuánto se mueve cada vértice (m): nada sale a escuadra perfecta, como los peatones, que tienen los vértices
        /// movidos un 1 %. Sale de la posición, así que lo que se toca sigue tocándose y los dos LOD coinciden.
        /// </summary>
        public float Wonk { get; set; }

        private const float WonkCell = 2.3f; // Lado de la retícula del ruido: ventanas vecinas se tuercen distinto.

        private static Vector3 WonkCorner(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)x * 1597334677u ^ (uint)y * 3812015801u ^ (uint)z * 2798796415u;
                h = (h ^ (h >> 15)) * 2246822519u;
                h ^= h >> 13;
                return new Vector3((h & 1023u) / 511.5f - 1f, ((h >> 10) & 1023u) / 511.5f - 1f, ((h >> 20) & 1023u) / 511.5f - 1f);
            }
        }

        private static Vector3 WonkAt(Vector3 p)
        {
            p /= WonkCell;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            Vector3 Edge(int j, int k) => Vector3.LerpUnclamped(WonkCorner(x, y + j, z + k), WonkCorner(x + 1, y + j, z + k), fx);
            return Vector3.LerpUnclamped(
                Vector3.LerpUnclamped(Edge(0, 0), Edge(1, 0), fy), Vector3.LerpUnclamped(Edge(0, 1), Edge(1, 1), fy), fz);
        }

        public Mesh ToMesh(string name)
        {
            if (Wonk > 0f)
            {
                for (int i = 0; i < _vertices.Count; i++)
                {
                    // A lo ancho, la mitad: las piezas pegadas a la pared no se despegan ni se hunden en ella.
                    Vector3 d = WonkAt(_vertices[i]) * Wonk;
                    _vertices[i] += new Vector3(0.5f * d.x, d.y, 0.5f * d.z);
                }
            }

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
            DefaultExtra = Vector4.zero;
        }

        /// <summary>
        /// uv1 de las caras que no traen uno propio (cajas, gajos, triángulos). Piedra con w = 1: iluminada de noche
        /// con focos (monumentos). Se vuelve a cero en <see cref="Clear"/>.
        /// </summary>
        public Vector4 DefaultExtra { get; set; }

        /// <summary>
        /// Cuadrilátero (a, b, c, d en orden alrededor) vuelto hacia <paramref name="facing"/>: si el orden lo deja de
        /// espaldas, se da la vuelta. Para piezas en las que es fácil equivocarse de sentido.
        /// </summary>
        public void QuadFacing(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, FacadeMaterial material, Color color,
            Vector2 uvMin, Vector2 uvMax, Vector4 extra = default)
        {
            Vector3 normal = Vector3.Cross(d - a, c - a);
            if (Vector3.Dot(normal, facing) < 0f)
            {
                Quad(b, a, d, c, -normal.normalized, material, color, new Vector2(uvMax.x, uvMin.y), new Vector2(uvMin.x, uvMax.y), extra);
                return;
            }

            Quad(a, b, c, d, normal.normalized, material, color, uvMin, uvMax, extra);
        }

        /// <summary>Cuadrilátero visible por las dos caras (celosías, banderas, carteles sueltos).</summary>
        public void DoubleQuad(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, FacadeMaterial material, Color color, Vector2 uvMin, Vector2 uvMax,
            Vector4 extra = default, bool readableBack = false)
        {
            Vector3 normal = Vector3.Cross(d - a, c - a);
            if (normal.sqrMagnitude < 1e-8f)
            {
                normal = Vector3.Cross(c - a, b - a);
            }

            normal.Normalize();
            Quad(a, b, c, d, normal, material, color, uvMin, uvMax, extra);
            // Por detrás se ve en espejo, como una bandera; con readableBack se lee igual que por delante (rótulos).
            Quad(b, a, d, c, -normal, material, color, readableBack ? uvMin : new Vector2(uvMax.x, uvMin.y),
                readableBack ? uvMax : new Vector2(uvMin.x, uvMax.y), extra);
        }

        /// <summary>
        /// Caja cerrada exenta (todo menos la base): pie en <paramref name="foot"/> (centro de la base), frente hacia
        /// <paramref name="forward"/>. Con bisel en el frente y por detrás, como las demás.
        /// </summary>
        public void Solid(Vector3 foot, Vector3 forward, float width, float height, float depth, FacadeMaterial material, Color color)
        {
            forward.y = 0f;
            forward.Normalize();
            var right = Vector3.Cross(forward, Vector3.up);
            var front = new CityFace(foot - right * (0.5f * width), forward);
            Box(front, 0f, width, 0f, height, 0f, 0.5f * depth, material, color, false);
            var back = new CityFace(foot + right * (0.5f * width), -forward);
            Box(back, 0f, width, 0f, height, 0f, 0.5f * depth, material, color, false);
        }

        /// <summary>Tronco de pirámide de base cuadrada (cara a cara con sus tapas de arriba), para pilares y peanas.</summary>
        public void Frustum(Vector3 foot, float bottomHalf, float topHalf, float height, FacadeMaterial material, Color color, bool cap = true)
        {
            Vector3[] low = new Vector3[4], high = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float angle = (i * 90f + 45f) * Mathf.Deg2Rad;
                var d = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.41421356f;
                low[i] = foot + d * bottomHalf;
                high[i] = foot + d * topHalf + Vector3.up * height;
            }

            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Quad(low[i], low[j], high[j], high[i], material, color);
            }

            if (cap)
            {
                Quad(high[0], high[1], high[2], high[3], material, color);
            }
        }
    }
}
