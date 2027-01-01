using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El dial del menú de prestigio: la calavera del árbol en el centro y, alrededor, las ocho armas en fichas como las de las mejoras, con sus mismos
    /// estados y colores (<see cref="UpgradeTreeMenu"/>). Una manecilla de hueso gira hacia el arma señalada y la calavera la sigue con la mirada. Aquí
    /// solo se mueve y se pinta; qué se elige y qué se compra lo lleva <see cref="PrestigeMenu"/>.
    /// </summary>
    internal sealed class PrestigeDialView
    {
        public const int Arms = 8;

        /// <summary>Del centro al de cada ficha, y lo que mide la ficha, en puntos de diseño.</summary>
        public const float Radius = 320f;
        public const float TileSize = 92f;

        // Las piezas no llenan su celda del atlas.
        private const float TileCell = TileSize / 0.82f;
        private const float SkullCell = 178f;
        private const float RingOuter = 136f;
        private const float RingInner = 106f;
        private const float HandFrom = RingOuter + 5f;
        private const float HandTo = Radius - 0.5f * TileSize - 11f;

        /// <summary>Los iconos, desde arriba y en el sentido del reloj.</summary>
        public static readonly UpgradeGlyph[] Glyphs =
        {
            UpgradeGlyph.Knife, UpgradeGlyph.Pistol, UpgradeGlyph.Smg, UpgradeGlyph.Chainsaw, UpgradeGlyph.Scythe, UpgradeGlyph.Launcher, UpgradeGlyph.Plague,
            UpgradeGlyph.Minigun,
        };

        // Los del árbol que no están en HudPainter.
        private static readonly Color TileBorder = new Color(0.13f, 0.10f, 0.09f);
        private static readonly Color LockedBorder = new Color(0.46f, 0.42f, 0.37f, 0.7f);
        private static readonly Color Ember = new Color(1f, 0.30f, 0.12f);

        private sealed class Arm
        {
            public Vector2 Way; // Hacia dónde queda, con la Y hacia abajo.
            public float Hover;
            public float Pop, PopSpeed; // El bote de elegirla o comprarla.
            public float Flash;
            public float Denied;
        }

        private readonly Arm[] _arms = new Arm[Arms];
        private Vector2 _center;
        private float _scale = 1f; // Píxeles por punto.
        private Vector2 _origin; // De dónde sale la calavera: su sitio en el árbol.
        private float _originScale;
        private bool _travels;
        private float _staying = 1f;
        private float _age;
        private float _clock;
        private float _angle = -200f; // De la manecilla, en el sentido del reloj y sin dar la vuelta.
        private float _angleSpeed;
        private float _reach, _reachSpeed; // Lo que asoma.
        private Vector2 _gaze;
        private float _jaw, _jawSpeed, _talk;
        private float _eyes; // El ardor de los ojos tras elegir o comprar.
        private float _wave = 1f; // La onda de la compra.
        private int _pointed = -1;

        /// <summary>Las que se pueden comprar. Las demás llevan candado.</summary>
        public readonly bool[] Offered = new bool[Arms];

        public int Owned = -1;
        public int Chosen = -1;

        /// <summary>A quién apunta la manecilla: la que está bajo el ratón o, si no hay, la elegida.</summary>
        public int Pointed
        {
            get => _pointed;
            set
            {
                if (value != _pointed)
                {
                    _pointed = value;
                    Turned = value >= 0;
                }
            }
        }

        /// <summary>La manecilla acaba de cambiar de arma.</summary>
        public bool Turned { get; private set; }

        /// <summary>A dónde mira la calavera, en píxeles.</summary>
        public Vector2 Watched;

        public PrestigeDialView()
        {
            for (int i = 0; i < Arms; i++)
            {
                _arms[i] = new Arm { Way = Way(45f * i) };
            }
        }

        // ------------------------------------------------------------ Dónde está

        /// <summary>El centro, en píxeles de OnGUI, y los píxeles de cada punto de diseño.</summary>
        public void Place(Vector2 center, float scale)
        {
            _center = center;
            _scale = scale;
        }

        /// <summary>Sobre el árbol, la calavera sale de donde está la de él, con su tamaño (el de su celda, en píxeles), y vuelve allí al cerrarse.</summary>
        public void ComeFrom(Vector2 skull, float size)
        {
            _origin = skull;
            _originScale = size / SkullCell;
            _travels = true;
        }

        /// <summary>El centro, ya contando el viaje desde el árbol.</summary>
        public Vector2 Center => _travels ? Vector2.Lerp(_origin, _center, Travelled) : _center;

        private float Scale => _travels ? Mathf.Lerp(_originScale, _scale, Travelled) : _scale;

        private float Travelled => EaseOut(Mathf.Clamp01(_age / 0.34f)) * Mathf.SmoothStep(0f, 1f, _staying);

        /// <summary>El centro de la ficha, en píxeles.</summary>
        public Vector2 TileAt(int arm) => Center + _arms[arm].Way * (Radius * Scale);

        /// <summary>El lado de la celda de la ficha, en píxeles: lo que miden la ficha y su icono sale de ahí.</summary>
        public float TilePixels => TileCell * _scale;

        /// <summary>De qué color es su ficha.</summary>
        public Color Face(int arm) => arm == Owned ? HudPainter.BoneWarm : !Offered[arm] ? HudPainter.DarkFace : Owned >= 0 ? HudPainter.BoneDim : HudPainter.Bone;

        /// <summary>El arma cuya ficha está en ese píxel, o -1.</summary>
        public int ArmAt(Vector2 pixel)
        {
            float half = 0.56f * TileSize * _scale;
            for (int i = 0; i < Arms; i++)
            {
                Vector2 away = TileAt(i) - pixel;
                if (Mathf.Abs(away.x) < half && Mathf.Abs(away.y) < half)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>La que hay hacia <paramref name="way"/> (Y hacia arriba) desde <paramref name="arm"/>, o desde el centro con -1. Si no hay, -1.</summary>
        public int Beside(int arm, Vector2 way)
        {
            int best = -1;
            float least = float.MaxValue;
            way.y = -way.y;
            Vector2 from = arm >= 0 ? _arms[arm].Way : Vector2.zero;
            for (int i = 0; i < Arms; i++)
            {
                Vector2 to = _arms[i].Way - from;
                float off = Vector2.Angle(way, to);
                if (i == arm || off > 75f)
                {
                    continue;
                }

                float cost = off / 45f + to.magnitude; // La más derecha y, entre parecidas, la más cercana.
                if (cost < least)
                {
                    least = cost;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>La que queda en la dirección de la palanca, desde el centro.</summary>
        public static int Toward(Vector2 way) => Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg, 360f) / 45f) % Arms;

        /// <summary>Hacia dónde cae ese ángulo, desde arriba y en el sentido del reloj, con la Y hacia abajo.</summary>
        private static Vector2 Way(float degrees) => new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), -Mathf.Cos(degrees * Mathf.Deg2Rad));

        // ------------------------------------------------------------ Lo que le pasa

        /// <summary>Se elige esa: la calavera abre la boca y la ficha bota.</summary>
        public void Choose(int arm)
        {
            Chosen = arm;
            Pointed = arm;
            _arms[arm].PopSpeed += 2.4f;
            _talk = 0.34f;
            _eyes = 1f;
        }

        public void Buy(int arm)
        {
            Owned = arm;
            _arms[arm].Flash = 1f;
            _arms[arm].PopSpeed += 5f;
            _wave = 0f;
            _talk = 0.9f;
            _eyes = 1.6f;
        }

        public void Deny(int arm) => _arms[arm].Denied = 1f;

        /// <summary>La manecilla pasa de una a otra de un salto, sin girar (para abrir con la que ya se tiene).</summary>
        public void Settle(int arm) => Pointed = Chosen = arm;

        /// <summary><paramref name="staying"/>: 1, y baja hasta 0 mientras se cierra.</summary>
        public void Step(float deltaTime, float staying)
        {
            Turned = false;
            _staying = staying;
            _age += deltaTime;
            _clock += deltaTime;
            StepHand(deltaTime);
            for (int i = 0; i < Arms; i++)
            {
                Arm arm = _arms[i];
                arm.Hover = Mathf.MoveTowards(arm.Hover, i == _pointed ? 1f : 0f, deltaTime * MenuStyle.HoverRate);
                Spring(ref arm.Pop, ref arm.PopSpeed, 0f, 22f, 0.38f, deltaTime);
                arm.Flash = Mathf.MoveTowards(arm.Flash, 0f, deltaTime * 1.6f);
                arm.Denied = Mathf.MoveTowards(arm.Denied, 0f, deltaTime * 2.5f);
            }

            // La calavera: mira y habla.
            Vector2 look = Vector2.ClampMagnitude((Watched - Center) / (420f * _scale), 1f);
            _gaze = Vector2.Lerp(_gaze, look, 1f - Mathf.Exp(-9f * deltaTime));
            _talk = Mathf.Max(0f, _talk - deltaTime);
            Spring(ref _jaw, ref _jawSpeed, _talk > 0f ? 0.72f + 0.28f * Mathf.Sin(_clock * 30f) : 0f, 26f, 0.55f, deltaTime);
            _eyes *= Mathf.Exp(-1.8f * deltaTime);
            _wave = Mathf.Min(1f, _wave + deltaTime / 0.7f);
        }

        /// <summary>La manecilla, por el camino más corto y con inercia: se pasa un poco y vuelve.</summary>
        private void StepHand(float deltaTime)
        {
            Spring(ref _reach, ref _reachSpeed, _pointed >= 0 && _age > 0.2f ? 1f : 0f, 19f, 0.62f, deltaTime);
            if (_pointed >= 0)
            {
                if (_reach < 0.02f) // Estaba recogida: sale ya cerca.
                {
                    _angle = 45f * _pointed - 50f;
                    _angleSpeed = 0f;
                }

                Spring(ref _angle, ref _angleSpeed, _angle + Mathf.DeltaAngle(_angle, 45f * _pointed), 17f, 0.52f, deltaTime);
            }
        }

        /// <summary>De 0 a 1, lo que lleva de salir cada cosa: primero la calavera y luego las fichas, una tras otra.</summary>
        private float Appear(int arm) => Mathf.Clamp01((_age - 0.06f - 0.024f * arm) / 0.30f);

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

        /// <summary>Un muelle: <paramref name="pace"/> es lo rápido que va y <paramref name="damping"/>, por debajo de 1, lo que rebota.</summary>
        internal static void Spring(ref float value, ref float speed, float target, float pace, float damping, float deltaTime)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime * pace / 0.25f));
            float step = deltaTime / steps;
            for (int i = 0; i < steps; i++)
            {
                speed += (pace * pace * (target - value) - 2f * damping * pace * speed) * step;
                value += speed * step;
            }
        }

        // ------------------------------------------------------------ Pintarlo, entre HudPainter.Begin y End

        /// <summary><paramref name="skull"/>: la opacidad de la calavera, que ya puede estar en pantalla cuando sale lo demás.</summary>
        public void Draw(float alpha, float skull)
        {
            Vector2 center = Center;
            float scale = Scale;
            DrawWheel(center, scale, alpha);
            for (int i = 0; i < Arms; i++)
            {
                DrawSpoke(i, center, scale, alpha);
            }

            DrawHand(center, scale, alpha);
            DrawSkull(center, scale, alpha, skull);
            for (int i = 0; i < Arms; i++)
            {
                DrawTile(i, center, scale, alpha);
            }
        }

        private static Color Bone(float alpha) => HudPainter.WithAlpha(HudPainter.Bone, alpha);

        /// <summary>Los círculos del fondo, los del árbol: uno por las fichas y otro por fuera, con una marca larga delante de cada arma.</summary>
        private void DrawWheel(Vector2 center, float scale, float alpha)
        {
            float shown = EaseOut(Mathf.Clamp01(_age / 0.5f)), grown = Mathf.Lerp(0.8f, 1f, shown);
            HudPainter.Arc(center, Radius * grown * scale, 1.5f * scale, 0f, 360f, Bone(0.13f * shown * alpha));
            float outer = (Radius + 74f) * grown * scale;
            HudPainter.Arc(center, outer, 1.3f * scale, 0f, 360f, Bone(0.075f * shown * alpha));
            for (int i = 0; i < 72; i++)
            {
                bool main = i % 9 == 0;
                Vector2 way = Way(5f * i);
                HudPainter.Line(center + way * (outer + 3f * scale), center + way * (outer + (main ? 19f : 10f) * scale), 1.3f * scale, Bone((main ? 0.20f : 0.07f) * shown * alpha));
            }
        }

        private void DrawSpoke(int index, Vector2 center, float scale, float alpha)
        {
            float appear = Appear(index);
            if (appear <= 0f)
            {
                return;
            }

            Arm arm = _arms[index];
            Vector2 from = center + arm.Way * (RingOuter * scale), to = center + arm.Way * (Mathf.Lerp(RingOuter, Radius - 0.5f * TileSize, EaseOut(appear)) * scale);
            if (index == Owned)
            {
                HudPainter.Line(from, to, 14f * scale, HudPainter.WithAlpha(HudPainter.Violet, 0.10f * alpha), 1f);
                HudPainter.Line(from, to, 3.6f * scale, Bone(0.88f * alpha));
                float along = Mathf.Repeat(0.42f * _clock, 1f); // Un pulso lento, como en las venas compradas del árbol.
                HudPainter.Glow(Vector2.Lerp(from, to, along), Vector2.one * (22f * scale), HudPainter.WithAlpha(HudPainter.Violet, 0.5f * Mathf.Sin(Mathf.PI * along) * alpha), 1f);
            }
            else
            {
                HudPainter.Line(from, to, (Offered[index] ? 2.6f : 2f) * scale, Bone((Offered[index] ? 0.42f : 0.17f) * alpha));
            }
        }

        /// <summary>La manecilla: una raya de hueso que se afina, con el rombo de los filetes del juego.</summary>
        private void DrawHand(Vector2 center, float scale, float alpha)
        {
            if (_reach < 0.02f)
            {
                return;
            }

            Vector2 way = Way(_angle);
            float seen = Mathf.Clamp01(1.4f * _reach) * alpha;
            Vector2 from = center + way * (HandFrom * scale), to = center + way * (Mathf.LerpUnclamped(HandFrom, HandTo, _reach) * scale);
            HudPainter.Line(from, to, 13f * scale, HudPainter.WithAlpha(HudPainter.Violet, 0.26f * seen), 1f);
            HudPainter.Taper(from, to, 7f * scale, 3f * scale, HudPainter.WithAlpha(HudPainter.BoneWarm, seen));
            Vector2 middle = Vector2.Lerp(from, to, 0.60f);
            HudPainter.Sprite(TreeSprite.DiamondFace, middle, 30f * scale, HudPainter.WithAlpha(HudPainter.Ink, seen), _angle);
            HudPainter.Sprite(TreeSprite.DiamondFace, middle, 21f * scale, HudPainter.WithAlpha(HudPainter.BoneWarm, seen), _angle);
        }

        /// <summary>La de la raíz del árbol, con los ojos violetas y un aro de ocho marcas que gira con la manecilla.</summary>
        private void DrawSkull(Vector2 center, float scale, float around, float alpha)
        {
            float size = SkullCell * scale, breathe = 0.5f + 0.5f * Mathf.Sin(1.3f * _clock);
            HudPainter.Glow(center, Vector2.one * (size * (2.5f + 0.2f * breathe + 0.5f * _eyes)), HudPainter.WithAlpha(HudPainter.Violet, (0.05f + 0.03f * breathe + 0.10f * _eyes) * around), 1f);
            HudPainter.Glow(center + new Vector2(0f, 0.06f * size), Vector2.one * (1.7f * size), new Color(0f, 0f, 0f, 0.75f * alpha));

            float runes = _travels ? 1f - Travelled : 0f;
            if (runes > 0f) // Los aros que lleva en el árbol.
            {
                HudPainter.Sprite(TreeSprite.RuneRing, center, 1.62f * size, Bone(0.34f * runes * alpha), 4f * Time.unscaledTime);
                HudPainter.Sprite(TreeSprite.RuneRing, center, 1.34f * size, Bone(0.16f * runes * alpha), -6.5f * Time.unscaledTime);
            }

            HudPainter.Arc(center, RingOuter * scale, 1.9f * scale, 0f, 360f, Bone(0.40f * around));
            HudPainter.Arc(center, RingInner * scale, 1.5f * scale, 0f, 360f, Bone(0.24f * around));
            for (int i = 0; i < 48; i++)
            {
                bool main = i % 6 == 0;
                Vector2 way = Way(_angle + 7.5f * i);
                float inner = main ? RingInner + 5f : i % 2 == 0 ? 116f : 122f;
                HudPainter.Line(center + way * (inner * scale), center + way * ((RingOuter - 5f) * scale), (main ? 4f : 1.8f) * scale, Bone((main ? 0.62f : 0.30f) * around));
            }

            HudPainter.Medal(center, size, new Color(0.14f, 0.13f, 0.13f, alpha), HudPainter.WithAlpha(HudPainter.Bone, 0.92f * alpha));
            float glyph = 0.64f * size;
            Vector2 skull = center + new Vector2(0f, -0.015f * size) + _gaze * (2.4f * scale);
            Rect uv = TreeAtlas.Uv(UpgradeGlyph.Skull);
            const float teeth = 0.22f; // Por dónde se abre la boca, desde abajo.
            Color bone = HudPainter.WithAlpha(HudPainter.Bone, 0.97f * alpha);
            HudPainter.Part(uv, new Rect(0f, teeth, 1f, 1f - teeth), skull - new Vector2(0f, 1.5f * _jaw * scale), Vector2.one * glyph, bone);
            HudPainter.Part(uv, new Rect(0f, 0f, 1f, teeth), skull + new Vector2(0f, 8f * _jaw * scale), Vector2.one * glyph, bone);

            // Los ojos del árbol son brasas; aquí, violetas.
            float burn = Mathf.Clamp01(0.55f + 0.15f * Mathf.Sin(1.7f * _clock) + 0.6f * _eyes), violet = _travels ? Travelled : 1f;
            Color fire = Color.Lerp(Ember, HudPainter.Violet, violet), core = Color.Lerp(new Color(1f, 0.75f, 0.45f), new Color(0.90f, 0.82f, 1f), violet);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 eye = skull + new Vector2(side * 0.25f, -0.02f) * (0.5f * glyph) + _gaze * (4.2f * scale);
                HudPainter.Glow(eye, Vector2.one * (glyph * (0.34f + 0.18f * _eyes)), HudPainter.WithAlpha(fire, burn * alpha), 1f);
                HudPainter.Sprite(TreeSprite.Dot, eye, 0.12f * glyph, HudPainter.WithAlpha(core, burn * alpha), 0f, 1f);
            }
        }

        /// <summary>Una ficha, con los estados de las del árbol.</summary>
        private void DrawTile(int index, Vector2 center, float scale, float alpha)
        {
            float appear = Appear(index);
            if (appear <= 0f)
            {
                return;
            }

            Arm arm = _arms[index];
            bool owned = index == Owned, open = Offered[index] || owned, affordable = open && Owned < 0;
            float seen = alpha * Mathf.Clamp01(1.6f * appear);
            float size = TileCell * scale * Mathf.LerpUnclamped(0.35f, 1f, WeaponRig.BackOut(appear, 1.7f)) * (1f + 0.09f * arm.Hover + arm.Pop);
            Vector2 at = center + arm.Way * (Radius * Mathf.Lerp(0.62f, 1f, EaseOut(appear)) * scale) + new Vector2(7f * scale * arm.Denied * Mathf.Sin(_clock * 58f), 0f);

            HudPainter.Glow(at + new Vector2(0f, 0.08f * size), Vector2.one * (1.65f * size), new Color(0f, 0f, 0f, 0.62f * seen));
            if (owned && _wave < 1f) // La onda de haberla comprado.
            {
                HudPainter.Sprite(TreeSprite.Ring, at, size * Mathf.Lerp(0.8f, 3.4f, EaseOut(_wave)), HudPainter.WithAlpha(HudPainter.Violet, 0.9f * (1f - _wave) * (1f - _wave) * alpha));
            }

            if (arm.Flash > 0f)
            {
                HudPainter.Glow(at, Vector2.one * (size * (3.6f - 1.4f * arm.Flash)), HudPainter.WithAlpha(Color.Lerp(HudPainter.Violet, Color.white, 0.25f), 0.65f * arm.Flash * seen), 1f);
            }

            if (affordable)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(3.1f * _clock + 0.8f * index);
                HudPainter.Glow(at, Vector2.one * (size * (2.0f + 0.2f * pulse)), HudPainter.WithAlpha(HudPainter.Violet, (0.14f + 0.12f * pulse) * seen), 1f);
            }
            else if (owned)
            {
                HudPainter.Glow(at, Vector2.one * (2.1f * size), HudPainter.WithAlpha(HudPainter.Violet, 0.18f * seen), 1f);
            }

            Color face = Color.Lerp(Face(index), Color.white, 0.08f * arm.Hover);
            Color border = owned || index == Chosen ? HudPainter.Violet : open ? TileBorder : LockedBorder;
            border = Color.Lerp(border, HudPainter.Crimson, arm.Denied);
            HudPainter.Tile(at, size, HudPainter.WithAlpha(face, seen), HudPainter.WithAlpha(border, border.a * seen));
            HudPainter.Glyph(Glyphs[index], at, 0.6f * size, open ? HudPainter.WithAlpha(HudPainter.Ink, 0.93f * seen) : HudPainter.WithAlpha(HudPainter.Bone, (0.34f + 0.3f * arm.Hover) * seen));
            if (!open)
            {
                Vector2 corner = at + new Vector2(0.36f, -0.36f) * size;
                HudPainter.Sprite(TreeSprite.Medallion, corner, 0.36f * size, new Color(0.10f, 0.09f, 0.09f, seen));
                HudPainter.Glyph(UpgradeGlyph.Lock, corner, 0.24f * size, HudPainter.WithAlpha(HudPainter.Bone, 0.8f * seen));
            }

            if (arm.Hover > 0.01f)
            {
                float ring = 1.42f * size * Mathf.Lerp(1.25f, 1f, EaseOut(arm.Hover));
                HudPainter.Sprite(TreeSprite.SelectRing, at, ring, new Color(1f, 1f, 1f, 0.9f * arm.Hover * seen), 22f * _clock);
            }
        }
    }
}
