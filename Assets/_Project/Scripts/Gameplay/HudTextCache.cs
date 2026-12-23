using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los textos del marcador, compuestos una vez y guardados en una textura. IMGUI vuelve a componer cada texto cada
    /// vez que se pinta, y con la sombra son cinco por fotograma: era casi todo lo que costaba la interfaz. Aquí Unity
    /// dibuja el texto en blanco una sola vez, y la sombra, el halo y el texto son esa misma imagen con otro color.
    ///
    /// Sale igual que pintándolo directamente porque Unity coloca la letra a píxeles enteros. Solo lo usa
    /// <see cref="HudPainter.Text"/>, en Repaint. Al llenarse la textura se vacía y se empieza otra vez.
    /// </summary>
    internal sealed class HudTextCache
    {
        /// <summary>Un texto guardado: su hueco en la textura y dónde cae respecto a la esquina de su rectángulo.</summary>
        public readonly struct Entry
        {
            public readonly RectInt Slot;
            public readonly Vector2Int Offset;

            public Entry(RectInt slot, Vector2Int offset)
            {
                Slot = slot;
                Offset = offset;
            }
        }

        /// <summary>Todo lo que cambia el dibujo del texto. Ni el sitio ni el color: se dan al pintarlo.</summary>
        private readonly struct Key : IEquatable<Key>
        {
            private readonly string _text;
            private readonly Font _font;
            private readonly int _fontSize;
            private readonly TextAnchor _anchor;
            private readonly Vector2 _box;

            public Key(string text, GUIStyle style, Vector2 box)
            {
                _text = text;
                _font = style.font;
                _fontSize = style.fontSize;
                _anchor = style.alignment;
                _box = box;
            }

            public bool Equals(Key other) => _fontSize == other._fontSize && _anchor == other._anchor && _box.Equals(other._box)
                && ReferenceEquals(_font, other._font) && string.Equals(_text, other._text);

            public override bool Equals(object other) => other is Key key && Equals(key);

            public override int GetHashCode() => (((_text.GetHashCode() * 397) ^ (_fontSize * 16 + (int)_anchor)) * 397) ^ _box.GetHashCode();
        }

        private readonly Dictionary<Key, Entry> _entries = new Dictionary<Key, Entry>();
        private readonly GUIContent _content = new GUIContent();
        private readonly Material _material;
        private readonly bool _linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        private RenderTexture _atlas;
        private int _x, _y, _rowHeight;
        private bool _previousSrgbWrite;

        public HudTextCache(Shader shader)
        {
            _material = new Material(shader) { name = "Textos del marcador", hideFlags = HideFlags.DontSave };
        }

        public bool Ready => _material != null;

        /// <summary>Busca el texto o lo compone. Devuelve false si no cabe: entonces hay que pintarlo directamente.</summary>
        public bool TryGet(string text, GUIStyle style, Vector2 box, out Entry entry)
        {
            if (_atlas == null || !_atlas.IsCreated())
            {
                CreateAtlas(); // La primera vez, o si la gráfica ha perdido la textura.
            }

            var key = new Key(text, style, box);
            if (_entries.TryGetValue(key, out entry))
            {
                return true;
            }

            _content.text = text;
            Vector2 size = style.CalcSize(_content);
            int margin = 3 + style.fontSize / 3; // La letra gótica se sale un poco de su caja.
            int width = Mathf.CeilToInt(size.x) + 2 * margin;
            int height = Mathf.CeilToInt(size.y) + 2 * margin;

            // IMGUI recorta lo que cae fuera de la pantalla, también al dibujar en una textura.
            if (width > Mathf.Min(_atlas.width, Screen.width) || height > Mathf.Min(_atlas.height, Screen.height))
            {
                return false;
            }

            int column = (int)style.alignment % 3, row = (int)style.alignment / 3;
            var offset = new Vector2Int(
                Mathf.FloorToInt(0.5f * column * (box.x - size.x)) - margin,
                Mathf.FloorToInt(0.5f * row * (box.y - size.y)) - margin);
            entry = new Entry(Allocate(width, height), offset);
            Compose(style, entry.Slot, new Rect(-offset.x, -offset.y, box.x, box.y));
            _entries.Add(key, entry);
            return true;
        }

        /// <summary>Abre la tanda para pintar textos guardados.</summary>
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

        /// <summary>Pinta un texto guardado con la esquina de su rectángulo en <paramref name="corner"/>.</summary>
        public void Draw(in Entry entry, Vector2 corner, Color color)
        {
            RectInt slot = entry.Slot;
            float x = SnapX(corner.x) + entry.Offset.x, y = SnapY(corner.y) + entry.Offset.y;
            float w = _atlas.width, h = _atlas.height;
            float left = slot.x / w, right = slot.xMax / w, bottom = slot.y / h, top = slot.yMax / h;
            float alpha = Mathf.Clamp01(color.a);
            color = _linear ? color.linear : color; // Como IMGUI: sus letras salen algo más oscuras que las formas con el mismo color.
            GL.Color(new Color(color.r * alpha, color.g * alpha, color.b * alpha, alpha));
            GL.TexCoord2(left, top);
            GL.Vertex3(x, y, 0f);
            GL.TexCoord2(right, top);
            GL.Vertex3(x + slot.width, y, 0f);
            GL.TexCoord2(right, bottom);
            GL.Vertex3(x + slot.width, y + slot.height, 0f);
            GL.TexCoord2(left, bottom);
            GL.Vertex3(x, y + slot.height, 0f);
        }

        // Al píxel que elige Unity: no parte justo por la mitad, sino 5/256 más allá (medido, igual en pantalla que en textura).
        private const float Half = 0.5f + 5f / 256f;

        private static float SnapX(float x) => Mathf.Ceil(x - Half);

        private static float SnapY(float y) => Mathf.Floor(y + Half);

        private void CreateAtlas()
        {
            if (_atlas != null)
            {
                _atlas.Release();
                UnityEngine.Object.Destroy(_atlas);
            }

            int side = Screen.height > 1300 ? 2048 : 1024;
            _atlas = new RenderTexture(2 * side, side, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "Textos del marcador",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            _atlas.Create();
            _material.mainTexture = _atlas;
            Clear();
        }

        private void Clear()
        {
            _entries.Clear();
            _x = _y = _rowHeight = 0;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _atlas;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = previous;
        }

        /// <summary>Hueco nuevo, por filas; si ya no queda sitio, se vacía todo.</summary>
        private RectInt Allocate(int width, int height)
        {
            if (_x + width > _atlas.width)
            {
                _x = 0;
                _y += _rowHeight;
                _rowHeight = 0;
            }

            if (_y + height > _atlas.height)
            {
                Clear();
            }

            var slot = new RectInt(_x, _y, width, height);
            _x += width;
            _rowHeight = Mathf.Max(_rowHeight, height);
            return slot;
        }

        private void Compose(GUIStyle style, RectInt slot, Rect rect)
        {
            RenderTexture previous = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            GL.PushMatrix();
            RenderTexture.active = _atlas;
            GL.sRGBWrite = false;
            GL.Viewport(new Rect(slot.x, slot.y, slot.width, slot.height));
            GL.LoadPixelMatrix(0f, slot.width, slot.height, 0f);
            HudPainter.SetColor(style, Color.white);
            GUI.Label(rect, _content, style);
            RenderTexture.active = previous;
            GL.sRGBWrite = srgb;
            GL.PopMatrix();
        }
    }
}
