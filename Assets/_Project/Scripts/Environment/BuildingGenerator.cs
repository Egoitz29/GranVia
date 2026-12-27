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

    /// <summary>Remate que llevan encima las ventanas nobles de un edificio.</summary>
    public enum WindowCrown
    {
        Plain,
        Keystone,
        Pediment,
        Arch,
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

        /// <summary>Los bloques de color, como la ropa de un peatón: paño, bajos y primera planta, molduras, contraventanas y tejado.</summary>
        public Color Wall;
        public Color Base;
        public Color Trim;
        public Color Accent;
        public Color RoofTint;
        public bool Pilasters;

        /// <summary>Contraventanas gordas del color <see cref="Accent"/> a los lados de cada ventana.</summary>
        public bool Shutters;

        /// <summary>Toldillos de lona en algunas ventanas.</summary>
        public bool WindowAwnings;

        public WindowCrown Crown;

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

        /// <summary>
        /// Primer rótulo de sus comercios, contando desde 1; los demás van seguidos, para que dos vecinos no lleven el mismo.
        /// 0 = al azar.
        /// </summary>
        public int FirstSign;

        /// <summary>Neón de la azotea (0..3), o -1.</summary>
        public int Neon;

        /// <summary>
        /// Inmueble haussmanniano (Campos Elíseos): entresuelo, balcones corridos en la segunda y en la última planta,
        /// barandilla de forja en cada ventana, mansarda de zinc y chimeneas de medianera con sus macetas de barro.
        /// </summary>
        public bool Haussmann;
    }

    /// <summary>
    /// Levanta edificios de principios del XX con el estilo de Docs/GuiaDeEstilo.md, hechos con el mismo molde que los
    /// peatones: pocas piezas, grandes y gordas, bloques de color de la paleta y nada a escuadra perfecta. Pocas
    /// ventanas de 2 m con marco grueso, impostas, cornisas y balcones que salen 30–120 cm, miradores, torreones con
    /// cúpula facetada y bajos con comercios, rótulos y toldos. Los biseles los pone <see cref="CityMesh.AutoBevel"/> y
    /// el temblor de los vértices <see cref="CityMesh.Wonk"/>. Solo geometría: el cristal, las facetas de los paños y
    /// los barrotes los pinta Facade.shader.
    /// </summary>
    public static class BuildingGenerator
    {
        public const float GroundFloorHeight = 4.9f;
        public const float FloorHeight = 4.5f;
        private const float BayWidth = 4.9f;
        private const float ParisBayWidth = 4.1f;
        private const float AtticHeight = 3.9f;
        private const float WindowInset = 0.28f;
        private const float PlinthDepth = 5f;

        /// <summary>De la cota de cornisa a la de cubierta: lo que levantan los escalones de la cornisa.</summary>
        private const float CorniceRise = 0.86f;

        /// <summary>Carpintería (uv1.w de la ventana): clara, verde de forja o de madera.</summary>
        private const float LightFrame = 0f;
        private const float GreenFrame = 1f;
        private const float WoodFrame = 2f;

        private static readonly Color[] AwningColors =
        {
            CityPalette.ToldoRojo, CityPalette.ToldoVerde, CityPalette.CartelAzul, CityPalette.ToldoRojo,
            CityPalette.Mostaza, CityPalette.Pizarra,
        };

        private static readonly Color[] ShopFrames =
        {
            CityPalette.VerdeForja, CityPalette.CartelAzul, CityPalette.MaderaOscura, CityPalette.LadrilloOscuro, CityPalette.Pizarra,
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

        private static float BayOf(in BuildingSpec spec)
        {
            return spec.Haussmann ? ParisBayWidth : BayWidth;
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
            int bays = Mathf.Max(1, Mathf.RoundToInt(width / BayOf(spec)));
            float bay = width / bays;
            float top = CorniceHeight(spec.Floors);
            Color iron = IronOf(spec);

            GroundFloor(mesh, face, width, bays, bay, spec, random, detailed, main);

            float windowWidth = Mathf.Min(spec.Haussmann ? 1.8f : 2.2f, bay * 0.48f);
            double carpentry = random.NextDouble();
            float frame = carpentry < 0.6 ? LightFrame : carpentry < 0.8 ? GreenFrame : WoodFrame;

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
                bool lastFloor = floor == spec.Floors - 1;
                // La primera planta va con los bajos (el bloque de color de abajo); la noble es la segunda.
                bool noble = floor == 1 || lastFloor;
                bool continuous = spec.Balconies == 3 && noble;
                bool entresol = floor == 0;
                Color wall = entresol ? spec.Base : spec.Wall;
                WindowCrown crown = noble && !continuous && !spec.WindowAwnings ? spec.Crown : spec.Crown == WindowCrown.Keystone ? WindowCrown.Keystone : WindowCrown.Plain;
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

                    bool balcony = !continuous && !spec.Haussmann && !entresol
                        && (spec.Balconies == 2 || (spec.Balconies == 1 && (b + floor) % 2 == 0) || (spec.Balconies == 3 && b % 3 == 1));
                    bool tall = balcony || continuous || (spec.Haussmann && !entresol);
                    float sill = tall ? 0.3f : entresol ? 0.8f : 1f;
                    float head = entresol ? 3.1f : crown <= WindowCrown.Keystone ? 3.4f : 3.15f;
                    float a = middle - 0.5f * windowWidth;
                    float c = middle + 0.5f * windowWidth;
                    bool shutters = spec.Shutters && !entresol;
                    WindowCell(mesh, face, u0, u0 + bay, v0, v0 + FloorHeight, a, c, v0 + sill, v0 + head, wall, spec, random, detailed,
                        frame, crown, shutters);
                    if (spec.WindowAwnings && !entresol && random.NextDouble() < 0.45)
                    {
                        Awning(mesh, face, a - 0.3f, c + 0.3f, v0 + head - 0.85f, v0 + head + 0.3f, 1.05f, spec.Accent, 0.28f);
                    }

                    if (balcony)
                    {
                        Balcony(mesh, face, middle - 0.5f * windowWidth - 0.45f, middle + 0.5f * windowWidth + 0.45f, v0 + 0.1f, 0.95f, spec.Trim, iron, detailed);
                    }

                    if (detailed && spec.Haussmann && !continuous && !entresol)
                    {
                        // Barandilla de forja delante de la ventana de suelo a techo (el «garde-corps» de París).
                        RailPanel(mesh, face.At(a - 0.1f, v0 + sill, 0.3f), face.At(c + 0.1f, v0 + sill, 0.3f), 1f, face.Normal, iron, false);
                        mesh.Box(face, a - 0.16f, c + 0.16f, v0 + sill + 0.98f, v0 + sill + 1.12f, 0.2f, 0.38f, FacadeMaterial.Iron, iron);
                    }

                    if (detailed && (balcony || continuous) && random.NextDouble() < 0.25)
                    {
                        FlowerBox(mesh, face, middle, v0 + 1.02f, (continuous ? 1.05f : 0.95f) + 0.12f, random);
                    }

                    if (detailed && entresol && !spec.Pilasters)
                    {
                        // Primera planta almohadillada: tres sillares gordos en cada machón, entre las ventanas.
                        for (int course = 0; course < 3; course++)
                        {
                            float v = v0 + 0.5f + course * 1.2f;
                            float inset = course % 2 == 0 ? 0.12f : 0.3f;
                            float half = 0.5f * (bay - windowWidth) - 0.42f - inset;
                            if (b == 0)
                            {
                                mesh.Box(face, 0f, half, v, v + 0.95f, 0f, 0.13f, FacadeMaterial.Stone, spec.Base);
                            }

                            float right = b == bays - 1 ? width : u0 + bay + half;
                            mesh.Box(face, u0 + bay - half, right, v, v + 0.95f, 0f, 0.13f, FacadeMaterial.Stone, spec.Base);
                        }
                    }
                }

                if (continuous)
                {
                    Balcony(mesh, face, 0.2f, width - 0.2f, v0 + 0.1f, 1.05f, spec.Trim, iron, detailed);
                }

                // Impostas: solo donde cambia el color y bajo la última planta. Pocas y gordas.
                if (floor == 1)
                {
                    mesh.Box(face, 0f, width, v0 - 0.38f, v0 + 0.12f, 0f, 0.42f, FacadeMaterial.Stone, spec.Trim);
                }
                else if (lastFloor)
                {
                    mesh.Box(face, 0f, width, v0 - 0.22f, v0 + 0.12f, 0f, 0.28f, FacadeMaterial.Stone, spec.Trim);
                }
            }

            float quoinFrom = GroundFloorHeight + FloorHeight + 0.12f;
            if (spec.Pilasters)
            {
                for (int b = 0; b <= bays; b++)
                {
                    float u = Mathf.Clamp(b * bay, 0.5f, width - 0.5f);
                    mesh.Box(face, u - 0.5f, u + 0.5f, quoinFrom, top - 0.4f, 0f, 0.34f, FacadeMaterial.Stone, spec.Trim, false);
                    if (detailed)
                    {
                        // Capitel de un solo bloque, y basa.
                        mesh.Box(face, u - 0.68f, u + 0.68f, top - 1.15f, top - 0.4f, 0f, 0.52f, FacadeMaterial.Stone, spec.Trim);
                        mesh.Box(face, u - 0.62f, u + 0.62f, quoinFrom, quoinFrom + 0.6f, 0f, 0.46f, FacadeMaterial.Stone, spec.Trim, false);
                    }
                }
            }
            else if (detailed)
            {
                // Cadenas de sillares en las esquinas, alternando largo y corto.
                int course = 0;
                for (float v = quoinFrom + 0.1f; v < top - 1.4f; v += 1.24f, course++)
                {
                    float length = course % 2 == 0 ? 1.05f : 0.68f;
                    mesh.Box(face, 0f, length, v, v + 0.98f, 0f, 0.18f, FacadeMaterial.Stone, spec.Trim);
                    mesh.Box(face, width - length, width, v, v + 0.98f, 0f, 0.18f, FacadeMaterial.Stone, spec.Trim);
                }
            }
            else
            {
                mesh.Box(face, 0f, 0.86f, quoinFrom, top - 0.4f, 0f, 0.14f, FacadeMaterial.Stone, spec.Trim, false);
                mesh.Box(face, width - 0.86f, width, quoinFrom, top - 0.4f, 0f, 0.14f, FacadeMaterial.Stone, spec.Trim, false);
            }

            Cornice(mesh, face, width, top, spec.Trim, detailed);

            if (main && spec.Crest)
            {
                Crest(mesh, face, width, top, spec, detailed);
            }
        }

        private static void Cornice(CityMesh mesh, in CityFace face, float width, float top, Color trim, bool detailed)
        {
            // Tres escalones que salen 40, 95 y 125 cm: el ala del sombrero del edificio.
            mesh.Box(face, 0f, width, top - 0.45f, top, 0f, 0.4f, FacadeMaterial.Stone, trim);
            mesh.Box(face, 0f, width, top, top + 0.52f, 0f, 0.95f, FacadeMaterial.Stone, trim);
            mesh.Box(face, 0f, width, top + 0.52f, top + CorniceRise, 0f, 1.25f, FacadeMaterial.Stone, trim);
            if (!detailed)
            {
                return;
            }

            // Canecillos gordos bajo el vuelo.
            int count = Mathf.Max(2, Mathf.RoundToInt(width / 1.9f));
            for (int i = 0; i < count; i++)
            {
                float u = (i + 0.5f) * width / count;
                mesh.Box(face, u - 0.27f, u + 0.27f, top - 0.5f, top, 0.35f, 0.88f, FacadeMaterial.Stone, trim);
            }
        }

        /// <summary>Ático en el centro de la cornisa con una cartela de piedra, su escudo de latón y jarrones encima.</summary>
        private static void Crest(CityMesh mesh, in CityFace face, float width, float top, in BuildingSpec spec, bool detailed)
        {
            float half = 0.5f * Mathf.Min(10f, width * 0.42f);
            float middle = 0.5f * width;
            float v = top + CorniceRise;
            mesh.Box(face, middle - half, middle + half, v, v + 2f, -0.6f, 0.35f, FacadeMaterial.Wall, spec.Wall, false);
            mesh.Box(face, middle - half - 0.25f, middle + half + 0.25f, v + 2f, v + 2.5f, -0.8f, 0.6f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, middle - 1.6f, middle + 1.6f, v + 2.5f, v + 3.5f, -0.5f, 0.42f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, middle - 1.9f, middle + 1.9f, v + 3.5f, v + 3.9f, -0.6f, 0.6f, FacadeMaterial.Stone, spec.Trim);
            if (!detailed)
            {
                return;
            }

            mesh.Box(face, middle - 1.4f, middle + 1.4f, v + 0.3f, v + 1.72f, 0.35f, 0.55f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, middle - 0.42f, middle + 0.42f, v + 0.6f, v + 1.42f, 0.55f, 0.68f, FacadeMaterial.Gold, CityPalette.Laton);
            Vase(mesh, face.At(middle - half + 0.3f, v + 2.5f, 0.05f), 1.35f, spec.Trim);
            Vase(mesh, face.At(middle + half - 0.3f, v + 2.5f, 0.05f), 1.35f, spec.Trim);
            Vase(mesh, face.At(middle, v + 3.9f, 0f), 1.6f, spec.Trim);
        }

        /// <summary>Jarrón de piedra facetado (remates de esquina y de ático).</summary>
        private static void Vase(CityMesh mesh, Vector3 foot, float scale, Color trim)
        {
            var profile = new[]
            {
                new Vector2(0.3f, 0f), new Vector2(0.18f, 0.2f), new Vector2(0.4f, 0.52f), new Vector2(0.34f, 0.8f),
                new Vector2(0.16f, 0.92f), new Vector2(0f, 1.22f),
            };
            for (int i = 0; i < profile.Length; i++)
            {
                profile[i] *= scale;
            }

            mesh.Revolve(foot, profile, 6, FacadeMaterial.Stone, trim, true);
        }

        /// <summary>
        /// Un paño de pared con su ventana rehundida: alféizar, jambas (o contraventanas) y dintel gordos, con clave,
        /// frontón o arco encima.
        /// </summary>
        private static void WindowCell(
            CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, float a, float b, float c, float d,
            Color wall, in BuildingSpec spec, System.Random random, bool detailed, float frame, WindowCrown crown, bool shutters)
        {
            var extra = new Vector4((float)random.NextDouble(), b - a, d - c, frame);
            float middle = 0.5f * (a + b);
            const float lintel = 0.38f;
            const float shutter = 0.62f;
            if (!detailed)
            {
                mesh.Panel(face, u0, u1, v0, v1, 0f, FacadeMaterial.Wall, wall);
                mesh.Panel(face, a - 0.32f, b + 0.32f, c - 0.28f, d + lintel, 0.07f, FacadeMaterial.Stone, spec.Trim);
                if (shutters)
                {
                    mesh.Panel(face, a - 0.1f - shutter, a - 0.1f, c, d, 0.12f, FacadeMaterial.Iron, spec.Accent);
                    mesh.Panel(face, b + 0.1f, b + 0.1f + shutter, c, d, 0.12f, FacadeMaterial.Iron, spec.Accent);
                }

                mesh.Panel(face, a, b, c, d, 0.12f, FacadeMaterial.Window, spec.Wall, extra);
                if (crown > WindowCrown.Keystone)
                {
                    WindowHead(mesh, face, middle, 0.5f * (b - a) + 0.5f, d + lintel, 0.34f, crown, spec.Trim);
                }

                return;
            }

            mesh.Panel(face, u0, a, v0, v1, 0f, FacadeMaterial.Wall, wall);
            mesh.Panel(face, b, u1, v0, v1, 0f, FacadeMaterial.Wall, wall);
            mesh.Panel(face, a, b, v0, c, 0f, FacadeMaterial.Wall, wall);
            mesh.Panel(face, a, b, d, v1, 0f, FacadeMaterial.Wall, wall);
            Opening(mesh, face, a, b, c, d, WindowInset, FacadeMaterial.Stone, spec.Trim);
            mesh.Panel(face, a, b, c, d, -WindowInset, FacadeMaterial.Window, spec.Wall, extra);

            float jamb = shutters ? 0.12f : 0.32f;
            mesh.Box(face, a - 0.44f, b + 0.44f, c - 0.3f, c, 0f, 0.38f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, a - jamb, a, c, d, 0f, 0.17f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, b, b + jamb, c, d, 0f, 0.17f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, a - 0.42f, b + 0.42f, d, d + lintel, 0f, 0.27f, FacadeMaterial.Stone, spec.Trim);
            if (shutters)
            {
                Shutter(mesh, face, a - 0.12f - shutter, a - 0.12f, c + 0.03f, d - 0.03f, spec.Accent);
                Shutter(mesh, face, b + 0.12f, b + 0.12f + shutter, c + 0.03f, d - 0.03f, spec.Accent);
            }

            if (crown == WindowCrown.Plain)
            {
                return;
            }

            if (crown == WindowCrown.Keystone)
            {
                // Clave: un sillar gordo en medio del dintel.
                mesh.Box(face, middle - 0.27f, middle + 0.27f, d - 0.16f, d + 0.6f, 0f, 0.38f, FacadeMaterial.Stone, spec.Trim);
                return;
            }

            WindowHead(mesh, face, middle, 0.5f * (b - a) + 0.5f, d + lintel, 0.34f, crown, spec.Trim);
        }

        /// <summary>Contraventana: una hoja gruesa con dos tableros más oscuros.</summary>
        private static void Shutter(CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, Color color)
        {
            mesh.Box(face, u0, u1, v0, v1, 0f, 0.13f, FacadeMaterial.Iron, color);
            float split = Mathf.Lerp(v0, v1, 0.42f);
            Color dark = color * 0.78f;
            mesh.Panel(face, u0 + 0.12f, u1 - 0.12f, v0 + 0.14f, split - 0.05f, 0.165f, FacadeMaterial.Iron, dark);
            mesh.Panel(face, u0 + 0.12f, u1 - 0.12f, split + 0.09f, v1 - 0.14f, 0.165f, FacadeMaterial.Iron, dark);
        }

        /// <summary>Frontón triangular o arco rebajado de cinco lados, macizo y saliente, con el pie en <paramref name="baseV"/>.</summary>
        private static void WindowHead(CityMesh mesh, in CityFace face, float middle, float half, float baseV, float o, WindowCrown crown, Color trim)
        {
            const float rise = 0.62f;
            int segments = crown == WindowCrown.Pediment ? 2 : 5;
            Vector3 foot = face.At(middle, baseV, o);
            for (int i = 0; i < segments; i++)
            {
                float t0 = (float)i / segments, t1 = (float)(i + 1) / segments;
                Vector2 p0, p1;
                if (crown == WindowCrown.Pediment)
                {
                    p0 = i == 0 ? new Vector2(-half, 0f) : new Vector2(0f, rise);
                    p1 = i == 0 ? new Vector2(0f, rise) : new Vector2(half, 0f);
                }
                else
                {
                    p0 = new Vector2(-half * Mathf.Cos(Mathf.PI * t0), rise * Mathf.Sin(Mathf.PI * t0));
                    p1 = new Vector2(-half * Mathf.Cos(Mathf.PI * t1), rise * Mathf.Sin(Mathf.PI * t1));
                }

                Vector3 f0 = face.At(middle + p0.x, baseV + p0.y, o), f1 = face.At(middle + p1.x, baseV + p1.y, o);
                mesh.Quad(foot, f1, f0, f0, face.Normal, FacadeMaterial.Stone, trim, Vector2.zero, Vector2.one);
                Vector3 b0 = face.At(middle + p0.x, baseV + p0.y, 0f), b1 = face.At(middle + p1.x, baseV + p1.y, 0f);
                mesh.QuadFacing(f0, f1, b1, b0, face.Right * (p0.x + p1.x) + Vector3.up * (half * 0.5f + p0.y + p1.y), FacadeMaterial.Stone, trim, Vector2.zero, Vector2.one);
            }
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
            mesh.Box(face, u0, u1, v - 0.28f, v + 0.08f, 0f, depth, FacadeMaterial.Stone, trim);
            const float railHeight = 1.05f;
            float o = depth - 0.1f;
            float v0 = v + 0.08f;
            if (!detailed)
            {
                RailPanel(mesh, face.At(u0 + 0.1f, v0, o), face.At(u1 - 0.1f, v0, o), railHeight, face.Normal, iron, false);
                return;
            }

            // Ménsulas bajo el vuelo: pocas y gordas.
            int brackets = Mathf.Max(2, Mathf.RoundToInt((u1 - u0) / 2.6f) + 1);
            for (int i = 0; i < brackets; i++)
            {
                float u = Mathf.Lerp(u0 + 0.45f, u1 - 0.45f, i / (brackets - 1f));
                mesh.Box(face, u - 0.2f, u + 0.2f, v - 0.82f, v - 0.28f, 0f, depth - 0.3f, FacadeMaterial.Stone, trim);
            }

            RailPanel(mesh, face.At(u0 + 0.1f, v0, o), face.At(u1 - 0.1f, v0, o), railHeight, face.Normal, iron, false);
            RailPanel(mesh, face.At(u0 + 0.1f, v0, 0f), face.At(u0 + 0.1f, v0, o), railHeight, -face.Right, iron, false);
            RailPanel(mesh, face.At(u1 - 0.1f, v0, o), face.At(u1 - 0.1f, v0, 0f), railHeight, face.Right, iron, false);
            // Pasamanos con bulto de verdad.
            mesh.Box(face, u0 + 0.02f, u1 - 0.02f, v0 + railHeight - 0.06f, v0 + railHeight + 0.08f, o - 0.08f, o + 0.08f, FacadeMaterial.Iron, iron);
        }

        /// <summary>Jardinera colgada del pasamanos: cajón de madera y tres matas gordas de pocas caras, alguna en flor.</summary>
        private static void FlowerBox(CityMesh mesh, in CityFace face, float middle, float v, float o, System.Random random)
        {
            mesh.Box(face, middle - 0.72f, middle + 0.72f, v - 0.3f, v + 0.08f, o - 0.2f, o + 0.2f, FacadeMaterial.Iron, CityPalette.MaderaOscura);
            for (int i = 0; i < 3; i++)
            {
                float scale = 0.85f + 0.35f * (float)random.NextDouble();
                double pick = random.NextDouble();
                Color leaf = pick < 0.3 ? CityPalette.ToldoRojo : pick < 0.45 ? CityPalette.CartelAmarillo : pick < 0.75 ? CityPalette.HojaClara : CityPalette.Hoja;
                mesh.Revolve(face.At(middle + (i - 1) * 0.46f, v + 0.02f, o),
                    new[] { new Vector2(0.24f * scale, 0f), new Vector2(0.3f * scale, 0.18f * scale), new Vector2(0.16f * scale, 0.42f * scale), new Vector2(0f, 0.46f * scale) },
                    5, FacadeMaterial.Hedge, leaf, true);
            }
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

        /// <summary>Toldo: lona inclinada de <paramref name="v1"/> (en la pared) a <paramref name="v0"/> (al vuelo), con costados y faldón de ondas.</summary>
        internal static void Awning(CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, float reach, Color color, float valanceHeight)
        {
            Vector3 p0 = face.At(u0, v0, reach);
            Vector3 p1 = face.At(u1, v0, reach);
            Vector3 p2 = face.At(u1, v1, 0.06f);
            Vector3 p3 = face.At(u0, v1, 0.06f);
            var size = new Vector2(u1 - u0, 1f);
            Vector3 normal = Vector3.Cross(p3 - p0, p2 - p0).normalized;
            Color under = color * 0.8f;
            mesh.Quad(p0, p1, p2, p3, normal, FacadeMaterial.Awning, color, Vector2.zero, size);
            mesh.Quad(p1, p0, p3, p2, -normal, FacadeMaterial.Awning, under, Vector2.zero, size);

            // Costados cerrados: el toldo es un bulto, no una hoja.
            Vector3 w0 = face.At(u0, v0, 0.06f), w1 = face.At(u1, v0, 0.06f);
            var plain = new Vector4(0f, 1f, 0f, 0f);
            mesh.Quad(w0, p0, p3, p3, -face.Right, FacadeMaterial.Awning, color, Vector2.zero, Vector2.one, plain);
            mesh.Quad(p1, w1, p2, p2, face.Right, FacadeMaterial.Awning, color, Vector2.zero, Vector2.one, plain);

            Vector3 drop = Vector3.down * valanceHeight;
            var valance = new Vector4(1f, 0f, 0f, 0f); // Faldón con ondas.
            mesh.Quad(p0 + drop, p1 + drop, p1, p0, face.Normal, FacadeMaterial.Awning, color, Vector2.zero, size, valance);
            mesh.Quad(p1 + drop, p0 + drop, p0, p1, -face.Normal, FacadeMaterial.Awning, under, Vector2.zero, size, valance);
        }

        /// <summary>
        /// Un tramo de mirador: caja acristalada de 90 cm de vuelo con antepecho, montantes gordos y, en el
        /// primero y el último tramo de la columna, repisa y tejadillo.
        /// </summary>
        private static void Mirador(
            CityMesh mesh, in CityFace face, float u0, float u1, float v0, float v1, in BuildingSpec spec, System.Random random,
            bool detailed, Color iron, bool first, bool last)
        {
            const float depth = 0.9f;
            const float sill = 1.15f;
            const float head = 0.42f;
            float a = u0 + 0.36f;
            float b = u1 - 0.36f;
            Color body = spec.Shutters || spec.WindowAwnings ? spec.Accent : iron;
            mesh.Panel(face, u0, u1, v0, v1, 0f, FacadeMaterial.Wall, spec.Wall);

            var leftFace = new CityFace(face.At(a, 0f, 0f), -face.Right);
            var rightFace = new CityFace(face.At(b, 0f, depth), face.Right);
            float seed = (float)random.NextDouble();
            mesh.Panel(face, a, b, v0 + sill, v1 - head, depth, FacadeMaterial.Window, spec.Wall,
                new Vector4(seed, b - a, v1 - head - v0 - sill, LightFrame));
            mesh.Panel(leftFace, 0f, depth, v0 + sill, v1 - head, 0f, FacadeMaterial.Window, spec.Wall,
                new Vector4(seed, depth, v1 - head - v0 - sill, LightFrame));
            mesh.Panel(rightFace, 0f, depth, v0 + sill, v1 - head, 0f, FacadeMaterial.Window, spec.Wall,
                new Vector4(seed, depth, v1 - head - v0 - sill, LightFrame));

            // Antepecho y friso: cajas que rodean el vuelo.
            mesh.Box(face, a, b, v0, v0 + sill, 0f, depth, FacadeMaterial.Iron, body, first);
            mesh.Box(face, a, b, v1 - head, v1, 0f, depth, FacadeMaterial.Iron, body, false);
            if (detailed)
            {
                // Montantes en las esquinas y una moldura clara que parte el antepecho.
                mesh.Box(face, a - 0.06f, a + 0.2f, v0 + sill, v1 - head, depth - 0.2f, depth + 0.07f, FacadeMaterial.Iron, body, false);
                mesh.Box(face, b - 0.2f, b + 0.06f, v0 + sill, v1 - head, depth - 0.2f, depth + 0.07f, FacadeMaterial.Iron, body, false);
                mesh.Box(face, a - 0.1f, b + 0.1f, v0 + sill - 0.12f, v0 + sill + 0.08f, 0f, depth + 0.13f, FacadeMaterial.Stone, spec.Trim);
                float third = (b - a) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    mesh.Box(face, a + i * third + 0.16f, a + (i + 1) * third - 0.16f, v0 + 0.28f, v0 + sill - 0.28f, depth, depth + 0.08f, FacadeMaterial.Iron, body * 0.82f);
                }
            }

            if (first)
            {
                mesh.Box(face, a - 0.22f, b + 0.22f, v0 - 0.42f, v0 + 0.04f, 0f, depth + 0.22f, FacadeMaterial.Stone, spec.Trim);
                if (detailed)
                {
                    mesh.Box(face, a + 0.15f, a + 0.6f, v0 - 1.15f, v0 - 0.42f, 0f, depth - 0.2f, FacadeMaterial.Stone, spec.Trim);
                    mesh.Box(face, b - 0.6f, b - 0.15f, v0 - 1.15f, v0 - 0.42f, 0f, depth - 0.2f, FacadeMaterial.Stone, spec.Trim);
                }
            }

            if (last)
            {
                // Tejadillo a tres aguas, del color del tejado.
                mesh.Box(face, a - 0.2f, b + 0.2f, v1, v1 + 0.3f, 0f, depth + 0.2f, FacadeMaterial.Stone, spec.Trim);
                float eave = v1 + 0.3f, peak = v1 + 1.05f;
                Vector3 p0 = face.At(a - 0.2f, eave, depth + 0.2f);
                Vector3 p1 = face.At(b + 0.2f, eave, depth + 0.2f);
                Vector3 p2 = face.At(b - 0.5f, peak, 0.05f);
                Vector3 p3 = face.At(a + 0.5f, peak, 0.05f);
                mesh.Quad(p0, p1, p2, p3, FacadeMaterial.Roof, spec.RoofTint);
                mesh.Quad(face.At(a - 0.2f, eave, 0f), p0, p3, face.At(a + 0.5f, peak, 0f), FacadeMaterial.Roof, spec.RoofTint);
                mesh.Quad(p1, face.At(b + 0.2f, eave, 0f), face.At(b - 0.5f, peak, 0f), p2, FacadeMaterial.Roof, spec.RoofTint);
            }
        }

        // ---------------------------------------------------------------- Bajos comerciales

        private static void GroundFloor(
            CityMesh mesh, in CityFace face, float width, int bays, float bay, in BuildingSpec spec, System.Random random,
            bool detailed, bool main)
        {
            Color stone = Color.Lerp(spec.Base, CityPalette.Granito, 0.22f);
            const float openingTop = 3.55f;
            const float pier = 0.46f;
            int portal = main ? random.Next(bays) : -1;

            // Zócalo de granito que baja hasta el suelo aunque la calle esté en cuesta, y dintel corrido.
            mesh.Panel(face, 0f, width, -PlinthDepth, 0f, 0.1f, FacadeMaterial.Stone, CityPalette.GranitoOscuro);
            mesh.Quad(face.At(0f, 0f, 0.1f), face.At(width, 0f, 0.1f), face.At(width, 0f, -0.6f), face.At(0f, 0f, -0.6f),
                Vector3.up, FacadeMaterial.Stone, CityPalette.GranitoOscuro, Vector2.zero, Vector2.one);
            mesh.Panel(face, 0f, width, openingTop, GroundFloorHeight, 0f, FacadeMaterial.Stone, stone);
            mesh.Box(face, 0f, width, GroundFloorHeight - 0.2f, GroundFloorHeight + 0.24f, 0f, 0.5f, FacadeMaterial.Stone, spec.Trim);

            int shopStart = 0;
            int shop = 0;
            Color lastAwning = Color.clear;
            while (shopStart < bays)
            {
                if (shopStart == portal)
                {
                    Portal(mesh, face, shopStart * bay, (shopStart + 1) * bay, openingTop, stone, spec, detailed);
                    shopStart++;
                    continue;
                }

                // Cada comercio ocupa uno o dos huecos y lleva un rótulo encima.
                int length = Mathf.Min(1 + random.Next(2), bays - shopStart);
                if (portal > shopStart)
                {
                    length = Mathf.Min(length, portal - shopStart);
                }

                Shop(mesh, face, shopStart, length, bay, pier, openingTop, stone, random, detailed,
                    main && spec.FirstSign > 0 ? spec.FirstSign + shop++ : 0, ref lastAwning);
                shopStart += length;
            }
        }

        private static void Shop(
            CityMesh mesh, in CityFace face, int first, int length, float bay, float pier, float openingTop, Color stone,
            System.Random random, bool detailed, int turn, ref Color lastAwning)
        {
            int sign = random.Next(32);
            if (turn > 0)
            {
                sign = turn * 13 % 32; // A saltos de 13 pasan los 32 antes de repetir, sin ir en el orden del atlas.
            }

            float seed = (float)random.NextDouble() * 0.9f;
            int cloth = random.Next(AwningColors.Length);
            if (turn > 0 && AwningColors[cloth] == lastAwning)
            {
                cloth = (cloth + 1) % AwningColors.Length;
            }

            Color accent = lastAwning = AwningColors[cloth];
            Color shopFrame = ShopFrames[random.Next(ShopFrames.Length)];
            bool awning = random.NextDouble() < 0.6;
            const float inset = 0.42f;

            for (int i = 0; i < length; i++)
            {
                float u0 = (first + i) * bay;
                float a = u0 + pier;
                float b = u0 + bay - pier;
                mesh.Panel(face, u0, a, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
                mesh.Panel(face, b, u0 + bay, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
                var extra = new Vector4(seed, b - a, openingTop - 0.6f, 0f);
                if (detailed)
                {
                    // Sin suelo: lo cubre la franja de granito a pie de fachada (evita z-fighting).
                    Opening(mesh, face, a, b, 0f, openingTop, inset, FacadeMaterial.Stone, stone, false);
                    // Zócalo del escaparate y marco grueso pintado.
                    mesh.Box(face, a, b, 0f, 0.6f, -inset, -inset + 0.26f, FacadeMaterial.Iron, shopFrame, false, false);
                    mesh.Box(face, a, a + 0.22f, 0.6f, openingTop, -inset, -inset + 0.18f, FacadeMaterial.Iron, shopFrame, false, false);
                    mesh.Box(face, b - 0.22f, b, 0.6f, openingTop, -inset, -inset + 0.18f, FacadeMaterial.Iron, shopFrame, false, false);
                }

                mesh.Panel(face, a, b, detailed ? 0.6f : 0.3f, openingTop, detailed ? -inset : 0.03f, FacadeMaterial.Shop, shopFrame, extra);

                if (awning)
                {
                    Awning(mesh, face, a - 0.2f, b + 0.2f, 2.7f, openingTop + 0.05f, 1.6f, accent, 0.4f);
                }
            }

            // Rótulo: proporción 4:1 centrado sobre el comercio, en una caja con marco.
            const float signHeight = 0.9f;
            float signWidth = Mathf.Min(signHeight * 4f * 1.25f, length * bay - 0.6f);
            float center = (first + 0.5f * length) * bay;
            float s0 = center - 0.5f * signWidth;
            float s1 = center + 0.5f * signWidth;
            const float v0 = 3.74f;
            mesh.Box(face, s0 - 0.17f, s1 + 0.17f, v0 - 0.15f, v0 + signHeight + 0.15f, 0f, 0.3f, FacadeMaterial.Iron, shopFrame);
            SignUv(sign, out Vector2 uvMin, out Vector2 uvMax);
            mesh.Panel(face, s0, s1, v0, v0 + signHeight, 0.325f, FacadeMaterial.Sign, Color.white, uvMin, uvMax, new Vector4(seed, 0f, 0f, 0f));
        }

        private static void Portal(
            CityMesh mesh, in CityFace face, float u0, float u1, float openingTop, Color stone, in BuildingSpec spec, bool detailed)
        {
            float middle = 0.5f * (u0 + u1);
            float a = middle - 1.05f;
            float b = middle + 1.05f;
            const float depth = 0.7f;
            Color door = spec.Accent * 0.72f;
            mesh.Panel(face, u0, a, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
            mesh.Panel(face, b, u1, 0f, openingTop, 0f, FacadeMaterial.Stone, stone);
            // El suelo del portal es un peldaño de granito por encima de la franja del zócalo,
            // que está a la misma cota (y = 0) y hacía z-fighting con el suelo del hueco.
            Opening(mesh, face, a, b, 0f, openingTop, depth, FacadeMaterial.Stone, stone, false);
            mesh.Box(face, a, b, 0f, 0.1f, -depth, 0.14f, FacadeMaterial.Stone, CityPalette.Granito, false, false);
            mesh.Panel(face, a, b, 0f, 2.65f, -depth, FacadeMaterial.Iron, door);
            mesh.Panel(face, a, b, 2.65f, openingTop, -depth, FacadeMaterial.Window, spec.Wall, new Vector4(0.02f, b - a, 0.9f, LightFrame));
            if (!detailed)
            {
                return;
            }

            for (int side = 0; side < 2; side++)
            {
                float d0 = side == 0 ? a + 0.12f : middle + 0.07f;
                float d1 = side == 0 ? middle - 0.07f : b - 0.12f;
                mesh.Box(face, d0, d1, 0.22f, 1.05f, -depth, -depth + 0.12f, FacadeMaterial.Iron, spec.Accent);
                mesh.Box(face, d0, d1, 1.22f, 2.5f, -depth, -depth + 0.12f, FacadeMaterial.Iron, spec.Accent);
                float knob = side == 0 ? d1 - 0.18f : d0 + 0.04f;
                mesh.Box(face, knob, knob + 0.14f, 0.98f, 1.32f, -depth + 0.1f, -depth + 0.24f, FacadeMaterial.Gold, CityPalette.Laton);
            }

            // Jambas gruesas y guardapolvo.
            mesh.Box(face, a - 0.5f, a, 0f, openingTop, 0f, 0.32f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, b, b + 0.5f, 0f, openingTop, 0f, 0.32f, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Box(face, a - 0.75f, b + 0.75f, openingTop, openingTop + 0.5f, 0f, 0.66f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(face, middle - 0.32f, middle + 0.32f, openingTop - 0.36f, openingTop + 0.75f, 0f, 0.8f, FacadeMaterial.Stone, spec.Trim);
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
            float deck = top + CorniceRise;
            float w = spec.Width;
            float d = spec.Depth;
            Color roofTint = spec.RoofTint;

            if (spec.Roof == RoofStyle.Mansard)
            {
                const float height = 4.2f;
                const float lean = 1.7f;
                float l = spec.LeftOpen ? lean : 0f;
                float r = spec.RightOpen ? lean : 0f;
                Vector3 a = front.At(0f, deck, 0.3f), b = front.At(w, deck, 0.3f);
                Vector3 c = front.At(w, deck, -d), e = front.At(0f, deck, -d);
                Vector3 a1 = front.At(l, deck + height, -lean), b1 = front.At(w - r, deck + height, -lean);
                Vector3 c1 = front.At(w - r, deck + height, -d), e1 = front.At(l, deck + height, -d);
                mesh.Quad(a, b, b1, a1, FacadeMaterial.Roof, roofTint);
                mesh.Quad(b, c, c1, b1, FacadeMaterial.Roof, spec.RightOpen ? roofTint : roofTint * 0.9f);
                mesh.Quad(e, a, a1, e1, FacadeMaterial.Roof, spec.LeftOpen ? roofTint : roofTint * 0.9f);
                mesh.Quad(c, e, e1, c1, FacadeMaterial.Roof, roofTint);
                mesh.Quad(a1, b1, c1, e1, FacadeMaterial.Roof, roofTint * 0.8f);

                // Cumbrera gorda a lo largo del borde alto.
                var ridge = new CityFace(front.At(l, deck + height, -lean), front.Normal);
                mesh.Box(ridge, -0.1f, w - l - r + 0.1f, -0.12f, 0.32f, -0.4f, 0.2f, FacadeMaterial.Iron, Color.Lerp(roofTint, CityPalette.Zinc, 0.5f));

                int bays = Mathf.Max(1, Mathf.RoundToInt(w / BayOf(spec)));
                float bay = w / bays;
                for (int i = 0; i < bays; i++)
                {
                    float middle = (i + 0.5f) * bay;
                    if (spec.Crest && Mathf.Abs(middle - 0.5f * w) < 0.5f * Mathf.Min(10f, w * 0.42f) + 0.8f)
                    {
                        continue; // El remate tapa esa buhardilla.
                    }

                    Dormer(mesh, front, middle, deck + 0.3f, spec, random, detailed, roofTint);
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
                    float inset = 2.8f * step;
                    float width = w - 2f * inset;
                    float depth = d - 2f * inset;
                    if (width < 5f || depth < 4f)
                    {
                        break;
                    }

                    var face = new CityFace(front.At(inset, deck, -inset), front.Normal);
                    PlainBlock(mesh, face, width, depth, AtticHeight, spec, random, detailed);
                    deck += AtticHeight;
                }
            }

            if (detailed)
            {
                // Chimeneas de ladrillo con su sombrerete.
                int count = 2 + random.Next(2);
                for (int i = 0; i < count; i++)
                {
                    float u = Mathf.Lerp(3f, Mathf.Max(3.5f, w - 5f), (float)random.NextDouble());
                    float o = -Mathf.Lerp(6f, d - 4f, (float)random.NextDouble());
                    float size = 1f + 0.5f * (float)random.NextDouble();
                    var face = new CityFace(front.At(u, deck - 0.2f, o), front.Normal);
                    float h = 1.9f + (float)random.NextDouble();
                    mesh.Box(face, 0f, size * 1.8f, 0f, h, -size, 0f, FacadeMaterial.Wall, CityPalette.LadrilloOscuro);
                    mesh.Panel(new CityFace(face.At(size * 1.8f, 0f, -size), -face.Normal), 0f, size * 1.8f, 0f, h, 0f, FacadeMaterial.Wall, CityPalette.LadrilloOscuro);
                    mesh.Box(face, -0.2f, size * 1.8f + 0.2f, h, h + 0.34f, -size - 0.2f, 0.2f, FacadeMaterial.Stone, spec.Trim);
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
            Color brick = Color.Lerp(spec.Wall, CityPalette.Terracota, 0.5f);
            for (int side = 0; side < 2; side++)
            {
                bool open = side == 0 ? spec.LeftOpen : spec.RightOpen;
                if (open)
                {
                    continue;
                }

                float u0 = side == 0 ? 0.3f : spec.Width - 1.7f;
                var face = new CityFace(front.At(u0, deck - 0.6f, -3f), front.Normal);
                const float height = 2.4f;
                mesh.Box(face, 0f, 1.4f, 0f, height, -length, 0f, FacadeMaterial.Wall, brick);
                mesh.Panel(new CityFace(face.At(1.4f, 0f, -length), -face.Normal), 0f, 1.4f, 0f, height, 0f, FacadeMaterial.Wall, brick);
                mesh.Box(face, -0.15f, 1.55f, height, height + 0.3f, -length - 0.15f, 0.15f, FacadeMaterial.Stone, spec.Trim);
                int pots = Mathf.Max(2, Mathf.RoundToInt(length / 1.25f));
                for (int i = 0; i < pots; i++)
                {
                    float o = -Mathf.Lerp(0.5f, length - 0.5f, (i + 0.5f) / pots);
                    var pot = new[] { new Vector2(0.3f, 0f), new Vector2(0.24f, 0.62f), new Vector2(0.34f, 0.7f), new Vector2(0.34f, 0.88f), new Vector2(0f, 0.88f) };
                    mesh.Revolve(face.At(0.7f, height + 0.3f, o), pot, 6, FacadeMaterial.Wall, CityPalette.Terracota, true);
                }
            }
        }

        private static void Parapet(CityMesh mesh, in CityFace front, float w, float deck, Color trim, bool detailed, bool finials)
        {
            // Balaustrada de piedra: pilares, balaustres gordos y albardilla; jarrones en las esquinas.
            int posts = Mathf.Max(2, Mathf.RoundToInt(w / 5f));
            for (int i = 0; i <= posts; i++)
            {
                float u = Mathf.Lerp(0.45f, w - 0.45f, (float)i / posts);
                mesh.Box(front, u - 0.45f, u + 0.45f, deck, deck + 1.4f, -0.1f, 0.7f, FacadeMaterial.Stone, trim, false);
                bool corner = i == 0 || i == posts;
                if (detailed && (corner || (finials && i % 2 == 0)))
                {
                    Vase(mesh, front.At(u, deck + 1.4f, 0.3f), corner ? 1.6f : 1.25f, trim);
                }
            }

            mesh.Box(front, 0f, w, deck + 1.0f, deck + 1.28f, 0.02f, 0.58f, FacadeMaterial.Stone, trim, true, false);
            if (detailed)
            {
                RailPanel(mesh, front.At(0f, deck, 0.3f), front.At(w, deck, 0.3f), 1.0f, front.Normal, trim, true);
            }
        }

        private static void Dormer(
            CityMesh mesh, in CityFace front, float middle, float v, in BuildingSpec spec, System.Random random, bool detailed, Color roof)
        {
            const float half = 1.15f;
            const float height = 2.5f;
            const float o = -0.05f;
            const float window = 0.78f;
            var extra = new Vector4((float)random.NextDouble(), 2f * window, 1.85f, LightFrame);
            mesh.Box(front, middle - half, middle + half, v, v + height, -1.6f, o, FacadeMaterial.Stone, spec.Trim, false);
            mesh.Panel(front, middle - window, middle + window, v + 0.35f, v + 2.2f, o + 0.04f, FacadeMaterial.Window, spec.Wall, extra);

            // Tejadillo a dos aguas, con su grueso.
            float eave = v + height, peakV = eave + 1f;
            float lu = middle - half - 0.28f, ru = middle + half + 0.28f;
            Vector3 peak = front.At(middle, peakV, o + 0.3f), peakBack = front.At(middle, peakV, -1.7f);
            Vector3 l = front.At(lu, eave, o + 0.3f), r = front.At(ru, eave, o + 0.3f);
            mesh.Quad(l, r, peak, peak, front.Normal, FacadeMaterial.Stone, spec.Trim, Vector2.zero, Vector2.one);
            mesh.Quad(l, peak, peakBack, front.At(lu, eave, -1.7f), FacadeMaterial.Roof, roof);
            mesh.Quad(peak, r, front.At(ru, eave, -1.7f), peakBack, FacadeMaterial.Roof, roof);
            if (!detailed)
            {
                return;
            }

            mesh.Box(front, lu, ru, eave - 0.16f, eave + 0.06f, -1.6f, o + 0.34f, FacadeMaterial.Stone, spec.Trim);
            mesh.Box(front, middle - window - 0.25f, middle + window + 0.25f, v + 0.12f, v + 0.35f, o, o + 0.26f, FacadeMaterial.Stone, spec.Trim);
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
            mesh.Panel(back, 0f, width, 0f, height, 0f, FacadeMaterial.Wall, spec.Base);
            mesh.Quad(face.At(0f, height, 0f), face.At(width, height, 0f), face.At(width, height, -depth), face.At(0f, height, -depth),
                Vector3.up, FacadeMaterial.Stone, CityPalette.LosaOscura, Vector2.zero, Vector2.one);
            mesh.Box(face, -0.4f, width + 0.4f, height - 0.2f, height + 0.32f, -depth, 0.45f, FacadeMaterial.Stone, spec.Trim);
        }

        private static void WindowRow(
            CityMesh mesh, in CityFace face, float width, float height, in BuildingSpec spec, System.Random random, bool detailed)
        {
            int bays = Mathf.Max(1, Mathf.RoundToInt(width / 4.2f));
            float bay = width / bays;
            float half = Mathf.Min(0.95f, 0.3f * bay);
            for (int b = 0; b < bays; b++)
            {
                float middle = (b + 0.5f) * bay;
                WindowCell(mesh, face, b * bay, (b + 1) * bay, 0f, height, middle - half, middle + half, 0.75f, height - 0.95f,
                    spec.Base, spec, random, detailed, LightFrame, WindowCrown.Plain, false);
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
                float v0 = GroundFloorHeight + floor * FloorHeight + (floor == spec.Floors ? CorniceRise : 0f);
                for (int s = 0; s < sides; s++)
                {
                    float angle = (s + 0.5f) * Mathf.PI * 2f / sides;
                    var normal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    var right = Vector3.Cross(normal, Vector3.up);
                    var face = new CityFace(center + normal * apothem - right * half, normal);
                    WindowCell(mesh, face, 0f, 2f * half, v0, v0 + FloorHeight, half - 0.66f, half + 0.66f, v0 + 0.95f, v0 + 3.45f,
                        floor == 0 ? spec.Base : spec.Wall, spec, random, detailed, LightFrame, WindowCrown.Plain, false);
                }

                mesh.Revolve(center, new[] { new Vector2(radius, v0 - 0.34f), new Vector2(radius + 0.36f, v0 - 0.2f), new Vector2(radius + 0.36f, v0 + 0.16f), new Vector2(radius, v0 + 0.24f) },
                    sides, FacadeMaterial.Stone, spec.Trim, true);
            }

            float drum = GroundFloorHeight + floors * FloorHeight + CorniceRise;
            mesh.Revolve(center, new[] { new Vector2(radius, drum - 0.5f), new Vector2(radius + 1f, drum - 0.05f), new Vector2(radius + 1f, drum + 0.45f), new Vector2(radius, drum + 0.55f) },
                sides, FacadeMaterial.Stone, spec.Trim, true);

            // Cúpula en bulbo: sube recta, se hincha y se cierra en punta.
            float baseV = drum + 0.55f;
            var dome = new[]
            {
                new Vector2(radius * 1.02f, baseV), new Vector2(radius * 1.06f, baseV + 0.9f), new Vector2(radius * 0.98f, baseV + 2.1f),
                new Vector2(radius * 0.78f, baseV + 3.3f), new Vector2(radius * 0.48f, baseV + 4.3f), new Vector2(radius * 0.26f, baseV + 4.8f),
            };
            mesh.Revolve(center, dome, sides, FacadeMaterial.Roof, spec.RoofTint, true);
            mesh.Revolve(center, new[] { new Vector2(radius * 1.06f, baseV + 0.55f), new Vector2(radius * 1.1f, baseV + 0.62f), new Vector2(radius * 1.1f, baseV + 0.86f), new Vector2(radius * 1.06f, baseV + 0.93f) },
                sides, FacadeMaterial.Gold, CityPalette.Laton, true);

            float lantern = baseV + 4.75f;
            mesh.Revolve(center, new[] { new Vector2(0.75f, lantern), new Vector2(0.75f, lantern + 1.3f), new Vector2(1.0f, lantern + 1.45f), new Vector2(1.0f, lantern + 1.65f), new Vector2(0.5f, lantern + 2.05f), new Vector2(0.16f, lantern + 2.4f) },
                sides, FacadeMaterial.Stone, spec.Trim, true);
            mesh.Revolve(center, new[] { new Vector2(0.16f, lantern + 2.3f), new Vector2(0.36f, lantern + 2.6f), new Vector2(0.36f, lantern + 2.85f), new Vector2(0.12f, lantern + 3.1f), new Vector2(0.08f, lantern + 3.6f), new Vector2(0.24f, lantern + 3.8f), new Vector2(0f, lantern + 5f) },
                sides, FacadeMaterial.Gold, CityPalette.Laton, true);
        }

        // ---------------------------------------------------------------- Torre del reloj

        /// <summary>Lado de la planta de la torre del reloj.</summary>
        public const float ClockTowerSide = 15.3f;

        /// <summary>
        /// La torre que cierra la avenida: se ve desde toda la calle. Arriba, en vez de reloj, el tambor
        /// redondeado con la pantalla de tónica envolviéndolo (<see cref="SignDrum"/>).
        /// </summary>
        public static void ClockTower(CityMesh mesh, Vector3 baseCenter, Vector3 normal, in BuildingSpec spec, bool detailed)
        {
            var random = new System.Random(spec.Seed);
            const float side = ClockTowerSide;
            const int floors = 12;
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

                const int bays = 3;
                const float margin = 1.7f;
                float bay = (side - 2f * margin) / bays;
                for (int floor = 0; floor < floors; floor++)
                {
                    float v0 = GroundFloorHeight + floor * FloorHeight;
                    mesh.Panel(face, 0f, margin, v0, v0 + FloorHeight, 0f, FacadeMaterial.Stone, spec.Trim);
                    mesh.Panel(face, side - margin, side, v0, v0 + FloorHeight, 0f, FacadeMaterial.Stone, spec.Trim);
                    for (int b = 0; b < bays; b++)
                    {
                        float middle = margin + (b + 0.5f) * bay;
                        WindowCell(mesh, face, margin + b * bay, margin + (b + 1) * bay, v0, v0 + FloorHeight, middle - 1f, middle + 1f,
                            v0 + 0.85f, v0 + 3.4f, spec.Wall, spec, random, detailed, LightFrame, WindowCrown.Plain, false);
                    }
                }

                // Contrafuertes hasta arriba.
                for (int b = 0; b <= bays; b++)
                {
                    float u = margin + b * bay;
                    mesh.Box(face, u - 0.55f, u + 0.55f, GroundFloorHeight, shaftTop, 0f, 0.62f, FacadeMaterial.Stone, spec.Trim, false);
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
