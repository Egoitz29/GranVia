using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Environment
{
    /// <summary>
    /// Reparte los edificios: dos hileras a lo largo de la avenida, las esquinas con torreón en las calles
    /// laterales, las casas que cierran esas calles y los dos fondos de la avenida (al este, la torre del
    /// reloj). Siempre sale la misma ciudad para la misma semilla.
    /// </summary>
    public sealed class CityBlocks
    {
        /// <summary>
        /// Los bloques de color de un edificio, pensados como la ropa de un peatón: paño, bajos con la primera planta,
        /// contraventanas y toldos, y tejado. Todos de la paleta (Docs/GuiaDeEstilo.md).
        /// </summary>
        private readonly struct Scheme
        {
            public readonly Color Wall, Base, Accent, Roof;

            public Scheme(Color wall, Color bottom, Color accent, Color roof)
            {
                Wall = wall;
                Base = bottom;
                Accent = accent;
                Roof = roof;
            }
        }

        private static readonly Scheme[] Schemes =
        {
            new Scheme(CityPalette.Crema, CityPalette.Terracota, CityPalette.ToldoVerde, CityPalette.Pizarra),
            new Scheme(CityPalette.Mostaza, CityPalette.Crema, CityPalette.VerdeForja, CityPalette.LadrilloOscuro),
            new Scheme(CityPalette.Salmon, CityPalette.Ladrillo, CityPalette.CartelAzul, CityPalette.Pizarra),
            new Scheme(CityPalette.Terracota, CityPalette.Arena, CityPalette.ToldoVerde, CityPalette.Zinc),
            new Scheme(CityPalette.Ladrillo, CityPalette.LadrilloOscuro, CityPalette.ToldoCrudo, CityPalette.Pizarra),
            new Scheme(CityPalette.Salvia, CityPalette.Crema, CityPalette.MaderaOscura, CityPalette.LadrilloOscuro),
            new Scheme(CityPalette.Arena, CityPalette.Ladrillo, CityPalette.CartelAzul, CityPalette.Zinc),
            new Scheme(CityPalette.Niebla, CityPalette.Cornisa, CityPalette.Ladrillo, CityPalette.Pizarra),
            new Scheme(CityPalette.Cornisa, CityPalette.Ocre, CityPalette.ToldoRojo, CityPalette.LadrilloOscuro),
            new Scheme(CityPalette.Ocre, CityPalette.LadrilloOscuro, CityPalette.VerdeForja, CityPalette.Zinc),
        };

        private readonly StreetEnvironmentConfig _config;
        private readonly StreetLayout _layout;
        private readonly Transform _root;
        private readonly Material _material;
        private readonly System.Random _random;
        private readonly CityMesh _builder = new CityMesh();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private int _count;
        private int _neon;
        private int _scheme = -1;
        private int _parisScheme = -1;

        public CityBlocks(StreetEnvironmentConfig config, StreetLayout layout, Transform root, Material material)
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
            float start = _layout.Street.xMin - StreetLayout.EndLength;
            float end = _layout.Street.xMax + StreetLayout.EndLength;
            bool paris = _layout.Theme == StreetTheme.CamposEliseos;
            if (paris)
            {
                // Las casas empiezan donde acaban los jardines y terminan al abrirse la plaza de la Estrella.
                start = ParisPlan.GardenEnd(_layout.Street);
                end = ParisPlan.ArcX(_layout.Street) - EtoileRadius * Mathf.Cos(EtoileFirst * Mathf.Deg2Rad);
            }


            // Tramos entre calles laterales.
            float cursor = start;
            for (int i = 0; i <= _layout.SideStreets.Count; i++)
            {
                bool last = i == _layout.SideStreets.Count;
                float stop = last ? end : _layout.SideStreets[i] - _layout.SideHalfWidth;
                Row(cursor, stop, north, Vector3.back, i > 0 || paris, !last || paris);
                Row(cursor, stop, south, Vector3.forward, i > 0 || paris, !last || paris);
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

            if (paris)
            {
                Etoile();
                ParkFronts(start);
                return _meshes;
            }

            StreetEnd(end, Vector3.left, true);
            StreetEnd(start, Vector3.right, false);
            return _meshes;
        }

        private void Row(float from, float to, float z, Vector3 normal, bool openStart, bool openEnd)
        {
            // Reparte el tramo en edificios de ancho variado que lo llenan justo.
            var widths = new List<float>();
            float total = 0f;
            float length = to - from;
            while (total < length)
            {
                float width = Mathf.Lerp(17f, 31f, (float)_random.NextDouble());
                widths.Add(width);
                total += width;
            }

            float scale = length / total;
            float x = from;
            bool madrid = _layout.Theme == StreetTheme.GranVia;
            int sign = normal.z < 0f ? 1 : 17; // Las dos aceras, a media vuelta de los 32 rótulos.
            for (int i = 0; i < widths.Count; i++)
            {
                float width = widths[i] * scale;
                bool first = i == 0 && openStart;
                bool last = i == widths.Count - 1 && openEnd;
                BuildingSpec spec = RandomSpec(width, _config.BuildingDepth);
                spec.Normal = normal;
                bool facesSouth = normal.z < 0f; // La hilera norte tiene su izquierda en las x bajas.
                float leftX = facesSouth ? x : x + width;
                spec.Origin = new Vector3(leftX, Baseline(x, x + width, z, z), z);
                spec.LeftOpen = facesSouth ? first : last;
                spec.RightOpen = facesSouth ? last : first;
                spec.CornerTower = first || last;
                if (spec.CornerTower)
                {
                    spec.Roof = RoofStyle.Mansard;
                    spec.Floors = 6;
                    spec.Balconies = 3;
                    spec.Neon = -1;
                }

                if (madrid)
                {
                    spec.FirstSign = sign;
                    sign += MaxShops;
                }

                Place(spec);
                x += width;
            }
        }

        /// <summary>Comercios que caben como mucho en una casa de la hilera (seis huecos y uno es el portal).</summary>
        private const int MaxShops = 5;

        private void SideStreet(float x, float facadeZ, float sign)
        {
            float start = facadeZ + sign * _config.BuildingDepth;
            float half = _layout.SideHalfWidth;
            const float length = 17f;
            for (int i = 0; i < 2; i++)
            {
                float z0 = start + sign * i * length;
                float z1 = z0 + sign * length;
                for (int side = -1; side <= 1; side += 2)
                {
                    BuildingSpec spec = RandomSpec(length, 14f);
                    spec.Normal = new Vector3(-side, 0f, 0f);
                    spec.Neon = -1;
                    Centered(ref spec, new Vector3(x + side * half, Baseline(x, x, z0, z1), 0.5f * (z0 + z1)));
                    Place(spec);
                }
            }

            BuildingSpec closing = RandomSpec(34f, 14f);
            closing.Normal = new Vector3(0f, 0f, -sign);
            closing.Floors = 6;
            closing.Neon = -1;
            float z = start + sign * 2f * length;
            Centered(ref closing, new Vector3(x, Baseline(x - 17f, x + 17f, z, z), z));
            Place(closing);
        }

        /// <summary>Lo que se mete en la calle la torre del reloj, y su ancho: la gente la rodea (StreetDresser).</summary>
        public const float ClockTowerReach = 0.5f * ClockTowerWidth - ClockTowerSetback, ClockTowerWidth = BuildingGenerator.ClockTowerSide;
        private const float ClockTowerSetback = 3f;

        private void StreetEnd(float x, Vector3 normal, bool clock)
        {
            float axis = _layout.AxisZ;
            float half = 0.5f * _layout.Walkable.height + _config.BuildingSetback + 2f;
            float y = Baseline(x, x, axis - half, axis + half);
            const float gap = 14f;
            float width = half - 0.5f * gap;
            for (int side = -1; side <= 1; side += 2)
            {
                BuildingSpec spec = RandomSpec(width, 22f);
                spec.Normal = normal;
                spec.Floors = 6;
                spec.Roof = RoofStyle.Mansard;
                spec.Balconies = 3;
                spec.Pilasters = true;
                spec.Shutters = false;
                Dress(ref spec, Schemes[0]);
                spec.Neon = -1;
                Centered(ref spec, new Vector3(x, y, axis + side * (0.5f * gap + 0.5f * width)));
                Place(spec);
            }

            BuildingSpec middle = RandomSpec(gap, 22f);
            middle.Normal = normal;
            middle.Shutters = false;
            Dress(ref middle, Schemes[3]);
            middle.Pilasters = true;
            if (clock)
            {
                var center = new Vector3(x, y, axis) - normal * ClockTowerSetback;
                Place(middle, "Torre del Reloj", (mesh, detailed) => BuildingGenerator.ClockTower(mesh, center, normal, middle, detailed));
                return;
            }

            middle.Floors = 9;
            middle.Roof = RoofStyle.Terrace;
            middle.Neon = 0;
            Centered(ref middle, new Vector3(x, y, axis));
            Place(middle);
        }

        private BuildingSpec RandomSpec(float width, float depth)
        {
            int roof = _random.Next(10);
            bool neon = width > 18f && _random.NextDouble() < 0.2;
            var spec = new BuildingSpec
            {
                Width = width,
                Depth = depth,
                Floors = FloorCounts[_random.Next(FloorCounts.Length)],
                Seed = _random.Next(),
                Roof = roof < 5 ? RoofStyle.Mansard : roof < 8 ? RoofStyle.Terrace : RoofStyle.Stepped,
                Pilasters = _random.NextDouble() < 0.4,
                Balconies = _random.Next(4),
                Neon = -1,
            };

            // Lo nuevo del estilo sale de la semilla del edificio: la ciudad conserva sus medidas.
            var style = new System.Random(spec.Seed ^ 0x5A17);
            spec.Miradores = style.NextDouble() < 0.45 ? 1 + style.Next(2) : 0;
            spec.Crest = style.NextDouble() < 0.35;
            double windows = style.NextDouble();
            spec.Shutters = !spec.Pilasters && windows < 0.55;
            spec.WindowAwnings = !spec.Shutters && windows < 0.85;
            spec.Crown = (WindowCrown)style.Next(4);

            // Dos vecinos nunca van vestidos igual.
            int scheme = style.Next(Schemes.Length - 1);
            _scheme = scheme >= _scheme && _scheme >= 0 ? scheme + 1 : scheme;
            Dress(ref spec, Schemes[_scheme]);
            if (neon)
            {
                spec.Neon = _neon++ % 4;
                spec.Roof = RoofStyle.Terrace;
            }

            if (_layout.Theme == StreetTheme.CamposEliseos)
            {
                Parisian(ref spec, style);
            }

            return spec;
        }

        /// <summary>Alturas en plantas de 4,5 m: de 23 a 32 m de cornisa.</summary>
        private static readonly int[] FloorCounts = { 4, 5, 5, 6 };

        private static void Dress(ref BuildingSpec spec, in Scheme scheme)
        {
            spec.Wall = scheme.Wall;
            spec.Base = scheme.Base;
            spec.Accent = scheme.Accent;
            spec.RoofTint = scheme.Roof;
            // Molduras claras con una gota del color del paño: casan con él y no son todas el mismo blanco.
            spec.Trim = scheme.Wall == CityPalette.Cornisa ? CityPalette.Crema : Color.Lerp(CityPalette.Cornisa, scheme.Wall, 0.2f);
        }

        // ---------------------------------------------------------------- Campos Elíseos

        /// <summary>Radio de la fachada de la plaza de la Estrella (desde el centro del Arco).</summary>
        private const float EtoileRadius = 66f;

        /// <summary>Ángulo (desde el eje de la avenida, hacia -X) donde empieza la primera casa de la plaza.</summary>
        private const float EtoileFirst = 62f;

        // París: piedra clara toda la avenida; el color lo ponen los bajos, las contraventanas y los toldos.
        private static readonly Scheme[] ParisSchemes =
        {
            new Scheme(CityPalette.Crema, CityPalette.Arena, CityPalette.Niebla, CityPalette.Zinc),
            new Scheme(CityPalette.Cornisa, Color.Lerp(CityPalette.Crema, CityPalette.Arena, 0.6f), CityPalette.Salvia, CityPalette.Pizarra),
            new Scheme(Color.Lerp(CityPalette.Crema, CityPalette.Mostaza, 0.2f), Color.Lerp(CityPalette.Arena, CityPalette.Ocre, 0.4f), CityPalette.VerdeForja, CityPalette.Zinc),
            new Scheme(CityPalette.Arena, Color.Lerp(CityPalette.Arena, CityPalette.Terracota, 0.45f), CityPalette.ToldoCrudo, CityPalette.Pizarra),
            new Scheme(Color.Lerp(CityPalette.Crema, CityPalette.Salmon, 0.35f), CityPalette.Arena, CityPalette.CartelAzul, CityPalette.Zinc),
        };

        /// <summary>Inmueble haussmanniano: misma altura de cornisa en toda la avenida, balcones corridos y mansarda.</summary>
        private void Parisian(ref BuildingSpec spec, System.Random style)
        {
            spec.Haussmann = true;
            spec.Floors = style.NextDouble() < 0.8 ? 5 : 4;
            spec.Roof = RoofStyle.Mansard;
            spec.Balconies = 3;
            spec.Miradores = 0;
            spec.Pilasters = style.NextDouble() < 0.12;
            spec.Crest = style.NextDouble() < 0.22;
            spec.Neon = -1;
            spec.Shutters = !spec.Pilasters && style.NextDouble() < 0.7;
            spec.WindowAwnings = false;
            // Como en la Gran Vía: dos vecinos nunca van vestidos igual.
            int scheme = style.Next(ParisSchemes.Length - 1);
            _parisScheme = scheme >= _parisScheme && _parisScheme >= 0 ? scheme + 1 : scheme;
            Dress(ref spec, ParisSchemes[_parisScheme]);
        }

        /// <summary>
        /// La plaza de la Estrella: casas iguales en corro alrededor del Arco, mirándolo, una pegada a otra. Cierran la
        /// avenida por completo; el sol se pone por encima de sus tejados.
        /// </summary>
        private void Etoile()
        {
            Vector3 center = new Vector3(ParisPlan.ArcX(_layout.Street), 0f, _layout.AxisZ);
            const int houses = 13; // Impar: una queda justo detrás del Arco, en el eje.
            const float span = (360f - 2f * EtoileFirst) / houses;
            float width = 2f * EtoileRadius * Mathf.Sin(0.5f * span * Mathf.Deg2Rad);
            float apothem = EtoileRadius * Mathf.Cos(0.5f * span * Mathf.Deg2Rad); // Las esquinas, sobre el círculo: se tocan.
            for (int i = 0; i < houses; i++)
            {
                // Ángulo medido desde -X: 0 mira a la avenida y 180 queda detrás del Arco.
                float radians = (EtoileFirst + (i + 0.5f) * span) * Mathf.Deg2Rad;
                var outward = new Vector3(-Mathf.Cos(radians), 0f, Mathf.Sin(radians));
                Vector3 front = center + outward * apothem;
                BuildingSpec spec = RandomSpec(width, 18f);
                spec.Normal = -outward;
                spec.Floors = 5;
                Dress(ref spec, ParisSchemes[i % 2]); // Dos vestidos alternos: vecinas distintas en un corro uniforme.
                spec.Shutters = false;
                spec.Crest = false;
                spec.Pilasters = true; // Los «hôtels des Maréchaux»: todos de la misma forma, con pilastras.
                front.y = Baseline(front.x - 3f, front.x + 3f, front.z - 3f, front.z + 3f);
                Centered(ref spec, front);
                Place(spec);
            }
        }

        /// <summary>
        /// Las casas que rodean los jardines: a los lados de la avenida la ciudad sigue hasta las manzanas que cierran
        /// el parque por el norte y por el sur, y por encima asoman las de la calle de detrás. Desde la torre se ve una
        /// ciudad entera, no los cantos de las dos hileras de la avenida.
        /// </summary>
        private void ParkFronts(float gardenEnd)
        {
            const float behind = 34f; // De una línea de fachadas a la de la calle de detrás.
            float west = ParisPlan.WestEnd(_layout.Street);
            float avenue = 0.5f * _layout.Walkable.height + _config.BuildingSetback + _config.BuildingDepth;
            for (int side = -1; side <= 1; side += 2)
            {
                float inner = _layout.AxisZ + side * avenue;
                float outer = _layout.AxisZ + side * ParisPlan.ParkHalfWidth;
                var toPark = new Vector3(0f, 0f, -side);

                BackgroundRow(new Vector2(gardenEnd, inner), new Vector2(gardenEnd, outer), Vector3.left, false);
                BackgroundRow(new Vector2(west, outer), new Vector2(gardenEnd, outer), toPark, false);

                BackgroundRow(new Vector2(gardenEnd + behind, inner), new Vector2(gardenEnd + behind, outer + side * behind), Vector3.left, true);
                BackgroundRow(new Vector2(west, outer + side * behind), new Vector2(gardenEnd + behind, outer + side * behind), toPark, true);
            }
        }

        /// <summary>
        /// Hilera de fondo entre dos puntos (x, z), a donde no llega nadie: solo la malla de lejos. Las de detrás son más
        /// altas y desiguales, para que asomen los tejados, y no dan sombra.
        /// </summary>
        private void BackgroundRow(Vector2 from, Vector2 to, Vector3 normal, bool behind)
        {
            float length = Vector2.Distance(from, to);
            int count = Mathf.Max(1, Mathf.RoundToInt(length / 25f));
            for (int i = 0; i < count; i++)
            {
                Vector2 middle = Vector2.Lerp(from, to, (i + 0.5f) / count);
                BuildingSpec spec = RandomSpec(length / count, _config.BuildingDepth);
                spec.Normal = normal;
                if (behind)
                {
                    spec.Floors = 7 + _random.Next(3);
                }

                Centered(ref spec, new Vector3(middle.x, Baseline(middle.x - 3f, middle.x + 3f, middle.y, middle.y), middle.y));
                PlaceFar(spec, behind ? ShadowCastingMode.Off : ShadowCastingMode.On);
            }
        }

        private void PlaceFar(BuildingSpec spec, ShadowCastingMode shadows)
        {
            var building = new GameObject($"Edificio de fondo {_count++}");
            building.transform.SetParent(_root, false);
            building.transform.position = Vector3.zero;
            AddLevel(building.transform, "Lejos", (mesh, detailed) => BuildingGenerator.Build(mesh, spec, detailed), false).shadowCastingMode = shadows;
            building.isStatic = true;
        }

        private static void Centered(ref BuildingSpec spec, Vector3 frontCenter)
        {
            spec.Origin = frontCenter - Vector3.Cross(spec.Normal, Vector3.up) * (0.5f * spec.Width);
        }

        /// <summary>Cota del portal: la más alta de la acera que toca (el zócalo baja hasta el resto).</summary>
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

        private void Place(BuildingSpec spec)
        {
            Place(spec, "Edificio", (mesh, detailed) => BuildingGenerator.Build(mesh, spec, detailed));
        }

        private void Place(BuildingSpec spec, string name, System.Action<CityMesh, bool> build)
        {
            var building = new GameObject($"{name} {_count++}");
            building.transform.SetParent(_root, false);
            building.transform.position = Vector3.zero;
            var near = AddLevel(building.transform, "Cerca", build, true);
            var far = AddLevel(building.transform, "Lejos", build, false);
            var group = building.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.24f, new Renderer[] { near }), new LOD(0.001f, new Renderer[] { far }) });
            group.RecalculateBounds();
            building.isStatic = true;
        }

        private MeshRenderer AddLevel(Transform parent, string name, System.Action<CityMesh, bool> build, bool detailed)
        {
            _builder.Clear();
            _builder.AutoBevel = detailed ? 0.14f : 0f; // De lejos el bisel no se ve: sin él, la mitad de caras.
            _builder.Wonk = 0.06f; // Los dos niveles se tuercen igual: no hay salto al cambiar de uno a otro.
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
