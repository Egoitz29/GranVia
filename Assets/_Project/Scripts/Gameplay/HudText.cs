using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;
using FontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los textos del marcador, ya compuestos. IMGUI vuelve a medir y a colocar todas las letras cada vez que pinta un
    /// texto, aunque no haya cambiado, y cada uno son cinco pinturas (la letra, su sombra y su halo): entre todos, un
    /// milisegundo por fotograma. Aquí cada texto es una malla con sus cinco capas que se guarda de un fotograma a otro
    /// y solo se rehace si cambian las letras, el tamaño, el color o el sitio que le toca a cada capa.
    ///
    /// En el juego compilado sale igual que con IMGUI (se va 3 niveles de 255 como mucho, y en el borde de las letras): el
    /// mismo atlas (un <see cref="FontAsset"/> con sus mismos parámetros), el mismo shader y las mismas cuentas, incluido el
    /// ajuste de cada capa al píxel entero (<see cref="GUIUtility.AlignRectToDevice(Rect)"/>). En el editor IMGUI usa otro
    /// generador, que redondea lo que avanza cada letra, y el suavizado del borde cambia un poco.
    ///
    /// Si a una letra le falta el dibujo, no pinta nada y devuelve false: lo pinta IMGUI (<see cref="HudPainter.Text"/>).
    ///
    /// No hace caso de <c>GUI.color</c> ni de los recortes de <c>GUI.BeginGroup</c>: el marcador no los usa.
    /// </summary>
    internal static class HudText
    {
        // Los del FontAsset que IMGUI se hace para cada letra.
        private const int SamplingSize = 90;
        private const int AtlasPadding = 9;
        private const int AtlasSize = 1024;

        /// <summary>El de las Noto: del chino, el japonés y el coreano salen cientos de dibujos distintos.</summary>
        private const int NotoAtlasSize = 2048;

        /// <summary>Lo que sobresale cada letra por los lados, en puntos del atlas: ahí cae el borde suave.</summary>
        private const float QuadPadding = 6f;

        /// <summary>Tres de halo, una de sombra y la letra encima.</summary>
        private const int Layers = 5;

        /// <summary>Tamaño de letra al que se mide lo que se arriman dos letras: grande, para que salga fino.</summary>
        private const int RulerSize = 2000;

        private const int MaxBlocks = 96;

        private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
            | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        [StructLayout(LayoutKind.Sequential)]
        private struct Corner
        {
            public Vector3 Position;
            public Vector2 Uv;
            public Vector2 Style;
        }

        private static readonly VertexAttributeDescriptor[] Channels =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 0),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2, 0),
        };

        /// <summary>Una letra en el atlas, en puntos a <see cref="SamplingSize"/>.</summary>
        private struct Letter
        {
            public bool Visible;
            public float BearingX, BearingY, Width, Height, Advance;
            public Vector2 UvMin, UvMax;
        }

        /// <summary>Una de las letras del juego (<see cref="GameFonts"/>), con lo que ya se sabe de ella.</summary>
        private sealed class Face
        {
            public Font Font;
            public int AtlasSize;
            public FontAsset Asset;
            public Material Material;
            public float PointSize, Scale, Ascent, Descent;
            public readonly Dictionary<char, Letter> Letters = new Dictionary<char, Letter>();
            public readonly Dictionary<int, float> Kerning = new Dictionary<int, float>();
        }

        /// <summary>Un texto compuesto.</summary>
        private sealed class Block
        {
            public Mesh Mesh;
            public int Capacity;
            public int LastFrame;

            // Lo que dice.
            public string Text;
            public Face Face;
            public int Pixels;
            public bool Shadowed;
            public bool Missing; // Alguna letra no está en el atlas: lo pinta IMGUI.

            // Dónde va.
            public Rect Rect;
            public TextAnchor Anchor;
            public float Unit;
            public Matrix4x4 GuiMatrix;
            public Vector2 Size;
            public readonly Vector2[] Offsets = new Vector2[Layers - 1];
            public Vector3 Origin;
            public int Letters;
            public TextAnchor Composed;

            // Cómo se pinta.
            public Color Color;
            public float Shadow;
            public bool Painted;
        }

        private static readonly Dictionary<Font, Face> Faces = new Dictionary<Font, Face>(); // null si no se ha podido hacer su atlas.
        private static readonly List<Block> Blocks = new List<Block>();
        private static readonly GUIContent RulerContent = new GUIContent();
        private static readonly Vector2[] Offsets = new Vector2[Layers - 1];
        private static GUIStyle _ruler;
        private static Corner[] _corners = new Corner[256];
        private static Color32[] _colors = new Color32[256];

        /// <summary>Pinta el texto. Solo en Repaint. <paramref name="unit"/> es <see cref="HudPainter.Unit"/>, que da la medida de la sombra.</summary>
        public static bool Draw(Rect rect, string text, int pixels, TextAnchor anchor, Color color, Font font, float shadow, float unit)
        {
            Block block = Find(text, font, pixels, shadow > 0f, rect);
            if (block == null || block.Missing)
            {
                return false;
            }

            Matrix4x4 matrix = GUI.matrix;
            if (block.Letters < 0 || !block.Rect.Equals(rect) || block.Anchor != anchor || block.Unit != unit || !block.GuiMatrix.Equals(matrix))
            {
                block.Rect = rect;
                block.Anchor = anchor;
                block.Unit = unit;
                block.GuiMatrix = matrix;
                if (!Place(block))
                {
                    block.Missing = true;
                    return false;
                }
            }

            if (block.Letters == 0)
            {
                return true; // Solo espacios.
            }

            if (!block.Painted || block.Shadow != shadow || !block.Color.Equals(color))
            {
                block.Color = color;
                block.Shadow = shadow;
                block.Painted = true;
                Paint(block);
            }

            // Con las matrices que tiene puestas IMGUI, que ya llevan GUI.matrix.
            block.Face.Material.SetPass(0);
            Graphics.DrawMeshNow(block.Mesh, Matrix4x4.Translate(block.Origin));
            return true;
        }

        /// <summary>Lo que ocupa el texto, como <c>GUIStyle.CalcSize</c>.</summary>
        public static bool Measure(string text, int pixels, Font font, out Vector2 size)
        {
            size = default;
            Face face = GetFace(font);
            if (face == null)
            {
                return false;
            }

            float scale = pixels / face.PointSize * face.Scale;
            float ascent = (float)(face.Ascent * scale), descent = (float)(face.Descent * scale), pen = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                if (!TryGetLetter(face, text, i, out Letter letter))
                {
                    return false;
                }

                pen += (letter.Advance + Kern(face, text, i)) * scale;
            }

            size = new Vector2(Trim(pen), Trim((float)(ascent - descent)));
            return true;
        }

        private static float Trim(float length) => (int)(length * 100f + 1f) / 100f;

        // ------------------------------------------------------------ Textos guardados

        /// <summary>El texto guardado que toca, o uno libre para componerlo: cada sitio de la pantalla tiene el suyo.</summary>
        private static Block Find(string text, Font font, int pixels, bool shadowed, in Rect rect)
        {
            int frame = Time.frameCount;
            Block same = null, free = null;
            for (int i = 0; i < Blocks.Count; i++)
            {
                Block block = Blocks[i];
                if (block.Pixels == pixels && block.Shadowed == shadowed && (object)block.Face?.Font == font && string.Equals(block.Text, text))
                {
                    if (block.Rect.x == rect.x && block.Rect.y == rect.y)
                    {
                        block.LastFrame = frame;
                        return block;
                    }

                    if (block.LastFrame != frame)
                    {
                        same = block; // El mismo texto en otro sitio: se habrá movido.
                    }
                }
                else if (frame - block.LastFrame > 1 && (free == null || block.LastFrame < free.LastFrame))
                {
                    free = block;
                }
            }

            if (same != null)
            {
                same.LastFrame = frame;
                return same;
            }

            Face face = GetFace(font);
            if (face == null)
            {
                return null;
            }

            if (free == null)
            {
                if (Blocks.Count >= MaxBlocks)
                {
                    return null;
                }

                free = new Block { Mesh = new Mesh { name = "Texto del marcador", hideFlags = HideFlags.DontSave } };
                free.Mesh.MarkDynamic();
                Blocks.Add(free);
            }

            free.Text = text;
            free.Face = face;
            free.Pixels = pixels;
            free.Shadowed = shadowed;
            free.Missing = false;
            free.Letters = -1;
            free.LastFrame = frame;
            return free;
        }

        /// <summary>
        /// Ajusta cada capa al píxel, como hace IMGUI con el rectángulo de cada etiqueta, y rehace la malla si alguna
        /// queda en otro sitio respecto de la letra.
        /// </summary>
        private static bool Place(Block block)
        {
            Rect rect = block.Rect;
            Rect main = GUIUtility.AlignRectToDevice(rect, out _, out _);
            block.Origin = new Vector3(main.x, main.y, 0f);
#if UNITY_EDITOR
            Vector2 size = rect.size; // IMGUI compone aquí con otro generador, que centra en el rectángulo sin ajustar.
#else
            Vector2 size = main.size;
#endif
            bool same = block.Letters >= 0 && block.Size.x == size.x && block.Size.y == size.y;
            if (block.Shadowed)
            {
                float u = block.Unit;
                float o = Mathf.Max(1f, 1.1f * u);
                Offsets[0] = Offset(new Rect(rect.x - o, rect.y, rect.width, rect.height), main);
                Offsets[1] = Offset(new Rect(rect.x + o, rect.y, rect.width, rect.height), main);
                Offsets[2] = Offset(new Rect(rect.x, rect.y - o, rect.width, rect.height), main);
                Offsets[3] = Offset(new Rect(rect.x + 1.2f * u, rect.y + 2f * u, rect.width, rect.height), main);
                for (int i = 0; i < Layers - 1; i++)
                {
                    same &= Offsets[i].x == block.Offsets[i].x && Offsets[i].y == block.Offsets[i].y;
                    block.Offsets[i] = Offsets[i];
                }
            }

            if (same && block.Composed == block.Anchor)
            {
                return true;
            }

            block.Size = size;
            block.Composed = block.Anchor;
            return Compose(block);
        }

        private static Vector2 Offset(Rect layer, in Rect main)
        {
            layer = GUIUtility.AlignRectToDevice(layer, out _, out _);
            return new Vector2(layer.x - main.x, layer.y - main.y);
        }

        // ------------------------------------------------------------ Malla

        private static bool Compose(Block block)
        {
            string text = block.Text;
            Face face = block.Face;
            int layers = block.Shadowed ? Layers : 1;
            int most = text.Length * layers * 4;
            if (_corners.Length < most)
            {
                _corners = new Corner[Mathf.NextPowerOfTwo(most)];
                _colors = new Color32[_corners.Length];
            }

            // Primero la letra, con el origen en la línea de base y la «y» hacia abajo.
            float scale = block.Pixels / face.PointSize * face.Scale;
            var style = new Vector2(1f, scale);
            float pen = 0f;
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (!TryGetLetter(face, text, i, out Letter letter))
                {
                    return false;
                }

                if (letter.Visible)
                {
                    float left = pen + (letter.BearingX - QuadPadding) * scale, right = left + (letter.Width + QuadPadding * 2f) * scale;
                    float top = -(letter.BearingY + QuadPadding) * scale, bottom = top + (letter.Height + QuadPadding * 2f) * scale;
                    _corners[count++] = new Corner { Position = new Vector3(left, bottom), Uv = letter.UvMin, Style = style };
                    _corners[count++] = new Corner { Position = new Vector3(left, top), Uv = new Vector2(letter.UvMin.x, letter.UvMax.y), Style = style };
                    _corners[count++] = new Corner { Position = new Vector3(right, top), Uv = letter.UvMax, Style = style };
                    _corners[count++] = new Corner { Position = new Vector3(right, bottom), Uv = new Vector2(letter.UvMax.x, letter.UvMin.y), Style = style };
                }

                pen += (letter.Advance + Kern(face, text, i)) * scale;
            }

            block.Letters = count / 4;
            block.Painted = false;
            if (count == 0)
            {
                return true;
            }

            // Luego, dentro del rectángulo ya ajustado, y las capas de debajo: copias movidas que se pintan antes.
            int column = (int)block.Anchor % 3, row = (int)block.Anchor / 3;
            float ascent = face.Ascent * scale, descent = face.Descent * scale;
            var place = new Vector3(
                0.5f * column * (Mathf.Max(0f, block.Size.x) - pen),
                row == 0 ? ascent : row == 1 ? 0.5f * Mathf.Max(0f, block.Size.y) + 0.5f * (ascent + descent) : Mathf.Max(0f, block.Size.y) + descent, 0f);
            for (int layer = layers - 1; layer >= 0; layer--)
            {
                Vector3 offset = layer < layers - 1 ? place + (Vector3)block.Offsets[layer] : place;
                for (int i = 0; i < count; i++)
                {
                    Corner corner = _corners[i];
                    corner.Position += offset;
                    _corners[layer * count + i] = corner;
                }
            }

            int total = count * layers;
            if (block.Capacity < total)
            {
                Grow(block, Mathf.NextPowerOfTwo(total));
            }

            block.Mesh.SetVertexBufferData(_corners, 0, 0, total, 0, Quiet);
            block.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, total / 4 * 6)
            {
                vertexCount = total,
                bounds = new Bounds(Vector3.zero, Vector3.one * 100000f),
            }, Quiet);
            return true;
        }

        private static void Grow(Block block, int capacity)
        {
            block.Capacity = capacity;
            block.Mesh.SetVertexBufferParams(capacity, Channels);
            var indices = new ushort[capacity / 4 * 6];
            for (int quad = 0; quad < capacity / 4; quad++)
            {
                int at = quad * 6, corner = quad * 4;
                indices[at] = (ushort)corner;
                indices[at + 1] = (ushort)(corner + 1);
                indices[at + 2] = (ushort)(corner + 2);
                indices[at + 3] = (ushort)(corner + 2);
                indices[at + 4] = (ushort)(corner + 3);
                indices[at + 5] = (ushort)corner;
            }

            block.Mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            block.Mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Quiet);
        }

        private static void Paint(Block block)
        {
            Color color = block.Color;
            int count = block.Letters * 4, at = 0;
            if (block.Shadowed)
            {
                Color32 halo = HudPainter.WithAlpha(HudPainter.Ink, Mathf.Min(1f, 0.28f * color.a * block.Shadow));
                Color32 shadow = HudPainter.WithAlpha(HudPainter.Ink, Mathf.Min(1f, 0.75f * color.a * block.Shadow));
                Array.Fill(_colors, halo, 0, count * 3);
                Array.Fill(_colors, shadow, count * 3, count);
                at = count * 4;
            }

            Array.Fill(_colors, (Color32)color, at, count);
            block.Mesh.SetVertexBufferData(_colors, 0, 0, at + count, 1, Quiet);
        }

        // ------------------------------------------------------------ Letras

        private static Face GetFace(Font font)
        {
            if (font == null)
            {
                return null;
            }

            if (Faces.TryGetValue(font, out Face face))
            {
                return face;
            }

            if (Faces.Count == 0)
            {
                Application.quitting += Release;
            }

            int atlasSize = GameFonts.IsNoto(font) ? NotoAtlasSize : AtlasSize;
            FontAsset asset = FontAsset.CreateFontAsset(font, SamplingSize, AtlasPadding, GlyphRenderMode.SDFAA, atlasSize, atlasSize);
            if (asset != null && asset.material != null)
            {
                asset.hideFlags = asset.material.hideFlags = asset.atlasTextures[0].hideFlags = HideFlags.DontSave;
#if UNITY_EDITOR
                asset.material.SetFloat("_Sharpness", 0f);
#else
                asset.material.SetFloat("_Sharpness", 0.5f);
#endif
                // Este shader recorta las letras con una textura que IMGUI comparte al pintar su primer texto. Hasta entonces no hay
                // ninguna y saldrían medio transparentes. Aquí no se recorta nada: el material lleva la suya, toda blanca.
                asset.material.SetTexture("_GUIClipTexture", Texture2D.whiteTexture);
                FaceInfo info = asset.faceInfo;
                face = new Face
                {
                    Font = font, AtlasSize = atlasSize, Asset = asset, Material = asset.material,
                    PointSize = info.pointSize, Scale = info.scale, Ascent = info.ascentLine, Descent = info.descentLine,
                };
                MeasureKerning(face, Figures());
            }

            Faces.Add(font, face);
            return face;
        }

        /// <summary>
        /// Todas las parejas de cifras y signos de los números, una sola vez cada una. Los contadores no paran de cambiar y así no
        /// hay que medir nada a mitad de partida.
        /// </summary>
        private static string Figures()
        {
            const string signs = "0123456789.,+/ ";
            var text = new StringBuilder();
            for (int i = 0; i < signs.Length; i++)
            {
                text.Append(signs[i]);
                for (int j = i + 1; j < signs.Length; j++)
                {
                    text.Append(signs[i]).Append(signs[j]);
                }
            }

            return text.Append(signs[0]).ToString();
        }

