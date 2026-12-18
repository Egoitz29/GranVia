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
        InkBlot = 21,
    }

    /// <summary>
    /// Pinta el atlas del árbol de mejoras en estilo low poly, como el resto del juego: fichas, rombos y
    /// medallón como gemas facetadas, anillo de runas poligonal, pergamino de esquinas cortadas, brillos
    /// en escalones, humo en triángulos, esquirlas y los iconos de <see cref="TreeGlyphs"/>.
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
            // Brillo en escalones octogonales: luz facetada, no un degradado liso.
            Fill(atlas, TreeSprite.Glow, (x, y) =>
            {
                float r = Math.Min(1f, PolygonRadius(x, y, 8));
                const float k = 4.2f;
                float value = ((float)Math.Exp(-k * r * r) - (float)Math.Exp(-k)) / (1f - (float)Math.Exp(-k));
                return (1f, Steps(value, 6f));
            });
            Fill(atlas, TreeSprite.Dot, (x, y) =>
            {
                float r = PolygonRadius(x, y, 6);
                float core = Clamp01(0.5f - (r - 0.24f) * PixelsPerUnit);
                float halo = 0.16f * Clamp01(0.5f - (r - 0.5f) * PixelsPerUnit) + 0.05f * Clamp01(0.5f - (r - 0.8f) * PixelsPerUnit);
                return (1f, Math.Max(core, halo));
            });

            Shape ring = G.Ring(0f, 0f, 0.82f, 0.1f);
            Fill(atlas, TreeSprite.Ring, (x, y) => (1f, Coverage(ring, x, y)));

            var select = new GlyphCanvas(Cell);
            select.Paint(new OutlineShape(G.Ngon(0f, 0f, 0.86f, 8, -90f), 0.025f));
            for (int i = 0; i < 4; i++)
            {
                float angle = i * (float)Math.PI / 2f;
                float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                select.Paint(G.Poly(
                    0.64f * cos, 0.64f * sin,
                    0.86f * cos - 0.11f * sin, 0.86f * sin + 0.11f * cos,
                    0.86f * cos + 0.11f * sin, 0.86f * sin - 0.11f * cos));
                float diagonal = angle + (float)Math.PI / 4f;
                select.Paint(G.Box(0.84f * (float)Math.Cos(diagonal), 0.84f * (float)Math.Sin(diagonal), 0.045f, 0.045f, 0f, 45f));
            }

            Copy(atlas, CellOf(TreeSprite.SelectRing), select);

            // Perfil de línea: se muestrea solo la columna central; núcleo sólido y borde nítido.
            Fill(atlas, TreeSprite.Line, (x, y) => (1f, Clamp01(2.6f * (1f - Math.Abs(y)))));

            // Fichas, rombos y medallones: gemas facetadas, cada cara de un tono según la luz.
            float[] tile = Chamfered(0.82f, 0.82f, 0.27f);
            Gem(atlas, TreeSprite.TileFace, tile, 0.15f);
            Outline(atlas, TreeSprite.TileBorder, new PolygonShape(tile), 0.075f);

            float[] diamond = { 0.88f, 0f, 0f, 0.88f, -0.88f, 0f, 0f, -0.88f };
            Gem(atlas, TreeSprite.DiamondFace, diamond, 0.17f);
            Outline(atlas, TreeSprite.DiamondBorder, new PolygonShape(diamond), 0.07f);

            float[] medallion = G.Regular(0f, 0f, 0.86f, 12, 90f + 15f);
            Gem(atlas, TreeSprite.Medallion, medallion, 0.13f);
            Outline(atlas, TreeSprite.MedallionBorder, new PolygonShape(medallion), 0.07f);

            Runes(atlas);
            Parchment(atlas);

            Fill(atlas, TreeSprite.Smoke, (x, y) => (1f, Shards(x, y, 5)));
            Fill(atlas, TreeSprite.Smoke2, (x, y) => (1f, Shards(x, y, 19)));
            Fill(atlas, TreeSprite.InkBlot, InkBlotPixel);

            Shape droplet = G.Poly(0.9f, 0f, -0.06f, 0.24f, -0.8f, 0f, -0.06f, -0.24f);
            Fill(atlas, TreeSprite.Droplet, (x, y) => (1f, Coverage(droplet, x, y)));

            Shape spark = G.Star(0f, 0f, 4, 0.96f, 0.13f);
            Shape sparkCore = G.Poly(0.3f, 0f, 0f, 0.3f, -0.3f, 0f, 0f, -0.3f);
            Fill(atlas, TreeSprite.Spark, (x, y) => (1f, Math.Max(Coverage(spark, x, y), 0.55f * Coverage(sparkCore, x, y))));

            Shape badge = new PolygonShape(Chamfered(0.92f, 0.92f, 0.46f));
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

        /// <summary>Luz de las facetas: de arriba a la izquierda.</summary>
        private const float LightX = -0.55f, LightY = 0.835f;

        /// <summary>
        /// Gema low poly de un polígono convexo (vértices en sentido antihorario): un bisel inclinado
        /// por lado y una cara de arriba en pirámide baja. Cada faceta es de un solo tono, según mire
        /// a la luz; sin grano ni manchas.
        /// </summary>
        private static void Gem(float[] atlas, TreeSprite sprite, float[] polygon, float bevel)
        {
            var shape = new PolygonShape(polygon);
            int count = polygon.Length / 2;
            var normalX = new float[count];
            var normalY = new float[count];
            var offset = new float[count];
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                float ex = polygon[2 * j] - polygon[2 * i], ey = polygon[2 * j + 1] - polygon[2 * i + 1];
                float length = (float)Math.Sqrt(ex * ex + ey * ey);
                normalX[i] = ey / length;
                normalY[i] = -ex / length;
                offset[i] = normalX[i] * polygon[2 * i] + normalY[i] * polygon[2 * i + 1];
            }

            Fill(atlas, sprite, (x, y) =>
            {
                float alpha = Clamp01(0.5f - shape.Distance(x, y) * PixelsPerUnit);
                if (alpha <= 0f)
                {
                    return (0f, 0f);
                }

                // La faceta es la del lado más cercano (en un polígono convexo, su eje medio la reparte).
                int facet = 0;
                float inside = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    float distance = offset[i] - (normalX[i] * x + normalY[i] * y);
                    if (distance < inside)
                    {
                        inside = distance;
                        facet = i;
                    }
                }

                float light = normalX[facet] * LightX + normalY[facet] * LightY;
                float lum = inside < bevel ? 0.72f + 0.25f * light : 0.93f + 0.05f * light;
                lum *= 1f - 0.35f * Clamp01(1f - inside * PixelsPerUnit / 1.6f);
                return (Clamp01(lum), alpha);
            });
        }

        private static void Outline(float[] atlas, TreeSprite sprite, Shape shape, float width)
        {
            Fill(atlas, sprite, (x, y) =>
                (1f, Clamp01(0.5f - (Math.Abs(shape.Distance(x, y)) - 0.5f * width) * PixelsPerUnit)));
        }

        /// <summary>Anillo ritual facetado: dos polígonos de 16 lados con dientes triangulares.</summary>
        private static void Runes(float[] atlas)
        {
            var canvas = new GlyphCanvas(Cell);
            canvas.Paint(new OutlineShape(G.Ngon(0f, 0f, 0.94f, 16), 0.013f));
            canvas.Paint(new OutlineShape(G.Ngon(0f, 0f, 0.74f, 16), 0.01f));
            uint state = 12345u;
            for (int i = 0; i < 48; i++)
            {
                float angle = i * 2f * (float)Math.PI / 48f;
                float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                if (i % 12 == 0)
                {
                    canvas.Paint(G.Box(0.84f * cos, 0.84f * sin, 0.06f, 0.06f, 0f, angle * 180f / (float)Math.PI + 45f));
                    continue;
                }

                if (i % 2 == 1)
                {
                    canvas.Paint(G.Box(0.86f * cos, 0.86f * sin, 0.018f, 0.018f, 0f, angle * 180f / (float)Math.PI + 45f));
                    continue;
                }

                // Dientes de distinta altura, como una escritura que no se entiende.
                state = state * 1664525u + 1013904223u;
                float tip = i % 4 == 0 ? 0.77f : 0.8f + 0.05f * ((state >> 8) % 100) / 100f;
                const float half = 0.045f;
                canvas.Paint(G.Poly(
                    0.91f * cos - half * sin, 0.91f * sin + half * cos,
                    tip * cos, tip * sin,
                    0.91f * cos + half * sin, 0.91f * sin - half * cos));
            }

            Copy(atlas, CellOf(TreeSprite.RuneRing), canvas);
        }

        /// <summary>Pergamino para la ficha (se dibuja en 9 trozos): esquinas cortadas, bisel facetado y filete.</summary>
        private static void Parchment(float[] atlas)
        {
            float[] polygon = Chamfered(0.97f, 0.97f, 0.2f);
            var panel = new PolygonShape(polygon);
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
                if (inside < 0.1f)
                {
                    // El bisel: cada lado y cada chaflán con su tono.
                    (float nx, float ny) = NearestNormal(polygon, x, y);
                    lum = 0.8f + 0.14f * (nx * LightX + ny * LightY);
                }

                float rule = Clamp01(1f - Math.Abs(inside - 0.17f) * PixelsPerUnit / 0.9f);
                lum *= 1f - 0.55f * rule;
                lum *= 1f - 0.5f * Clamp01(1f - inside * PixelsPerUnit / 1.4f);
                return (Clamp01(lum), alpha);
            });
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

        /// <summary>
        /// Humo low poly: un mosaico de triángulos, cada uno de un solo valor (el de su centro), que
        /// se apaga hacia el borde.
        /// </summary>
        private static float Shards(float x, float y, int seed)
        {
            const float size = 0.19f;
            float shift = seed * 0.37f;
            float gx = x / size + shift, gy = y / size;
            int ix = (int)Math.Floor(gx), iy = (int)Math.Floor(gy);
            float fx = gx - ix, fy = gy - iy;
            bool flip = ((ix + iy) & 1) == 0;
            int triangle;
            float cx, cy;
            if (flip)
            {
                triangle = fx > fy ? 0 : 1;
                cx = triangle == 0 ? 2f / 3f : 1f / 3f;
                cy = triangle == 0 ? 1f / 3f : 2f / 3f;
            }
            else
            {
                triangle = fx + fy < 1f ? 0 : 1;
                cx = cy = triangle == 0 ? 1f / 3f : 2f / 3f;
            }

            float centerX = (ix + cx - shift) * size, centerY = (iy + cy) * size;
            float r = (float)Math.Sqrt(centerX * centerX + centerY * centerY);
            float radial = Smooth(1f, 0.15f, r);
            float noise = Fbm(centerX * 1.8f + seed, centerY * 1.8f - seed, seed);
            float value = Clamp01((noise * 1.3f - 0.15f) * radial * radial * 1.2f);
            return value * (0.75f + 0.5f * Hash(ix, iy * 2 + triangle, seed));
        }

        // ------------------------------------------------------------ Polígonos

        /// <summary>Rectángulo con las esquinas cortadas a 45° (octógono), en sentido antihorario.</summary>
        private static float[] Chamfered(float halfX, float halfY, float chamfer) => new[]
        {
            halfX, -halfY + chamfer, halfX, halfY - chamfer,
            halfX - chamfer, halfY, -halfX + chamfer, halfY,
            -halfX, halfY - chamfer, -halfX, -halfY + chamfer,
            -halfX + chamfer, -halfY, halfX - chamfer, -halfY,
        };

        /// <summary>Normal hacia fuera del lado más cercano de un polígono convexo antihorario.</summary>
        private static (float x, float y) NearestNormal(float[] polygon, float x, float y)
        {
            int count = polygon.Length / 2;
            float best = float.MaxValue, bestX = 0f, bestY = 1f;
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                float ex = polygon[2 * j] - polygon[2 * i], ey = polygon[2 * j + 1] - polygon[2 * i + 1];
                float length = (float)Math.Sqrt(ex * ex + ey * ey);
                float nx = ey / length, ny = -ex / length;
                float distance = nx * (polygon[2 * i] - x) + ny * (polygon[2 * i + 1] - y);
                if (distance < best)
                {
                    best = distance;
                    bestX = nx;
                    bestY = ny;
                }
            }

            return (bestX, bestY);
        }

        /// <summary>«Radio» poligonal: 1 en el borde de un polígono regular de <paramref name="sides"/> lados y apotema 1.</summary>
        private static float PolygonRadius(float x, float y, int sides)
        {
            float best = 0f;
            for (int i = 0; i < sides; i++)
            {
                float angle = (i + 0.5f) * 2f * (float)Math.PI / sides;
                best = Math.Max(best, x * (float)Math.Cos(angle) + y * (float)Math.Sin(angle));
            }

            return best;
        }

        /// <summary>Valor en <paramref name="count"/> escalones, con un paso corto entre ellos.</summary>
        private static float Steps(float value, float count)
        {
            float scaled = value * count;
            float floor = (float)Math.Floor(scaled);
            return Clamp01((floor + Smooth(0.42f, 0.58f, scaled - floor)) / count);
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
