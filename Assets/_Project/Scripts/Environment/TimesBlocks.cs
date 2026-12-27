using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Environment
{
    /// <summary>Un rascacielos de Times Square: podio forrado de pantallas y fuste con retranqueos.</summary>
    public struct TowerSpec
    {
        /// <summary>Esquina inferior izquierda de la fachada, vista de frente, a ras de acera.</summary>
        public Vector3 Origin;
        public Vector3 Normal;
        public float Width;
        public float Depth;
        public int Seed;

        /// <summary>Alto del podio (bajos y plantas de pantallas).</summary>
        public float Podium;

        /// <summary>Alto total del fuste (sin la corona).</summary>
        public float Height;

        /// <summary>Muro cortina de cristal; si no, obra con ventanas en rejilla.</summary>
        public bool Glass;
        public Color Tint;
        public Color PodiumColor;

        /// <summary>Retranqueos del fuste (0 = prisma).</summary>
        public int Setbacks;

        /// <summary>0 depósito de agua, 1 corona de luz, 2 aguja, 3 casetón con antena.</summary>
        public int Crown;

        /// <summary>0..1: cuánto del podio llevan las pantallas (0 = ninguna).</summary>
        public float Screens;

        /// <summary>Pantalla grande en lo alto del fuste.</summary>
        public bool HighScreen;

        /// <summary>De las que mandan: una sola pantalla enorme a plena luz. Las demás van más bajas, partidas y con menos brillo.</summary>
        public bool Hero;

        /// <summary>Torres desde la última de las que mandan (0 = ella misma): decide qué anuncios le tocan.</summary>
        public int Turn;

        /// <summary>Su primer cartel de los siete; los demás van seguidos.</summary>
        public int Poster;

        /// <summary>Rótulo vertical de teatro (pantalla en bandera).</summary>
        public bool Blade;

        /// <summary>Marquesina de teatro sobre la puerta.</summary>
        public bool Marquee;

        public bool LeftOpen;
        public bool RightOpen;
    }

    /// <summary>
    /// Times Square (<see cref="StreetTheme.TimesSquare"/>): dos hileras de rascacielos con los podios forrados de
    /// pantallas de LED (Facade.shader, M_SCREEN), de punta a punta y sin calles transversales, fustes de cristal
    /// o de obra con retranqueos, coronas de luz, agujas y depósitos de agua. Al fondo (+X), la torre estrecha de las
    /// pantallas con la bola; al principio (-X), otra pared de pantallas. Detrás, más torres que llenan el cielo.
    /// Mismo material y paleta que la Gran Vía (Docs/GuiaDeEstilo.md).
    /// </summary>
    public sealed class TimesBlocks
    {
        private const float Depth = 28f;
        private const float GroundFloor = 5.4f;

        private static readonly Color[] GlassTints =
        {
            // Azules, verdes de agua y malvas: se distinguen unos de otros y dejan los cálidos para la obra y la gente.
            CityPalette.Niebla, Color.Lerp(CityPalette.Zinc, CityPalette.CartelAzul, 0.55f), CityPalette.Cristal,
            Color.Lerp(CityPalette.Zinc, CityPalette.ToldoVerde, 0.4f), Color.Lerp(CityPalette.Niebla, CityPalette.NeonRosa, 0.18f),
        };

        private static readonly Color[] Masonry =
        {
            CityPalette.Ladrillo, CityPalette.Terracota, CityPalette.Arena, CityPalette.Crema, CityPalette.Salmon,
            CityPalette.Ocre, CityPalette.LadrilloOscuro, Color.Lerp(CityPalette.Mostaza, CityPalette.Arena, 0.55f),
        };

        private readonly StreetEnvironmentConfig _config;
        private readonly StreetLayout _layout;
        private readonly Transform _root;
        private readonly Material _material;
        private readonly System.Random _random;
        private readonly CityMesh _builder = new CityMesh();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private int _count;
        private int _glassTint = -1;
        private int _masonryTint = -1;

        public TimesBlocks(StreetEnvironmentConfig config, StreetLayout layout, Transform root, Material material)
        {
            _config = config;
            _layout = layout;
            _root = root;
            _material = material;
            _random = new System.Random(config.BuildingRandomSeed);
        }

        /// <summary>Mallas creadas (las destruye el dueño del entorno).</summary>
        public List<Mesh> Build()
        {
            Rect walkable = _layout.Walkable;
            float north = walkable.yMax + _config.BuildingSetback;
            float south = walkable.yMin - _config.BuildingSetback;
            float start = walkable.xMin - _config.BuildingSetback;
            float end = walkable.xMax + _config.BuildingSetback;

            float cursor = start;
            for (int i = 0; i <= _layout.SideStreets.Count; i++)
            {
                bool last = i == _layout.SideStreets.Count;
                float stop = last ? end : _layout.SideStreets[i] - _layout.SideHalfWidth;
                Row(cursor, stop, north, Vector3.back, i > 0, !last);
                Row(cursor, stop, south, Vector3.forward, i > 0, !last);
                if (!last)
                {
                    cursor = _layout.SideStreets[i] + _layout.SideHalfWidth;
                }
            }

            foreach (float x in _layout.SideStreets)
            {
                SideStreet(x, north, 1f);
                SideStreet(x, south, -1f);
            }

            StreetEnd(end, Vector3.left, true);
            StreetEnd(start, Vector3.right, false);
            Skyline(start, end, north, south);
            return _meshes;
        }

        // ---------------------------------------------------------------- Reparto

        private void Row(float from, float to, float z, Vector3 normal, bool openStart, bool openEnd)
        {
            var widths = new List<float>();
            float total = 0f;
            float length = to - from;
            while (total < length)
            {
                float width = Mathf.Lerp(18f, 34f, (float)_random.NextDouble());
                widths.Add(width);
                total += width;
            }

            float scale = length / total;
            float x = from;
            int sinceHero = normal.z < 0f ? 1 : 3; // Las grandes de una acera, a medio camino de las de la otra.
            for (int i = 0; i < widths.Count; i++)
            {
                float width = widths[i] * scale;
                bool first = i == 0 && openStart;
                bool last = i == widths.Count - 1 && openEnd;
                TowerSpec spec = RandomTower(width, Depth, true);
                spec.Normal = normal;
                bool facesSouth = normal.z < 0f; // La hilera norte tiene su izquierda en las x bajas.
                float leftX = facesSouth ? x : x + width;
                spec.Origin = new Vector3(leftX, Baseline(x, x + width, z, z), z);
                spec.LeftOpen = facesSouth ? first : last;
                spec.RightOpen = facesSouth ? last : first;
                if (first || last)
                {
                    spec.Screens = Mathf.Max(spec.Screens, 0.8f); // Las esquinas, siempre forradas: las pantallas doblan.
                }

                Rank(ref spec, sinceHero >= HeroEvery - 1);
                sinceHero = spec.Hero ? 0 : sinceHero + 1;
                spec.Turn = sinceHero;
                spec.Poster = 4 * i + (facesSouth ? 0 : 2);
                Place(spec);
                x += width;
            }
        }

        /// <summary>Una torre de cada tantas lleva una pantalla de las que mandan.</summary>
        private const int HeroEvery = 4;

        /// <summary>Reparte los papeles: pocas pantallas enormes y el resto detrás, para que la vista sepa adónde ir.</summary>
        private static void Rank(ref TowerSpec spec, bool hero)
        {
            spec.Hero = hero;
            if (hero)
            {
                spec.Podium = Mathf.Max(spec.Podium, GroundFloor + 4.2f * 5f);
                spec.Screens = 1f;
                spec.Marquee = false; // Nada delante de la pantalla.
                spec.Blade = false;
                return;
            }

            spec.HighScreen = false;
            spec.Screens = Mathf.Min(spec.Screens, 0.6f);
        }

        private TowerSpec RandomTower(float width, float depth, bool onTheSquare)
        {
            var spec = new TowerSpec
            {
                Width = width,
                Depth = depth,
                Seed = _random.Next(),
            };

            var style = new System.Random(spec.Seed);
            bool tall = style.NextDouble() < 0.62;
            spec.Glass = tall ? style.NextDouble() < 0.75 : style.NextDouble() < 0.2;
            spec.Height = tall ? Mathf.Lerp(95f, 210f, (float)style.NextDouble()) : Mathf.Lerp(42f, 82f, (float)style.NextDouble());
            spec.Podium = GroundFloor + 4.2f * (3 + style.Next(4));
            spec.Tint = NextTint(spec.Glass, style);
            spec.PodiumColor = Color.Lerp(CityPalette.Fundicion, CityPalette.Pizarra, (float)style.NextDouble() * 0.6f);
            spec.Setbacks = tall ? 1 + style.Next(3) : style.Next(2);
            spec.Crown = spec.Glass ? (style.NextDouble() < 0.5 ? 1 : style.NextDouble() < 0.5 ? 2 : 3) : style.NextDouble() < 0.7 ? 0 : 3;
            spec.Screens = onTheSquare ? (style.NextDouble() < 0.85 ? Mathf.Lerp(0.55f, 1f, (float)style.NextDouble()) : 0f) : 0f;
            spec.HighScreen = onTheSquare && tall && style.NextDouble() < 0.35;
            spec.Blade = onTheSquare && style.NextDouble() < 0.35;
            spec.Marquee = onTheSquare && style.NextDouble() < 0.4;
            return spec;
        }

        /// <summary>Un color de su gama distinto del anterior: dos torres vecinas nunca van del mismo.</summary>
        private Color NextTint(bool glass, System.Random random)
        {
            Color[] tints = glass ? GlassTints : Masonry;
            int last = glass ? _glassTint : _masonryTint;
            int tint = random.Next(tints.Length - 1);
            tint = last >= 0 && tint >= last ? tint + 1 : tint;
            if (glass)
            {
                _glassTint = tint;
            }
            else
            {
                _masonryTint = tint;
            }

            return tints[tint];
        }

        private void SideStreet(float x, float facadeZ, float sign)
        {
            float start = facadeZ + sign * Depth;
            float half = _layout.SideHalfWidth;
            const float length = 19f;
            for (int i = 0; i < 2; i++)
            {
                float z0 = start + sign * i * length;
                float z1 = z0 + sign * length;
                for (int side = -1; side <= 1; side += 2)
                {
                    TowerSpec spec = RandomTower(length, 18f, false);
                    spec.Normal = new Vector3(-side, 0f, 0f);
                    spec.Screens = i == 0 && _random.NextDouble() < 0.6 ? 0.7f : 0f;
                    Centered(ref spec, new Vector3(x + side * half, Baseline(x, x, z0, z1), 0.5f * (z0 + z1)));
                    Place(spec);
                }
            }

            TowerSpec closing = RandomTower(2f * half + 16f, 20f, false);
            closing.Normal = new Vector3(0f, 0f, -sign);
            closing.Height = Mathf.Max(closing.Height, 120f);
            closing.Glass = true;
            closing.Tint = GlassTints[_random.Next(GlassTints.Length)];
            closing.HighScreen = true; // Se ve desde la plaza al fondo de la calle.
            float z = start + sign * 2f * length;
            Centered(ref closing, new Vector3(x, Baseline(x - 10f, x + 10f, z, z), z));
            Place(closing);
        }

        /// <summary>Lo que se mete en la calle la torre de la bola, y su ancho: la gente la rodea (StreetDresser).</summary>
        public const float BallTowerReach = 7f, BallTowerWidth = 26f;

        /// <summary>Lo que cierra cada punta: dos torres a los lados y, en medio, la torre de las pantallas (con la bola en +X).</summary>
        private void StreetEnd(float x, Vector3 normal, bool ball)
        {
            float axis = _layout.AxisZ;
            float half = 0.5f * _layout.Walkable.height + _config.BuildingSetback + 2f;
            float y = Baseline(x, x, axis - half, axis + half);
            const float gap = 30f;
            float width = half - 0.5f * gap;
            for (int side = -1; side <= 1; side += 2)
            {
                TowerSpec spec = RandomTower(width, 30f, true);
                spec.Normal = normal;
                spec.Height = Mathf.Max(spec.Height, 140f);
                spec.Screens = 1f;
                Rank(ref spec, false); // En las puntas manda la del medio.
                spec.Turn = side < 0 ? 2 : 3;
                spec.Poster = 2 + 2 * side;
                Centered(ref spec, new Vector3(x, y, axis + side * (0.5f * gap + 0.5f * width)));
                Place(spec);
            }

            if (ball)
            {
                var front = new Vector3(x - BallTowerReach, y, axis);
                int ballSeed = _random.Next();
                Place("Torre de la bola", (mesh, detailed) => BallTower(mesh, front, normal, BallTowerWidth, 24f, ballSeed, detailed));

                // Detrás, un edificio que tapa las dos rendijas entre la torre y sus vecinas. Más bajo que ella: la bola se
                // sigue recortando contra el cielo.
                TowerSpec back = RandomTower(gap, 26f, false);
                back.Normal = normal;
                back.Height = 78f;
                back.Setbacks = 0;
                back.Crown = 3;
                Centered(ref back, new Vector3(x - normal.x * 2f, y, axis));
                Place(back);
                return;
            }

            TowerSpec middle = RandomTower(gap, 30f, true);
            middle.Normal = normal;
            middle.Height = 175f;
            middle.Glass = true;
            Rank(ref middle, true);
            middle.HighScreen = true;
            middle.Crown = 1;
            Centered(ref middle, new Vector3(x - normal.x * 2f, y, axis));
            Place(middle);
        }

        /// <summary>Más torres detrás de las hileras: Manhattan llena el cielo por encima de los tejados.</summary>
        private void Skyline(float start, float end, float north, float south)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float facade = side > 0 ? north : south;
                for (float x = start - 40f; x < end + 40f; x += Mathf.Lerp(38f, 70f, (float)_random.NextDouble()))
                {
                    if (_layout.SideStreetDistance(x) < 22f)
                    {
                        continue;
                    }

                    float z = facade + side * (Depth + Mathf.Lerp(46f, 64f, (float)_random.NextDouble()));
                    TowerSpec spec = RandomTower(Mathf.Lerp(24f, 40f, (float)_random.NextDouble()), 26f, false);
                    spec.Normal = new Vector3(0f, 0f, -side);
                    spec.Glass = _random.NextDouble() < 0.7;
                    spec.Tint = NextTint(spec.Glass, _random);
                    spec.Height = Mathf.Lerp(150f, 290f, (float)_random.NextDouble());
                    spec.Setbacks = 1 + _random.Next(3);
                    spec.Crown = _random.Next(4);
                    spec.HighScreen = _random.NextDouble() < 0.12;
                    Centered(ref spec, new Vector3(x, Baseline(x - 5f, x + 5f, z, z) - 0.5f, z));
                    Place(spec);
                }
            }
        }

        // ---------------------------------------------------------------- Rascacielos

        /// <summary>Levanta un rascacielos: bajos con tiendas, podio de pantallas, fuste con retranqueos y corona.</summary>
        public static void Tower(CityMesh mesh, in TowerSpec spec, bool detailed)
        {
            var random = new System.Random(spec.Seed ^ 0x3C1);
            Vector3 n = spec.Normal.normalized;
            Vector3 r = Vector3.Cross(n, Vector3.up);
            Vector3 origin = spec.Origin;
            float seed = (spec.Seed & 0xFFFF) / 65536f;

            // Bajos y podio: la caja entera, con las caras abiertas forradas.
            Faces(origin, n, spec.Width, spec.Depth, out CityFace front, out CityFace right, out CityFace back, out CityFace left);
            bool[] open = { true, spec.RightOpen, false, spec.LeftOpen };
            CityFace[] faces = { front, right, back, left };
            float[] widths = { spec.Width, spec.Depth, spec.Width, spec.Depth };
            for (int k = 0; k < 4; k++)
            {
                if (open[k])
                {
                    Shops(mesh, faces[k], widths[k], spec, random, detailed, k == 0);
                    PodiumFace(mesh, faces[k], widths[k], spec, random, seed + k * 0.17f, k == 0, detailed);
                }
                else
                {
                    // Medianera o trasera: obra lisa oscura (asoma por encima de los vecinos más bajos).
                    mesh.Panel(faces[k], 0f, widths[k], -2f, spec.Podium, 0f, FacadeMaterial.Curtain, spec.PodiumColor,
                        new Vector2(0f, -2f), new Vector2(widths[k], spec.Podium), new Vector4(seed + k * 0.31f, Fit(widths[k], 3.4f), 4.2f, 1f));
                }
            }

            // Cornisa del podio y su azotea.
            mesh.Box(front, -0.2f, spec.Width + 0.2f, spec.Podium - 1f, spec.Podium + 0.2f, 0f, 1f, FacadeMaterial.Stone, CityPalette.GranitoOscuro);
            Top(mesh, origin, n, r, spec.Width, spec.Depth, spec.Podium, CityPalette.Fundicion);

            // Fuste: tramos que se van retranqueando.
            float shaft = spec.Height - spec.Podium;
            if (shaft < 4f)
            {
                return;
            }

            int tiers = spec.Setbacks + 1;
            float y = spec.Podium;
            float front0 = spec.Screens > 0f ? 2.5f : 0.5f; // El fuste, algo detrás de las pantallas.
            // Ventanas grandes, a la medida de la gente: pocas por planta y siempre enteras (el hueco se ajusta a cada cara).
            float bay = spec.Glass ? 3f : 3.4f;
            float floor = spec.Glass ? 4.8f : 4.5f;
            Color pier = spec.Glass ? spec.Tint * 0.8f : Color.Lerp(spec.Tint, CityPalette.Cornisa, 0.45f);
            float topWidth = spec.Width, topDepth = spec.Depth;
            Vector3 topLeft = origin;
            for (int t = 0; t < tiers; t++)
            {
                float share = t == 0 ? 0.55f : 0.45f / (tiers - 1);
                float h = tiers == 1 ? shaft : shaft * share;
                float y1 = t == tiers - 1 ? spec.Height : y + h;
                float inFront = front0 + t * 3f;
                float inSide = 0.6f + t * 2.2f;
                float inBack = 1f + t * 1.5f;
                float w = spec.Width - 2f * inSide;
                float d = spec.Depth - inFront - inBack;
                if (w < 6f || d < 6f)
                {
                    break;
                }

                Vector3 fl = origin + r * inSide - n * inFront;
                Faces(fl, n, w, d, out CityFace tf, out CityFace tr, out CityFace tb, out CityFace tl);
                CityFace[] tierFaces = { tf, tr, tb, tl };
                float[] tierWidths = { w, d, w, d };
                for (int k = 0; k < 4; k++)
                {
                    float cell = Fit(tierWidths[k], bay);
                    mesh.Panel(tierFaces[k], 0f, tierWidths[k], y, y1, 0f, FacadeMaterial.Curtain, spec.Tint,
                        Vector2.zero, new Vector2(tierWidths[k], y1 - y), new Vector4(seed + t * 0.137f + k * 0.071f, cell, Fit(y1 - y, floor), spec.Glass ? 0f : 1f));

                    // Pilastras gordas en las esquinas y, en algunos frentes, cada dos huecos: el fuste se lee en bloques.
                    float corner = spec.Glass ? 0.55f : 0.8f;
                    mesh.Box(tierFaces[k], -0.12f, corner, y, y1, 0f, 0.4f, FacadeMaterial.Stone, pier, false);
                    mesh.Box(tierFaces[k], tierWidths[k] - corner, tierWidths[k] + 0.12f, y, y1, 0f, 0.4f, FacadeMaterial.Stone, pier, false);
                    if (k == 0 && (spec.Seed & 3) != 0)
                    {
                        int cells = Mathf.RoundToInt(tierWidths[k] / cell);
                        for (int i = 2; i < cells - 1; i += 2)
                        {
                            float u = i * cell;
                            mesh.Box(tierFaces[k], u - 0.34f, u + 0.34f, y, y1, 0f, 0.5f, FacadeMaterial.Stone, pier, false);
                        }
                    }
                }

                // Remate de cada tramo: cornisa (en obra) o canto metálico (en cristal), y la azotea.
                Color edge = spec.Glass ? Color.Lerp(spec.Tint, CityPalette.Cornisa, 0.3f) : CityPalette.Cornisa;
                for (int k = 0; k < 4; k++)
                {
                    mesh.Box(tierFaces[k], -0.4f, tierWidths[k] + 0.4f, y1 - (spec.Glass ? 1.2f : 1.9f), y1 + 0.25f, 0f, spec.Glass ? 0.6f : 1f,
                        spec.Glass ? FacadeMaterial.Iron : FacadeMaterial.Stone, edge);
                }

                Top(mesh, fl, n, r, w, d, y1, CityPalette.Zinc);

                if (t == 0 && spec.HighScreen)
                {
                    // Pantalla grande en lo alto, con su marco (se ve desde toda la plaza).
                    float sh = Mathf.Min(26f, (y1 - y) * 0.55f);
                    float v0 = Mathf.Max(y + 3f, Mathf.Min(y1 - sh - 4f, y + 10f));
                    ScreenPanel(mesh, tf, 1.2f, w - 1.2f, v0, v0 + sh, 0.55f, seed + 0.77f, Ad(3, spec.Poster + 3), spec.Hero ? HeroLevel : BackLevel, detailed);
                }

                topLeft = fl;
                topWidth = w;
                topDepth = d;
                y = y1;
            }

            Crown(mesh, topLeft, n, r, topWidth, topDepth, y, spec, seed, random, detailed);
        }

        /// <summary>Bajos: tiendas entre pilares de granito, con su dintel; a veces la marquesina de un teatro.</summary>
        private static void Shops(CityMesh mesh, in CityFace face, float width, in TowerSpec spec, System.Random random, bool detailed, bool main)
        {
            int bays = Mathf.Max(1, Mathf.RoundToInt(width / 6f));
            float bay = width / bays;
            const float inset = 0.3f;
            // Pilares gordos del color del edificio, dintel saliente y, entre medias, tiendas con toldo de color.
            Color stone = Color.Lerp(spec.Tint, CityPalette.Granito, 0.35f);
            Color band = Color.Lerp(stone, CityPalette.Cornisa, 0.45f);
            const float half = 0.5f;
            float awningTop = GroundFloor - 0.95f;
            for (int i = 0; i < bays; i++)
            {
                float u0 = i * bay;
                float left = u0 + (i == 0 ? 2f * half : half), right = u0 + bay - (i == bays - 1 ? 2f * half : half);
                Pier(mesh, face, i == 0 ? 0f : u0 - half, u0 + (i == 0 ? 2f * half : half), stone, band, inset, detailed);
                Color frame = ShopFrames[random.Next(ShopFrames.Length)];
                bool awning = random.NextDouble() < 0.45;
                Color cloth = Awnings[random.Next(Awnings.Length)];
                mesh.Panel(face, left, right, 0f, GroundFloor - 0.8f, -inset, FacadeMaterial.Shop, frame,
                    new Vector4(ShopSeed(spec.Seed, i), right - left, GroundFloor - 0.8f, 0f));
                if (awning && !(main && spec.Marquee && u0 + bay > width * 0.22f && u0 < width * 0.78f))
                {
                    BuildingGenerator.Awning(mesh, face, left - 0.1f, right + 0.1f, awningTop - 0.95f, awningTop, 1.7f, cloth, 0.42f);
                }
            }

            Pier(mesh, face, width - 2f * half, width, stone, band, inset, detailed);
            mesh.Box(face, 0f, width, GroundFloor - 0.8f, GroundFloor + 0.1f, -inset, 0.55f, FacadeMaterial.Stone, band, true, false);

            if (!main || !spec.Marquee)
            {
                return;
            }

            // Marquesina de teatro: visera con el canto de luz y el rótulo encima.
            float a = width * 0.25f, b = width * 0.75f;
            mesh.Box(face, a, b, 4.2f, 5.1f, 0f, 2.6f, FacadeMaterial.Iron, CityPalette.Fundicion);
            float seed = (spec.Seed % 613) / 613f;
            ScreenPanel(mesh, new CityFace(face.At(0f, 0f, 2.6f), face.Normal), a + 0.15f, b - 0.15f, 4.28f, 5.02f, 0.02f, seed, 3f, BackLevel, false);
            if (detailed)
            {
                var rightFace = new CityFace(face.At(b, 0f, 2.6f), face.Right);
                ScreenPanel(mesh, rightFace, 0.1f, 2.5f, 4.28f, 5.02f, 0.02f, seed + 0.3f, 3f, BackLevel, false);
                var leftFace = new CityFace(face.At(a, 0f, 0f), -face.Right);
                ScreenPanel(mesh, leftFace, 0.1f, 2.5f, 4.28f, 5.02f, 0.02f, seed + 0.6f, 3f, BackLevel, false);
            }
        }

        private static readonly Color[] ShopFrames =
        {
            CityPalette.Fundicion, CityPalette.CartelAzul, CityPalette.VerdeForja, CityPalette.LadrilloOscuro, CityPalette.MaderaOscura,
        };

        private static readonly Color[] Awnings =
        {
            CityPalette.ToldoRojo, CityPalette.CartelAzul, CityPalette.ToldoVerde, CityPalette.Mostaza, CityPalette.Pizarra,
        };

        /// <summary>Semilla suelta de cada tienda: con pasos iguales, los escaparates de una fachada se apagarían en orden.</summary>
        private static float ShopSeed(int seed, int bay)
        {
            return Mathf.Repeat(Mathf.Sin((seed % 977) * 12.9898f + bay * 78.233f) * 4375.85f, 1f);
        }

        /// <summary>Pilar de los bajos, con basa y capitel de un bloque.</summary>
        private static void Pier(CityMesh mesh, in CityFace face, float u0, float u1, Color stone, Color band, float inset, bool detailed)
        {
            mesh.Box(face, u0, u1, -0.6f, GroundFloor - 0.8f, -inset, 0.35f, FacadeMaterial.Stone, stone, false);
            if (detailed)
            {
                mesh.Box(face, u0 - 0.1f, u1 + 0.1f, -0.6f, 0.55f, 0f, 0.48f, FacadeMaterial.Stone, band, false);
            }
        }

        /// <summary>El tamaño más parecido a <paramref name="size"/> que cabe un número entero de veces en <paramref name="length"/>.</summary>
        private static float Fit(float length, float size)
        {
            return length / Mathf.Max(1, Mathf.RoundToInt(length / size));
        }

        private const float HeroLevel = 1f, BackLevel = 0.8f; // Se guarda en lineal: 0,8 da un 60 % de luz.

        /// <summary>Lo que enseñan las grandes: formas que se leen de lejos (sol, franjas con nombre, carteles), no cintas de letra pequeña.</summary>
        private static readonly float[] HeroPrograms = { 2f, 4f, 1f, 2f };

        /// <summary>
        /// Los decimales del «hint» de una pantalla: el turno (1 Lethe Cola y rótulos, 2 franjas, 3 titulares, 0 cualquiera menos
        /// Lethe) y el primero de sus carteles. Facade.shader (ScreenColor) los lee; en 64 avos, que un float guarda exactos.
        /// </summary>
        private static float Ad(int turn, int poster)
        {
            return (turn * 8 + poster % 7) / 64f;
        }

        /// <summary>Podio: muro oscuro forrado de pantallas (una grande, dos, o grande con cinta de noticias).</summary>
        private static void PodiumFace(CityMesh mesh, in CityFace face, float width, in TowerSpec spec, System.Random random, float seed, bool main, bool detailed)
        {
            mesh.Panel(face, 0f, width, GroundFloor, spec.Podium, 0f, FacadeMaterial.Curtain, spec.PodiumColor,
                Vector2.zero, new Vector2(width, spec.Podium - GroundFloor), new Vector4(seed, Fit(width, 3.4f), Fit(spec.Podium - GroundFloor, 4.2f), 1f));
            if (spec.Screens <= 0f)
            {
                return;
            }

            float u0 = 0.5f, u1 = width - 0.5f;
            float v0 = GroundFloor + 0.8f;
            float v1 = Mathf.Lerp(v0 + 6f, spec.Podium - 0.9f, spec.Screens);
            int layout = random.Next(4);
            int other = !main && spec.Turn == 3 ? 2 : 3;
            float ad = main ? Ad(spec.Turn, spec.Poster) : Ad(other, spec.Poster + 3); // La vuelta de la esquina, otro anuncio.
            float second = Ad(other, spec.Poster + (main ? 2 : 5));
            if (spec.Hero)
            {
                ScreenPanel(mesh, face, u0, u1, v0, v1, 0.4f, seed, HeroPrograms[layout] + ad, HeroLevel, detailed);
                NeonFrame(mesh, face, u0, u1, v0, v1, 0.4f, seed);
                return;
            }

            // Las de detrás dejan pared a los lados: se leen como carteles sueltos y no como un muro de luz.
            float margin = 0.09f * width;
            u0 += margin;
            u1 -= margin;
            switch (layout)
            {
                case 0:
                    ScreenPanel(mesh, face, u0, u1, v0, v1, 0.4f, seed, ad, BackLevel, detailed);
                    break;
                case 1:
                {
                    float mid = Mathf.Lerp(v0, v1, 0.45f);
                    ScreenPanel(mesh, face, u0, u1, v0, mid - 0.4f, 0.4f, seed, ad, BackLevel, detailed);
                    ScreenPanel(mesh, face, u0, u1, mid + 0.4f, v1, 0.4f, seed + 0.41f, second, BackLevel, detailed);
                    break;
                }

                case 2:
                {
                    float mid = Mathf.Lerp(u0, u1, 0.5f + 0.15f * ((float)random.NextDouble() - 0.5f));
                    ScreenPanel(mesh, face, u0, mid - 0.4f, v0, v1, 0.4f, seed, ad, BackLevel, detailed);
                    ScreenPanel(mesh, face, mid + 0.4f, u1, v0 + 2f, v1, 0.4f, seed + 0.23f, second, BackLevel, detailed);
                    break;
                }

                default:
                    ScreenPanel(mesh, face, u0, u1, v0, v0 + 1.8f, 0.4f, seed + 0.11f, 3f, BackLevel, detailed); // Cinta de noticias.
                    ScreenPanel(mesh, face, u0, u1, v0 + 2.6f, v1, 0.4f, seed, ad, BackLevel, detailed);
                    break;
            }

            if (spec.Blade && detailed && width > 14f)
            {
                // Rótulo vertical en bandera, perpendicular a la fachada.
                float u = 2.2f;
                float bv0 = v0 + 1f, bv1 = Mathf.Min(v1 + 6f, spec.Podium + 8f);
                Vector3 a = face.At(u, bv0, 0.5f), b = face.At(u, bv0, 3.8f), c = face.At(u, bv1, 3.8f), d = face.At(u, bv1, 0.5f);
                mesh.DoubleQuad(a, b, c, d, FacadeMaterial.Screen, new Color(BackLevel, BackLevel, BackLevel), Vector2.zero, Vector2.one,
                    new Vector4(seed + 0.57f, 3.3f, bv1 - bv0, 1f + Ad(0, spec.Poster + 4)), readableBack: true);
                // Un tubo de neón por el canto de fuera, que se apaga con su rótulo.
                mesh.DoubleQuad(b, face.At(u, bv0, 4.05f), face.At(u, bv1, 4.05f), c, FacadeMaterial.Screen, NeonColor(seed),
                    Vector2.zero, Vector2.one, new Vector4(seed + 0.57f, 0.25f, bv1 - bv0, NeonTube));
                mesh.Box(face, u - 0.12f, u + 0.12f, bv0 - 0.3f, bv0, 0.4f, 3.9f, FacadeMaterial.Iron, CityPalette.Fundicion);
                mesh.Box(face, u - 0.12f, u + 0.12f, bv1, bv1 + 0.3f, 0.4f, 3.9f, FacadeMaterial.Iron, CityPalette.Fundicion);
            }
        }

        /// <summary>El «hint» de Facade.shader para un tubo de neón liso.</summary>
        private const float NeonTube = 9f;

        private static Color NeonColor(float seed)
        {
            return Mathf.Repeat(seed * 5.3f, 1f) < 0.5f ? CityPalette.NeonRosa : CityPalette.NeonCian;
        }

        /// <summary>Tubo de neón alrededor de una pantalla de las grandes, sobre su marco. Lleva su semilla: se apagan juntos.</summary>
        private static void NeonFrame(CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, float o, float seed)
        {
            const float outer = 0.29f, inner = 0.05f;
            float front = o + 0.35f;
            Color color = NeonColor(seed);
            var extra = new Vector4(Mathf.Repeat(seed, 1f), 1f, 1f, NeonTube);
            mesh.Panel(face, u0 - outer, u0 - inner, v0 - outer, v1 + outer, front, FacadeMaterial.Screen, color, Vector2.zero, Vector2.one, extra);
            mesh.Panel(face, u1 + inner, u1 + outer, v0 - outer, v1 + outer, front, FacadeMaterial.Screen, color, Vector2.zero, Vector2.one, extra);
            mesh.Panel(face, u0 - inner, u1 + inner, v1 + inner, v1 + outer, front, FacadeMaterial.Screen, color, Vector2.zero, Vector2.one, extra);
            mesh.Panel(face, u0 - inner, u1 + inner, v0 - outer, v0 - inner, front, FacadeMaterial.Screen, color, Vector2.zero, Vector2.one, extra);
        }

        /// <summary>Pantalla con su marco, a <paramref name="o"/> de la cara. hint: 0 cambia de programa; si no, programa + 1. level: su brillo.</summary>
        private static void ScreenPanel(CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, float o, float seed, float hint, float level, bool detailed)
        {
            if (u1 - u0 < 0.5f || v1 - v0 < 0.4f)
            {
                return;
            }

            if (o > 0.05f)
            {
                mesh.Box(face, u0 - 0.35f, u1 + 0.35f, v0 - 0.35f, v1 + 0.35f, 0f, o, FacadeMaterial.Iron, CityPalette.Fundicion, true, detailed);
                if (detailed && o > 0.3f)
                {
                    // Marco gordo que sobresale, como el de una tele vieja.
                    const float rim = 0.38f;
                    float o1 = o + 0.32f;
                    mesh.Box(face, u0 - 0.35f, u0 - 0.35f + rim, v0 - 0.35f, v1 + 0.35f, o - 0.05f, o1, FacadeMaterial.Iron, CityPalette.FundicionLuz);
                    mesh.Box(face, u1 + 0.35f - rim, u1 + 0.35f, v0 - 0.35f, v1 + 0.35f, o - 0.05f, o1, FacadeMaterial.Iron, CityPalette.FundicionLuz);
                    mesh.Box(face, u0 - 0.35f + rim, u1 + 0.35f - rim, v1 + 0.35f - rim, v1 + 0.35f, o - 0.05f, o1, FacadeMaterial.Iron, CityPalette.FundicionLuz, true, false);
                    mesh.Box(face, u0 - 0.35f + rim, u1 + 0.35f - rim, v0 - 0.35f, v0 - 0.35f + rim, o - 0.05f, o1, FacadeMaterial.Iron, CityPalette.FundicionLuz, true, false);
                }
            }

            mesh.Panel(face, u0, u1, v0, v1, o + 0.05f, FacadeMaterial.Screen, new Color(level, level, level),
                Vector2.zero, Vector2.one, new Vector4(Mathf.Repeat(seed, 1f), u1 - u0, v1 - v0, hint));
        }

        private static void Crown(CityMesh mesh, Vector3 fl, Vector3 n, Vector3 r, float w, float d, float y, in TowerSpec spec, float seed, System.Random random, bool detailed)
        {
            Vector3 center = fl + r * (0.5f * w) - n * (0.5f * d) + Vector3.up * y;
            switch (spec.Crown)
            {
                case 0:
                {
                    // Depósito de agua de madera sobre patas, el de los tejados de Nueva York.
                    Vector3 foot = center + r * (w * 0.2f) - n * (d * 0.15f);
                    if (detailed)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            Vector3 leg = foot + Quaternion.Euler(0f, 45f + 90f * i, 0f) * Vector3.forward * 2.3f;
                            mesh.Solid(leg, n, 0.55f, 3.2f, 0.55f, FacadeMaterial.Iron, CityPalette.Fundicion);
                        }
                    }

                    mesh.Revolve(foot + Vector3.up * 3.2f, new[]
                    {
                        new Vector2(0f, 0f), new Vector2(3f, 0f), new Vector2(3.2f, 0.3f), new Vector2(3f, 5f),
                    }, 8, FacadeMaterial.Stone, CityPalette.Madera, true);
                    if (detailed)
                    {
                        // Dos zunchos gordos.
                        for (int i = 0; i < 2; i++)
                        {
                            float band = 4.4f + 2f * i;
                            mesh.Revolve(foot + Vector3.up * band, new[] { new Vector2(3.05f, 0f), new Vector2(3.4f, 0.08f), new Vector2(3.4f, 0.42f), new Vector2(3f, 0.5f) },
                                8, FacadeMaterial.Iron, CityPalette.Fundicion, true);
                        }
                    }

                    mesh.Revolve(foot + Vector3.up * 8.2f, new[]
                    {
                        new Vector2(3f, -0.15f), new Vector2(3.6f, 0f), new Vector2(1.5f, 1.9f), new Vector2(0f, 2.6f),
                    }, 8, FacadeMaterial.Roof, CityPalette.LadrilloOscuro, true);
                    break;
                }

                case 1:
                {
                    // Corona de luz: una franja de pantalla alrededor y un remate escalonado.
                    Faces(fl, n, w, d, out CityFace a, out CityFace b, out CityFace c, out CityFace e);
                    CityFace[] faces = { a, b, c, e };
                    float[] widths = { w, d, w, d };
                    for (int k = 0; k < 4; k++)
                    {
                        ScreenPanel(mesh, faces[k], 0.6f, widths[k] - 0.6f, y + 0.8f, y + 4.8f, 0.3f, seed + 0.9f + k * 0.01f, 4f, BackLevel, detailed);
                        mesh.Box(faces[k], -0.2f, widths[k] + 0.2f, y, y + 6f, -0.1f, 0.1f, FacadeMaterial.Iron, spec.Tint * 0.7f, false, false);
                    }

                    Top(mesh, fl, n, r, w, d, y + 6f, CityPalette.Zinc);
                    mesh.Frustum(center + Vector3.up * 6f, 0.32f * Mathf.Min(w, d), 0.18f * Mathf.Min(w, d), 5f, FacadeMaterial.Iron, spec.Tint * 0.85f);
                    break;
                }

                case 2:
                {
                    // Aguja: pirámide de cristal y mástil.
                    float s = 0.42f * Mathf.Min(w, d);
                    mesh.Frustum(center, s, s * 0.15f, s * 1.6f, FacadeMaterial.Iron, Color.Lerp(spec.Tint, CityPalette.Cornisa, 0.25f));
                    mesh.Revolve(center + Vector3.up * (s * 1.6f), new[]
                    {
                        new Vector2(0.95f, 0f), new Vector2(0.7f, 6f), new Vector2(0.4f, 18f), new Vector2(0f, 22f),
                    }, 6, FacadeMaterial.Iron, CityPalette.Zinc, true);
                    break;
                }

                default:
                {
                    // Casetón de máquinas y antena.
                    mesh.Solid(center, n, w * 0.45f, 5f, d * 0.45f, FacadeMaterial.Curtain, spec.Tint * 0.85f);
                    mesh.Revolve(center + Vector3.up * 5f, new[]
                    {
                        new Vector2(0.7f, 0f), new Vector2(0.5f, 9f), new Vector2(0.3f, 16f), new Vector2(0f, 17f),
                    }, 6, FacadeMaterial.Iron, CityPalette.Zinc, true);
                    break;
                }
            }
        }

        /// <summary>
        /// La torre estrecha del fondo: tiendas abajo y, de arriba abajo, pantallas apiladas en el frente y los costados;
        /// encima, el mástil con la bola de Nochevieja (una pantalla esférica).
        /// </summary>
        private static void BallTower(CityMesh mesh, Vector3 frontCenter, Vector3 normal, float width, float depth, int seedInt, bool detailed)
        {
            var random = new System.Random(seedInt);
            Vector3 n = normal.normalized;
            Vector3 r = Vector3.Cross(n, Vector3.up);
            Vector3 origin = frontCenter - r * (0.5f * width);
            const float height = 112f;
            var spec = new TowerSpec
            {
                Origin = origin, Normal = n, Width = width, Depth = depth, Seed = seedInt, Podium = height, Height = height,
                Glass = false, Tint = CityPalette.Crema, PodiumColor = CityPalette.Fundicion, Screens = 0f,
                LeftOpen = true, RightOpen = true,
            };
            Faces(origin, n, width, depth, out CityFace front, out CityFace right, out CityFace back, out CityFace left);
            CityFace[] faces = { front, right, back, left };
            float[] widths = { width, depth, width, depth };
            for (int k = 0; k < 4; k++)
            {
                if (k != 2)
                {
                    Shops(mesh, faces[k], widths[k], spec, random, detailed, false);
                }

                mesh.Panel(faces[k], 0f, widths[k], k == 2 ? -1f : GroundFloor, height, 0f, FacadeMaterial.Curtain, CityPalette.Crema,
                    new Vector2(0f, 0f), new Vector2(widths[k], height), new Vector4(0.37f + k * 0.1f, Fit(widths[k], 3.4f), Fit(height, 4.5f), 1f));
            }

            // Pantallas apiladas de abajo arriba, de alturas distintas; en los costados, la mitad delantera.
            float v = GroundFloor + 1f;
            int index = 0;
            while (v < height - 12f)
            {
                bool hero = index == 2; // Una manda; las demás, más bajas.
                float h = index == 1 ? 2.2f : hero ? 24f : Mathf.Lerp(7f, 11f, (float)random.NextDouble());
                h = Mathf.Min(h, height - 10f - v);
                float seed = (float)random.NextDouble();
                float hint = index == 1 ? 3f : hero ? 2f : Ad(2 + index % 2, 2 * index); // Apiladas: franjas y titulares, a turnos.
                float level = hero ? HeroLevel : BackLevel;
                ScreenPanel(mesh, front, 0.6f, width - 0.6f, v, v + h, 0.55f, seed, hint, level, detailed);
                ScreenPanel(mesh, right, 0.6f, depth * 0.6f, v, v + h, 0.55f, seed + 0.31f, hint, level, detailed);
                ScreenPanel(mesh, left, depth * 0.4f, depth - 0.6f, v, v + h, 0.55f, seed + 0.53f, hint, level, detailed);
                v += h + 1.1f;
                index++;
            }

            // Remate: cornisa, azotea, el mástil de celosía y la bola.
            for (int k = 0; k < 4; k++)
            {
                mesh.Box(faces[k], -0.4f, widths[k] + 0.4f, height - 1.2f, height, 0f, 0.8f, FacadeMaterial.Stone, CityPalette.Cornisa);
            }

            Top(mesh, origin, n, r, width, depth, height, CityPalette.Zinc);
            Vector3 mast = origin + r * (0.5f * width) - n * (0.5f * depth) + Vector3.up * height;
            mesh.Frustum(mast, 3.2f, 1.6f, 22f, FacadeMaterial.Lattice, CityPalette.Fundicion);
            mesh.Revolve(mast + Vector3.up * 22f, new[]
            {
                new Vector2(0.4f, 0f), new Vector2(0.3f, 10f), new Vector2(0f, 12f),
            }, 6, FacadeMaterial.Iron, CityPalette.Zinc, true);

            mesh.DefaultExtra = new Vector4(0.913f, 3f, 1f, 2f); // La bola: una pantalla con el programa del sol.
            var sphere = new Vector2[9];
            for (int i = 0; i < sphere.Length; i++)
            {
                float a = Mathf.PI * (i / (float)(sphere.Length - 1) - 0.5f);
                sphere[i] = new Vector2(2.4f * Mathf.Cos(a), 2.4f * (Mathf.Sin(a) + 1f));
            }

            mesh.Revolve(mast + Vector3.up * 25.5f, sphere, detailed ? 14 : 8, FacadeMaterial.Screen, Color.white, true);
            mesh.DefaultExtra = Vector4.zero;
        }

        // ---------------------------------------------------------------- Ayudas

        /// <summary>Las cuatro caras de una caja (frente, derecha, trasera, izquierda), cada una con su u de izquierda a derecha.</summary>
        private static void Faces(Vector3 frontLeft, Vector3 n, float width, float depth, out CityFace front, out CityFace right, out CityFace back, out CityFace left)
        {
            Vector3 r = Vector3.Cross(n, Vector3.up);
            front = new CityFace(frontLeft, n);
            right = new CityFace(frontLeft + r * width, r);
            back = new CityFace(frontLeft + r * width - n * depth, -n);
            left = new CityFace(frontLeft - n * depth, -r);
        }

        /// <summary>Azotea plana a la altura y (sobre el pie de la fachada).</summary>
        private static void Top(CityMesh mesh, Vector3 frontLeft, Vector3 n, Vector3 r, float width, float depth, float y, Color color)
        {
            Vector3 a = frontLeft + Vector3.up * y;
            mesh.QuadFacing(a, a + r * width, a + r * width - n * depth, a - n * depth, Vector3.up, FacadeMaterial.Roof, color,
                Vector2.zero, new Vector2(width, depth));
        }

        private static void Centered(ref TowerSpec spec, Vector3 frontCenter)
        {
            spec.Origin = frontCenter - Vector3.Cross(spec.Normal, Vector3.up) * (0.5f * spec.Width);
        }

        private float Baseline(float x0, float x1, float z0, float z1)
        {
            float height = float.MinValue;
            for (int i = 0; i <= 4; i++)
            {
                float t = i / 4f;
                height = Mathf.Max(height, _layout.GroundHeight(Mathf.Lerp(x0, x1, t), Mathf.Lerp(z0, z1, t)));
            }

            return height + 0.02f;
        }

        private void Place(TowerSpec spec)
        {
            Place("Rascacielos", (mesh, detailed) => Tower(mesh, spec, detailed));
        }

        private void Place(string name, System.Action<CityMesh, bool> build)
        {
            var building = new GameObject($"{name} {_count++}");
            building.transform.SetParent(_root, false);
            building.transform.position = Vector3.zero;
            MeshRenderer near = AddLevel(building.transform, "Cerca", build, true);
            MeshRenderer far = AddLevel(building.transform, "Lejos", build, false);
            var group = building.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.3f, new Renderer[] { near }), new LOD(0.001f, new Renderer[] { far }) });
            group.RecalculateBounds();
            building.isStatic = true;
        }

        private MeshRenderer AddLevel(Transform parent, string name, System.Action<CityMesh, bool> build, bool detailed)
        {
            _builder.Clear();
            _builder.AutoBevel = detailed ? 0.14f : 0f;
            _builder.Wonk = 0.06f;
            build(_builder, detailed);
            Mesh mesh = _builder.ToMesh(parent.name + " " + name);
            _meshes.Add(mesh);
            var level = new GameObject(name);
            level.transform.SetParent(parent, false);
            level.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = level.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            return meshRenderer;
        }
    }
}
