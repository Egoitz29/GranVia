using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>Cómo remata un edificio por arriba.</summary>
    public enum RoofStyle
    {
        Mansard,
        Terrace,
        Stepped,
    }

    /// <summary>Un edificio de la calle: dónde está, cuánto mide y de qué estilo es.</summary>
    public struct BuildingSpec
    {
        /// <summary>Esquina inferior izquierda de la fachada, vista de frente, a ras de acera.</summary>
        public Vector3 Origin;
        public Vector3 Normal;
        public float Width;
        public float Depth;
        public int Floors;
        public int Seed;
        public RoofStyle Roof;
        public Color Wall;
        public Color Trim;
        public bool Pilasters;

        /// <summary>0 = sin balcones, 1 = alternos, 2 = en todas, 3 = corridos en dos plantas.</summary>
        public int Balconies;

        /// <summary>Costados que dan a una calle lateral: llevan fachada; si no, medianera lisa.</summary>
        public bool LeftOpen;
        public bool RightOpen;

        /// <summary>Torreón con cúpula en la esquina abierta.</summary>
        public bool CornerTower;

        /// <summary>Neón de la azotea (0..3), o -1.</summary>
        public int Neon;

        /// <summary>Estilo low poly: menos ventanas y más grandes, molduras gordas y algún ladrillo suelto.</summary>
        public bool LowPoly;
    }

    /// <summary>
    /// Levanta edificios de aire madrileño de principios del XX: bajos con comercios, rótulos y toldos,
    /// plantas con ventanas, molduras y balcones de forja, cornisa y remate (mansarda, azotea o retranqueo).
    /// Solo geometría; las habitaciones, el cristal y la luz los pone Facade.shader.
    /// </summary>
    public static class BuildingGenerator
    {
        public const float GroundFloorHeight = 4.9f;
        public const float FloorHeight = 3.55f;
        private const float BayWidth = 3.4f;
        private const float LowPolyBayWidth = 4.3f;
        private const float WindowInset = 0.28f;
        private const float PlinthDepth = 5f;

        private static readonly Color Iron = new Color(0.10f, 0.11f, 0.12f);
        private static readonly Color Slate = new Color(0.62f, 0.66f, 0.74f);
        private static readonly Color Gold = new Color(0.86f, 0.64f, 0.24f);

        private static readonly Color[] AwningColors =
        {
            new Color(0.62f, 0.10f, 0.10f), new Color(0.08f, 0.28f, 0.20f), new Color(0.12f, 0.20f, 0.42f),
            new Color(0.72f, 0.45f, 0.10f), new Color(0.36f, 0.10f, 0.24f), new Color(0.20f, 0.20f, 0.22f),
        };

        /// <summary>Altura de la cornisa sobre la acera.</summary>
        public static float CorniceHeight(int floors)
        {
            return GroundFloorHeight + floors * FloorHeight;
        }

        public static void Build(CityMesh mesh, in BuildingSpec spec, bool detailed)
        {
            var random = new System.Random(spec.Seed);
            var front = new CityFace(spec.Origin, spec.Normal);
            var left = new CityFace(front.At(0f, 0f, -spec.Depth), -front.Right);
            var right = new CityFace(front.At(spec.Width, 0f, 0f), front.Right);
            var back = new CityFace(front.At(spec.Width, 0f, -spec.Depth), -spec.Normal);
            float top = CorniceHeight(spec.Floors);

            Facade(mesh, front, spec.Width, spec, random, detailed, true);
            Side(mesh, left, spec, random, detailed, spec.LeftOpen, top);
            Side(mesh, right, spec, random, detailed, spec.RightOpen, top);
            mesh.Panel(back, 0f, spec.Width, -PlinthDepth, top, 0f, FacadeMaterial.Wall, spec.Wall * 0.85f);

            Roof(mesh, front, spec, random, detailed, top);

            if (spec.CornerTower && (spec.LeftOpen || spec.RightOpen))
            {
                float u = spec.LeftOpen ? 1.1f : spec.Width - 1.1f;
                CornerTower(mesh, front.At(u, 0f, -1.1f), spec, random, detailed, top);
            }
        }

        private static void Side(
            CityMesh mesh, in CityFace face, in BuildingSpec spec, System.Random random, bool detailed, bool open, float top)
        {
            if (open)
            {
                Facade(mesh, face, spec.Depth, spec, random, detailed, false);
                return;
            }

            // Medianera: lisa y algo más sucia.
            mesh.Panel(face, 0f, spec.Depth, -PlinthDepth, top, 0f, FacadeMaterial.Wall, Color.Lerp(spec.Wall, new Color(0.62f, 0.52f, 0.44f), 0.5f) * 0.9f);
        }

        // ---------------------------------------------------------------- Fachada

        private static void Facade(
            CityMesh mesh, in CityFace face, float width, in BuildingSpec spec, System.Random random, bool detailed, bool main)
        {
            int bays = Mathf.Max(1, Mathf.RoundToInt(width / BayOf(spec)));
            float bay = width / bays;
            float top = CorniceHeight(spec.Floors);

            GroundFloor(mesh, face, width, bays, bay, spec, random, detailed, main);

            float windowWidth = spec.LowPoly ? Mathf.Min(1.8f, bay * 0.43f) : Mathf.Min(1.35f, bay * 0.45f);
            float balconyHalf = spec.LowPoly ? 1.35f : 1.05f;
            bool pediments = random.NextDouble() < 0.5;
            float shutters = random.NextDouble() < 0.5 ? 0f : 1f;

            for (int floor = 0; floor < spec.Floors; floor++)
            {
                float v0 = GroundFloorHeight + floor * FloorHeight;
                bool noble = floor == 0 || floor == spec.Floors - 1;
                bool continuous = spec.Balconies == 3 && noble;
                for (int b = 0; b < bays; b++)
                {
                    float u0 = b * bay;
                    float middle = u0 + 0.5f * bay;
                    bool balcony = !continuous && (spec.Balconies == 2 || (spec.Balconies == 1 && (b + floor) % 2 == 0) || (spec.Balconies == 3 && b % 3 == 1));
                    bool tall = balcony || continuous;
                    float sill = tall ? 0.22f : 0.85f;
                    WindowCell(mesh, face, u0, u0 + bay, v0, v0 + FloorHeight, middle - 0.5f * windowWidth, middle + 0.5f * windowWidth,
                        v0 + sill, v0 + 2.85f, spec, random, detailed, shutters, pediments && noble);
                    if (detailed && balcony)
                    {
                        Balcony(mesh, face, middle - balconyHalf, middle + balconyHalf, v0 + 0.05f, spec.LowPoly ? 0.8f : 0.6f, spec);
                    }
                }

                if (continuous)
                {
                    Balcony(mesh, face, 0.15f, width - 0.15f, v0 + 0.05f, spec.LowPoly ? 0.95f : 0.75f, spec);
                }

                // Imposta entre plantas.
                if (floor > 0 && (detailed || noble))
                {
                    float relief = noble ? 0.16f : 0.07f;
                    mesh.Box(face, 0f, width, v0 - (spec.LowPoly ? 0.2f : 0.12f), v0 + 0.1f, 0f, spec.LowPoly ? relief + 0.08f : relief, FacadeMaterial.Stone, spec.Trim);
                }
            }

            if (spec.Pilasters)
            {
                for (int b = 0; b <= bays; b++)
                {
                    float u = Mathf.Clamp(b * bay, 0.3f, width - 0.3f);
                    mesh.Box(face, u - 0.3f, u + 0.3f, GroundFloorHeight + FloorHeight, top - 0.2f, 0f, 0.2f, FacadeMaterial.Stone, spec.Trim, false);
                    if (detailed)
                    {
                        mesh.Box(face, u - 0.42f, u + 0.42f, top - 0.75f, top - 0.2f, 0f, 0.34f, FacadeMaterial.Stone, spec.Trim);
                    }
                }
            }
            else if (detailed)
            {
                // Cadenas de sillares en las esquinas.
                float step = spec.LowPoly ? 1.7f : 0.9f;
                float block = spec.LowPoly ? 0.85f : 0.46f;
                float reach = spec.LowPoly ? 0.8f : 0.62f;
                float relief = spec.LowPoly ? 0.12f : 0.06f;
                for (float v = GroundFloorHeight + 0.15f; v < top - 1f; v += step)
                {
                    mesh.Box(face, 0f, reach, v, v + block, 0f, relief, FacadeMaterial.Stone, spec.Trim);
                    mesh.Box(face, width - reach, width, v, v + block, 0f, relief, FacadeMaterial.Stone, spec.Trim);
                }
            }

            Cornice(mesh, face, width, top, spec.Trim, detailed, spec.LowPoly);
        }

        private static float BayOf(in BuildingSpec spec) => spec.LowPoly ? LowPolyBayWidth : BayWidth;

        private static void Cornice(CityMesh mesh, in CityFace face, float width, float top, Color trim, bool detailed, bool lowPoly)
        {
            mesh.Box(face, 0f, width, top - 0.18f, top + 0.1f, 0f, 0.3f, FacadeMaterial.Stone, trim);
            mesh.Box(face, 0f, width, top + 0.1f, top + 0.42f, 0f, 0.8f, FacadeMaterial.Stone, trim);
            mesh.Box(face, 0f, width, top + 0.42f, top + 0.56f, 0f, 0.95f, FacadeMaterial.Stone, trim);
            if (!detailed)
            {
                return;
            }

            // Canecillos bajo el vuelo.
            int count = Mathf.Max(2, Mathf.RoundToInt(width / (lowPoly ? 1.9f : 0.85f)));
            float half = lowPoly ? 0.26f : 0.11f;
            float drop = lowPoly ? 0.5f : 0.16f;
            for (int i = 0; i < count; i++)
            {
                float u = (i + 0.5f) * width / count;
                mesh.Box(face, u - half, u + half, top - drop, top + 0.1f, lowPoly ? 0f : 0.3f, 0.68f, FacadeMaterial.Stone, trim);
            }
        }

        /// <summary>Un paño de pared con su ventana rehundida, alféizar, jambas y dintel.</summary>
        private static void WindowCell(
            CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, float a, float b, float c, float d,
            in BuildingSpec spec, System.Random random, bool detailed, float shutters, bool pediment)
        {
            var extra = new Vector4((float)random.NextDouble(), b - a, d - c, shutters);
            if (!detailed)
            {
                mesh.Panel(face, u0, u1, v0, v1, 0f, FacadeMaterial.Wall, spec.Wall);
                float border = spec.LowPoly ? 0.26f : 0.14f;
                mesh.Panel(face, a - border, b + border, c - border, d + border + 0.06f, 0.04f, FacadeMaterial.Stone, spec.Trim);
                mesh.Panel(face, a, b, c, d, 0.08f, FacadeMaterial.Window, spec.Wall, extra);
                return;
            }

            mesh.Panel(face, u0, a, v0, v1, 0f, FacadeMaterial.Wall, spec.Wall);
            mesh.Panel(face, b, u1, v0, v1, 0f, FacadeMaterial.Wall, spec.Wall);
            mesh.Panel(face, a, b, v0, c, 0f, FacadeMaterial.Wall, spec.Wall);
            mesh.Panel(face, a, b, d, v1, 0f, FacadeMaterial.Wall, spec.Wall);
            Opening(mesh, face, a, b, c, d, WindowInset, FacadeMaterial.Stone, spec.Trim);
            mesh.Panel(face, a, b, c, d, -WindowInset, FacadeMaterial.Window, spec.Wall, extra);

            if (spec.LowPoly)
            {
                LowPolyFrame(mesh, face, u0, a, b, c, d, v0, spec, random, pediment);
                return;
            }

            mesh.Box(face, a - 0.2f, b + 0.2f, c - 0.14f, c, 0f, 0.16f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, a - 0.16f, a, c, d, 0f, 0.07f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, b, b + 0.16f, c, d, 0f, 0.07f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, a - 0.24f, b + 0.24f, d, d + 0.2f, 0f, pediment ? 0.24f : 0.13f, FacadeMaterial.Stone, spec.Trim);
            if (pediment)
            {
                // Frontón triangular.
                float middle = 0.5f * (a + b);
                Vector3 p0 = face.At(a - 0.24f, d + 0.2f, 0.16f);
                Vector3 p1 = face.At(b + 0.24f, d + 0.2f, 0.16f);
                Vector3 p2 = face.At(middle, d + 0.56f, 0.16f);
                mesh.Quad(p0, p1, p2, p2, face.Normal, FacadeMaterial.Stone, spec.Trim, Vector2.zero, Vector2.one);
                mesh.Quad(p0, p2, face.At(middle, d + 0.56f, 0f), face.At(a - 0.24f, d + 0.2f, 0f), FacadeMaterial.Stone, spec.Trim);
                mesh.Quad(p2, p1, face.At(b + 0.24f, d + 0.2f, 0f), face.At(middle, d + 0.56f, 0f), FacadeMaterial.Stone, spec.Trim);
            }
        }

        /// <summary>Marco de una ventana low poly: cuatro piezas gordas y, a veces, unos ladrillos que asoman al lado.</summary>
        private static void LowPolyFrame(
            CityMesh mesh, in CityFace face, float u0, float a, float b, float c, float d, float v0,
            in BuildingSpec spec, System.Random random, bool pediment)
        {
            const float w = 0.24f;
            mesh.Box(face, a - 0.36f, b + 0.36f, c - 0.24f, c, 0f, 0.32f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, a - w, a, c, d, 0f, 0.14f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, b, b + w, c, d, 0f, 0.14f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, a - 0.32f, b + 0.32f, d, d + 0.3f, 0f, pediment ? 0.36f : 0.22f, FacadeMaterial.Stone, spec.Trim);

            // Donde no hay sitio (torreones y áticos) no se ponen.
            if (a - u0 < 1f || random.NextDouble() > 0.4)
            {
                return;
            }

            Color brick = spec.Wall * Mathf.Lerp(0.74f, 0.9f, (float)random.NextDouble());
            float left = u0 + 0.12f;
            float bottom = v0 + 1.45f + 0.7f * (float)random.NextDouble();
            mesh.Box(face, left, left + 0.5f, bottom, bottom + 0.24f, 0f, 0.07f, FacadeMaterial.Wall, brick);
            mesh.Box(face, left + 0.16f, left + 0.66f, bottom + 0.32f, bottom + 0.56f, 0f, 0.07f, FacadeMaterial.Wall, brick);
            if (random.NextDouble() < 0.5)
            {
                mesh.Box(face, left - 0.04f, left + 0.46f, bottom + 0.64f, bottom + 0.88f, 0f, 0.07f, FacadeMaterial.Wall, brick);
            }
        }

        /// <summary>Las cuatro caras interiores de un hueco.</summary>
        private static void Opening(
            CityMesh mesh, in CityFace face, float a, float b, float c, float d, float depth, FacadeMaterial material, Color color)
        {
            mesh.Quad(face.At(a, c, 0f), face.At(a, c, -depth), face.At(a, d, -depth), face.At(a, d, 0f),
                face.Right, material, color, Vector2.zero, Vector2.one);
            mesh.Quad(face.At(b, c, -depth), face.At(b, c, 0f), face.At(b, d, 0f), face.At(b, d, -depth),
                -face.Right, material, color, Vector2.zero, Vector2.one);
            mesh.Quad(face.At(a, c, 0f), face.At(b, c, 0f), face.At(b, c, -depth), face.At(a, c, -depth),
                Vector3.up, material, color, Vector2.zero, Vector2.one);
            mesh.Quad(face.At(a, d, -depth), face.At(b, d, -depth), face.At(b, d, 0f), face.At(a, d, 0f),
                Vector3.down, material, color, Vector2.zero, Vector2.one);
        }

        private static void Balcony(CityMesh mesh, in CityFace face, float u0, float u1, float v, float depth, in BuildingSpec spec)
        {
            mesh.Box(face, u0, u1, v - (spec.LowPoly ? 0.24f : 0.12f), v + 0.04f, 0f, depth, FacadeMaterial.Stone, spec.Trim);
            const float railHeight = 1.02f;
            float o = depth - 0.05f;
            float v0 = v + 0.04f;
            float v1 = v0 + railHeight;
            RailPanel(mesh, face.At(u0 + 0.04f, v0, o), face.At(u1 - 0.04f, v0, o), v1 - v0, face.Normal);
            RailPanel(mesh, face.At(u0 + 0.04f, v0, 0f), face.At(u0 + 0.04f, v0, o), v1 - v0, -face.Right);
            RailPanel(mesh, face.At(u1 - 0.04f, v0, o), face.At(u1 - 0.04f, v0, 0f), v1 - v0, face.Right);
            if (spec.LowPoly)
            {
                // Pasamanos de verdad, por delante y por los lados.
                mesh.Box(face, u0 - 0.02f, u1 + 0.02f, v1 - 0.05f, v1 + 0.08f, o - 0.08f, o + 0.07f, FacadeMaterial.Iron, Iron);
                mesh.Box(face, u0 - 0.02f, u0 + 0.11f, v1 - 0.05f, v1 + 0.08f, 0f, o - 0.08f, FacadeMaterial.Iron, Iron);
                mesh.Box(face, u1 - 0.11f, u1 + 0.02f, v1 - 0.05f, v1 + 0.08f, 0f, o - 0.08f, FacadeMaterial.Iron, Iron);
            }
        }

        /// <summary>Barandilla de forja (los barrotes los recorta el shader), por las dos caras.</summary>
        private static void RailPanel(CityMesh mesh, Vector3 a, Vector3 b, float height, Vector3 normal)
        {
            Vector3 up = Vector3.up * height;
            float length = Vector3.Distance(a, b);
            mesh.Quad(a, b, b + up, a + up, normal, FacadeMaterial.Rail, Iron, Vector2.zero, new Vector2(length, 1f));
            mesh.Quad(b, a, a + up, b + up, -normal, FacadeMaterial.Rail, Iron, Vector2.zero, new Vector2(length, 1f));
        }

        // ---------------------------------------------------------------- Bajos comerciales

        private static void GroundFloor(
            CityMesh mesh, in CityFace face, float width, int bays, float bay, in BuildingSpec spec, System.Random random,
            bool detailed, bool main)
        {
            Color stone = Color.Lerp(spec.Trim, new Color(0.62f, 0.60f, 0.58f), 0.45f);
            const float openingTop = 3.55f;
            const float pier = 0.36f;
            int portal = main ? random.Next(bays) : -1;

            // Zócalo que baja hasta el suelo aunque la calle esté en cuesta, y dintel corrido.
            mesh.Panel(face, 0f, width, -PlinthDepth, 0f, 0.1f, FacadeMaterial.Stone, stone * 0.8f);
            mesh.Quad(face.At(0f, 0f, 0.1f), face.At(width, 0f, 0.1f), face.At(width, 0f, -0.6f), face.At(0f, 0f, -0.6f),
                Vector3.up, FacadeMaterial.Stone, stone * 0.8f, Vector2.zero, Vector2.one);
            mesh.Panel(face, 0f, width, openingTop, GroundFloorHeight, 0f, FacadeMaterial.Stone, stone);
            mesh.Box(face, 0f, width, GroundFloorHeight - 0.2f, GroundFloorHeight + 0.14f, 0f, 0.34f, FacadeMaterial.Stone, spec.Trim);

            int shopStart = 0;
            while (shopStart < bays)
            {
                if (shopStart == portal)
                {
                    Portal(mesh, face, shopStart * bay, (shopStart + 1) * bay, pier, openingTop, stone, spec, detailed);
                    shopStart++;
                    continue;
                }

                // Cada comercio ocupa dos o tres huecos y lleva un rótulo encima.
                int length = Mathf.Min(2 + random.Next(2), bays - shopStart);
                if (portal > shopStart)
                {
                    length = Mathf.Min(length, portal - shopStart);
                }

                Shop(mesh, face, shopStart, length, bay, pier, openingTop, stone, random, detailed);
                shopStart += length;
            }
        }

        private static void Shop(
            CityMesh mesh, in CityFace face, int first, int length, float bay, float pier, float openingTop, Color stone,
            System.Random random, bool detailed)
        {
            int sign = random.Next(32);
            float seed = (float)random.NextDouble() * 0.9f;
            Color accent = AwningColors[random.Next(AwningColors.Length)];
            bool awning = random.NextDouble() < 0.55;
            const float inset = 0.4f;

            for (int i = 0; i < length; i++)
            {
                float u0 = (first + i) * bay;
                float a = u0 + pier;
                float b = u0 + bay - pier;
                mesh.Panel(face, u0, a, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
                mesh.Panel(face, b, u0 + bay, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
                var extra = new Vector4(seed, b - a, openingTop - 0.35f, 0f);
                if (detailed)
                {
                    Opening(mesh, face, a, b, 0f, openingTop, inset, FacadeMaterial.Stone, stone);
                    mesh.Box(face, a, b, 0f, 0.35f, -inset, -inset + 0.16f, FacadeMaterial.Iron, accent * 0.55f, false, false);
                }

                mesh.Panel(face, a, b, 0.35f, openingTop, detailed ? -inset : 0.02f, FacadeMaterial.Shop, accent, extra);

                if (awning)
                {
                    // Lona inclinada con su faldón.
                    float lu = a - 0.12f;
                    float ru = b + 0.12f;
                    Vector3 p0 = face.At(lu, 2.75f, 1.5f);
                    Vector3 p1 = face.At(ru, 2.75f, 1.5f);
                    Vector3 p2 = face.At(ru, openingTop + 0.05f, 0.06f);
                    Vector3 p3 = face.At(lu, openingTop + 0.05f, 0.06f);
                    var size = new Vector2(ru - lu, 1f);
                    Vector3 normal = Vector3.Cross(p3 - p0, p2 - p0).normalized;
                    mesh.Quad(p0, p1, p2, p3, normal, FacadeMaterial.Awning, accent, Vector2.zero, size);
                    mesh.Quad(p1, p0, p3, p2, -normal, FacadeMaterial.Awning, accent * 0.8f, Vector2.zero, size);
                    Vector3 drop = Vector3.down * 0.26f;
                    mesh.Quad(p0 + drop, p1 + drop, p1, p0, face.Normal, FacadeMaterial.Awning, accent, Vector2.zero, size);
                    mesh.Quad(p1 + drop, p0 + drop, p0, p1, -face.Normal, FacadeMaterial.Awning, accent * 0.8f, Vector2.zero, size);
                }
            }

            // Rótulo: proporción 4:1 centrado sobre el comercio.
            float signHeight = 0.86f;
            float signWidth = Mathf.Min(signHeight * 4f * 1.25f, length * bay - 0.5f);
            float center = (first + 0.5f * length) * bay;
            float s0 = center - 0.5f * signWidth;
            float s1 = center + 0.5f * signWidth;
            const float v0 = 3.72f;
            mesh.Box(face, s0 - 0.06f, s1 + 0.06f, v0 - 0.06f, v0 + signHeight + 0.06f, 0f, 0.16f, FacadeMaterial.Iron, accent * 0.4f);
            SignUv(sign, out Vector2 uvMin, out Vector2 uvMax);
            mesh.Panel(face, s0, s1, v0, v0 + signHeight, 0.175f, FacadeMaterial.Sign, Color.white, uvMin, uvMax, new Vector4(seed, 0f, 0f, 0f));
        }

        private static void Portal(
            CityMesh mesh, in CityFace face, float u0, float u1, float pier, float openingTop, Color stone, in BuildingSpec spec, bool detailed)
        {
            float middle = 0.5f * (u0 + u1);
            float a = middle - 0.95f;
            float b = middle + 0.95f;
            const float depth = 0.7f;
            var door = new Color(0.22f, 0.12f, 0.07f);
            mesh.Panel(face, u0, a, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
            mesh.Panel(face, b, u1, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
            Opening(mesh, face, a, b, 0f, openingTop, depth, FacadeMaterial.Stone, stone);
            mesh.Panel(face, a, b, 0f, 2.65f, -depth, FacadeMaterial.Iron, door);
            mesh.Panel(face, a, b, 2.65f, openingTop, -depth, FacadeMaterial.Window, spec.Wall, new Vector4(0.02f, b - a, 0.9f, 1f));
            if (!detailed)
            {
                return;
            }

            for (int side = 0; side < 2; side++)
            {
                float d0 = side == 0 ? a + 0.08f : middle + 0.04f;
                float d1 = side == 0 ? middle - 0.04f : b - 0.08f;
                mesh.Box(face, d0, d1, 0.15f, 1.05f, -depth, -depth + 0.06f, FacadeMaterial.Iron, door * 1.3f);
                mesh.Box(face, d0, d1, 1.2f, 2.5f, -depth, -depth + 0.06f, FacadeMaterial.Iron, door * 1.3f);
                float knob = side == 0 ? d1 - 0.1f : d0 + 0.04f;
                mesh.Box(face, knob, knob + 0.06f, 1.0f, 1.25f, -depth + 0.06f, -depth + 0.13f, FacadeMaterial.Gold, Gold);
            }

            // Jambas y balconcillo de honor.
            mesh.Box(face, a - 0.34f, a, 0f, openingTop, 0f, 0.2f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, b, b + 0.34f, 0f, openingTop, 0f, 0.2f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, a - 0.5f, b + 0.5f, openingTop, openingTop + 0.32f, 0f, 0.42f, FacadeMaterial.Stone, spec.Trim);
        }

        /// <summary>Rótulo i (0..31) del atlas: 4 columnas × 8 filas en la mitad de arriba.</summary>
        private static void SignUv(int index, out Vector2 min, out Vector2 max)
        {
            int column = index % 4;
            int row = index / 4;
            const float inset = 0.001f;
            min = new Vector2(column * 0.25f + inset, 1f - (row + 1) * 0.0625f + inset);
            max = new Vector2((column + 1) * 0.25f - inset, 1f - row * 0.0625f - inset);
        }

        // ---------------------------------------------------------------- Remates

        private static void Roof(
            CityMesh mesh, in CityFace front, in BuildingSpec spec, System.Random random, bool detailed, float top)
        {
            float deck = top + 0.5f;
            float w = spec.Width;
            float d = spec.Depth;
            Color roofTint = Slate * Mathf.Lerp(0.8f, 1.1f, (float)random.NextDouble());

            if (spec.Roof == RoofStyle.Mansard)
            {
                const float height = 3.5f;
                const float lean = 1.5f;
                float l = spec.LeftOpen ? lean : 0f;
                float r = spec.RightOpen ? lean : 0f;
                Vector3 a = front.At(0f, deck, 0f), b = front.At(w, deck, 0f);
                Vector3 c = front.At(w, deck, -d), e = front.At(0f, deck, -d);
                Vector3 a1 = front.At(l, deck + height, -lean), b1 = front.At(w - r, deck + height, -lean);
                Vector3 c1 = front.At(w - r, deck + height, -d), e1 = front.At(l, deck + height, -d);
                mesh.Quad(a, b, b1, a1, FacadeMaterial.Roof, roofTint);
                mesh.Quad(b, c, c1, b1, FacadeMaterial.Roof, spec.RightOpen ? roofTint : roofTint * 0.9f);
                mesh.Quad(e, a, a1, e1, FacadeMaterial.Roof, spec.LeftOpen ? roofTint : roofTint * 0.9f);
                mesh.Quad(c, e, e1, c1, FacadeMaterial.Roof, roofTint);
                mesh.Quad(a1, b1, c1, e1, FacadeMaterial.Roof, roofTint * 0.8f);

                int bays = Mathf.Max(1, Mathf.RoundToInt(w / BayOf(spec)));
                float bay = w / bays;
                for (int i = 0; i < bays; i++)
                {
                    float middle = (i + 0.5f) * bay;
                    Dormer(mesh, front, middle, deck + 0.35f, spec, random, detailed);
                }

                deck += height;
            }
            else
            {
                mesh.Quad(front.At(0f, deck, 0f), front.At(w, deck, 0f), front.At(w, deck, -d), front.At(0f, deck, -d),
                    Vector3.up, FacadeMaterial.Stone, new Color(0.52f, 0.36f, 0.28f), Vector2.zero, Vector2.one);
                Parapet(mesh, front, w, d, deck, spec.Trim, detailed);

                // Ático retranqueado (dos plantas si el edificio es escalonado).
                int steps = spec.Roof == RoofStyle.Stepped ? 2 : 1;
                for (int step = 1; step <= steps; step++)
                {
                    float inset = 2.6f * step;
                    float width = w - 2f * inset;
                    float depth = d - 2f * inset;
                    if (width < 5f || depth < 4f)
                    {
                        break;
                    }

                    var face = new CityFace(front.At(inset, deck, -inset), front.Normal);
                    PlainBlock(mesh, face, width, depth, FloorHeight, spec, random, detailed);
                    deck += FloorHeight;
                }
            }

            if (detailed)
            {
                // Chimeneas y casetones.
                int count = 2 + random.Next(3);
                for (int i = 0; i < count; i++)
                {
                    float u = Mathf.Lerp(3f, Mathf.Max(3.5f, w - 4f), (float)random.NextDouble());
                    float o = -Mathf.Lerp(6f, d - 4f, (float)random.NextDouble());
                    float size = 0.6f + 0.5f * (float)random.NextDouble();
                    var face = new CityFace(front.At(u, deck - 0.2f, o), front.Normal);
                    float h = 1.4f + (float)random.NextDouble();
                    mesh.Box(face, 0f, size * 1.8f, 0f, h, -size, 0f, FacadeMaterial.Wall, new Color(0.62f, 0.38f, 0.28f));
                    mesh.Panel(new CityFace(face.At(size * 1.8f, 0f, -size), -face.Normal), 0f, size * 1.8f, 0f, h, 0f, FacadeMaterial.Wall, new Color(0.62f, 0.38f, 0.28f));
                    mesh.Box(face, -0.08f, size * 1.8f + 0.08f, h, h + 0.12f, -size - 0.08f, 0.08f, FacadeMaterial.Stone, spec.Trim);
                }
            }

            if (spec.Neon >= 0)
            {
                Neon(mesh, front, w, deck, spec.Neon, (float)random.NextDouble() * 0.5f);
            }
        }

        private static void Parapet(CityMesh mesh, in CityFace front, float w, float d, float deck, Color trim, bool detailed)
        {
            // Balaustrada: pilares y pasamanos con forja entre medias.
            int posts = Mathf.Max(2, Mathf.RoundToInt(w / 3.4f));
            for (int i = 0; i <= posts; i++)
            {
                float u = Mathf.Lerp(0.25f, w - 0.25f, (float)i / posts);
                mesh.Box(front, u - 0.22f, u + 0.22f, deck, deck + 1.15f, 0f, 0.4f, FacadeMaterial.Stone, trim, false);
                if (detailed && i % 2 == 0)
                {
                    mesh.Revolve(front.At(u, deck + 1.15f, 0.2f),
                        new[] { new Vector2(0.1f, 0f), new Vector2(0.24f, 0.22f), new Vector2(0.2f, 0.42f), new Vector2(0.06f, 0.6f), new Vector2(0f, 0.72f) },
                        8, FacadeMaterial.Stone, trim);
                }
            }

            if (detailed)
            {
                RailPanel(mesh, front.At(0f, deck, 0.2f), front.At(w, deck, 0.2f), 1.0f, front.Normal);
            }
        }

        private static void Dormer(
            CityMesh mesh, in CityFace front, float middle, float v, in BuildingSpec spec, System.Random random, bool detailed)
        {
            const float half = 0.75f;
            const float height = 1.95f;
            float o = -0.15f;
            var extra = new Vector4((float)random.NextDouble(), 1.1f, 1.45f, 0f);
            mesh.Box(front, middle - half, middle + half, v, v + height, -1.4f, o, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Panel(front, middle - 0.55f, middle + 0.55f, v + 0.25f, v + 1.7f, o + 0.02f, FacadeMaterial.Window, spec.Wall, extra);
            if (!detailed)
            {
                return;
            }

            // Tejadillo a dos aguas.
            Vector3 peak = front.At(middle, v + height + 0.62f, o + 0.15f);
            Vector3 peakBack = front.At(middle, v + height + 0.62f, -1.5f);
            Vector3 l = front.At(middle - half - 0.15f, v + height, o + 0.15f);
            Vector3 r = front.At(middle + half + 0.15f, v + height, o + 0.15f);
            Vector3 lb = front.At(middle - half - 0.15f, v + height, -1.5f);
            Vector3 rb = front.At(middle + half + 0.15f, v + height, -1.5f);
            mesh.Quad(l, r, peak, peak, front.Normal, FacadeMaterial.Stone, spec.Trim, Vector2.zero, Vector2.one);
            mesh.Quad(l, peak, peakBack, lb, FacadeMaterial.Roof, Slate);
            mesh.Quad(peak, r, rb, peakBack, FacadeMaterial.Roof, Slate);
        }

        /// <summary>Volumen sencillo con ventanas por delante y por los lados (áticos).</summary>
        private static void PlainBlock(
            CityMesh mesh, in CityFace face, float width, float depth, float height, in BuildingSpec spec, System.Random random, bool detailed)
        {
            var left = new CityFace(face.At(0f, 0f, -depth), -face.Right);
            var right = new CityFace(face.At(width, 0f, 0f), face.Right);
            var back = new CityFace(face.At(width, 0f, -depth), -face.Normal);
            WindowRow(mesh, face, width, height, spec, random, detailed);
            WindowRow(mesh, left, depth, height, spec, random, detailed);
            WindowRow(mesh, right, depth, height, spec, random, detailed);
            mesh.Panel(back, 0f, width, 0f, height, 0f, FacadeMaterial.Wall, spec.Wall);
            mesh.Quad(face.At(0f, height, 0f), face.At(width, height, 0f), face.At(width, height, -depth), face.At(0f, height, -depth),
                Vector3.up, FacadeMaterial.Stone, new Color(0.5f, 0.36f, 0.28f), Vector2.zero, Vector2.one);
            mesh.Box(face, -0.25f, width + 0.25f, height - 0.1f, height + 0.22f, -depth, 0.28f, FacadeMaterial.Stone, spec.Trim);
        }

        private static void WindowRow(
            CityMesh mesh, in CityFace face, float width, float height, in BuildingSpec spec, System.Random random, bool detailed)
        {
            int bays = Mathf.Max(1, Mathf.RoundToInt(width / 3.2f));
            float bay = width / bays;
            for (int b = 0; b < bays; b++)
            {
                float middle = (b + 0.5f) * bay;
                WindowCell(mesh, face, b * bay, (b + 1) * bay, 0f, height, middle - 0.7f, middle + 0.7f, 0.5f, height - 0.75f,
                    spec, random, detailed, 0f, false);
            }
        }

        /// <summary>Neón de azotea sobre su estructura de hierro.</summary>
        private static void Neon(CityMesh mesh, in CityFace front, float width, float deck, int index, float seed)
        {
            float w = Mathf.Min(13f, width - 2f);
            float h = w * 0.5f;
            float u0 = 0.5f * (width - w);
            float v0 = deck + 1.2f;
            const float o = -3.2f;
            var uvMin = new Vector2(index * 0.25f, 1f - 1792f / 2048f);
            var uvMax = new Vector2((index + 1) * 0.25f, 1f - 1536f / 2048f);
            mesh.Panel(front, u0, u0 + w, v0, v0 + h, o, FacadeMaterial.Neon, Color.white, uvMin, uvMax, new Vector4(seed, 0f, 0f, 0f));
            var back = new CityFace(front.At(u0 + w, 0f, o - 0.15f), -front.Normal);
            mesh.Panel(back, 0f, w, v0, v0 + h, 0f, FacadeMaterial.Iron, Iron);
            for (int i = 0; i < 5; i++)
            {
                float u = Mathf.Lerp(u0 + 0.2f, u0 + w - 0.4f, i / 4f);
                mesh.Box(front, u, u + 0.16f, deck - 4f, v0 + h, o - 0.3f, o - 0.14f, FacadeMaterial.Iron, Iron, false);
            }
        }

        // ---------------------------------------------------------------- Torreón de esquina

        private static void CornerTower(
            CityMesh mesh, Vector3 center, in BuildingSpec spec, System.Random random, bool detailed, float top)
        {
            const int sides = 12;
            const float radius = 3.1f;
            float apothem = radius * Mathf.Cos(Mathf.PI / sides);
            float half = radius * Mathf.Sin(Mathf.PI / sides);
            float start = GroundFloorHeight + 0.14f;

            // Ménsula que lo sujeta, cuerpo con ventanas en cada lado y tambor por encima del tejado.
            mesh.Revolve(center, new[] { new Vector2(0.4f, start - 1.3f), new Vector2(1.9f, start - 0.7f), new Vector2(radius + 0.1f, start), new Vector2(radius + 0.1f, start + 0.25f), new Vector2(radius - 0.2f, start + 0.25f) },
                sides, FacadeMaterial.Stone, spec.Trim);
            int floors = spec.Floors + 1;
            for (int floor = 0; floor < floors; floor++)
            {
                float v0 = GroundFloorHeight + floor * FloorHeight + (floor == spec.Floors ? 0.5f : 0f);
                for (int s = 0; s < sides; s++)
                {
                    float angle = (s + 0.5f) * Mathf.PI * 2f / sides;
                    var normal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    var right = Vector3.Cross(normal, Vector3.up);
                    var face = new CityFace(center + normal * apothem - right * half, normal);
                    WindowCell(mesh, face, 0f, 2f * half, v0, v0 + FloorHeight, half - 0.42f, half + 0.42f, v0 + 0.8f, v0 + 2.8f,
                        spec, random, detailed, 0f, false);
                }

                mesh.Revolve(center, new[] { new Vector2(radius, v0 - 0.12f), new Vector2(radius + 0.16f, v0 - 0.08f), new Vector2(radius + 0.16f, v0 + 0.1f), new Vector2(radius, v0 + 0.14f) },
                    sides * 2, FacadeMaterial.Stone, spec.Trim);
            }

            float drum = GroundFloorHeight + floors * FloorHeight + 0.5f;
            mesh.Revolve(center, new[] { new Vector2(radius, drum - 0.2f), new Vector2(radius + 0.7f, drum + 0.1f), new Vector2(radius + 0.7f, drum + 0.4f), new Vector2(radius, drum + 0.5f) },
                sides * 2, FacadeMaterial.Stone, spec.Trim);

            // Cúpula de pizarra, linterna y aguja dorada.
            var dome = new Vector2[9];
            for (int i = 0; i < dome.Length; i++)
            {
                float t = i / (dome.Length - 1f) * Mathf.PI * 0.46f;
                dome[i] = new Vector2(radius * 1.02f * Mathf.Cos(t), drum + 0.5f + 4.3f * Mathf.Sin(t));
            }

            mesh.Revolve(center, dome, sides * 2, FacadeMaterial.Roof, Slate);
            float lantern = dome[dome.Length - 1].y - 0.1f;
            mesh.Revolve(center, new[] { new Vector2(0.62f, lantern), new Vector2(0.62f, lantern + 1.3f), new Vector2(0.85f, lantern + 1.4f), new Vector2(0.4f, lantern + 1.9f), new Vector2(0.12f, lantern + 2.3f) },
                12, FacadeMaterial.Stone, spec.Trim);
            mesh.Revolve(center, new[] { new Vector2(0.12f, lantern + 2.2f), new Vector2(0.28f, lantern + 2.5f), new Vector2(0.12f, lantern + 2.8f), new Vector2(0.06f, lantern + 3.4f), new Vector2(0f, lantern + 4.8f) },
                10, FacadeMaterial.Gold, Gold);
        }

        // ---------------------------------------------------------------- Torre del reloj

        /// <summary>
        /// La torre del reloj que cierra la avenida: se ve desde toda la calle y su reloj avanza de las
        /// doce del mediodía a medianoche según se apaga la ciudad.
        /// </summary>
        public static void ClockTower(CityMesh mesh, Vector3 baseCenter, Vector3 normal, in BuildingSpec spec, bool detailed)
        {
            var random = new System.Random(spec.Seed);
            const float side = 15.3f;
            const int floors = 15;
            float v = -PlinthDepth;
            float shaftTop = GroundFloorHeight + floors * FloorHeight;
            Vector3 n = normal;
            for (int f = 0; f < 4; f++)
            {
                var right = Vector3.Cross(n, Vector3.up);
                var face = new CityFace(baseCenter + n * (0.5f * side) - right * (0.5f * side), n);
                mesh.Panel(face, 0f, side, v, GroundFloorHeight, 0f, FacadeMaterial.Stone, spec.Trim);

                // Puerta monumental.
                mesh.Panel(face, side * 0.5f - 2f, side * 0.5f + 2f, 0f, 4.4f, 0.04f, FacadeMaterial.Shop, new Color(0.3f, 0.2f, 0.1f), new Vector4(0.01f, 4f, 4.4f, 0f));

                const int bays = 4;
                const float margin = 1.6f;
                float bay = (side - 2f * margin) / bays;
                for (int floor = 0; floor < floors; floor++)
                {
                    float v0 = GroundFloorHeight + floor * FloorHeight;
                    mesh.Panel(face, 0f, margin, v0, v0 + FloorHeight, 0f, FacadeMaterial.Stone, spec.Trim);
                    mesh.Panel(face, side - margin, side, v0, v0 + FloorHeight, 0f, FacadeMaterial.Stone, spec.Trim);
                    for (int b = 0; b < bays; b++)
                    {
                        float middle = margin + (b + 0.5f) * bay;
                        WindowCell(mesh, face, margin + b * bay, margin + (b + 1) * bay, v0, v0 + FloorHeight, middle - 0.7f, middle + 0.7f,
                            v0 + 0.6f, v0 + 2.9f, spec, random, detailed, 0f, false);
                    }
                }

                // Contrafuertes hasta arriba.
                for (int b = 0; b <= bays; b++)
                {
                    float u = margin + b * bay;
                    mesh.Box(face, u - 0.35f, u + 0.35f, GroundFloorHeight, shaftTop, 0f, 0.45f, FacadeMaterial.Stone, spec.Trim, false);
                }

                mesh.Box(face, -0.6f, side + 0.6f, shaftTop, shaftTop + 1.1f, -1f, 1.1f, FacadeMaterial.Stone, spec.Trim);

                // Cuerpo del reloj.
                const float clockSide = 13f;
                const float clockHeight = 13f;
                float c0 = 0.5f * (side - clockSide);
                var clock = new CityFace(baseCenter + n * (0.5f * clockSide) - right * (0.5f * clockSide) + Vector3.up * (shaftTop + 1.1f), n);
                mesh.Panel(clock, 0f, clockSide, 0f, clockHeight, 0f, FacadeMaterial.Stone, spec.Trim);
                mesh.Panel(clock, 1.5f, clockSide - 1.5f, 1.5f, clockHeight - 1.5f, 0.3f, FacadeMaterial.Iron, Iron);
                Disc(mesh, clock, 0.5f * clockSide, 0.5f * clockHeight, 4.8f, 0.45f);
                mesh.Box(clock, 0f, 1.3f, 0f, clockHeight, 0f, 0.7f, FacadeMaterial.Stone, spec.Trim, false);
                mesh.Box(clock, clockSide - 1.3f, clockSide, 0f, clockHeight, 0f, 0.7f, FacadeMaterial.Stone, spec.Trim, false);
                mesh.Box(clock, -0.5f, clockSide + 0.5f, clockHeight, clockHeight + 1f, -1f, 1.2f, FacadeMaterial.Stone, spec.Trim);

                // Campanario abierto: cuatro huecos por lado, oscuros.
                const float belfrySide = 10.4f;
                var belfry = new CityFace(baseCenter + n * (0.5f * belfrySide) - right * (0.5f * belfrySide) + Vector3.up * (shaftTop + 2.1f + clockHeight), n);
                mesh.Panel(belfry, 0f, belfrySide, 0f, 7f, -0.5f, FacadeMaterial.Window, spec.Wall, new Vector4(0.015f, belfrySide, 7f, 0f));
                for (int i = 0; i < 5; i++)
                {
                    float u = Mathf.Lerp(0f, belfrySide - 0.9f, i / 4f);
                    mesh.Box(belfry, u, u + 0.9f, 0f, 7f, -0.6f, 0.2f, FacadeMaterial.Stone, spec.Trim, false);
                }

                mesh.Box(belfry, -0.4f, belfrySide + 0.4f, 7f, 8f, -1f, 0.9f, FacadeMaterial.Stone, spec.Trim);

                // Faldón del chapitel.
                float roofBase = shaftTop + 10.1f + clockHeight;
                float hb = 0.5f * belfrySide;
                Vector3 corner0 = baseCenter + n * hb - right * hb + Vector3.up * roofBase;
                Vector3 corner1 = baseCenter + n * hb + right * hb + Vector3.up * roofBase;
                Vector3 apex0 = baseCenter + n * 1f - right * 1f + Vector3.up * (roofBase + 11f);
                Vector3 apex1 = baseCenter + n * 1f + right * 1f + Vector3.up * (roofBase + 11f);
                mesh.Quad(corner0, corner1, apex1, apex0, FacadeMaterial.Roof, Slate);

                // Pináculo de cada esquina.
                Vector3 pinnacle = baseCenter + n * (0.5f * clockSide - 0.5f) + right * (0.5f * clockSide - 0.5f) + Vector3.up * (shaftTop + 2.1f + clockHeight);
                mesh.Revolve(pinnacle, new[] { new Vector2(0.8f, 0f), new Vector2(0.8f, 2.2f), new Vector2(1.05f, 2.4f), new Vector2(0.5f, 3.6f), new Vector2(0f, 6f) },
                    8, FacadeMaterial.Stone, spec.Trim);
                n = right;
            }

            float tip = shaftTop + 10.1f + 13f + 11f;
            mesh.Revolve(baseCenter, new[] { new Vector2(1.5f, tip - 0.3f), new Vector2(1.7f, tip + 0.2f), new Vector2(1.1f, tip + 1.6f), new Vector2(0.25f, tip + 2.6f), new Vector2(0.18f, tip + 5f), new Vector2(0.6f, tip + 5.6f), new Vector2(0.18f, tip + 6.2f), new Vector2(0f, tip + 11f) },
                12, FacadeMaterial.Gold, Gold);
        }

        /// <summary>Esfera de reloj: un abanico de cuñas con la uv centrada.</summary>
        private static void Disc(CityMesh mesh, in CityFace face, float u, float v, float radius, float o)
        {
            const int segments = 28;
            for (int i = 0; i < segments; i += 1)
            {
                float a0 = -i * Mathf.PI * 2f / segments;
                float a1 = -(i + 1) * Mathf.PI * 2f / segments;
                var d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                var d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                mesh.Triangle(face.At(u, v, o), face.At(u + d0.x * radius, v + d0.y * radius, o), face.At(u + d1.x * radius, v + d1.y * radius, o),
                    face.Normal, FacadeMaterial.Clock, Color.white,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f) + d0 * 0.5f, new Vector2(0.5f, 0.5f) + d1 * 0.5f);
            }
        }
    }
}
