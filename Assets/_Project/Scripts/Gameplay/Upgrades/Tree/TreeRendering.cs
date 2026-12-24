using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>El atlas del árbol en una textura (lo pinta <see cref="TreeAtlasPainter"/> una sola vez).</summary>
    internal static class TreeAtlas
    {
        private static Texture2D _texture;

        public static Texture2D Texture
        {
            get
            {
                if (_texture == null)
                {
                    Build();
                }

                return _texture;
            }
        }

        public static Rect Uv(int cell)
        {
            const float size = TreeAtlasPainter.Size;
            const float cellSize = TreeAtlasPainter.Cell / size;
            const float inset = 0.5f / size;
            int column = cell % TreeAtlasPainter.Columns;
            int row = cell / TreeAtlasPainter.Columns;
            return new Rect(column * cellSize + inset, 1f - (row + 1) * cellSize + inset, cellSize - 2f * inset, cellSize - 2f * inset);
        }

        public static Rect Uv(TreeSprite sprite) => Uv(TreeAtlasPainter.CellOf(sprite));

        public static Rect Uv(UpgradeGlyph glyph) => Uv(TreeAtlasPainter.CellOf(glyph));

        private static void Build()
        {
            float[] data = TreeAtlasPainter.Build();
            int size = TreeAtlasPainter.Size;
            var pixels = new Color32[size * size];
            for (int j = 0; j < size; j++)
            {
                // El pintor va de arriba abajo; las texturas de Unity, de abajo arriba.
                int target = (size - 1 - j) * size;
                int source = j * size * 4;
                for (int i = 0; i < size; i++)
                {
                    int k = source + i * 4;
                    pixels[target + i] = new Color32(ToByte(data[k]), ToByte(data[k + 1]), ToByte(data[k + 2]), ToByte(data[k + 3]));
                }
            }

            // Lineal (sin conversión sRGB): los valores ya están en gamma y se dibuja con sRGBWrite apagado.
            _texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "Atlas del árbol de mejoras",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                mipMapBias = -0.35f,
                anisoLevel = 1,
                hideFlags = HideFlags.DontSave,
            };
            _texture.SetPixels32(pixels);
            _texture.Apply(true, true);
        }

        private static byte ToByte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);
    }

    /// <summary>
    /// Dibuja quads del atlas con GL en coordenadas de pantalla de OnGUI (y hacia abajo), en una sola
    /// tanda entre <see cref="Begin"/> y <see cref="End"/>. Los colores van en gamma y sin premultiplicar;
    /// <c>additive</c> = 1 suma luz en vez de tapar.
    ///
    /// Con <c>keep</c> (el marcador, que se pinta en todos los fotogramas) cada tanda guarda sus formas en una malla y solo
    /// calcula y sube las que cambian: la barra del cargador de la minigun son 300 rayas y a cada disparo cambia una.
    /// Sale la misma imagen que con GL.
    /// </summary>
    internal sealed class TreeBatch
    {
        private readonly Material _material;
        private readonly bool _keep;
        private bool _previousSrgbWrite;
        private Color _current;
        private Rect _whiteUv;

        public TreeBatch(bool keep = false)
        {
            _keep = keep;
            Shader shader = Resources.Load<Shader>("UpgradeTree/TreeQuad");
            if (shader == null)
            {
                Debug.LogError("Árbol de mejoras: falta el shader Resources/UpgradeTree/TreeQuad.");
                return;
            }

            _material = new Material(shader) { name = "Árbol de mejoras", hideFlags = HideFlags.DontSave, mainTexture = TreeAtlas.Texture };
            Rect white = TreeAtlas.Uv(TreeSprite.White);
            _whiteUv = new Rect(white.center.x - 0.001f, white.center.y - 0.001f, 0.002f, 0.002f);
        }

        public bool Ready => _material != null;

        public void Dispose()
        {
            if (_material != null)
            {
                Object.Destroy(_material);
            }

            foreach (Sheet sheet in _sheets)
            {
                Object.DestroyImmediate(sheet.Mesh);
            }

            _sheets.Clear();
        }

        public void Begin()
        {
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            _previousSrgbWrite = GL.sRGBWrite;
            GL.sRGBWrite = false;
            _material.SetPass(0);
            if (_keep)
            {
                OpenSheet();
            }
            else
            {
                GL.Begin(GL.QUADS);
            }
        }

        public void End()
        {
            if (_keep)
            {
                DrawSheet();
            }
            else
            {
                GL.End();
            }

            GL.sRGBWrite = _previousSrgbWrite;
            GL.PopMatrix();
        }

        private void SetColor(Color color, float additive)
        {
            float alpha = Mathf.Clamp01(color.a);
            _current = new Color(color.r * alpha, color.g * alpha, color.b * alpha, alpha * (1f - Mathf.Clamp01(additive)));
            if (!_keep)
            {
                GL.Color(_current);
            }
        }

        private void Corner(float u, float v, float x, float y)
        {
            if (!_keep)
            {
                GL.TexCoord2(u, v);
                GL.Vertex3(x, y, 0f);
                return;
            }

            if (_count == _sheet.Corners.Length)
            {
                System.Array.Resize(ref _sheet.Corners, _count * 2);
            }

            _firstChanged = Mathf.Min(_firstChanged, _count);
            ref SheetCorner corner = ref _sheet.Corners[_count++];
            corner.Position.x = x;
            corner.Position.y = y;
            corner.Color = _current;
            corner.Uv.x = u;
            corner.Uv.y = v;
            _lastChanged = _count;
        }

        // ------------------------------------------------------------ Tandas guardadas

        /// <summary>Una tanda del marcador, tal como quedó la última vez.</summary>
        private sealed class Sheet
        {
            public Mesh Mesh;
            public SheetCorner[] Corners = new SheetCorner[256];
            public Shape[] Shapes = new Shape[64];
            public int CornerCount, ShapeCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SheetCorner
        {
            public Vector3 Position;
            public Color Color;
            public Vector2 Uv;
        }

        /// <summary>Lo que se pidió en una forma de cuatro esquinas y dónde empiezan (-1: hay que calcularla siempre).</summary>
        private struct Shape
        {
            public int Corner;
            public Rect Uv;
            public Vector2 A, B;
            public float C, D, Additive;
            public Color Color;
        }

        private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
            | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        private static readonly VertexAttributeDescriptor[] Channels =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
        };

        /// <summary>
        /// El marcador pinta menos en cada fotograma. Con el editor en pausa el fotograma no avanza aunque la vista se repinte: ahí
        /// se vuelve a empezar por la primera, para que no se acumulen.
        /// </summary>
        private const int MaxSheets = 16;

        // Una por tanda del fotograma, en el orden en que se pintan.
        private readonly List<Sheet> _sheets = new List<Sheet>();
        private Sheet _sheet;
        private int _frame, _opened, _known, _count, _shape, _firstChanged, _lastChanged;

        private void OpenSheet()
        {
            if (_frame != Time.frameCount || _opened == MaxSheets)
            {
                _frame = Time.frameCount;
                _opened = 0;
            }

            if (_opened == _sheets.Count)
            {
                var added = new Sheet { Mesh = new Mesh { name = "Formas del marcador", hideFlags = HideFlags.DontSave } };
                added.Mesh.MarkDynamic();
                _sheets.Add(added);
            }

            _sheet = _sheets[_opened++];
            _known = _sheet.ShapeCount;
            _sheet.ShapeCount = 0; // Si algo falla antes de End, la próxima vez se calcula todo.
            _count = _shape = _lastChanged = 0;
            _firstChanged = int.MaxValue;
        }

        /// <summary>
        /// Apunta la forma siguiente. Si es la misma que la última vez y cae en el mismo sitio, sus esquinas ya están y devuelve true.
        /// </summary>
        private bool IsKept(Rect uv, Vector2 a, Vector2 b, float c, float d, Color color, float additive)
        {
            if (!_keep)
            {
                return false;
            }

            ref Shape shape = ref NextShape();
            if (_shape <= _known && shape.Corner == _count
                && shape.A.x == a.x && shape.A.y == a.y && shape.B.x == b.x && shape.B.y == b.y && shape.C == c && shape.D == d
                && shape.Color.r == color.r && shape.Color.g == color.g && shape.Color.b == color.b && shape.Color.a == color.a
                && shape.Additive == additive && shape.Uv.x == uv.x && shape.Uv.y == uv.y && shape.Uv.width == uv.width && shape.Uv.height == uv.height)
            {
                _count += 4;
                return true;
            }

            shape.Corner = _count;
            shape.Uv = uv;
            shape.A = a;
            shape.B = b;
            shape.C = c;
            shape.D = d;
            shape.Color = color;
            shape.Additive = additive;
            return false;
        }

        private ref Shape NextShape()
        {
            if (_shape == _sheet.Shapes.Length)
            {
                System.Array.Resize(ref _sheet.Shapes, _shape * 2);
            }

            return ref _sheet.Shapes[_shape++];
        }

        /// <summary>La forma que viene no tiene cuatro esquinas, o no se compara.</summary>
        private void SkipShape()
        {
            if (_keep)
            {
                NextShape().Corner = -1;
            }
        }

        /// <summary>La última forma apuntada no llegó a pintarse.</summary>
        private void ForgetShape()
        {
            if (_keep)
            {
                _sheet.Shapes[_shape - 1].Corner = -1;
            }
        }

        private void DrawSheet()
        {
            _sheet.ShapeCount = _shape;
            if (_count == 0)
            {
                return;
            }

            Mesh mesh = _sheet.Mesh;
            if (mesh.vertexCount < _count)
            {
                Grow(mesh, _sheet.Corners.Length);
                _firstChanged = 0;
                _lastChanged = _count;
                _sheet.CornerCount = 0;
            }

            if (_firstChanged < _lastChanged)
            {
                mesh.SetVertexBufferData(_sheet.Corners, _firstChanged, _firstChanged, _lastChanged - _firstChanged, 0, Quiet);
            }

            if (_sheet.CornerCount != _count)
            {
                _sheet.CornerCount = _count;
                var everything = new Bounds(Vector3.zero, Vector3.one * 100000f);
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, _count / 4 * 6) { vertexCount = _count, bounds = everything }, Quiet);
            }

            Graphics.DrawMeshNow(mesh, Matrix4x4.identity);
        }

        private static void Grow(Mesh mesh, int corners)
        {
            var indices = new int[corners / 4 * 6];
            for (int quad = 0; quad < corners / 4; quad++)
            {
                int at = quad * 6, corner = quad * 4;
                indices[at] = corner;
                indices[at + 1] = corner + 1;
                indices[at + 2] = corner + 2;
                indices[at + 3] = corner;
                indices[at + 4] = corner + 2;
                indices[at + 5] = corner + 3;
            }

            mesh.SetVertexBufferParams(corners, Channels);
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Quiet);
        }

        // ------------------------------------------------------------ Formas

        /// <summary>Cuadrilátero libre: a-b-c-d en orden (arriba izq., arriba dcha., abajo dcha., abajo izq.).</summary>
        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Rect uv, Color color, float additive = 0f)
        {
            SkipShape();
            Corners(a, b, c, d, uv, color, additive);
        }

        private void Corners(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Rect uv, Color color, float additive)
        {
            SetColor(color, additive);
            Corner(uv.xMin, uv.yMax, a.x, a.y);
            Corner(uv.xMax, uv.yMax, b.x, b.y);
            Corner(uv.xMax, uv.yMin, c.x, c.y);
            Corner(uv.xMin, uv.yMin, d.x, d.y);
        }

        /// <summary>Pieza del atlas centrada, girada <paramref name="degrees"/> (en sentido horario en pantalla).</summary>
        public void Sprite(Rect uv, Vector2 center, Vector2 size, float degrees, Color color, float additive = 0f)
        {
            if (IsKept(uv, center, size, degrees, 0f, color, additive))
            {
                return;
            }

            Vector2 right, down;
            if (degrees == 0f)
            {
                right = new Vector2(0.5f * size.x, 0f);
                down = new Vector2(0f, 0.5f * size.y);
            }
            else
            {
                float radians = degrees * Mathf.Deg2Rad;
                float cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
                right = new Vector2(cos, sin) * (0.5f * size.x);
                down = new Vector2(-sin, cos) * (0.5f * size.y);
            }

            Corners(center - right - down, center + right - down, center + right + down, center - right + down, uv, color, additive);
        }

        public void Sprite(TreeSprite sprite, Vector2 center, float size, Color color, float additive = 0f, float degrees = 0f) =>
            Sprite(TreeAtlas.Uv(sprite), center, new Vector2(size, size), degrees, color, additive);

        public void Glyph(UpgradeGlyph glyph, Vector2 center, float size, Color color, float additive = 0f, float degrees = 0f) =>
            Sprite(TreeAtlas.Uv(glyph), center, new Vector2(size, size), degrees, color, additive);

        /// <summary>Gota estirada en la dirección de <paramref name="direction"/>.</summary>
        public void Stretched(TreeSprite sprite, Vector2 center, Vector2 direction, float length, float width, Color color, float additive = 0f)
        {
            float degrees = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            Sprite(TreeAtlas.Uv(sprite), center, new Vector2(length, width), degrees, color, additive);
        }

        /// <summary>Línea suave de <paramref name="width"/> píxeles (núcleo sólido, bordes difuminados).</summary>
        public void Line(Vector2 a, Vector2 b, float width, Color color, float additive = 0f) =>
            Taper(a, b, width, width, color, additive);

        /// <summary>Como <see cref="Line"/>, pero el grosor pasa de <paramref name="widthA"/> en a hasta <paramref name="widthB"/> en b.</summary>
        public void Taper(Vector2 a, Vector2 b, float widthA, float widthB, Color color, float additive = 0f)
        {
            // Sin recorte del atlas: así no se confunde con una pieza.
            if (IsKept(default, a, b, widthA, widthB, color, additive))
            {
                return;
            }

            Vector2 direction = b - a;
            float length = direction.magnitude;
            if (length < 0.01f)
            {
                ForgetShape();
                return;
            }

            Vector2 side = new Vector2(-direction.y, direction.x) / length;
            Vector2 normalA = side * (0.5f * widthA), normalB = side * (0.5f * widthB);
            Rect uv = TreeAtlas.Uv(TreeSprite.Line);
            float u = uv.center.x;
            SetColor(color, additive);
            Corner(u, uv.yMax, a.x + normalA.x, a.y + normalA.y);
            Corner(u, uv.yMax, b.x + normalB.x, b.y + normalB.y);
            Corner(u, uv.yMin, b.x - normalB.x, b.y - normalB.y);
            Corner(u, uv.yMin, a.x - normalA.x, a.y - normalA.y);
        }

        /// <summary>
        /// Sector de corona macizo, separado de sus vecinos por <paramref name="gap"/> píxeles con los lados paralelos.
        /// Mismos ángulos que <see cref="Arc"/>. El borde va sin suavizar: se remata con un filo encima.
        /// </summary>
        public void Sector(Vector2 center, float inner, float outer, float middleDegrees, float sweepDegrees, float gap, Color color)
        {
            float halfInner = 0.5f * sweepDegrees - GapDegrees(gap, inner), halfOuter = 0.5f * sweepDegrees - GapDegrees(gap, outer);
            int segments = Mathf.Max(2, Mathf.CeilToInt(sweepDegrees / 3f));
            for (int i = 0; i < segments; i++)
            {
                float a = 2f * i / segments - 1f, b = 2f * (i + 1) / segments - 1f;
                Quad(At(outer, a * halfOuter), At(outer, b * halfOuter), At(inner, b * halfInner), At(inner, a * halfInner), _whiteUv, color, 0f);
            }

            Vector2 At(float radius, float degrees) => center + Direction(middleDegrees + degrees) * radius;
        }

        /// <summary>El filo de un <see cref="Sector"/>: los dos arcos y los dos lados.</summary>
        public void SectorBorder(Vector2 center, float inner, float outer, float middleDegrees, float sweepDegrees, float gap, float width, Color color, float additive = 0f)
        {
            float halfInner = 0.5f * sweepDegrees - GapDegrees(gap, inner), halfOuter = 0.5f * sweepDegrees - GapDegrees(gap, outer);
            Arc(center, outer, width, middleDegrees - halfOuter, 2f * halfOuter, color, additive);
            Arc(center, inner, width, middleDegrees - halfInner, 2f * halfInner, color, additive);
            for (int side = -1; side <= 1; side += 2)
            {
                Line(center + Direction(middleDegrees + side * halfInner) * inner, center + Direction(middleDegrees + side * halfOuter) * outer, width, color, additive);
            }
        }

        private static float GapDegrees(float gap, float radius) => Mathf.Asin(Mathf.Clamp01(0.5f * gap / radius)) * Mathf.Rad2Deg;

        private static Vector2 Direction(float degrees) => new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), -Mathf.Cos(degrees * Mathf.Deg2Rad));

        /// <summary>
        /// Arco de <paramref name="width"/> píxeles de grosor, de bordes suaves como <see cref="Line"/> pero sin juntas:
        /// cada trozo es un sector de corona. Los ángulos en grados, 0 arriba y creciendo en el sentido de las agujas
        /// del reloj (en pantalla, con la Y hacia abajo).
        /// </summary>
        public void Arc(Vector2 center, float radius, float width, float fromDegrees, float sweepDegrees, Color color, float additive = 0f) =>
            PenArc(center, radius, width, width, 0f, 0f, 0f, fromDegrees, sweepDegrees, color, additive);

        /// <summary>
        /// Arco trazado con pluma ancha, como las letras góticas: el grosor va de <paramref name="thin"/> (donde el trazo
        /// corre paralelo a la pluma, inclinada <paramref name="nibDegrees"/>) a <paramref name="thick"/>, y los extremos se
        /// afilan a lo largo de <paramref name="taperInDegrees"/> y <paramref name="taperOutDegrees"/> grados. Mismos
        /// ángulos que <see cref="Arc"/>.
        /// </summary>
        public void PenArc(Vector2 center, float radius, float thick, float thin, float nibDegrees, float taperInDegrees, float taperOutDegrees,
            float fromDegrees, float sweepDegrees, Color color, float additive = 0f)
        {
            if (sweepDegrees <= 0f || radius <= 0f)
            {
                return;
            }

            // En un arco corto los afilados no pueden comerse todo el trazo.
            float taperTotal = taperInDegrees + taperOutDegrees;
            if (taperTotal > sweepDegrees && taperTotal > 0f)
            {
                taperInDegrees *= sweepDegrees / taperTotal;
                taperOutDegrees *= sweepDegrees / taperTotal;
            }

            int segments = Mathf.Max(2, Mathf.CeilToInt(sweepDegrees / 4f));
            Rect uv = TreeAtlas.Uv(TreeSprite.Line);
            float u = uv.center.x;
            SkipShape();
            SetColor(color, additive);
            float previousAngle = fromDegrees;
            float previousWidth = PenWidth(0f);
            for (int i = 1; i <= segments; i++)
            {
                float along = sweepDegrees * i / segments;
                float angle = fromDegrees + along;
                float width = PenWidth(along);
                var d0 = new Vector2(Mathf.Sin(previousAngle * Mathf.Deg2Rad), -Mathf.Cos(previousAngle * Mathf.Deg2Rad));
                var d1 = new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), -Mathf.Cos(angle * Mathf.Deg2Rad));
                float outer0 = radius + 0.5f * previousWidth, inner0 = Mathf.Max(0f, radius - 0.5f * previousWidth);
                float outer1 = radius + 0.5f * width, inner1 = Mathf.Max(0f, radius - 0.5f * width);
                Corner(u, uv.yMax, center.x + d0.x * outer0, center.y + d0.y * outer0);
                Corner(u, uv.yMax, center.x + d1.x * outer1, center.y + d1.y * outer1);
                Corner(u, uv.yMin, center.x + d1.x * inner1, center.y + d1.y * inner1);
                Corner(u, uv.yMin, center.x + d0.x * inner0, center.y + d0.y * inner0);
                previousAngle = angle;
                previousWidth = width;
            }

            float PenWidth(float along)
            {
                float angle = (fromDegrees + along - nibDegrees) * Mathf.Deg2Rad;
                float width = Mathf.Lerp(thin, thick, Mathf.Abs(Mathf.Sin(angle)));
                if (taperInDegrees > 0f && along < taperInDegrees)
                {
                    width *= Mathf.SmoothStep(0.15f, 1f, along / taperInDegrees);
                }

                float left = sweepDegrees - along;
                if (taperOutDegrees > 0f && left < taperOutDegrees)
                {
                    width *= Mathf.SmoothStep(0.15f, 1f, left / taperOutDegrees);
                }

                return width;
            }
        }

        /// <summary>Circunferencia de trazos (o a trozos, con <paramref name="dash"/> &lt; 1).</summary>
        public void Circle(Vector2 center, float radius, float width, Color color, int segments, float dash = 1f, float phaseDegrees = 0f)
        {
            float step = 2f * Mathf.PI / segments;
            float phase = phaseDegrees * Mathf.Deg2Rad;
            for (int i = 0; i < segments; i++)
            {
                float a0 = phase + i * step;
                float a1 = a0 + step * dash;
                Line(center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius,
                    center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius, width, color);
            }
        }

        public void Fill(Rect rect, Color color, float additive = 0f)
        {
            Quad(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin),
                new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax), _whiteUv, color, additive);
        }

        /// <summary>Pieza estirada en 9 trozos: las esquinas (<paramref name="sourceBorder"/> px del atlas) no se deforman.</summary>
        public void NineSlice(TreeSprite sprite, Rect rect, float sourceBorder, float border, Color color)
        {
            Rect uv = TreeAtlas.Uv(sprite);
            float inset = sourceBorder / TreeAtlasPainter.Size;
            float[] xs = { rect.xMin, rect.xMin + border, rect.xMax - border, rect.xMax };
            float[] ys = { rect.yMin, rect.yMin + border, rect.yMax - border, rect.yMax };
            float[] us = { uv.xMin, uv.xMin + inset, uv.xMax - inset, uv.xMax };
            float[] vs = { uv.yMax, uv.yMax - inset, uv.yMin + inset, uv.yMin };
            SkipShape();
            SetColor(color, 0f);
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    Corner(us[column], vs[row], xs[column], ys[row]);
                    Corner(us[column + 1], vs[row], xs[column + 1], ys[row]);
                    Corner(us[column + 1], vs[row + 1], xs[column + 1], ys[row + 1]);
                    Corner(us[column], vs[row + 1], xs[column], ys[row + 1]);
                }
            }
        }
    }
}
