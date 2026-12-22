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

        /// <summary>Columnas de miradores acristalados: 0 = ninguna, 1 = en el centro, 2 = en los extremos.</summary>
        public int Miradores;

        /// <summary>Remate central sobre la cornisa (ático con cartela de latón y jarrones).</summary>
        public bool Crest;

        /// <summary>Costados que dan a una calle lateral: llevan fachada; si no, medianera lisa.</summary>
        public bool LeftOpen;
        public bool RightOpen;

        /// <summary>Torreón con cúpula en la esquina abierta.</summary>
        public bool CornerTower;

        /// <summary>Neón de la azotea (0..3), o -1.</summary>
        public int Neon;

        /// <summary>
        /// Inmueble haussmanniano (Campos Elíseos): entresuelo, balcones corridos en la segunda y en la última planta,
        /// barandilla de forja en cada ventana, mansarda de zinc y chimeneas de medianera con sus macetas de barro.
        /// </summary>
        public bool Haussmann;
    }

    /// <summary>
    /// Levanta edificios de la Gran Vía de principios del XX con el estilo de Docs/GuiaDeEstilo.md: volúmenes
    /// gruesos y biselados (el bisel lo pone <see cref="CityMesh.AutoBevel"/>), cornisas y balcones que salen
    /// 30–90 cm, miradores, remates con jarrones, torreones de esquina con cúpula facetada y bajos con
    /// comercios, rótulos y toldos. Colores de <see cref="CityPalette"/>. Solo geometría; el cristal, la luz de
    /// las ventanas y las juntas los pinta Facade.shader.
    /// </summary>
    public static class BuildingGenerator
    {
        public const float GroundFloorHeight = 4.9f;
        public const float FloorHeight = 3.55f;
        private const float BayWidth = 3.4f;
        private const float WindowInset = 0.18f;
        private const float PlinthDepth = 5f;

        /// <summary>Marco de la carpintería (uv1.w de la ventana): claro o verde de forja.</summary>
        private const float LightFrame = 0f;
        private const float GreenFrame = 1f;

        private static readonly Color[] AwningColors =
        {
            CityPalette.ToldoRojo, CityPalette.ToldoVerde, CityPalette.ToldoCrudo, CityPalette.ToldoRojo,
            CityPalette.Ocre, CityPalette.Pizarra,
        };

        private static readonly Color[] ShopFrames =
        {
            CityPalette.VerdeForja, CityPalette.Fundicion, CityPalette.MaderaOscura, CityPalette.Pizarra,
        };

        /// <summary>Altura de la cornisa sobre la acera.</summary>
        public static float CorniceHeight(int floors)
        {
            return GroundFloorHeight + floors * FloorHeight;
        }

        /// <summary>Hierro de las barandillas y miradores del edificio: fundición o verde de forja.</summary>
        private static Color IronOf(in BuildingSpec spec)
        {
            return (spec.Seed & 1) == 0 ? CityPalette.Fundicion : CityPalette.VerdeForja;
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
            mesh.Panel(back, 0f, spec.Width, -PlinthDepth, top, 0f, FacadeMaterial.Wall, Medianera(spec));

            Roof(mesh, front, spec, random, detailed, top);

            if (spec.CornerTower && (spec.LeftOpen || spec.RightOpen))
            {
                float u = spec.LeftOpen ? 1.1f : spec.Width - 1.1f;
                CornerTower(mesh, front.At(u, 0f, -1.1f), spec, random, detailed);
            }
        }

        private static Color Medianera(in BuildingSpec spec)
        {
            return Color.Lerp(spec.Wall, CityPalette.Terracota, 0.3f) * 0.9f;
        }

        private static void Side(
            CityMesh mesh, in CityFace face, in BuildingSpec spec, System.Random random, bool detailed, bool open, float top)
        {
            if (open)
            {
                Facade(mesh, face, spec.Depth, spec, random, detailed, false);
                return;
            }

            // Medianera: lisa, un poco más terrosa que la fachada.
            mesh.Panel(face, 0f, spec.Depth, -PlinthDepth, top, 0f, FacadeMaterial.Wall, Medianera(spec));
        }

        // ---------------------------------------------------------------- Fachada

        private static void Facade(
            CityMesh mesh, in CityFace face, float width, in BuildingSpec spec, System.Random random, bool detailed, bool main)
        {
            int bays = Mathf.Max(1, Mathf.RoundToInt(width / BayWidth));
            float bay = width / bays;
            float top = CorniceHeight(spec.Floors);
            Color iron = IronOf(spec);

            GroundFloor(mesh, face, width, bays, bay, spec, random, detailed, main);

            float windowWidth = Mathf.Min(1.35f, bay * 0.45f);
            bool pediments = random.NextDouble() < 0.5;
            float frame = random.NextDouble() < 0.6 ? LightFrame : GreenFrame;

            // Miradores: una columna acristalada que sube desde la segunda planta hasta la penúltima.
            int miradorA = -1, miradorB = -1;
            if (main && spec.Miradores > 0 && spec.Floors >= 4 && bays >= 3)
            {
                if (spec.Miradores == 1)
                {
                    miradorA = bays / 2;
                }
                else
                {
                    miradorA = 0;
                    miradorB = bays - 1;
                }
            }

            int miradorFrom = 1;
            int miradorTo = spec.Floors - 2;

            for (int floor = 0; floor < spec.Floors; floor++)
            {
                float v0 = GroundFloorHeight + floor * FloorHeight;
                // En París la planta noble es la segunda (la primera es el entresuelo, de ventanas bajas).
                bool noble = spec.Haussmann ? floor == 1 || floor == spec.Floors - 1 : floor == 0 || floor == spec.Floors - 1;
                bool continuous = spec.Balconies == 3 && noble;
                bool entresol = spec.Haussmann && floor == 0;
                for (int b = 0; b < bays; b++)
                {
                    float u0 = b * bay;
                    float middle = u0 + 0.5f * bay;
                    bool mirador = (b == miradorA || b == miradorB) && floor >= miradorFrom && floor <= miradorTo;
                    if (mirador)
                    {
                        Mirador(mesh, face, u0, u0 + bay, v0, v0 + FloorHeight, spec, random, detailed, iron,
                            floor == miradorFrom, floor == miradorTo);
                        continue;
                    }

                    bool balcony = !continuous && !spec.Haussmann
                        && (spec.Balconies == 2 || (spec.Balconies == 1 && (b + floor) % 2 == 0) || (spec.Balconies == 3 && b % 3 == 1));
                    bool tall = balcony || continuous || (spec.Haussmann && !entresol);
                    float sill = entresol ? 0.55f : tall ? 0.22f : 0.85f;
                    float head = entresol ? 2.45f : 2.8f;
                    WindowCell(mesh, face, u0, u0 + bay, v0, v0 + FloorHeight, middle - 0.5f * windowWidth, middle + 0.5f * windowWidth,
                        v0 + sill, v0 + head, spec, random, detailed, frame, pediments && noble);
                    if (detailed && balcony)
                    {
                        Balcony(mesh, face, middle - 1.1f, middle + 1.1f, v0 + 0.06f, 0.7f, spec.Trim, iron, true);
                    }

                    if (detailed && spec.Haussmann && !continuous && !entresol)
                    {
                        // Barandilla de forja delante de la ventana de suelo a techo (el «garde-corps» de París).
                        float a = middle - 0.5f * windowWidth - 0.08f;
                        float c = middle + 0.5f * windowWidth + 0.08f;
                        RailPanel(mesh, face.At(a, v0 + sill, 0.16f), face.At(c, v0 + sill, 0.16f), 0.95f, face.Normal, iron, false);
                    }

                    if (detailed && entresol)
                    {
                        // Entresuelo almohadillado: llagas horizontales gruesas en los machones, entre las ventanas.
                        float a = middle - 0.5f * windowWidth - 0.32f;
                        float c = middle + 0.5f * windowWidth + 0.32f;
                        for (float v = v0 + 0.3f; v < v0 + FloorHeight - 0.4f; v += 0.55f)
                        {
                            mesh.Box(face, u0, a, v, v + 0.4f, 0f, 0.06f, FacadeMaterial.Stone, spec.Wall, false);
                            mesh.Box(face, c, u0 + bay, v, v + 0.4f, 0f, 0.06f, FacadeMaterial.Stone, spec.Wall, false);
                        }
                    }
                }

                if (continuous)
                {
                    Balcony(mesh, face, 0.15f, width - 0.15f, v0 + 0.06f, 0.85f, spec.Trim, iron, detailed);
                }

                // Imposta entre plantas: gruesa en las nobles.
                if (floor > 0 && (detailed || noble))
                {
                    mesh.Box(face, 0f, width, v0 - 0.16f, v0 + 0.12f, 0f, noble ? 0.24f : 0.1f, FacadeMaterial.Stone, spec.Trim);
                }
            }

            if (spec.Pilasters)
            {
                for (int b = 0; b <= bays; b++)
                {
                    float u = Mathf.Clamp(b * bay, 0.34f, width - 0.34f);
                    mesh.Box(face, u - 0.34f, u + 0.34f, GroundFloorHeight + FloorHeight, top - 0.3f, 0f, 0.22f, FacadeMaterial.Stone, spec.Trim, false);
                    if (detailed)
                    {
                        // Capitel en dos escalones.
                        mesh.Box(face, u - 0.44f, u + 0.44f, top - 0.95f, top - 0.6f, 0f, 0.3f, FacadeMaterial.Stone, spec.Trim);
                        mesh.Box(face, u - 0.52f, u + 0.52f, top - 0.6f, top - 0.3f, 0f, 0.38f, FacadeMaterial.Stone, spec.Trim);
                    }
                }
            }
            else if (detailed)
            {
                // Cadenas de sillares en las esquinas, alternando largo y corto.
                int course = 0;
                for (float v = GroundFloorHeight + 0.2f; v < top - 1.2f; v += 0.95f, course++)
                {
                    float length = course % 2 == 0 ? 0.85f : 0.55f;
                    mesh.Box(face, 0f, length, v, v + 0.62f, 0f, 0.12f, FacadeMaterial.Stone, spec.Trim);
                    mesh.Box(face, width - length, width, v, v + 0.62f, 0f, 0.12f, FacadeMaterial.Stone, spec.Trim);
                }
            }

            Cornice(mesh, face, width, top, spec.Trim, detailed);

            if (main && spec.Crest)
            {
                Crest(mesh, face, width, top, spec, detailed);
            }
        }

        private static void Cornice(CityMesh mesh, in CityFace face, float width, float top, Color trim, bool detailed)
        {
            // Tres escalones que salen 35, 75 y 95 cm: se leen desde la otra acera.
            mesh.Box(face, 0f, width, top - 0.3f, top, 0f, 0.35f, FacadeMaterial.Stone, trim);
            mesh.Box(face, 0f, width, top, top + 0.42f, 0f, 0.75f, FacadeMaterial.Stone, trim);
            mesh.Box(face, 0f, width, top + 0.42f, top + 0.64f, 0f, 0.95f, FacadeMaterial.Stone, trim);
            if (!detailed)
            {
                return;
            }

            // Canecillos gordos bajo el vuelo.
            int count = Mathf.Max(2, Mathf.RoundToInt(width / 1.15f));
            for (int i = 0; i < count; i++)
            {
                float u = (i + 0.5f) * width / count;
                mesh.Box(face, u - 0.16f, u + 0.16f, top - 0.3f, top, 0.35f, 0.72f, FacadeMaterial.Stone, trim);
            }
        }

        /// <summary>Ático en el centro de la cornisa con una cartela de latón y jarrones encima.</summary>
        private static void Crest(CityMesh mesh, in CityFace face, float width, float top, in BuildingSpec spec, bool detailed)
        {
            float half = 0.5f * Mathf.Min(10f, width * 0.42f);
            float middle = 0.5f * width;
            float v = top + 0.64f;
            mesh.Box(face, middle - half, middle + half, v, v + 2f, -0.6f, 0.3f, FacadeMaterial.Wall, spec.Wall, false);
            mesh.Box(face, middle - half - 0.2f, middle + half + 0.2f, v + 2f, v + 2.36f, -0.8f, 0.5f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, middle - 1.5f, middle + 1.5f, v + 2.36f, v + 3.3f, -0.5f, 0.38f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, middle - 1.7f, middle + 1.7f, v + 3.3f, v + 3.58f, -0.6f, 0.5f, FacadeMaterial.Stone, spec.Trim);
            if (!detailed)
            {
                return;
            }

            mesh.Box(face, middle - 1.0f, middle + 1.0f, v + 0.5f, v + 1.55f, 0.3f, 0.42f, FacadeMaterial.Gold, CityPalette.Laton);
            mesh.Box(face, middle - half + 0.3f, middle - half + 0.9f, v + 0.3f, v + 1.8f, 0.3f, 0.4f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, middle + half - 0.9f, middle + half - 0.3f, v + 0.3f, v + 1.8f, 0.3f, 0.4f, FacadeMaterial.Stone, spec.Trim);
            Vase(mesh, face.At(middle - half, v + 2.36f, 0.1f), 1.0f, spec.Trim);
            Vase(mesh, face.At(middle + half, v + 2.36f, 0.1f), 1.0f, spec.Trim);
            Vase(mesh, face.At(middle, v + 3.58f, 0f), 1.3f, spec.Trim);
        }

        /// <summary>Jarrón de piedra facetado (remates de esquina y de ático).</summary>
        private static void Vase(CityMesh mesh, Vector3 foot, float scale, Color trim)
        {
            var profile = new[]
            {
                new Vector2(0.26f, 0f), new Vector2(0.26f, 0.14f), new Vector2(0.14f, 0.24f), new Vector2(0.34f, 0.5f),
                new Vector2(0.32f, 0.72f), new Vector2(0.16f, 0.86f), new Vector2(0.22f, 0.94f), new Vector2(0.06f, 1.12f),
                new Vector2(0f, 1.2f),
            };
            for (int i = 0; i < profile.Length; i++)
            {
                profile[i] *= scale;
            }

            mesh.Revolve(foot, profile, 8, FacadeMaterial.Stone, trim, true);
        }

        /// <summary>Un paño de pared con su ventana rehundida, alféizar, jambas, dintel y clave o frontón.</summary>
        private static void WindowCell(
            CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, float a, float b, float c, float d,
            in BuildingSpec spec, System.Random random, bool detailed, float frame, bool pediment)
        {
            var extra = new Vector4((float)random.NextDouble(), b - a, d - c, frame);
            if (!detailed)
            {
                mesh.Panel(face, u0, u1, v0, v1, 0f, FacadeMaterial.Wall, spec.Wall);
                mesh.Panel(face, a - 0.18f, b + 0.18f, c - 0.18f, d + 0.26f, 0.05f, FacadeMaterial.Stone, spec.Trim);
                mesh.Panel(face, a, b, c, d, 0.1f, FacadeMaterial.Window, spec.Wall, extra);
                return;
            }

            mesh.Panel(face, u0, a, v0, v1, 0f, FacadeMaterial.Wall, spec.Wall);
            mesh.Panel(face, b, u1, v0, v1, 0f, FacadeMaterial.Wall, spec.Wall);
            mesh.Panel(face, a, b, v0, c, 0f, FacadeMaterial.Wall, spec.Wall);
            mesh.Panel(face, a, b, d, v1, 0f, FacadeMaterial.Wall, spec.Wall);
            Opening(mesh, face, a, b, c, d, WindowInset, FacadeMaterial.Stone, spec.Trim);
            mesh.Panel(face, a, b, c, d, -WindowInset, FacadeMaterial.Window, spec.Wall, extra);

            float middle = 0.5f * (a + b);
            mesh.Box(face, a - 0.24f, b + 0.24f, c - 0.2f, c, 0f, 0.22f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, a - 0.2f, a, c, d, 0f, 0.1f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, b, b + 0.2f, c, d, 0f, 0.1f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, a - 0.3f, b + 0.3f, d, d + 0.28f, 0f, pediment ? 0.3f : 0.18f, FacadeMaterial.Stone, spec.Trim);
            if (!pediment)
            {
                // Clave: un sillar gordo en medio del dintel.
                mesh.Box(face, middle - 0.17f, middle + 0.17f, d - 0.12f, d + 0.4f, 0f, 0.26f, FacadeMaterial.Stone, spec.Trim);
                return;
            }

            // Frontón triangular grueso.
            float half = 0.5f * (b - a) + 0.34f;
            float baseV = d + 0.28f;
            float apexV = baseV + 0.5f;
            const float o = 0.24f;
            Vector3 p0 = face.At(middle - half, baseV, o);
            Vector3 p1 = face.At(middle + half, baseV, o);
            Vector3 p2 = face.At(middle, apexV, o);
            mesh.Quad(p0, p1, p2, p2, face.Normal, FacadeMaterial.Stone, spec.Trim, Vector2.zero, Vector2.one);
            mesh.Quad(p0, p2, face.At(middle, apexV, 0f), face.At(middle - half, baseV, 0f), FacadeMaterial.Stone, spec.Trim);
            mesh.Quad(p2, p1, face.At(middle + half, baseV, 0f), face.At(middle, apexV, 0f), FacadeMaterial.Stone, spec.Trim);
        }

        /// <summary>Las cuatro caras interiores de un hueco.</summary>
        private static void Opening(
            CityMesh mesh, in CityFace face, float a, float b, float c, float d, float depth, FacadeMaterial material, Color color,
            bool floor = true)
        {
            mesh.Quad(face.At(a, c, 0f), face.At(a, c, -depth), face.At(a, d, -depth), face.At(a, d, 0f),
                face.Right, material, color, Vector2.zero, Vector2.one);
            mesh.Quad(face.At(b, c, -depth), face.At(b, c, 0f), face.At(b, d, 0f), face.At(b, d, -depth),
                -face.Right, material, color, Vector2.zero, Vector2.one);
            if (floor)
            {
                mesh.Quad(face.At(a, c, 0f), face.At(b, c, 0f), face.At(b, c, -depth), face.At(a, c, -depth),
                    Vector3.up, material, color, Vector2.zero, Vector2.one);
            }

            mesh.Quad(face.At(a, d, -depth), face.At(b, d, -depth), face.At(b, d, 0f), face.At(a, d, 0f),
                Vector3.down, material, color, Vector2.zero, Vector2.one);
        }

        private static void Balcony(
            CityMesh mesh, in CityFace face, float u0, float u1, float v, float depth, Color trim, Color iron, bool detailed)
        {
            mesh.Box(face, u0, u1, v - 0.22f, v + 0.06f, 0f, depth, FacadeMaterial.Stone, trim);
            if (!detailed)
            {
                return;
            }

            // Ménsulas bajo el vuelo.
            int brackets = Mathf.Max(2, Mathf.RoundToInt((u1 - u0) / 1.6f) + 1);
            for (int i = 0; i < brackets; i++)
            {
                float u = Mathf.Lerp(u0 + 0.3f, u1 - 0.3f, i / (brackets - 1f));
                mesh.Box(face, u - 0.12f, u + 0.12f, v - 0.62f, v - 0.22f, 0f, depth - 0.2f, FacadeMaterial.Stone, trim);
            }

            const float railHeight = 1.02f;
            float o = depth - 0.06f;
            float v0 = v + 0.06f;
            RailPanel(mesh, face.At(u0 + 0.05f, v0, o), face.At(u1 - 0.05f, v0, o), railHeight, face.Normal, iron, false);
            RailPanel(mesh, face.At(u0 + 0.05f, v0, 0f), face.At(u0 + 0.05f, v0, o), railHeight, -face.Right, iron, false);
            RailPanel(mesh, face.At(u1 - 0.05f, v0, o), face.At(u1 - 0.05f, v0, 0f), railHeight, face.Right, iron, false);
        }

        /// <summary>
        /// Barandilla por las dos caras; los barrotes los recorta el shader. uv1.x = 1: balaustrada de piedra
        /// (balaustres gordos) en vez de forja.
        /// </summary>
        private static void RailPanel(CityMesh mesh, Vector3 a, Vector3 b, float height, Vector3 normal, Color color, bool balusters)
        {
            Vector3 up = Vector3.up * height;
            float length = Vector3.Distance(a, b);
            var extra = new Vector4(balusters ? 1f : 0f, 0f, 0f, 0f);
            mesh.Quad(a, b, b + up, a + up, normal, FacadeMaterial.Rail, color, Vector2.zero, new Vector2(length, 1f), extra);
            mesh.Quad(b, a, a + up, b + up, -normal, FacadeMaterial.Rail, color, Vector2.zero, new Vector2(length, 1f), extra);
        }

        /// <summary>
        /// Un tramo de mirador: caja acristalada de 75 cm de vuelo con antepecho, montantes de forja y, en el
        /// primero y el último tramo de la columna, repisa y tejadillo.
        /// </summary>
        private static void Mirador(
            CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, in BuildingSpec spec, System.Random random,
            bool detailed, Color iron, bool first, bool last)
        {
            const float depth = 0.75f;
            const float sill = 0.95f;
            float a = u0 + 0.28f;
            float b = u1 - 0.28f;
            mesh.Panel(face, u0, u1, v0, v1, 0f, FacadeMaterial.Wall, spec.Wall);

            var leftFace = new CityFace(face.At(a, 0f, 0f), -face.Right);
            var rightFace = new CityFace(face.At(b, 0f, depth), face.Right);
            float seed = (float)random.NextDouble();
            mesh.Panel(face, a, b, v0 + sill, v1 - 0.3f, depth, FacadeMaterial.Window, spec.Wall,
                new Vector4(seed, b - a, v1 - 0.3f - v0 - sill, GreenFrame));
            mesh.Panel(leftFace, 0f, depth, v0 + sill, v1 - 0.3f, 0f, FacadeMaterial.Window, spec.Wall,
                new Vector4(seed, depth, v1 - 0.3f - v0 - sill, GreenFrame));
            mesh.Panel(rightFace, 0f, depth, v0 + sill, v1 - 0.3f, 0f, FacadeMaterial.Window, spec.Wall,
                new Vector4(seed, depth, v1 - 0.3f - v0 - sill, GreenFrame));

            // Antepecho y friso: cajas que rodean el vuelo.
            mesh.Box(face, a, b, v0, v0 + sill, 0f, depth, FacadeMaterial.Iron, iron, first);
            mesh.Box(face, a, b, v1 - 0.3f, v1, 0f, depth, FacadeMaterial.Iron, iron, false);
            if (detailed)
            {
                // Montantes en las esquinas y en medio.
                float middle = 0.5f * (a + b);
                mesh.Box(face, a - 0.02f, a + 0.12f, v0 + sill, v1 - 0.3f, depth - 0.12f, depth + 0.03f, FacadeMaterial.Iron, iron, false);
                mesh.Box(face, b - 0.12f, b + 0.02f, v0 + sill, v1 - 0.3f, depth - 0.12f, depth + 0.03f, FacadeMaterial.Iron, iron, false);
                mesh.Box(face, middle - 0.05f, middle + 0.05f, v0 + sill, v1 - 0.3f, depth - 0.04f, depth + 0.03f, FacadeMaterial.Iron, iron, false, false);
                mesh.Box(face, a + 0.1f, b - 0.1f, v0 + sill - 0.25f, v0 + sill - 0.12f, depth, depth + 0.04f, FacadeMaterial.Gold, CityPalette.Laton, false);
            }

            if (first)
            {
                mesh.Box(face, a - 0.16f, b + 0.16f, v0 - 0.3f, v0 + 0.02f, 0f, depth + 0.14f, FacadeMaterial.Stone, spec.Trim);
                if (detailed)
                {
                    mesh.Box(face, a + 0.1f, a + 0.38f, v0 - 0.9f, v0 - 0.3f, 0f, depth - 0.15f, FacadeMaterial.Stone, spec.Trim);
                    mesh.Box(face, b - 0.38f, b - 0.1f, v0 - 0.9f, v0 - 0.3f, 0f, depth - 0.15f, FacadeMaterial.Stone, spec.Trim);
                }
            }

            if (last)
            {
                // Tejadillo de zinc a tres aguas.
                mesh.Box(face, a - 0.14f, b + 0.14f, v1, v1 + 0.2f, 0f, depth + 0.12f, FacadeMaterial.Stone, spec.Trim);
                Vector3 p0 = face.At(a - 0.14f, v1 + 0.2f, depth + 0.12f);
                Vector3 p1 = face.At(b + 0.14f, v1 + 0.2f, depth + 0.12f);
                Vector3 p2 = face.At(b - 0.25f, v1 + 0.75f, 0.05f);
                Vector3 p3 = face.At(a + 0.25f, v1 + 0.75f, 0.05f);
                mesh.Quad(p0, p1, p2, p3, FacadeMaterial.Roof, CityPalette.Zinc);
                mesh.Quad(face.At(a - 0.14f, v1 + 0.2f, 0f), p0, p3, face.At(a + 0.25f, v1 + 0.75f, 0f), FacadeMaterial.Roof, CityPalette.Zinc);
                mesh.Quad(p1, face.At(b + 0.14f, v1 + 0.2f, 0f), face.At(b - 0.25f, v1 + 0.75f, 0f), p2, FacadeMaterial.Roof, CityPalette.Zinc);
            }
        }

        // ---------------------------------------------------------------- Bajos comerciales

        private static void GroundFloor(
            CityMesh mesh, in CityFace face, float width, int bays, float bay, in BuildingSpec spec, System.Random random,
            bool detailed, bool main)
        {
            Color stone = Color.Lerp(spec.Trim, CityPalette.Granito, 0.5f);
            const float openingTop = 3.55f;
            const float pier = 0.4f;
            int portal = main ? random.Next(bays) : -1;

            // Zócalo de granito que baja hasta el suelo aunque la calle esté en cuesta, y dintel corrido.
            mesh.Panel(face, 0f, width, -PlinthDepth, 0f, 0.1f, FacadeMaterial.Stone, CityPalette.GranitoOscuro);
            mesh.Quad(face.At(0f, 0f, 0.1f), face.At(width, 0f, 0.1f), face.At(width, 0f, -0.6f), face.At(0f, 0f, -0.6f),
                Vector3.up, FacadeMaterial.Stone, CityPalette.GranitoOscuro, Vector2.zero, Vector2.one);
            mesh.Panel(face, 0f, width, openingTop, GroundFloorHeight, 0f, FacadeMaterial.Stone, stone);
            mesh.Box(face, 0f, width, GroundFloorHeight - 0.24f, GroundFloorHeight + 0.16f, 0f, 0.42f, FacadeMaterial.Stone, spec.Trim);

            int shopStart = 0;
            while (shopStart < bays)
            {
                if (shopStart == portal)
                {
                    Portal(mesh, face, shopStart * bay, (shopStart + 1) * bay, openingTop, stone, spec, detailed);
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
            Color shopFrame = ShopFrames[random.Next(ShopFrames.Length)];
            bool awning = random.NextDouble() < 0.55;
            const float inset = 0.4f;

            for (int i = 0; i < length; i++)
            {
                float u0 = (first + i) * bay;
                float a = u0 + pier;
                float b = u0 + bay - pier;
                mesh.Panel(face, u0, a, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
                mesh.Panel(face, b, u0 + bay, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
                var extra = new Vector4(seed, b - a, openingTop - 0.4f, 0f);
                if (detailed)
                {
                    // Sin suelo: lo cubre la franja de granito a pie de fachada (evita z-fighting).
                    Opening(mesh, face, a, b, 0f, openingTop, inset, FacadeMaterial.Stone, stone, false);
                    // Zócalo del escaparate y marco grueso pintado.
                    mesh.Box(face, a, b, 0f, 0.4f, -inset, -inset + 0.18f, FacadeMaterial.Iron, shopFrame, false, false);
                    mesh.Box(face, a, a + 0.14f, 0.4f, openingTop, -inset, -inset + 0.12f, FacadeMaterial.Iron, shopFrame, false, false);
                    mesh.Box(face, b - 0.14f, b, 0.4f, openingTop, -inset, -inset + 0.12f, FacadeMaterial.Iron, shopFrame, false, false);
                }

                mesh.Panel(face, a, b, 0.4f, openingTop, detailed ? -inset : 0.02f, FacadeMaterial.Shop, shopFrame, extra);

                if (awning)
                {
                    // Lona inclinada con su faldón.
                    float lu = a - 0.14f;
                    float ru = b + 0.14f;
                    Vector3 p0 = face.At(lu, 2.7f, 1.6f);
                    Vector3 p1 = face.At(ru, 2.7f, 1.6f);
                    Vector3 p2 = face.At(ru, openingTop + 0.05f, 0.06f);
                    Vector3 p3 = face.At(lu, openingTop + 0.05f, 0.06f);
                    var size = new Vector2(ru - lu, 1f);
                    Vector3 normal = Vector3.Cross(p3 - p0, p2 - p0).normalized;
                    mesh.Quad(p0, p1, p2, p3, normal, FacadeMaterial.Awning, accent, Vector2.zero, size);
                    mesh.Quad(p1, p0, p3, p2, -normal, FacadeMaterial.Awning, accent * 0.8f, Vector2.zero, size);
                    Vector3 drop = Vector3.down * 0.32f;
                    var valance = new Vector4(1f, 0f, 0f, 0f); // Faldón con ondas.
                    mesh.Quad(p0 + drop, p1 + drop, p1, p0, face.Normal, FacadeMaterial.Awning, accent, Vector2.zero, size, valance);
                    mesh.Quad(p1 + drop, p0 + drop, p0, p1, -face.Normal, FacadeMaterial.Awning, accent * 0.8f, Vector2.zero, size, valance);
                }
            }

            // Rótulo: proporción 4:1 centrado sobre el comercio, en una caja con marco.
            float signHeight = 0.86f;
            float signWidth = Mathf.Min(signHeight * 4f * 1.25f, length * bay - 0.5f);
            float center = (first + 0.5f * length) * bay;
            float s0 = center - 0.5f * signWidth;
            float s1 = center + 0.5f * signWidth;
            const float v0 = 3.72f;
            mesh.Box(face, s0 - 0.1f, s1 + 0.1f, v0 - 0.1f, v0 + signHeight + 0.1f, 0f, 0.18f, FacadeMaterial.Iron, shopFrame);
            SignUv(sign, out Vector2 uvMin, out Vector2 uvMax);
            mesh.Panel(face, s0, s1, v0, v0 + signHeight, 0.185f, FacadeMaterial.Sign, Color.white, uvMin, uvMax, new Vector4(seed, 0f, 0f, 0f));
        }

        private static void Portal(
            CityMesh mesh, in CityFace face, float u0, float u1, float openingTop, Color stone, in BuildingSpec spec, bool detailed)
        {
            float middle = 0.5f * (u0 + u1);
            float a = middle - 0.95f;
            float b = middle + 0.95f;
            const float depth = 0.7f;
            Color door = CityPalette.MaderaOscura;
            mesh.Panel(face, u0, a, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
            mesh.Panel(face, b, u1, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
            // El suelo del portal es un peldaño de granito por encima de la franja del zócalo,
            // que está a la misma cota (y = 0) y hacía z-fighting con el suelo del hueco.
            Opening(mesh, face, a, b, 0f, openingTop, depth, FacadeMaterial.Stone, stone, false);
            mesh.Box(face, a, b, 0f, 0.06f, -depth, 0.04f, FacadeMaterial.Stone, CityPalette.Granito, false, false);
            mesh.Panel(face, a, b, 0f, 2.65f, -depth, FacadeMaterial.Iron, door);
            mesh.Panel(face, a, b, 2.65f, openingTop, -depth, FacadeMaterial.Window, spec.Wall, new Vector4(0.02f, b - a, 0.9f, GreenFrame));
            if (!detailed)
            {
                return;
            }

            for (int side = 0; side < 2; side++)
            {
                float d0 = side == 0 ? a + 0.1f : middle + 0.05f;
                float d1 = side == 0 ? middle - 0.05f : b - 0.1f;
                mesh.Box(face, d0, d1, 0.15f, 1.05f, -depth, -depth + 0.08f, FacadeMaterial.Iron, CityPalette.Madera);
                mesh.Box(face, d0, d1, 1.2f, 2.5f, -depth, -depth + 0.08f, FacadeMaterial.Iron, CityPalette.Madera);
                float knob = side == 0 ? d1 - 0.12f : d0 + 0.04f;
                mesh.Box(face, knob, knob + 0.08f, 1.0f, 1.3f, -depth + 0.08f, -depth + 0.16f, FacadeMaterial.Gold, CityPalette.Laton);
            }

            // Jambas gruesas y balconcillo de honor.
            mesh.Box(face, a - 0.4f, a, 0f, openingTop, 0f, 0.24f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, b, b + 0.4f, 0f, openingTop, 0f, 0.24f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, a - 0.6f, b + 0.6f, openingTop, openingTop + 0.38f, 0f, 0.5f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, middle - 0.22f, middle + 0.22f, openingTop - 0.3f, openingTop + 0.5f, 0f, 0.34f, FacadeMaterial.Stone, spec.Trim);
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
            float deck = top + 0.64f;
            float w = spec.Width;
            float d = spec.Depth;
            Color roofTint = random.NextDouble() < 0.7 ? CityPalette.Pizarra : CityPalette.Zinc;
            if (spec.Haussmann)
            {
                roofTint = Color.Lerp(CityPalette.Zinc, CityPalette.Pizarra, 0.35f * (float)random.NextDouble()); // Zinc de París.
            }


            if (spec.Roof == RoofStyle.Mansard)
            {
                const float height = 3.5f;
                const float lean = 1.5f;
                float l = spec.LeftOpen ? lean : 0f;
                float r = spec.RightOpen ? lean : 0f;
                Vector3 a = front.At(0f, deck, 0.2f), b = front.At(w, deck, 0.2f);
                Vector3 c = front.At(w, deck, -d), e = front.At(0f, deck, -d);
                Vector3 a1 = front.At(l, deck + height, -lean), b1 = front.At(w - r, deck + height, -lean);
                Vector3 c1 = front.At(w - r, deck + height, -d), e1 = front.At(l, deck + height, -d);
                mesh.Quad(a, b, b1, a1, FacadeMaterial.Roof, roofTint);
                mesh.Quad(b, c, c1, b1, FacadeMaterial.Roof, spec.RightOpen ? roofTint : roofTint * 0.9f);
                mesh.Quad(e, a, a1, e1, FacadeMaterial.Roof, spec.LeftOpen ? roofTint : roofTint * 0.9f);
                mesh.Quad(c, e, e1, c1, FacadeMaterial.Roof, roofTint);
                mesh.Quad(a1, b1, c1, e1, FacadeMaterial.Roof, roofTint * 0.8f);

                // Cumbrera de zinc a lo largo del borde alto.
                var ridge = new CityFace(front.At(l, deck + height, -lean), front.Normal);
                mesh.Box(ridge, 0f, w - l - r, -0.05f, 0.22f, -0.3f, 0.1f, FacadeMaterial.Iron, CityPalette.Zinc);

                int bays = Mathf.Max(1, Mathf.RoundToInt(w / BayWidth));
                float bay = w / bays;
                for (int i = 0; i < bays; i++)
                {
                    float middle = (i + 0.5f) * bay;
                    if (spec.Crest && Mathf.Abs(middle - 0.5f * w) < 0.5f * Mathf.Min(10f, w * 0.42f) + 0.6f)
                    {
                        continue; // El remate tapa esa buhardilla.
                    }

                    Dormer(mesh, front, middle, deck + 0.35f, spec, random, detailed, roofTint);
                }

                deck += height;
            }
            else
            {
                mesh.Quad(front.At(0f, deck, 0f), front.At(w, deck, 0f), front.At(w, deck, -d), front.At(0f, deck, -d),
                    Vector3.up, FacadeMaterial.Stone, CityPalette.LosaOscura, Vector2.zero, Vector2.one);
                Parapet(mesh, front, w, deck, spec.Trim, detailed, !spec.Crest);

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
                // Chimeneas de ladrillo con su sombrerete.
                int count = 2 + random.Next(3);
                for (int i = 0; i < count; i++)
                {
                    float u = Mathf.Lerp(3f, Mathf.Max(3.5f, w - 4f), (float)random.NextDouble());
                    float o = -Mathf.Lerp(6f, d - 4f, (float)random.NextDouble());
                    float size = 0.7f + 0.5f * (float)random.NextDouble();
                    var face = new CityFace(front.At(u, deck - 0.2f, o), front.Normal);
                    float h = 1.5f + (float)random.NextDouble();
                    mesh.Box(face, 0f, size * 1.8f, 0f, h, -size, 0f, FacadeMaterial.Wall, CityPalette.LadrilloOscuro);
                    mesh.Panel(new CityFace(face.At(size * 1.8f, 0f, -size), -face.Normal), 0f, size * 1.8f, 0f, h, 0f, FacadeMaterial.Wall, CityPalette.LadrilloOscuro);
                    mesh.Box(face, -0.12f, size * 1.8f + 0.12f, h, h + 0.2f, -size - 0.12f, 0.12f, FacadeMaterial.Stone, spec.Trim);
                }
            }

            if (detailed && spec.Haussmann)
            {
                PartyChimneys(mesh, front, spec, deck);
            }

            if (spec.Neon >= 0)
            {
                Neon(mesh, front, w, deck, spec.Neon, (float)random.NextDouble() * 0.5f);
            }
        }

        /// <summary>
        /// Chimeneas de medianera de París: un murete de ladrillo revocado a lo largo de cada costado cerrado, con una
        /// fila de macetas de barro encima. Es lo que dibuja el perfil de los tejados de zinc.
        /// </summary>
        private static void PartyChimneys(CityMesh mesh, in CityFace front, in BuildingSpec spec, float deck)
        {
            float length = Mathf.Max(4f, spec.Depth - 7f);
            for (int side = 0; side < 2; side++)
            {
                bool open = side == 0 ? spec.LeftOpen : spec.RightOpen;
                if (open)
                {
                    continue;
                }

                float u0 = side == 0 ? 0.3f : spec.Width - 1.5f;
                var face = new CityFace(front.At(u0, deck - 0.6f, -3f), front.Normal);
                const float height = 2.3f;
                mesh.Box(face, 0f, 1.2f, 0f, height, -length, 0f, FacadeMaterial.Wall, Color.Lerp(spec.Wall, CityPalette.Terracota, 0.25f));
                mesh.Panel(new CityFace(face.At(1.2f, 0f, -length), -face.Normal), 0f, 1.2f, 0f, height, 0f, FacadeMaterial.Wall, Color.Lerp(spec.Wall, CityPalette.Terracota, 0.25f));
                mesh.Box(face, -0.1f, 1.3f, height, height + 0.18f, -length - 0.1f, 0.1f, FacadeMaterial.Stone, spec.Trim);
                int pots = Mathf.Max(2, Mathf.RoundToInt(length / 0.7f));
                for (int i = 0; i < pots; i++)
                {
                    float o = -Mathf.Lerp(0.35f, length - 0.35f, (i + 0.5f) / pots);
                    var pot = new[] { new Vector2(0.17f, 0f), new Vector2(0.15f, 0.42f), new Vector2(0.19f, 0.48f), new Vector2(0.19f, 0.56f), new Vector2(0.1f, 0.56f) };
                    mesh.Revolve(face.At(0.6f, height + 0.18f, o), pot, 6, FacadeMaterial.Wall, CityPalette.Terracota, true);
                }
            }
        }

        private static void Parapet(CityMesh mesh, in CityFace front, float w, float deck, Color trim, bool detailed, bool finials)
        {
            // Balaustrada de piedra: pilares, balaustres gordos y albardilla; jarrones en las esquinas.
            int posts = Mathf.Max(2, Mathf.RoundToInt(w / 3.4f));
            for (int i = 0; i <= posts; i++)
            {
                float u = Mathf.Lerp(0.3f, w - 0.3f, (float)i / posts);
                mesh.Box(front, u - 0.28f, u + 0.28f, deck, deck + 1.2f, 0f, 0.5f, FacadeMaterial.Stone, trim, false);
                bool corner = i == 0 || i == posts;
                if (detailed && (corner || (finials && i % 2 == 0)))
                {
                    Vase(mesh, front.At(u, deck + 1.2f, 0.25f), corner ? 1.15f : 0.85f, trim);
                }
            }

            mesh.Box(front, 0f, w, deck + 1.0f, deck + 1.2f, 0.06f, 0.44f, FacadeMaterial.Stone, trim, true, false);
            if (detailed)
            {
                RailPanel(mesh, front.At(0f, deck, 0.25f), front.At(w, deck, 0.25f), 1.0f, front.Normal, trim, true);
            }
        }

        private static void Dormer(
            CityMesh mesh, in CityFace front, float middle, float v, in BuildingSpec spec, System.Random random, bool detailed, Color roof)
        {
            const float half = 0.85f;
            const float height = 2.05f;
            float o = -0.15f;
            var extra = new Vector4((float)random.NextDouble(), 1.2f, 1.5f, LightFrame);
            mesh.Box(front, middle - half, middle + half, v, v + height, -1.4f, o, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Panel(front, middle - 0.6f, middle + 0.6f, v + 0.25f, v + 1.75f, o + 0.02f, FacadeMaterial.Window, spec.Wall, extra);
            if (!detailed)
            {
                return;
            }

            // Tejadillo a dos aguas.
            Vector3 peak = front.At(middle, v + height + 0.7f, o + 0.2f);
            Vector3 peakBack = front.At(middle, v + height + 0.7f, -1.5f);
            Vector3 l = front.At(middle - half - 0.2f, v + height, o + 0.2f);
            Vector3 r = front.At(middle + half + 0.2f, v + height, o + 0.2f);
            Vector3 lb = front.At(middle - half - 0.2f, v + height, -1.5f);
            Vector3 rb = front.At(middle + half + 0.2f, v + height, -1.5f);
            mesh.Quad(l, r, peak, peak, front.Normal, FacadeMaterial.Stone, spec.Trim, Vector2.zero, Vector2.one);
            mesh.Quad(l, peak, peakBack, lb, FacadeMaterial.Roof, roof);
            mesh.Quad(peak, r, rb, peakBack, FacadeMaterial.Roof, roof);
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
                Vector3.up, FacadeMaterial.Stone, CityPalette.LosaOscura, Vector2.zero, Vector2.one);
            mesh.Box(face, -0.3f, width + 0.3f, height - 0.12f, height + 0.26f, -depth, 0.34f, FacadeMaterial.Stone, spec.Trim);
        }

        private static void WindowRow(
            CityMesh mesh, in CityFace face, float width, float height, in BuildingSpec spec, System.Random random, bool detailed)
        {
            int bays = Mathf.Max(1, Mathf.RoundToInt(width / 3.2f));
            float bay = width / bays;
            for (int b = 0; b < bays; b++)
            {
                float middle = (b + 0.5f) * bay;
                WindowCell(mesh, face, b * bay, (b + 1) * bay, 0f, height, middle - 0.7f, middle + 0.7f, 0.5f, height - 0.8f,
                    spec, random, detailed, LightFrame, false);
            }
        }

        // Celdas de los neones en Signs_Color.png (2048², 512x256 cada una, filas 1536..1792 desde arriba).
        // Pegadas encima están los carteles opacos y debajo la pantalla de tónica: el quad no llega a sus
        // bordes, o el filtrado (y los mipmaps) mete esa fila opaca como una raya flotante. Además se recorta
        // al contorno de las letras (medido en el atlas, con margen): menos píxeles con recorte que pintar.
        private const float NeonCellX0 = 12f, NeonCellX1 = 500f, NeonCellBottom = 250f;
        private static readonly float[] NeonCellTop = { 76f, 56f, 66f, 70f };

        /// <summary>
        /// Neón de azotea: solo las letras, recortadas del atlas, sobre una celosía fina de hierro. Por detrás
        /// se ve la espalda de chapa de las mismas letras.
        /// </summary>
        private static void Neon(CityMesh mesh, in CityFace front, float width, float deck, int index, float seed)
        {
            float w = Mathf.Min(13f, width - 2f); // Ancho de la celda entera, 512 px.
            float h = w * 0.5f;
            float u0 = 0.5f * (width - w);
            float v0 = deck + 0.6f; // Pie de la celda (fila 256).
            const float o = -3.2f;

            // Letras: solo su recuadro dentro de la celda, a la misma escala y en el mismo sitio que antes.
            float meters = w / 512f;
            float top = NeonCellTop[index];
            float lu0 = u0 + NeonCellX0 * meters;
            float lu1 = u0 + NeonCellX1 * meters;
            float lv0 = v0 + (256f - NeonCellBottom) * meters;
            float lv1 = v0 + (256f - top) * meters;
            var uvMin = new Vector2((index * 512f + NeonCellX0) / 2048f, 1f - (1536f + NeonCellBottom) / 2048f);
            var uvMax = new Vector2((index * 512f + NeonCellX1) / 2048f, 1f - (1536f + top) / 2048f);
            mesh.Panel(front, lu0, lu1, lv0, lv1, o, FacadeMaterial.Neon, Color.white, uvMin, uvMax, new Vector4(seed, 0f, 0f, 0f));
            var back = new CityFace(front.At(lu1, 0f, o - 0.12f), -front.Normal);
            mesh.Panel(back, 0f, lu1 - lu0, lv0, lv1, 0f, FacadeMaterial.Neon, CityPalette.Fundicion,
                new Vector2(uvMax.x, uvMin.y), new Vector2(uvMin.x, uvMax.y), new Vector4(seed, 1f, 0f, 0f));

            // Celosía: montantes delgados hasta media altura de las letras y un larguero que las sostiene.
            const float bar = 0.12f;
            for (int i = 0; i < 4; i++)
            {
                float u = Mathf.Lerp(u0 + 0.8f, u0 + w - 0.8f - bar, i / 3f);
                mesh.Box(front, u, u + bar, deck, v0 + 0.55f * h, o - 0.32f, o - 0.2f, FacadeMaterial.Iron, CityPalette.Fundicion, false);
            }

            mesh.Box(front, u0 + 0.6f, u0 + w - 0.6f, v0 + 0.1f, v0 + 0.1f + bar, o - 0.32f, o - 0.2f, FacadeMaterial.Iron, CityPalette.Fundicion);
            mesh.Box(front, u0 + 0.6f, u0 + w - 0.6f, v0 + 0.45f * h, v0 + 0.45f * h + bar, o - 0.32f, o - 0.2f, FacadeMaterial.Iron, CityPalette.Fundicion);
        }

        // ---------------------------------------------------------------- Torreón de esquina

        /// <summary>
        /// Rotonda de esquina de la Gran Vía: cuerpo de ocho caras con ventanas, ménsula, tambor, cúpula de
        /// pizarra en bulbo con anillo de latón, linterna y aguja. Todo facetado: se lee como low poly.
        /// </summary>
        private static void CornerTower(
            CityMesh mesh, Vector3 center, in BuildingSpec spec, System.Random random, bool detailed)
        {
            const int sides = 8;
            const float radius = 3.3f;
            float apothem = radius * Mathf.Cos(Mathf.PI / sides);
            float half = radius * Mathf.Sin(Mathf.PI / sides);
            float start = GroundFloorHeight + 0.16f;

            // Ménsula que lo sujeta.
            mesh.Revolve(center, new[] { new Vector2(0.4f, start - 1.6f), new Vector2(2.0f, start - 0.8f), new Vector2(radius + 0.15f, start - 0.1f), new Vector2(radius + 0.15f, start + 0.25f), new Vector2(radius - 0.2f, start + 0.25f) },
                sides, FacadeMaterial.Stone, spec.Trim, true);
            int floors = spec.Floors + 1;
            for (int floor = 0; floor < floors; floor++)
            {
                float v0 = GroundFloorHeight + floor * FloorHeight + (floor == spec.Floors ? 0.64f : 0f);
                for (int s = 0; s < sides; s++)
                {
                    float angle = (s + 0.5f) * Mathf.PI * 2f / sides;
                    var normal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    var right = Vector3.Cross(normal, Vector3.up);
                    var face = new CityFace(center + normal * apothem - right * half, normal);
                    WindowCell(mesh, face, 0f, 2f * half, v0, v0 + FloorHeight, half - 0.46f, half + 0.46f, v0 + 0.8f, v0 + 2.75f,
                        spec, random, detailed, LightFrame, false);
                }

                mesh.Revolve(center, new[] { new Vector2(radius, v0 - 0.16f), new Vector2(radius + 0.24f, v0 - 0.1f), new Vector2(radius + 0.24f, v0 + 0.12f), new Vector2(radius, v0 + 0.18f) },
                    sides, FacadeMaterial.Stone, spec.Trim, true);
            }

            float drum = GroundFloorHeight + floors * FloorHeight + 0.64f;
            mesh.Revolve(center, new[] { new Vector2(radius, drum - 0.3f), new Vector2(radius + 0.8f, drum + 0.05f), new Vector2(radius + 0.8f, drum + 0.45f), new Vector2(radius, drum + 0.55f) },
                sides, FacadeMaterial.Stone, spec.Trim, true);

            // Cúpula en bulbo: sube recta, se hincha y se cierra en punta.
            float baseV = drum + 0.55f;
            var dome = new[]
            {
                new Vector2(radius * 1.02f, baseV), new Vector2(radius * 1.06f, baseV + 0.9f), new Vector2(radius * 0.98f, baseV + 2.1f),
                new Vector2(radius * 0.78f, baseV + 3.3f), new Vector2(radius * 0.48f, baseV + 4.3f), new Vector2(radius * 0.26f, baseV + 4.8f),
            };
            mesh.Revolve(center, dome, sides, FacadeMaterial.Roof, CityPalette.Pizarra, true);
            mesh.Revolve(center, new[] { new Vector2(radius * 1.06f, baseV + 0.55f), new Vector2(radius * 1.1f, baseV + 0.62f), new Vector2(radius * 1.1f, baseV + 0.86f), new Vector2(radius * 1.06f, baseV + 0.93f) },
                sides, FacadeMaterial.Gold, CityPalette.Laton, true);

            float lantern = baseV + 4.75f;
            mesh.Revolve(center, new[] { new Vector2(0.75f, lantern), new Vector2(0.75f, lantern + 1.3f), new Vector2(1.0f, lantern + 1.45f), new Vector2(1.0f, lantern + 1.65f), new Vector2(0.5f, lantern + 2.05f), new Vector2(0.16f, lantern + 2.4f) },
                sides, FacadeMaterial.Stone, spec.Trim, true);
            mesh.Revolve(center, new[] { new Vector2(0.16f, lantern + 2.3f), new Vector2(0.36f, lantern + 2.6f), new Vector2(0.36f, lantern + 2.85f), new Vector2(0.12f, lantern + 3.1f), new Vector2(0.08f, lantern + 3.6f), new Vector2(0.24f, lantern + 3.8f), new Vector2(0f, lantern + 5f) },
                sides, FacadeMaterial.Gold, CityPalette.Laton, true);
        }

        // ---------------------------------------------------------------- Torre del reloj

        /// <summary>
        /// La torre que cierra la avenida: se ve desde toda la calle. Arriba, en vez de reloj, el tambor
        /// redondeado con la pantalla de tónica envolviéndolo (<see cref="SignDrum"/>).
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
                mesh.Panel(face, side * 0.5f - 2f, side * 0.5f + 2f, 0f, 4.4f, 0.04f, FacadeMaterial.Shop, CityPalette.MaderaOscura, new Vector4(0.01f, 4f, 4.4f, 0f));
                mesh.Box(face, side * 0.5f - 2.5f, side * 0.5f + 2.5f, 4.4f, 5.0f, 0f, 0.6f, FacadeMaterial.Stone, spec.Trim);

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
                            v0 + 0.6f, v0 + 2.9f, spec, random, detailed, LightFrame, false);
                    }
                }

                // Contrafuertes hasta arriba.
                for (int b = 0; b <= bays; b++)
                {
                    float u = margin + b * bay;
                    mesh.Box(face, u - 0.4f, u + 0.4f, GroundFloorHeight, shaftTop, 0f, 0.5f, FacadeMaterial.Stone, spec.Trim, false);
                }

                mesh.Box(face, -0.6f, side + 0.6f, shaftTop, shaftTop + 1.1f, -1f, 1.1f, FacadeMaterial.Stone, spec.Trim);

                // Tambor de esquinas redondeadas con la pantalla envolvente (lo construye SignDrum); aquí, la
                // cornisa cuadrada que lo corona.
                const float clockSide = 13f;
                const float clockHeight = 13f;
                var clock = new CityFace(baseCenter + n * (0.5f * clockSide) - right * (0.5f * clockSide) + Vector3.up * (shaftTop + 1.1f), n);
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
                mesh.Quad(corner0, corner1, apex1, apex0, FacadeMaterial.Roof, CityPalette.Pizarra);

                // Pináculo de cada esquina.
                Vector3 pinnacle = baseCenter + n * (0.5f * clockSide - 0.5f) + right * (0.5f * clockSide - 0.5f) + Vector3.up * (shaftTop + 2.1f + clockHeight);
                mesh.Revolve(pinnacle, new[] { new Vector2(0.85f, 0f), new Vector2(0.85f, 2.2f), new Vector2(1.15f, 2.4f), new Vector2(1.15f, 2.7f), new Vector2(0.5f, 3.8f), new Vector2(0f, 6f) },
                    8, FacadeMaterial.Stone, spec.Trim, true);
                n = right;
            }

            SignDrum(mesh, baseCenter + Vector3.up * (shaftTop + 1.1f), normal, spec, random);

            float tip = shaftTop + 10.1f + 13f + 11f;
            mesh.Revolve(baseCenter, new[] { new Vector2(1.5f, tip - 0.3f), new Vector2(1.7f, tip + 0.2f), new Vector2(1.1f, tip + 1.6f), new Vector2(0.25f, tip + 2.6f), new Vector2(0.18f, tip + 5f), new Vector2(0.6f, tip + 5.6f), new Vector2(0.18f, tip + 6.2f), new Vector2(0f, tip + 11f) },
                8, FacadeMaterial.Gold, CityPalette.Laton, true);
        }

        // ---------------------------------------------------------------- Tambor del cartel

        private const float DrumHalf = 6.5f;   // Medio lado del tambor (el del antiguo cuerpo del reloj).
        private const float DrumRadius = 2.4f; // Radio de las esquinas redondeadas.
        private const int DrumArc = 3;         // Segmentos por media esquina.
        private const int DrumStraight = 3;    // Segmentos por tramo recto.

        /// <summary>
        /// Cuerpo alto de la torre a la manera del edificio Capitol: un tambor de esquinas redondeadas con la
        /// pantalla de tónica envolviéndolo entre dos marcos de hierro, una balconada corrida, una cinta de
        /// ventanas curvas y la cornisa. Cada cara muestra el cartel entero, de media esquina a media esquina,
        /// así que se lee igual desde la avenida que desde las bocacalles. Mide 13 m (base en <paramref name="origin"/>).
        /// </summary>
        private static void SignDrum(CityMesh mesh, Vector3 origin, Vector3 normal, in BuildingSpec spec, System.Random random)
        {
            const float screenOffset = 0.35f;
            float faceLength = 2f * (DrumHalf - DrumRadius) + 0.5f * Mathf.PI * (DrumRadius + screenOffset);
            float screenH = 0.5f * faceLength; // El cartel es 2:1.
            float s0 = 0.95f;
            float s1 = s0 + screenH;

            var outer = new System.Collections.Generic.List<Vector3>(16);
            var inner = new System.Collections.Generic.List<Vector3>(16);
            var normals = new System.Collections.Generic.List<Vector3>(16);
            Vector3 n = normal;
            for (int f = 0; f < 4; f++)
            {
                // Zócalo de piedra sobre la cornisa del fuste.
                DrumSlab(mesh, origin, n, 0f, s0 - 0.2f, 0.55f, FacadeMaterial.Stone, spec.Trim, outer, inner, normals);

                // Pantalla entre dos marcos de hierro.
                DrumSlab(mesh, origin, n, s0 - 0.2f, s0, 0.5f, FacadeMaterial.Iron, CityPalette.Fundicion, outer, inner, normals);
                DrumSide(origin, n, screenOffset, outer, normals);
                float total = 0f;
                for (int i = 1; i < outer.Count; i++)
                {
                    total += Vector3.Distance(outer[i - 1], outer[i]);
                }

                float along = 0f;
                for (int i = 1; i < outer.Count; i++)
                {
                    float next = along + Vector3.Distance(outer[i - 1], outer[i]);
                    var uvMin = new Vector2(0.5f * along / total, 0f);
                    var uvMax = new Vector2(0.5f * next / total, 1f - 1792f / 2048f);
                    mesh.Quad(outer[i - 1] + Vector3.up * s0, outer[i] + Vector3.up * s0, outer[i] + Vector3.up * s1, outer[i - 1] + Vector3.up * s1,
                        (normals[i - 1] + normals[i]).normalized, FacadeMaterial.Neon, Color.white, uvMin, uvMax, new Vector4(0.01f, 2f, 0f, 0f));
                    along = next;
                }

                DrumSlab(mesh, origin, n, s1, s1 + 0.22f, 0.5f, FacadeMaterial.Iron, CityPalette.Fundicion, outer, inner, normals);

                // Balconada corrida, cinta de ventanas curvas y muro hasta la cornisa.
                float w0 = s1 + 0.62f;
                const float w1 = 10.45f;
                DrumSlab(mesh, origin, n, s1 + 0.22f, w0, 0.75f, FacadeMaterial.Stone, spec.Trim, outer, inner, normals);
                DrumSide(origin, n, 0f, outer, normals);
                for (int i = 1; i < outer.Count; i++)
                {
                    float width = Vector3.Distance(outer[i - 1], outer[i]);
                    var extra = new Vector4((float)random.NextDouble(), width, w1 - w0, LightFrame);
                    mesh.Quad(outer[i - 1] + Vector3.up * w0, outer[i] + Vector3.up * w0, outer[i] + Vector3.up * w1, outer[i - 1] + Vector3.up * w1,
                        (normals[i - 1] + normals[i]).normalized, FacadeMaterial.Window, spec.Wall, Vector2.zero, Vector2.one, extra);
                }

                DrumSlab(mesh, origin, n, w1, w1 + 0.3f, 0.5f, FacadeMaterial.Stone, spec.Trim, outer, inner, normals);
                DrumSlab(mesh, origin, n, w1 + 0.3f, 13f, 0f, FacadeMaterial.Stone, spec.Trim, outer, inner, normals);
                n = Vector3.Cross(n, Vector3.up);
            }
        }

        /// <summary>
        /// Contorno de una cara del tambor, a <paramref name="offset"/> por fuera: media esquina, tramo recto y
        /// media esquina, en el sentido en que crece la u de <see cref="CityFace"/>.
        /// </summary>
        private static void DrumSide(Vector3 origin, Vector3 n, float offset, System.Collections.Generic.List<Vector3> points, System.Collections.Generic.List<Vector3> normals)
        {
            points.Clear();
            normals.Clear();
            var right = Vector3.Cross(n, Vector3.up);
            float straight = DrumHalf - DrumRadius;
            float radius = DrumRadius + offset;
            for (int i = 0; i <= DrumArc; i++)
            {
                float t = Mathf.Lerp(0.25f * Mathf.PI, 0f, (float)i / DrumArc);
                Vector3 dir = n * Mathf.Cos(t) - right * Mathf.Sin(t);
                points.Add(origin + (n - right) * straight + dir * radius);
                normals.Add(dir);
            }

            for (int i = 1; i <= DrumStraight; i++)
            {
                points.Add(origin + n * (DrumHalf + offset) + right * Mathf.Lerp(-straight, straight, (float)i / DrumStraight));
                normals.Add(n);
            }

            for (int i = 1; i <= DrumArc; i++)
            {
                float t = Mathf.Lerp(0f, 0.25f * Mathf.PI, (float)i / DrumArc);
                Vector3 dir = n * Mathf.Cos(t) + right * Mathf.Sin(t);
                points.Add(origin + (n + right) * straight + dir * radius);
                normals.Add(dir);
            }
        }

        /// <summary>Franja del tambor entre dos alturas, saliente <paramref name="offset"/>, con sus tapas.</summary>
        private static void DrumSlab(
            CityMesh mesh, Vector3 origin, Vector3 n, float v0, float v1, float offset, FacadeMaterial material, Color color,
            System.Collections.Generic.List<Vector3> outer, System.Collections.Generic.List<Vector3> inner, System.Collections.Generic.List<Vector3> normals)
        {
            DrumSide(origin, n, 0f, inner, normals);
            DrumSide(origin, n, offset, outer, normals);
            Vector3 lo = Vector3.up * v0, hi = Vector3.up * v1;
            for (int i = 1; i < outer.Count; i++)
            {
                mesh.Quad(outer[i - 1] + lo, outer[i] + lo, outer[i] + hi, outer[i - 1] + hi,
                    (normals[i - 1] + normals[i]).normalized, material, color, Vector2.zero, Vector2.one);
                if (offset > 0.01f)
                {
                    mesh.Quad(outer[i - 1] + hi, outer[i] + hi, inner[i] + hi, inner[i - 1] + hi, Vector3.up, material, color, Vector2.zero, Vector2.one);
                    mesh.Quad(inner[i - 1] + lo, inner[i] + lo, outer[i] + lo, outer[i - 1] + lo, Vector3.down, material, color, Vector2.zero, Vector2.one);
                }
            }
        }
    }
}
