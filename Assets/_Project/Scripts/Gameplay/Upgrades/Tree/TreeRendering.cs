using UnityEngine;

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
    /// </summary>
    internal sealed class TreeBatch
    {
        private readonly Material _material;
        private bool _previousSrgbWrite;
        private Color _current;
        private Rect _whiteUv;

        public TreeBatch()
        {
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
        }

        public void Begin()
        {
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            _previousSrgbWrite = GL.sRGBWrite;
            GL.sRGBWrite = false;
            _material.SetPass(0);
            GL.Begin(GL.QUADS);
        }

        public void End()
        {
            GL.End();
            GL.sRGBWrite = _previousSrgbWrite;
            GL.PopMatrix();
        }

        private void SetColor(Color color, float additive)
        {
            float alpha = Mathf.Clamp01(color.a);
            _current = new Color(color.r * alpha, color.g * alpha, color.b * alpha, alpha * (1f - Mathf.Clamp01(additive)));
            GL.Color(_current);
        }

        /// <summary>Cuadrilátero libre: a-b-c-d en orden (arriba izq., arriba dcha., abajo dcha., abajo izq.).</summary>
        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Rect uv, Color color, float additive = 0f)
        {
            SetColor(color, additive);
            GL.TexCoord2(uv.xMin, uv.yMax);
            GL.Vertex3(a.x, a.y, 0f);
            GL.TexCoord2(uv.xMax, uv.yMax);
            GL.Vertex3(b.x, b.y, 0f);
            GL.TexCoord2(uv.xMax, uv.yMin);
            GL.Vertex3(c.x, c.y, 0f);
            GL.TexCoord2(uv.xMin, uv.yMin);
            GL.Vertex3(d.x, d.y, 0f);
        }

        /// <summary>Pieza del atlas centrada, girada <paramref name="degrees"/> (en sentido horario en pantalla).</summary>
        public void Sprite(Rect uv, Vector2 center, Vector2 size, float degrees, Color color, float additive = 0f)
        {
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

            Quad(center - right - down, center + right - down, center + right + down, center - right + down, uv, color, additive);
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
        public void Line(Vector2 a, Vector2 b, float width, Color color, float additive = 0f)
        {
            Vector2 direction = b - a;
            float length = direction.magnitude;
            if (length < 0.01f)
            {
                return;
            }

            Vector2 normal = new Vector2(-direction.y, direction.x) * (0.5f * width / length);
            Rect uv = TreeAtlas.Uv(TreeSprite.Line);
            float u = uv.center.x;
            SetColor(color, additive);
            GL.TexCoord2(u, uv.yMax);
            GL.Vertex3(a.x + normal.x, a.y + normal.y, 0f);
            GL.TexCoord2(u, uv.yMax);
            GL.Vertex3(b.x + normal.x, b.y + normal.y, 0f);
            GL.TexCoord2(u, uv.yMin);
            GL.Vertex3(b.x - normal.x, b.y - normal.y, 0f);
            GL.TexCoord2(u, uv.yMin);
            GL.Vertex3(a.x - normal.x, a.y - normal.y, 0f);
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
            SetColor(color, 0f);
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    GL.TexCoord2(us[column], vs[row]);
                    GL.Vertex3(xs[column], ys[row], 0f);
                    GL.TexCoord2(us[column + 1], vs[row]);
                    GL.Vertex3(xs[column + 1], ys[row], 0f);
                    GL.TexCoord2(us[column + 1], vs[row + 1]);
                    GL.Vertex3(xs[column + 1], ys[row + 1], 0f);
                    GL.TexCoord2(us[column], vs[row + 1]);
                    GL.Vertex3(xs[column], ys[row + 1], 0f);
                }
            }
        }
    }
}