#pragma warning disable CS0618 // TextCore da por viejas las tablas de letras, pero sin ellas no hay forma pública de saber dónde cae cada una.
        private static bool TryGetLetter(Face face, string text, int index, out Letter letter)
        {
            if (face.Letters.TryGetValue(text[index], out letter))
            {
                return true;
            }

            // Todas las que falten del texto de una vez.
            face.Asset.TryAddCharacters(text, out string _);
            foreach (char one in text)
            {
                if (face.Letters.ContainsKey(one) || !IsPlain(one) || !face.Asset.characterLookupTable.TryGetValue(one, out UnityEngine.TextCore.Text.Character character)
                    || character.glyph == null || character.glyph.atlasIndex != 0)
                {
                    continue;
                }

                GlyphMetrics metrics = character.glyph.metrics;
                GlyphRect cell = character.glyph.glyphRect;
                face.Letters.Add(one, new Letter
                {
                    Visible = !char.IsWhiteSpace(one) && cell.width > 0 && cell.height > 0,
                    BearingX = metrics.horizontalBearingX,
                    BearingY = metrics.horizontalBearingY,
                    Width = metrics.width,
                    Height = metrics.height,
                    Advance = metrics.horizontalAdvance,
                    UvMin = new Vector2(cell.x - QuadPadding, cell.y - QuadPadding) / face.AtlasSize,
                    UvMax = new Vector2(cell.x + cell.width + QuadPadding, cell.y + cell.height + QuadPadding) / face.AtlasSize,
                });
            }

            // El atlas nace de 1 × 1 y crece con la primera letra. El material se queda con el tamaño que tenía al dárselo,
            // y de él saca el ancho del borde suave: hay que volver a dárselo.
            face.Material.mainTexture = face.Asset.atlasTextures[0];
            return face.Letters.TryGetValue(text[index], out letter);
        }
