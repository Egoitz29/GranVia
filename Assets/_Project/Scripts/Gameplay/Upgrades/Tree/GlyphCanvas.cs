using System;
using System.Collections.Generic;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>
    /// Lienzo de cobertura (0..1) para dibujar iconos con formas vectoriales: cada forma es una
    /// distancia con signo, así que los bordes salen suaves (antialias de un píxel) a cualquier tamaño.
    /// Coordenadas de -1 a 1 en los dos ejes, con la y hacia arriba; la fila 0 del resultado es la de
    /// arriba. Pintar con valor 1 pone tinta y con 0 la borra (para huecos).
    ///
    /// C# puro, sin Unity: así se puede previsualizar fuera del editor.
    /// </summary>
    public sealed class GlyphCanvas
    {
        private readonly float _pixelsPerUnit;
        private readonly Stack<Frame> _stack = new Stack<Frame>();
        private Frame _frame = Frame.Identity;

        public GlyphCanvas(int size)
        {
            Size = size;
            Alpha = new float[size * size];
            _pixelsPerUnit = size * 0.5f;
        }

        public int Size { get; }

        /// <summary>Cobertura 0..1 por píxel, fila 0 arriba.</summary>
        public float[] Alpha { get; }

        public void Clear()
        {
            Array.Clear(Alpha, 0, Alpha.Length);
        }

        /// <summary>Lo que se pinte hasta <see cref="Pop"/> se desplaza, escala y gira (grados, antihorario).</summary>
        public void Push(float x, float y, float scale = 1f, float degrees = 0f)
        {
            _stack.Push(_frame);
            float radians = degrees * (float)Math.PI / 180f;
            float cos = (float)Math.Cos(radians);
            float sin = (float)Math.Sin(radians);
            _frame = new Frame
            {
                X = _frame.X + _frame.Scale * (_frame.Cos * x - _frame.Sin * y),
                Y = _frame.Y + _frame.Scale * (_frame.Sin * x + _frame.Cos * y),
                Scale = _frame.Scale * scale,
                Cos = _frame.Cos * cos - _frame.Sin * sin,
                Sin = _frame.Sin * cos + _frame.Cos * sin,
            };
        }

        public void Pop()
        {
            _frame = _stack.Pop();
        }

        public void Paint(Shape shape, float value = 1f)
        {
            shape.GetBounds(out float minX, out float minY, out float maxX, out float maxY);

            // Caja en coordenadas del lienzo (esquinas transformadas).
            float canvasMinX = float.MaxValue, canvasMinY = float.MaxValue, canvasMaxX = float.MinValue, canvasMaxY = float.MinValue;
            for (int corner = 0; corner < 4; corner++)
            {
                float localX = (corner & 1) == 0 ? minX : maxX;
                float localY = (corner & 2) == 0 ? minY : maxY;
                float x = _frame.X + _frame.Scale * (_frame.Cos * localX - _frame.Sin * localY);
                float y = _frame.Y + _frame.Scale * (_frame.Sin * localX + _frame.Cos * localY);
                canvasMinX = Math.Min(canvasMinX, x);
                canvasMaxX = Math.Max(canvasMaxX, x);
                canvasMinY = Math.Min(canvasMinY, y);
                canvasMaxY = Math.Max(canvasMaxY, y);
            }

            float pad = 2f / _pixelsPerUnit;
            int i0 = Math.Max(0, (int)Math.Floor((canvasMinX - pad + 1f) * _pixelsPerUnit));
            int i1 = Math.Min(Size - 1, (int)Math.Ceiling((canvasMaxX + pad + 1f) * _pixelsPerUnit));
            int j0 = Math.Max(0, (int)Math.Floor((1f - canvasMaxY - pad) * _pixelsPerUnit));
            int j1 = Math.Min(Size - 1, (int)Math.Ceiling((1f - canvasMinY + pad) * _pixelsPerUnit));

            float inverseScale = 1f / _frame.Scale;
            float pixelsPerLocal = _pixelsPerUnit * _frame.Scale;
            for (int j = j0; j <= j1; j++)
            {
                float y = 1f - (j + 0.5f) / _pixelsPerUnit;
                for (int i = i0; i <= i1; i++)
                {
                    float x = (i + 0.5f) / _pixelsPerUnit - 1f;
                    float dx = x - _frame.X;
                    float dy = y - _frame.Y;
                    float localX = (_frame.Cos * dx + _frame.Sin * dy) * inverseScale;
                    float localY = (-_frame.Sin * dx + _frame.Cos * dy) * inverseScale;
                    float coverage = 0.5f - shape.Distance(localX, localY) * pixelsPerLocal;
                    if (coverage <= 0f)
                    {
                        continue;
                    }

                    if (coverage > 1f)
                    {
                        coverage = 1f;
                    }

                    int index = j * Size + i;
                    Alpha[index] += (value - Alpha[index]) * coverage;
                }
            }
        }

        public void Erase(Shape shape)
        {
            Paint(shape, 0f);
        }

        private struct Frame
        {
            public float X;
            public float Y;
            public float Scale;
            public float Cos;
            public float Sin;

            public static Frame Identity => new Frame { Scale = 1f, Cos = 1f };
        }
    }

    /// <summary>Forma vectorial: distancia con signo (negativa dentro) y caja que la contiene.</summary>
    public abstract class Shape
    {
        public abstract float Distance(float x, float y);

        public abstract void GetBounds(out float minX, out float minY, out float maxX, out float maxY);

        protected static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);

        protected static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }

    public sealed class CircleShape : Shape
    {
        private readonly float _x, _y, _radius;

        public CircleShape(float x, float y, float radius)
        {
            _x = x;
            _y = y;
            _radius = radius;
        }

        public override float Distance(float x, float y) => Length(x - _x, y - _y) - _radius;

        public override void GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = _x - _radius;
            maxX = _x + _radius;
            minY = _y - _radius;
            maxY = _y + _radius;
        }
    }

    public sealed class RingShape : Shape
    {
        private readonly float _x, _y, _radius, _halfWidth;

        public RingShape(float x, float y, float radius, float halfWidth)
        {
            _x = x;
            _y = y;
            _radius = radius;
            _halfWidth = halfWidth;
        }

        public override float Distance(float x, float y) => Math.Abs(Length(x - _x, y - _y) - _radius) - _halfWidth;

        public override void GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            float reach = _radius + _halfWidth;
            minX = _x - reach;
            maxX = _x + reach;
            minY = _y - reach;
            maxY = _y + reach;
        }
    }

    /// <summary>Elipse girada (distancia aproximada, buena para el antialias).</summary>
    public sealed class EllipseShape : Shape
    {
        private readonly float _x, _y, _radiusX, _radiusY, _cos, _sin;

        public EllipseShape(float x, float y, float radiusX, float radiusY, float degrees)
        {
            _x = x;
            _y = y;
            _radiusX = radiusX;
            _radiusY = radiusY;
            float radians = degrees * (float)Math.PI / 180f;
            _cos = (float)Math.Cos(radians);
            _sin = (float)Math.Sin(radians);
        }

        public override float Distance(float x, float y)
        {
            float dx = x - _x;
            float dy = y - _y;
            float localX = _cos * dx + _sin * dy;
            float localY = -_sin * dx + _cos * dy;
            float k0 = Length(localX / _radiusX, localY / _radiusY);
            float k1 = Length(localX / (_radiusX * _radiusX), localY / (_radiusY * _radiusY));
            return k1 <= 1e-6f ? -Math.Min(_radiusX, _radiusY) : k0 * (k0 - 1f) / k1;
        }

        public override void GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            float reach = Math.Max(_radiusX, _radiusY);
            minX = _x - reach;
            maxX = _x + reach;
            minY = _y - reach;
            maxY = _y + reach;
        }
    }

    /// <summary>Rectángulo girado con esquinas redondeadas.</summary>
    public sealed class BoxShape : Shape
    {
        private readonly float _x, _y, _halfX, _halfY, _corner, _cos, _sin;

        public BoxShape(float x, float y, float halfX, float halfY, float corner, float degrees)
        {
            _x = x;
            _y = y;
            _halfX = halfX;
            _halfY = halfY;
            _corner = Math.Min(corner, Math.Min(halfX, halfY));
            float radians = degrees * (float)Math.PI / 180f;
            _cos = (float)Math.Cos(radians);
            _sin = (float)Math.Sin(radians);
        }

        public override float Distance(float x, float y)
        {
            float dx = x - _x;
            float dy = y - _y;
            float qx = Math.Abs(_cos * dx + _sin * dy) - (_halfX - _corner);
            float qy = Math.Abs(-_sin * dx + _cos * dy) - (_halfY - _corner);
            return Length(Math.Max(qx, 0f), Math.Max(qy, 0f)) + Math.Min(Math.Max(qx, qy), 0f) - _corner;
        }

        public override void GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            float reach = Length(_halfX, _halfY);
            minX = _x - reach;
            maxX = _x + reach;
            minY = _y - reach;
            maxY = _y + reach;
        }
    }

    /// <summary>Trazo de varios tramos con grosor variable en cada punto (extremos redondos).</summary>
    public sealed class StrokeShape : Shape
    {
        private readonly float[] _x, _y, _radius;
        private readonly float _minX, _minY, _maxX, _maxY;

        public StrokeShape(float[] x, float[] y, float[] radius)
        {
            _x = x;
            _y = y;
            _radius = radius;
            _minX = _minY = float.MaxValue;
            _maxX = _maxY = float.MinValue;
            for (int i = 0; i < x.Length; i++)
            {
                _minX = Math.Min(_minX, x[i] - radius[i]);
                _maxX = Math.Max(_maxX, x[i] + radius[i]);
                _minY = Math.Min(_minY, y[i] - radius[i]);
                _maxY = Math.Max(_maxY, y[i] + radius[i]);
            }
        }

        public override float Distance(float x, float y)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < _x.Length; i++)
            {
                float ax = _x[i], ay = _y[i];
                float ex = _x[i + 1] - ax, ey = _y[i + 1] - ay;
                float lengthSq = ex * ex + ey * ey;
                float t = lengthSq > 1e-9f ? Clamp01(((x - ax) * ex + (y - ay) * ey) / lengthSq) : 0f;
                float distance = Length(x - (ax + ex * t), y - (ay + ey * t)) - (_radius[i] + (_radius[i + 1] - _radius[i]) * t);
                if (distance < best)
                {
                    best = distance;
                }
            }

            if (_x.Length == 1)
            {
                best = Length(x - _x[0], y - _y[0]) - _radius[0];
            }

            return best;
        }

        public override void GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = _minX;
            minY = _minY;
            maxX = _maxX;
            maxY = _maxY;
        }
    }

    /// <summary>Polígono relleno (cualquier forma simple, en cualquier sentido de giro).</summary>
    public sealed class PolygonShape : Shape
    {
        private readonly float[] _x, _y;
        private readonly float _minX, _minY, _maxX, _maxY;

        public PolygonShape(float[] xy)
        {
            int count = xy.Length / 2;
            _x = new float[count];
            _y = new float[count];
            _minX = _minY = float.MaxValue;
            _maxX = _maxY = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                _x[i] = xy[2 * i];
                _y[i] = xy[2 * i + 1];
                _minX = Math.Min(_minX, _x[i]);
                _maxX = Math.Max(_maxX, _x[i]);
                _minY = Math.Min(_minY, _y[i]);
                _maxY = Math.Max(_maxY, _y[i]);
            }
        }

        public override float Distance(float x, float y)
        {
            int count = _x.Length;
            float best = (x - _x[0]) * (x - _x[0]) + (y - _y[0]) * (y - _y[0]);
            float sign = 1f;
            for (int i = 0, j = count - 1; i < count; j = i, i++)
            {
                float ex = _x[j] - _x[i], ey = _y[j] - _y[i];
                float wx = x - _x[i], wy = y - _y[i];
                float t = Clamp01((wx * ex + wy * ey) / (ex * ex + ey * ey));
                float bx = wx - ex * t, by = wy - ey * t;
                best = Math.Min(best, bx * bx + by * by);
                bool c1 = y >= _y[i];
                bool c2 = y < _y[j];
                bool c3 = ex * wy > ey * wx;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3))
                {
                    sign = -sign;
                }
            }

            return sign * (float)Math.Sqrt(best);
        }

        public override void GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = _minX;
            minY = _minY;
            maxX = _maxX;
            maxY = _maxY;
        }
    }

    /// <summary>Arco de circunferencia con grosor, de <c>from</c> a <c>to</c> grados en sentido antihorario.</summary>
    public sealed class ArcShape : Shape
    {
        private readonly float _x, _y, _radius, _halfWidth, _from, _span;
        private readonly float _startX, _startY, _endX, _endY;

        public ArcShape(float x, float y, float radius, float fromDegrees, float toDegrees, float halfWidth)
        {
            _x = x;
            _y = y;
            _radius = radius;
            _halfWidth = halfWidth;
            _from = fromDegrees * (float)Math.PI / 180f;
            float span = (toDegrees - fromDegrees) * (float)Math.PI / 180f;
            while (span < 0f)
            {
                span += 2f * (float)Math.PI;
            }

            _span = span;
            _startX = x + radius * (float)Math.Cos(_from);
            _startY = y + radius * (float)Math.Sin(_from);
            _endX = x + radius * (float)Math.Cos(_from + _span);
            _endY = y + radius * (float)Math.Sin(_from + _span);
        }

        public override float Distance(float x, float y)
        {
            float dx = x - _x;
            float dy = y - _y;
            float angle = (float)Math.Atan2(dy, dx) - _from;
            float twoPi = 2f * (float)Math.PI;
            angle %= twoPi;
            if (angle < 0f)
            {
                angle += twoPi;
            }

            if (angle <= _span)
            {
                return Math.Abs(Length(dx, dy) - _radius) - _halfWidth;
            }

            return Math.Min(Length(x - _startX, y - _startY), Length(x - _endX, y - _endY)) - _halfWidth;
        }

        public override void GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            float reach = _radius + _halfWidth;
            minX = _x - reach;
            maxX = _x + reach;
            minY = _y - reach;
            maxY = _y + reach;
        }
    }

    /// <summary>Contorno de un polígono con grosor (para anillos facetados).</summary>
    public sealed class OutlineShape : Shape
    {
        private readonly Shape _shape;
        private readonly float _halfWidth;

        public OutlineShape(Shape shape, float halfWidth)
        {
            _shape = shape;
            _halfWidth = halfWidth;
        }

        public override float Distance(float x, float y) => Math.Abs(_shape.Distance(x, y)) - _halfWidth;

        public override void GetBounds(out float minX, out float minY, out float maxX, out float maxY)
        {
            _shape.GetBounds(out minX, out minY, out maxX, out maxY);
            minX -= _halfWidth;
            minY -= _halfWidth;
            maxX += _halfWidth;
            maxY += _halfWidth;
        }
    }

    /// <summary>
    /// Atajos para construir formas con pocas letras al dibujar iconos.
    ///
    /// Estilo low poly (como el resto del juego): los círculos, anillos, elipses, arcos y curvas salen
    /// facetados, con pocos lados, no redondos.
    /// </summary>
    public static class G
    {
        /// <summary>Lados de un círculo facetado de ese radio: 6 en los pequeños, hasta 14 en los grandes.</summary>
        public static int Sides(float radius) => Math.Max(6, Math.Min(14, (int)Math.Round(5f + radius * 12f)));

        /// <summary>Vértices de un polígono regular, en sentido antihorario.</summary>
        public static float[] Regular(float x, float y, float radius, int sides, float degrees)
        {
            var xy = new float[sides * 2];
            for (int i = 0; i < sides; i++)
            {
                float angle = (degrees + i * 360f / sides) * (float)Math.PI / 180f;
                xy[2 * i] = x + radius * (float)Math.Cos(angle);
                xy[2 * i + 1] = y + radius * (float)Math.Sin(angle);
            }

            return xy;
        }

        /// <summary>Polígono regular con el lado plano arriba; el radio es el de un círculo de área parecida.</summary>
        public static Shape Ngon(float x, float y, float radius, int sides, float degrees = 0f)
        {
            float circumradius = radius * (1f + 0.5f * (1f / (float)Math.Cos(Math.PI / sides) - 1f));
            return new PolygonShape(Regular(x, y, circumradius, sides, 90f + 180f / sides + degrees));
        }

        public static Shape Circle(float x, float y, float radius) => Ngon(x, y, radius, Sides(radius));

        public static Shape Ring(float x, float y, float radius, float width) =>
            new OutlineShape(Ngon(x, y, radius, Sides(radius)), 0.5f * width);

        public static Shape Ellipse(float x, float y, float radiusX, float radiusY, float degrees = 0f)
        {
            int sides = Sides(Math.Max(radiusX, radiusY));
            float radians = degrees * (float)Math.PI / 180f;
            float cos = (float)Math.Cos(radians), sin = (float)Math.Sin(radians);
            var xy = new float[sides * 2];
            for (int i = 0; i < sides; i++)
            {
                float angle = (90f + 180f / sides + i * 360f / sides) * (float)Math.PI / 180f;
                float localX = radiusX * (float)Math.Cos(angle), localY = radiusY * (float)Math.Sin(angle);
                xy[2 * i] = x + cos * localX - sin * localY;
                xy[2 * i + 1] = y + sin * localX + cos * localY;
            }

            return new PolygonShape(xy);
        }

        public static Shape Box(float x, float y, float halfX, float halfY, float corner = 0f, float degrees = 0f) =>
            new BoxShape(x, y, halfX, halfY, corner, degrees);

        public static Shape Poly(params float[] xy) => new PolygonShape(xy);

        /// <summary>Arco facetado: tramos rectos de unos 30°.</summary>
        public static Shape Arc(float x, float y, float radius, float fromDegrees, float toDegrees, float width)
        {
            float span = toDegrees - fromDegrees;
            while (span <= 0f)
            {
                span += 360f;
            }

            int segments = Math.Max(2, (int)Math.Round(span / 30f));
            var xs = new float[segments + 1];
            var ys = new float[segments + 1];
            var radii = new float[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float angle = (fromDegrees + span * i / segments) * (float)Math.PI / 180f;
                xs[i] = x + radius * (float)Math.Cos(angle);
                ys[i] = y + radius * (float)Math.Sin(angle);
                radii[i] = 0.5f * width;
            }

            return new StrokeShape(xs, ys, radii);
        }

        /// <summary>Segmento recto de grosor <paramref name="width"/> con extremos redondos.</summary>
        public static Shape Line(float ax, float ay, float bx, float by, float width) =>
            Taper(ax, ay, bx, by, width, width);

        /// <summary>Segmento cuyo grosor pasa de <paramref name="widthA"/> a <paramref name="widthB"/>.</summary>
        public static Shape Taper(float ax, float ay, float bx, float by, float widthA, float widthB) =>
            new StrokeShape(new[] { ax, bx }, new[] { ay, by }, new[] { 0.5f * widthA, 0.5f * widthB });

        /// <summary>Línea quebrada de grosor constante por los puntos (x, y, x, y...).</summary>
        public static Shape Path(float width, params float[] xy)
        {
            int count = xy.Length / 2;
            var x = new float[count];
            var y = new float[count];
            var radius = new float[count];
            for (int i = 0; i < count; i++)
            {
                x[i] = xy[2 * i];
                y[i] = xy[2 * i + 1];
                radius[i] = 0.5f * width;
            }

            return new StrokeShape(x, y, radius);
        }

        /// <summary>Curva de Bézier cúbica con grosor que pasa de <paramref name="widthStart"/> a <paramref name="widthEnd"/>.</summary>
        public static Shape Curve(
            float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3,
            float widthStart, float widthEnd, int segments = 7)
        {
            var x = new float[segments + 1];
            var y = new float[segments + 1];
            var radius = new float[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float u = 1f - t;
                float a = u * u * u, b = 3f * u * u * t, c = 3f * u * t * t, d = t * t * t;
                x[i] = a * x0 + b * x1 + c * x2 + d * x3;
                y[i] = a * y0 + b * y1 + c * y2 + d * y3;
                radius[i] = 0.5f * (widthStart + (widthEnd - widthStart) * t);
            }

            return new StrokeShape(x, y, radius);
        }

        /// <summary>Estrella de <paramref name="points"/> puntas.</summary>
        public static Shape Star(float x, float y, int points, float outer, float inner, float degrees = 90f)
        {
            var xy = new float[points * 4];
            for (int i = 0; i < points * 2; i++)
            {
                float angle = (degrees + i * 180f / points) * (float)Math.PI / 180f;
                float radius = i % 2 == 0 ? outer : inner;
                xy[2 * i] = x + radius * (float)Math.Cos(angle);
                xy[2 * i + 1] = y + radius * (float)Math.Sin(angle);
            }

            return new PolygonShape(xy);
        }
    }
}
