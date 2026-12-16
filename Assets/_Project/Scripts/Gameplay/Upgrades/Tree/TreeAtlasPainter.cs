using System;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>Piezas del atlas del árbol (además de los iconos).</summary>
    public enum TreeSprite
    {
        White = 0,
        Glow = 1,
        Dot = 2,
        Ring = 3,
        SelectRing = 4,
        Line = 5,
        TileFace = 6,
        TileBorder = 7,
        DiamondFace = 8,
        DiamondBorder = 9,
        Medallion = 10,
        MedallionBorder = 11,
        RuneRing = 12,
        Parchment = 13,
        Smoke = 14,
        Droplet = 15,
        Spark = 16,
        Badge = 17,
        Vignette = 18,
        Smoke2 = 19,
        InkStroke = 20,
        InkBlot = 21,
    }

    /// <summary>
    /// Pinta el atlas del árbol de mejoras: fichas de hueso con relieve y grano, rombos, medallón,
    /// anillo de runas, pergamino, brillos, humo, gotas y los iconos de <see cref="TreeGlyphs"/>.
    /// Todo en escala de grises (se tiñe al dibujar) y con alfa premultiplicado, en celdas de
    /// <see cref="Cell"/> píxeles; la fila 0 es la de arriba. C# puro, sin Unity.
    /// </summary>
    public static class TreeAtlasPainter
    {
        public const int Cell = 128;
        public const int Columns = 8;
        public const int Size = Cell * Columns;
        public const int GlyphStart = 24;

        private const float PixelsPerUnit = Cell * 0.5f;

        public static int CellOf(TreeSprite sprite) => (int)sprite;

        public static int CellOf(UpgradeGlyph glyph) => GlyphStart + (int)glyph;

        /// <summary>RGBA premultiplicado, <see cref="Size"/> × <see cref="Size"/>, fila 0 arriba.</summary>
        public static float[] Build()
        {
            var atlas = new float[Size * Size * 4];

            Fill(atlas, TreeSprite.White, (x, y) => (1f, 1f));
            Fill(atlas, TreeSprite.Glow, (x, y) =>
            {
                float r2 = Math.Min(1f, x * x + y * y);
                const float k = 4.2f;
                return (1f, ((float)Math.Exp(-k * r2) - (float)Math.Exp(-k)) / (1f - (float)Math.Exp(-k)));
            });
            Fill(atlas, TreeSprite.Dot, (x, y) =>
            {
                float r = (float)Math.Sqrt(x * x + y * y);
                float core = Clamp01(0.5f - (r - 0.2f) * PixelsPerUnit);
                float halo = (float)Math.Exp(-9f * r * r) * (1f - Smooth(0.85f, 1f, r));
                return (1f, Math.Max(core, halo));
            });

            Shape ring = G.Ring(0f, 0f, 0.82f, 0.1f);
            Fill(atlas, TreeSprite.Ring, (x, y) => (1f, Coverage(ring, x, y)));

            var select = new GlyphCanvas(Cell);
            select.Paint(G.Ring(0f, 0f, 0.86f, 0.05f));
            for (int i = 0; i < 4; i++)
            {
                float angle = i * (float)Math.PI / 2f;
                float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                select.Paint(G.Poly(
                    0.66f * cos, 0.66f * sin,
                    0.84f * cos - 0.09f * sin, 0.84f * sin + 0.09f * cos,
                    0.84f * cos + 0.09f * sin, 0.84f * sin - 0.09f * cos));
                float diagonal = angle + (float)Math.PI / 4f;
                select.Paint(G.Circle(0.86f * (float)Math.Cos(diagonal), 0.86f * (float)Math.Sin(diagonal), 0.04f));
            }

            Copy(atlas, CellOf(TreeSprite.SelectRing), select);

            // Perfil de línea: se muestrea solo la columna central; núcleo sólido y bordes suaves.
            Fill(atlas, TreeSprite.Line, (x, y) => (1f, Clamp01(1.6f * (1f - Math.Abs(y)))));

            Shape tile = G.Box(0f, 0f, 0.82f, 0.82f, 0.24f);
            Face(atlas, TreeSprite.TileFace, tile, 11);
            Outline(atlas, TreeSprite.TileBorder, tile, 0.075f);

            Shape diamond = G.Box(0f, 0f, 0.6f, 0.6f, 0.13f, 45f);
            Face(atlas, TreeSprite.DiamondFace, diamond, 23);
            Outline(atlas, TreeSprite.DiamondBorder, diamond, 0.07f);

            Shape medallion = G.Circle(0f, 0f, 0.84f);
            Face(atlas, TreeSprite.Medallion, medallion, 37);
            Outline(atlas, TreeSprite.MedallionBorder, medallion, 0.07f);

            Runes(atlas);
            Parchment(atlas);

            Fill(atlas, TreeSprite.Smoke, (x, y) => (1f, SmokeAlpha(x, y, 5)));
            Fill(atlas, TreeSprite.Smoke2, (x, y) => (1f, SmokeAlpha(x, y, 19)));
            Fill(atlas, TreeSprite.InkStroke, InkStrokePixel);
            Fill(atlas, TreeSprite.InkBlot, InkBlotPixel);

            Shape droplet = G.Taper(-0.42f, 0f, 0.86f, 0f, 0.84f, 0.02f);
            Fill(atlas, TreeSprite.Droplet, (x, y) => (1f, Coverage(droplet, x, y)));

            Shape spark = G.Star(0f, 0f, 4, 0.96f, 0.13f);
            Fill(atlas, TreeSprite.Spark, (x, y) =>
            {
                float r2 = x * x + y * y;
                return (1f, Math.Max(Coverage(spark, x, y), 0.8f * (float)Math.Exp(-14f * r2)));
            });

            Shape badge = G.Box(0f, 0f, 0.92f, 0.92f, 0.5f);
            Fill(atlas, TreeSprite.Badge, (x, y) => (1f, Coverage(badge, x, y)));

            Fill(atlas, TreeSprite.Vignette, (x, y) =>
            {
                float r = (float)Math.Sqrt(x * x + y * y);
                return (1f, Smooth(0.42f, 1.3f, r));
            });

            var glyph = new GlyphCanvas(Cell);
            for (int i = 1; i < TreeGlyphs.Count; i++)
            {
                glyph.Clear();
                TreeGlyphs.Draw((UpgradeGlyph)i, glyph);
                Copy(atlas, CellOf((UpgradeGlyph)i), glyph);
            }

            return atlas;
        }

        // ------------------------------------------------------------ Piezas

        /// <summary>Cara con relieve: más clara arriba, bisel con luz arriba a la izquierda, grano y manchas.</summary>
        private static void Face(float[] atlas, TreeSprite sprite, Shape shape, int seed)
        {
            Fill(atlas, sprite, (x, y) =>
            {
                float distance = shape.Distance(x, y);
                float alpha = Clamp01(0.5f - distance * PixelsPerUnit);
                if (alpha <= 0f)
                {
                    return (0f, 0f);
                }

                float inside = -distance;
                const float step = 0.004f;
                float gx = shape.Distance(x + step, y) - shape.Distance(x - step, y);
                float gy = shape.Distance(x, y + step) - shape.Distance(x, y - step);
                float length = (float)Math.Sqrt(gx * gx + gy * gy) + 1e-6f;
                float light = (gx * -0.6f + gy * 0.8f) / length;
                float bevel = Clamp01(1f - inside / 0.11f);
                bevel *= bevel;

                float lum = 0.9f + 0.07f * y;
                lum += 0.22f * light * bevel;
                lum -= 0.05f * bevel;
                lum *= 1f - 0.4f * Clamp01(1f - inside / 0.035f);
                lum *= 1f + 0.07f * (Fbm(x * 7f, y * 7f, seed) * 2f - 1f);
                lum *= 1f - 0.08f * Smooth(0.55f, 0.8f, Fbm(x * 2.4f + 10f, y * 2.4f, seed + 7));
                return (Clamp01(lum), alpha);
            });
        }

        private static void Outline(float[] atlas, TreeSprite sprite, Shape shape, float width)
        {
            Fill(atlas, sprite, (x, y) =>
                (1f, Clamp01(0.5f - (Math.Abs(shape.Distance(x, y)) - 0.5f * width) * PixelsPerUnit)));
        }

        private static void Runes(float[] atlas)
        {
            var canvas = new GlyphCanvas(Cell);
            canvas.Paint(G.Ring(0f, 0f, 0.94f, 0.022f));
            canvas.Paint(G.Ring(0f, 0f, 0.74f, 0.018f));
            uint state = 12345u;
            for (int i = 0; i < 48; i++)
            {
                float angle = i * 2f * (float)Math.PI / 48f;
                float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                if (i % 12 == 0)
                {
                    canvas.Paint(G.Box(0.84f * cos, 0.84f * sin, 0.05f, 0.05f, 0f, angle * 180f / (float)Math.PI + 45f));
                    continue;
                }

                // Marcas de distinta longitud, como una escritura que no se entiende.
                state = state * 1664525u + 1013904223u;
                float inner = i % 4 == 0 ? 0.77f : 0.8f + 0.06f * ((state >> 8) % 100) / 100f;
                canvas.Paint(G.Line(inner * cos, inner * sin, 0.91f * cos, 0.91f * sin, i % 4 == 0 ? 0.03f : 0.02f));
                if (i % 3 == 1)
                {
                    float mid = 0.5f * (inner + 0.91f);
                    float tangentX = -sin * 0.035f, tangentY = cos * 0.035f;
                    canvas.Paint(G.Line(mid * cos - tangentX, mid * sin - tangentY, mid * cos + tangentX, mid * sin + tangentY, 0.018f));
                }
            }

            Copy(atlas, CellOf(TreeSprite.RuneRing), canvas);
        }

        /// <summary>Pergamino para la ficha (se dibuja en 9 trozos): bordes quemados, grano y doble filete.</summary>
        private static void Parchment(float[] atlas)
        {
            Shape panel = G.Box(0f, 0f, 0.97f, 0.97f, 0.14f);
            Fill(atlas, TreeSprite.Parchment, (x, y) =>
            {
                float distance = panel.Distance(x, y);
                float alpha = Clamp01(0.5f - distance * PixelsPerUnit);
                if (alpha <= 0f)
                {
                    return (0f, 0f);
                }

                float inside = -distance;
                float lum = 1f;
                lum *= 1f - 0.26f * Smooth(0.24f, 0f, inside);
                lum *= 1f + 0.05f * (Fbm(x * 6f, y * 6f, 3) * 2f - 1f);
                float rule = Clamp01(1f - Math.Abs(inside - 0.1f) * PixelsPerUnit / 0.9f);
                lum *= 1f - 0.62f * rule;
                lum *= 1f - 0.55f * Clamp01(1f - inside * PixelsPerUnit / 1.4f);
                return (Clamp01(lum), alpha);
            });
        }

        /// <summary>
        /// Pincelada horizontal de tinta (respaldo del marcador): cuerpo gordo, borde mordido,
        /// extremos que se afinan y se abren en cerdas secas.
        /// </summary>
        private static (float lum, float alpha) InkStrokePixel(float x, float y)
        {
            float along = Clamp01((x + 0.96f) / 1.92f);
            float body = 0.62f * (float)Math.Pow(Math.Sin(Math.PI * Math.Min(1f, along * 1.04f)), 0.42f);
            body *= 0.86f + 0.22f * Fbm(x * 1.6f + 4f, 0.5f, 41);
            float edge = body + 0.07f * (Fbm(x * 9f, y * 9f, 43) - 0.5f);
            float alpha = Clamp01((edge - Math.Abs(y + 0.04f * (float)Math.Sin(x * 2.3f))) * PixelsPerUnit * 0.5f);

            // Cerdas: rayas a lo largo que se secan hacia la cola (derecha) y un poco en la cabeza.
            float dry = Smooth(0.55f, 1f, along) + 0.5f * Smooth(0.1f, 0f, along);
            float bristle = Fbm(x * 1.2f, y * 26f, 47);
            alpha *= 1f - Clamp01(dry) * Smooth(0.42f, 0.62f, bristle);
            float lum = 0.86f + 0.14f * Fbm(x * 3f, y * 3f, 49);
            return (lum, alpha);
        }

        /// <summary>Mancha de tinta: un charco redondo con gotas salpicadas alrededor.</summary>
        private static (float lum, float alpha) InkBlotPixel(float x, float y)
        {
            float r = (float)Math.Sqrt(x * x + y * y);
            float angle = (float)Math.Atan2(y, x);
            float wobble = 0.08f * (float)Math.Sin(angle * 5f + 1.3f) + 0.05f * (float)Math.Sin(angle * 9f + 0.4f);
            float distance = r - (0.5f + wobble + 0.06f * (Fbm(x * 4f, y * 4f, 53) - 0.5f));
            float alpha = Clamp01(0.5f - distance * PixelsPerUnit);
            uint state = 977u;
            for (int i = 0; i < 9; i++)
            {
                state = state * 1664525u + 1013904223u;
                float a = (state >> 8) % 1000 / 1000f * 2f * (float)Math.PI;
                state = state * 1664525u + 1013904223u;
                float d = 0.66f + 0.26f * ((state >> 8) % 1000 / 1000f);
                float size = 0.035f + 0.05f * (1f - (d - 0.66f) / 0.26f);
                float dx = x - d * (float)Math.Cos(a), dy = y - d * (float)Math.Sin(a);
                alpha = Math.Max(alpha, Clamp01(0.5f - ((float)Math.Sqrt(dx * dx + dy * dy) - size) * PixelsPerUnit));
            }

            return (0.9f + 0.1f * Fbm(x * 5f, y * 5f, 59), alpha);
        }

        private static float SmokeAlpha(float x, float y, int seed)
        {
            float r = (float)Math.Sqrt(x * x + y * y);
            float radial = Smooth(1f, 0.15f, r);
            float noise = Fbm(x * 1.8f + seed, y * 1.8f - seed, seed);
            return Clamp01((noise * 1.3f - 0.15f) * radial * radial * 1.2f);
        }

        // ------------------------------------------------------------ Celdas

        private static void Fill(float[] atlas, TreeSprite sprite, Func<float, float, (float lum, float alpha)> pixel)
        {
            int cell = CellOf(sprite);
            int left = cell % Columns * Cell;
            int top = cell / Columns * Cell;
            for (int j = 0; j < Cell; j++)
            {
                float y = 1f - (j + 0.5f) / PixelsPerUnit;
                for (int i = 0; i < Cell; i++)
                {
                    float x = (i + 0.5f) / PixelsPerUnit - 1f;
                    (float lum, float alpha) = pixel(x, y);
                    int index = ((top + j) * Size + left + i) * 4;
                    float value = lum * alpha;
                    atlas[index] = value;
                    atlas[index + 1] = value;
                    atlas[index + 2] = value;
                    atlas[index + 3] = alpha;
                }
            }
        }

        private static void Copy(float[] atlas, int cell, GlyphCanvas canvas)
        {
            int left = cell % Columns * Cell;
            int top = cell / Columns * Cell;
            for (int j = 0; j < Cell; j++)
            {
                for (int i = 0; i < Cell; i++)
                {
                    float alpha = Clamp01(canvas.Alpha[j * Cell + i]);
                    int index = ((top + j) * Size + left + i) * 4;
                    atlas[index] = alpha;
                    atlas[index + 1] = alpha;
                    atlas[index + 2] = alpha;
                    atlas[index + 3] = alpha;
                }
            }
        }

        // ------------------------------------------------------------ Utilidades

        private static float Coverage(Shape shape, float x, float y) => Clamp01(0.5f - shape.Distance(x, y) * PixelsPerUnit);

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        private static float Smooth(float edge0, float edge1, float value)
        {
            float t = Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed);
            float c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        /// <summary>Ruido fractal 0..1.</summary>
        private static float Fbm(float x, float y, int seed)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int octave = 0; octave < 4; octave++)
            {
                sum += amplitude * ValueNoise(x, y, seed + octave * 31);
                total += amplitude;
                x *= 2.03f;
                y *= 2.03f;
                amplitude *= 0.5f;
            }

            return sum / total;
        }
    }
}