#pragma warning restore CS0618

        /// <summary>Las que van una detrás de otra sin más. Los saltos de línea y los acentos que se montan en otra letra los pinta IMGUI.</summary>
        private static bool IsPlain(char letter)
        {
            switch (char.GetUnicodeCategory(letter))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.LineSeparator:
                case UnicodeCategory.ParagraphSeparator:
                case UnicodeCategory.NonSpacingMark:
                case UnicodeCategory.SpacingCombiningMark:
                case UnicodeCategory.EnclosingMark:
                case UnicodeCategory.Surrogate:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>Lo que se arrima (o se aparta) la letra siguiente a esta, en puntos del atlas.</summary>
        private static float Kern(Face face, string text, int index)
        {
            if (index + 1 >= text.Length)
            {
                return 0f;
            }

            if (!face.Kerning.TryGetValue(Pair(text, index), out float kern))
            {
                MeasureKerning(face, text);
                face.Kerning.TryGetValue(Pair(text, index), out kern);
            }

            return kern;
        }

        private static int Pair(string text, int index) => (text[index] << 16) | text[index + 1];

        /// <summary>
        /// Las parejas de letras del texto que aún no han salido nunca. La tabla de la letra no es pública, pero IMGUI dice dónde
        /// pone el cursor delante de cada letra, y de ahí sale. Se hace una vez por pareja.
        /// </summary>
        private static void MeasureKerning(Face face, string text)
        {
            if (_ruler == null)
            {
                _ruler = new GUIStyle { wordWrap = false, richText = false, clipping = TextClipping.Overflow, fontSize = RulerSize };
            }

            _ruler.font = face.Font;
            RulerContent.text = text;
            var sheet = new Rect(0f, 0f, RulerSize, RulerSize);
            float unit = face.PointSize / (RulerSize * face.Scale);
            float from = _ruler.GetCursorPixelPosition(sheet, RulerContent, 0).x;
            for (int i = 0; i + 1 < text.Length; i++)
            {
                float to = _ruler.GetCursorPixelPosition(sheet, RulerContent, i + 1).x;
                if (!face.Kerning.ContainsKey(Pair(text, i)) && TryGetLetter(face, text, i, out Letter letter))
                {
                    float kern = (to - from) * unit - letter.Advance;
                    face.Kerning.Add(Pair(text, i), Mathf.Abs(kern) < 0.005f ? 0f : kern);
                }

                from = to;
            }
        }

        /// <summary>Al salir de la partida: nada de esto es de la escena, y en el editor se quedaría de una vez para otra.</summary>
        private static void Release()
        {
            Application.quitting -= Release;
            foreach (Block block in Blocks)
            {
                UnityEngine.Object.DestroyImmediate(block.Mesh);
            }

            foreach (Face face in Faces.Values)
            {
                if (face != null)
                {
                    UnityEngine.Object.DestroyImmediate(face.Material);
                    foreach (Texture2D atlas in face.Asset.atlasTextures)
                    {
                        UnityEngine.Object.DestroyImmediate(atlas);
                    }

                    UnityEngine.Object.DestroyImmediate(face.Asset);
                }
            }

            Blocks.Clear();
            Faces.Clear();
        }
    }
}
