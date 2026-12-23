using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Lo común de la interfaz fuera del árbol (marcador, armas, la Lista, portada y final): la paleta de la
    /// Muerte de <c>Docs/GuiaDeEstilo.md</c>, el mismo atlas y la misma tanda de GL que el árbol de mejoras
    /// (<see cref="TreeAtlasPainter"/>, <see cref="TreeBatch"/>) y el texto con la letra de <see cref="GameFonts"/>.
    ///
    /// Todo en píxeles de pantalla; las medidas se dan para 1080 de alto y se multiplican por <see cref="Unit"/>.
    /// Uso en OnGUI, solo en Repaint: <see cref="Begin"/>, formas, <see cref="End"/>, y luego el texto encima.
    /// </summary>
    internal static class HudPainter
    {
        // Paleta (guía de estilo, «La Muerte»).
        public static readonly Color Bone = Hex(0xDECFAD);
        public static readonly Color BoneWarm = Hex(0xEDD9A8);
        public static readonly Color BoneDim = Hex(0x9E9480);
        public static readonly Color Ink = Hex(0x171112);
        public static readonly Color InkBrown = Hex(0x231A17);
        public static readonly Color Violet = Hex(0xAD8AFF); // El filo violeta del contagio (InkFx.ShadowViolet): sustituye al oro de la UI.
        public static readonly Color VioletDeep = Hex(0x7A5BC4);
        public static readonly Color Ember = Hex(0xFF4D1F);
        public static readonly Color Crimson = Hex(0xDB3324);
        public static readonly Color Parchment = Hex(0xEDDEBD);
        public static readonly Color Aura = Hex(0x70DBE6);

        /// <summary>Tinta de pluma sobre pergamino (la de la ficha del árbol), y su rojo.</summary>
        public static readonly Color PenInk = new Color(0.15f, 0.11f, 0.1f);
        public static readonly Color RedInk = new Color(0.6f, 0.13f, 0.09f);

        /// <summary>Cara de las fichas apagadas y de los medallones (las del árbol).</summary>
        public static readonly Color DarkFace = new Color(0.2f, 0.19f, 0.19f);
        public static readonly Color MedalFace = new Color(0.12f, 0.11f, 0.11f);

        private static TreeBatch _batch;
        private static GUIStyle _style;
        private static HudTextCache _texts;

        /// <summary>Píxeles por unidad de diseño (todo está medido para 1080 de alto).</summary>
        public static float Unit => Mathf.Max(0.6f, Screen.height / 1080f);

        private static TreeBatch Batch
        {
            get
            {
                if (_batch == null || !_batch.Ready)
                {
                    _batch = new TreeBatch();
                }

                return _batch.Ready ? _batch : null;
            }
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        // ------------------------------------------------------------ Formas

        /// <summary>Abre la tanda de formas. Si no hay shader, devuelve false y no hay que dibujar ni llamar a End.</summary>
        public static bool Begin()
        {
            TreeBatch batch = Batch;
            if (batch == null)
            {
                return false;
            }

            batch.Begin();
            return true;
        }

        public static void End() => _batch.End();

        public static void Fill(Rect rect, Color color, float additive = 0f) => _batch.Fill(rect, color, additive);

        public static void Sprite(TreeSprite sprite, Vector2 center, Vector2 size, Color color, float degrees = 0f, float additive = 0f) =>
            _batch.Sprite(TreeAtlas.Uv(sprite), center, size, degrees, color, additive);

        public static void Sprite(TreeSprite sprite, Vector2 center, float size, Color color, float degrees = 0f, float additive = 0f) =>
            _batch.Sprite(TreeAtlas.Uv(sprite), center, new Vector2(size, size), degrees, color, additive);

        public static void Glyph(UpgradeGlyph glyph, Vector2 center, float size, Color color, float degrees = 0f, float additive = 0f) =>
            _batch.Glyph(glyph, center, size, color, additive, degrees);

        /// <summary>
        /// Un trozo de una pieza del atlas (<c>TreeAtlas.Uv</c>), en su sitio dentro de la pieza entera, que iría en
        /// <paramref name="center"/> con tamaño <paramref name="size"/>. <paramref name="part"/> va de 0 a 1 con el origen abajo a la izquierda.
        /// </summary>
        public static void Part(Rect uv, Rect part, Vector2 center, Vector2 size, Color color, float additive = 0f)
        {
            if (part.width <= 0f || part.height <= 0f)
            {
                return;
            }

            var cut = new Rect(uv.x + part.x * uv.width, uv.y + part.y * uv.height, part.width * uv.width, part.height * uv.height);
            Vector2 offset = part.center - new Vector2(0.5f, 0.5f);
            _batch.Sprite(cut, center + new Vector2(offset.x * size.x, -offset.y * size.y), new Vector2(part.width * size.x, part.height * size.y), 0f, color, additive);
        }

        public static void Line(Vector2 a, Vector2 b, float width, Color color, float additive = 0f) => _batch.Line(a, b, width, color, additive);

        /// <summary>Raya cuyo grosor pasa de <paramref name="widthA"/> en a hasta <paramref name="widthB"/> en b.</summary>
        public static void Taper(Vector2 a, Vector2 b, float widthA, float widthB, Color color, float additive = 0f) =>
            _batch.Taper(a, b, widthA, widthB, color, additive);

        /// <summary>Arco suave; grados desde arriba, en el sentido de las agujas del reloj.</summary>
        public static void Arc(Vector2 center, float radius, float width, float fromDegrees, float sweepDegrees, Color color, float additive = 0f) =>
            _batch.Arc(center, radius, width, fromDegrees, sweepDegrees, color, additive);

        /// <summary>Arco de pluma ancha (grueso y fino como la letra gótica, con los extremos afilados). Ver <see cref="TreeBatch.PenArc"/>.</summary>
        public static void PenArc(Vector2 center, float radius, float thick, float thin, float nibDegrees, float taperIn, float taperOut,
            float fromDegrees, float sweepDegrees, Color color, float additive = 0f) =>
            _batch.PenArc(center, radius, thick, thin, nibDegrees, taperIn, taperOut, fromDegrees, sweepDegrees, color, additive);

        /// <summary>Gajo macizo de una rueda. Ver <see cref="TreeBatch.Sector"/>.</summary>
        public static void Sector(Vector2 center, float inner, float outer, float middleDegrees, float sweepDegrees, float gap, Color color) =>
            _batch.Sector(center, inner, outer, middleDegrees, sweepDegrees, gap, color);

        /// <summary>El filo de un <see cref="Sector"/>.</summary>
        public static void SectorBorder(Vector2 center, float inner, float outer, float middleDegrees, float sweepDegrees, float gap, float width, Color color, float additive = 0f) =>
            _batch.SectorBorder(center, inner, outer, middleDegrees, sweepDegrees, gap, width, color, additive);

        public static void NineSlice(TreeSprite sprite, Rect rect, float sourceBorder, float border, Color color) =>
            _batch.NineSlice(sprite, rect, sourceBorder, border, color);

        /// <summary>Sombra o brillo suave (con <paramref name="additive"/> = 1 suma luz).</summary>
        public static void Glow(Vector2 center, Vector2 size, Color color, float additive = 0f) =>
            _batch.Sprite(TreeAtlas.Uv(TreeSprite.Glow), center, size, 0f, color, additive);

        /// <summary>
        /// Respaldo de tinta para que el texto se lea sobre la calle soleada: una sombra ancha y suave y otra más
        /// densa hacia la esquina de la pantalla (<paramref name="corner"/>), sin bordes.
        /// </summary>
        public static void InkBacking(Vector2 center, Vector2 size, float alpha, Vector2 corner)
        {
            Glow(center, size * 1.25f, WithAlpha(Ink, 0.55f * alpha));
            Glow(Vector2.Lerp(center, corner, 0.35f), size * 0.8f, WithAlpha(Ink, 0.4f * alpha));
        }

        /// <summary>Filete del árbol: dos rayas con un rombo en medio.</summary>
        public static void Ornament(Vector2 center, float halfWidth, Color color)
        {
            float u = Unit;
            float gap = 12f * u;
            Line(new Vector2(center.x - halfWidth, center.y), new Vector2(center.x - gap, center.y), 1.4f * u, color);
            Line(new Vector2(center.x + gap, center.y), new Vector2(center.x + halfWidth, center.y), 1.4f * u, color);
            Sprite(TreeSprite.DiamondFace, center, 13f * u, WithAlpha(color, Mathf.Min(1f, color.a * 1.8f)));
        }

        /// <summary>Medallón de hueso con su borde (el del botón de cerrar del árbol).</summary>
        public static void Medal(Vector2 center, float size, Color face, Color border)
        {
            Sprite(TreeSprite.Medallion, center, size, face);
            Sprite(TreeSprite.MedallionBorder, center, size, border);
        }

        /// <summary>Ficha con relieve, como las mejoras del árbol.</summary>
        public static void Tile(Vector2 center, float size, Color face, Color border)
        {
            Sprite(TreeSprite.TileFace, center, size, face);
            Sprite(TreeSprite.TileBorder, center, size, border);
        }

        /// <summary>Rectángulo hueco girado (marco del sello de la Lista).</summary>
        public static void Frame(Vector2 center, Vector2 halfSize, float degrees, float width, Color color)
        {
            float radians = degrees * Mathf.Deg2Rad;
            var right = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * halfSize.x;
            var down = new Vector2(-Mathf.Sin(radians), Mathf.Cos(radians)) * halfSize.y;
            Vector2 a = center - right - down, b = center + right - down, c = center + right + down, d = center - right + down;
            Line(a, b, width, color);
            Line(b, c, width, color);
            Line(c, d, width, color);
            Line(d, a, width, color);
        }

        /// <summary>
        /// Barra de tinta: un surco oscuro, la parte llena encima y un rombo con brillo en la punta.
        /// <paramref name="fill"/> de 0 a 1, de izquierda a derecha.
        /// </summary>
        public static void Bar(Vector2 from, float length, float fill, float width, Color color, float alpha)
        {
            float u = Unit;
            var to = new Vector2(from.x + length, from.y);
            Line(from, to, width + 3f * u, WithAlpha(Ink, 0.55f * alpha));
            Line(from, to, width, WithAlpha(Bone, 0.16f * alpha));
            fill = Mathf.Clamp01(fill);
            if (fill <= 0f)
            {
                return;
            }

            var tip = new Vector2(from.x + length * fill, from.y);
            Line(from, tip, width, WithAlpha(color, alpha));
            Glow(tip, Vector2.one * 4f * (width + 6f * u), WithAlpha(color, 0.35f * alpha), 1f);
            Sprite(TreeSprite.DiamondFace, tip, width + 7f * u, WithAlpha(Color.Lerp(color, Color.white, 0.35f), alpha));
        }

        // ------------------------------------------------------------ Texto

        /// <summary>Tamaño de letra en píxeles para un tamaño de diseño (a 1080 de alto).</summary>
        public static int FontSize(float size) => Mathf.Max(8, Mathf.RoundToInt(size * Unit));

        // Uno reutilizado: medir el texto en cada OnGUI creaba un GUIContent nuevo (basura cada frame).
        private static readonly GUIContent MeasureContent = new GUIContent();

        public static Vector2 Measure(string text, float size, FontStyle font = FontStyle.Normal)
        {
            GUIStyle style = Style(size, font, TextAnchor.UpperLeft);
            MeasureContent.text = text;
            return style.CalcSize(MeasureContent);
        }

        /// <summary>
        /// Texto con la letra del juego. <paramref name="shadow"/> &gt; 0 le pone debajo una sombra de tinta y un halo
        /// fino (para leerse sobre la calle soleada); 0 para el texto sobre pergamino.
        /// </summary>
        public static void Text(Rect rect, string text, float size, TextAnchor anchor, Color color, FontStyle font = FontStyle.Normal, float shadow = 1f)
        {
            if (string.IsNullOrEmpty(text) || color.a <= 0.003f)
            {
                return;
            }

            GUIStyle style = Style(size, font, anchor);
            float u = Unit;
            float o = Mathf.Max(1f, 1.1f * u);
            var drop = new Vector2(1.2f * u, 2f * u);
            Color haloColor = WithAlpha(Ink, Mathf.Min(1f, 0.28f * color.a * shadow));
            Color dropColor = WithAlpha(Ink, Mathf.Min(1f, 0.75f * color.a * shadow));

            // Lo normal: el texto ya compuesto, pintado con cada color. Girado o ampliado (el sello, el salto de las
            // almas) lo compone IMGUI cada vez, que así sale más fino.
            HudTextCache texts = Texts;
            if (texts != null && GUI.matrix.isIdentity && texts.TryGet(text, style, rect.size, out HudTextCache.Entry entry))
            {
                texts.Begin();
                if (shadow > 0f)
                {
                    texts.Draw(entry, new Vector2(rect.x - o, rect.y), haloColor);
                    texts.Draw(entry, new Vector2(rect.x + o, rect.y), haloColor);
                    texts.Draw(entry, new Vector2(rect.x, rect.y - o), haloColor);
                    texts.Draw(entry, rect.position + drop, dropColor);
                }

                texts.Draw(entry, rect.position, color);
                texts.End();
                return;
            }

            if (shadow > 0f)
            {
                SetColor(style, haloColor);
                GUI.Label(new Rect(rect.x - o, rect.y, rect.width, rect.height), text, style);
                GUI.Label(new Rect(rect.x + o, rect.y, rect.width, rect.height), text, style);
                GUI.Label(new Rect(rect.x, rect.y - o, rect.width, rect.height), text, style);
                SetColor(style, dropColor);
                GUI.Label(new Rect(rect.x + drop.x, rect.y + drop.y, rect.width, rect.height), text, style);
            }

            SetColor(style, color);
            GUI.Label(rect, text, style);
        }

        private static HudTextCache Texts
        {
            get
            {
                if (_texts == null || !_texts.Ready)
                {
                    Shader shader = Resources.Load<Shader>("UpgradeTree/TreeQuad");
                    _texts = shader != null ? new HudTextCache(shader) : null;
                }

                return _texts;
            }
        }

        private static GUIStyle Style(float size, FontStyle font, TextAnchor anchor)
        {
            _style ??= new GUIStyle(GUI.skin.label)
            {
                wordWrap = false,
                richText = false,
                clipping = TextClipping.Overflow,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            };

            // Cada estilo es su propia letra (GameFonts.For): negrita = New Rocker, el resto Grenze.
            _style.font = GameFonts.For(font);
            _style.fontStyle = FontStyle.Normal;
            _style.fontSize = FontSize(size);
            _style.alignment = anchor;
            return _style;
        }

        // IMGUI pinta los colores tal cual en el editor, pero en el juego compilado los pasa a lineal y salen más oscuros:
        // se le dan ya compensados, para que las letras sean del mismo color en los dos sitios.
        private static readonly bool Compensate = !Application.isEditor && QualitySettings.activeColorSpace == ColorSpace.Linear;

        internal static void SetColor(GUIStyle style, Color color)
        {
            color = Compensate ? color.gamma : color;
            style.normal.textColor = color;
            style.hover.textColor = color;
        }

        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
    }
}
