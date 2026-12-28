using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Las fotos de los mapas para el menú de inicio: cada uno de día y lleno, al ocaso con media ciudad muerta y de noche
    /// casi vacío. Se ve la que toca según lo que lleva apagado, y entre una y otra se funden.
    ///
    /// Están en <c>Resources/Menu/Mapa_momento.jpg</c>. Se importan sin conversión de color, porque aquí se pinta en gamma,
    /// como el resto de la interfaz. En OnGUI, solo en Repaint y fuera de <see cref="HudPainter.Begin"/>.
    /// </summary>
    internal sealed class MenuPhotos
    {
        private static readonly string[] Moments = { "dia", "ocaso", "noche" };

        private readonly Material[] _photos = new Material[Moments.Length];
        private static Material _plain;
        private static Material _stamp;

        public MenuPhotos(string map)
        {
            for (int i = 0; i < Moments.Length; i++)
            {
                _photos[i] = MakeMaterial(Resources.Load<Texture2D>($"Menu/{map}_{Moments[i]}"));
            }
        }

        private static Material MakeMaterial(Texture texture)
        {
            Shader shader = Resources.Load<Shader>("UpgradeTree/TreeQuad");
            return shader != null && texture != null
                ? new Material(shader) { name = "Foto del menú", hideFlags = HideFlags.DontSave, mainTexture = texture }
                : null;
        }

        public void Dispose()
        {
            foreach (Material photo in _photos)
            {
                if (photo != null)
                {
                    Object.Destroy(photo);
                }
            }
        }

        /// <summary>La foto llenando <paramref name="rect"/>, recortada sin deformarse.</summary>
        /// <param name="darkness">Ciudad apagada, de 0 a 1.</param>
        /// <param name="focus">Punto de la foto que se busca centrar (0 a 1, con el origen abajo a la izquierda).</param>
        /// <param name="light">1 = tal cual; menos, más oscura.</param>
        public void Draw(Rect rect, float darkness, Vector2 focus, float zoom, float light, float alpha)
        {
            // Con muchos muertos ya se nota la noche, pero la mezcla a medias (gente doble) dura poco.
            float moment = 2f * Mathf.Clamp01(darkness);
            int first = Mathf.Min((int)moment, Moments.Length - 2);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.75f, moment - first));
            if (blend < 1f)
            {
                DrawPhoto(_photos[first], rect, focus, zoom, light, alpha);
            }

            if (blend > 0f)
            {
                DrawPhoto(_photos[first + 1], rect, focus, zoom, light, alpha * blend);
            }
        }

        private static void DrawPhoto(Material photo, Rect rect, Vector2 focus, float zoom, float light, float alpha)
        {
            if (photo == null || alpha <= 0f)
            {
                return;
            }

            Texture texture = photo.mainTexture;
            float shape = rect.width * texture.height / (rect.height * texture.width);
            Vector2 size = (shape < 1f ? new Vector2(shape, 1f) : new Vector2(1f, 1f / shape)) / Mathf.Max(1f, zoom);
            var uv = new Rect(Mathf.Clamp(focus.x - 0.5f * size.x, 0f, 1f - size.x), Mathf.Clamp(focus.y - 0.5f * size.y, 0f, 1f - size.y), size.x, size.y);
            var color = new Color(light, light, light, alpha);
            Quad(photo, rect, uv, color, color, false);
        }

        /// <summary>
        /// El sello de «Souls» del logo, el mismo de las cápsulas de Steam, con el recuadro centrado en <paramref name="center"/>.
        /// Lo saca <c>Marketing/Steam/generar.ps1</c>, ya torcido y con el alfa premultiplicado.
        /// </summary>
        public static void Stamp(Vector2 center, float width, float alpha)
        {
            if (_stamp == null)
            {
                _stamp = MakeMaterial(Resources.Load<Texture2D>("Menu/Sello"));
            }

            if (_stamp == null || alpha <= 0f)
            {
                return;
            }

            float height = width * _stamp.mainTexture.height / _stamp.mainTexture.width;
            var color = new Color(1f, 1f, 1f, alpha);
            Quad(_stamp, new Rect(center.x - 0.5f * width, center.y - 0.5f * height, width, height), new Rect(0f, 0f, 1f, 1f), color, color, false);
        }

        /// <summary>Un degradado de <paramref name="from"/> (izquierda o arriba) a <paramref name="to"/>.</summary>
        public static void Gradient(Rect rect, Color from, Color to, bool vertical)
        {
            if (_plain == null)
            {
                _plain = MakeMaterial(Texture2D.whiteTexture);
            }

            if (_plain != null)
            {
                Quad(_plain, rect, new Rect(0f, 0f, 1f, 1f), from, to, vertical);
            }
        }

        private static void Quad(Material material, Rect rect, Rect uv, Color from, Color to, bool vertical)
        {
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            bool previous = GL.sRGBWrite;
            GL.sRGBWrite = false;
            material.SetPass(0);
            GL.Begin(GL.QUADS);
            Vertex(rect.xMin, rect.yMin, uv.xMin, uv.yMax, from);
            Vertex(rect.xMax, rect.yMin, uv.xMax, uv.yMax, vertical ? from : to);
            Vertex(rect.xMax, rect.yMax, uv.xMax, uv.yMin, to);
            Vertex(rect.xMin, rect.yMax, uv.xMin, uv.yMin, vertical ? to : from);
            GL.End();
            GL.sRGBWrite = previous;
            GL.PopMatrix();
        }

        private static void Vertex(float x, float y, float u, float v, Color color)
        {
            GL.Color(new Color(color.r * color.a, color.g * color.a, color.b * color.a, color.a)); // Alfa premultiplicado.
            GL.TexCoord2(u, v);
            GL.Vertex3(x, y, 0f);
        }
    }
}
