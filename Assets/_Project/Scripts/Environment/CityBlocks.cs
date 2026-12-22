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
        // Fachadas de la paleta (Docs/GuiaDeEstilo.md): revocos cálidos, ladrillo y algún edificio blanco.
        private static readonly Color[] Walls =
        {
            CityPalette.Crema, CityPalette.Arena, CityPalette.Ocre, CityPalette.Terracota, CityPalette.Ladrillo,
            CityPalette.Crema, CityPalette.Arena, CityPalette.Terracota, CityPalette.Cornisa, CityPalette.Ladrillo,
        };

        // Molduras: casi siempre blanco de cornisa; a veces crema o granito.
        private static readonly Color[] Trims =
        {
            CityPalette.Cornisa, CityPalette.Cornisa, CityPalette.Crema, CityPalette.Granito,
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
                    spec.Floors = 7;
                    spec.Balconies = 3;
                    spec.Neon = -1;
                }

                Place(spec);
                x += width;
            }
        }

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
            closing.Floors = 8;
            closing.Neon = -1;
            float z = start + sign * 2f * length;
            Centered(ref closing, new Vector3(x, Baseline(x - 17f, x + 17f, z, z), z));
            Place(closing);
        }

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
                spec.Floors = 8;
                spec.Roof = RoofStyle.Mansard;
                spec.Balconies = 3;
                spec.Pilasters = true;
                spec.Wall = Walls[0];
                spec.Trim = Trims[0];
                spec.Neon = -1;
                Centered(ref spec, new Vector3(x, y, axis + side * (0.5f * gap + 0.5f * width)));
                Place(spec);
            }

            BuildingSpec middle = RandomSpec(gap, 22f);
            middle.Normal = normal;
            middle.Wall = Walls[3];
            middle.Trim = Trims[0];
            middle.Pilasters = true;
            if (clock)
            {
                var center = new Vector3(x, y, axis) - normal * 3f;
                Place(middle, "Torre del Reloj", (mesh, detailed) => BuildingGenerator.ClockTower(mesh, center, normal, middle, detailed));
                return;
            }

            middle.Floors = 12;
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
                Floors = 5 + _random.Next(4),
                Seed = _random.Next(),
                Roof = roof < 5 ? RoofStyle.Mansard : roof < 8 ? RoofStyle.Terrace : RoofStyle.Stepped,
                Wall = Walls[_random.Next(Walls.Length)],
                Trim = Trims[_random.Next(Trims.Length)],
                Pilasters = _random.NextDouble() < 0.4,
                Balconies = _random.Next(4),
                Neon = -1,
            };

            // Lo nuevo del estilo sale de la semilla del edificio: la ciudad conserva sus medidas.
            var style = new System.Random(spec.Seed ^ 0x5A17);
            spec.Miradores = style.NextDouble() < 0.45 ? 1 + style.Next(2) : 0;
            spec.Crest = style.NextDouble() < 0.35;
            if (spec.Trim == spec.Wall || spec.Trim == CityPalette.Crema && spec.Wall == CityPalette.Cornisa)
            {
                spec.Trim = CityPalette.Granito; // Fachada blanca: molduras de granito para que se lean.
            }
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

        // ---------------------------------------------------------------- Campos Elíseos

        /// <summary>Radio de la fachada de la plaza de la Estrella (desde el centro del Arco).</summary>
        private const float EtoileRadius = 66f;

        /// <summary>Ángulo (desde el eje de la avenida, hacia -X) donde empieza la primera casa de la plaza.</summary>
        private const float EtoileFirst = 62f;

        // Piedra de París: crema, blanco de cornisa y algo de arena; molduras claras.
        private static readonly Color[] ParisWalls =
        {
            CityPalette.Crema, CityPalette.Cornisa, CityPalette.Crema, CityPalette.Arena, CityPalette.Cornisa,
            Color.Lerp(CityPalette.Crema, CityPalette.Arena, 0.5f),
        };

        /// <summary>Inmueble haussmanniano: misma altura de cornisa en toda la avenida, balcones corridos y mansarda.</summary>
        private void Parisian(ref BuildingSpec spec, System.Random style)
        {
            spec.Haussmann = true;
            spec.Floors = style.NextDouble() < 0.8 ? 6 : 5;
            spec.Roof = RoofStyle.Mansard;
            spec.Balconies = 3;
            spec.Miradores = 0;
            spec.Pilasters = style.NextDouble() < 0.12;
            spec.Crest = style.NextDouble() < 0.22;
            spec.Neon = -1;
            spec.Wall = ParisWalls[style.Next(ParisWalls.Length)];
            spec.Trim = spec.Wall == CityPalette.Cornisa ? CityPalette.Crema : CityPalette.Cornisa;
        }

        /// <summary>
        /// La plaza de la Estrella: casas iguales en corro alrededor del Arco, mirándolo, con huecos para las avenidas
        /// que salen de ella. Detrás del Arco queda abierta (por ahí se pone el sol).
        /// </summary>
        private void Etoile()
        {
            Vector3 center = new Vector3(ParisPlan.ArcX(_layout.Street), 0f, _layout.AxisZ);
            const float step = 20f;
            const float span = 17.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                for (float angle = EtoileFirst + 0.5f * span; angle < 152f; angle += step)
                {
                    float radians = angle * Mathf.Deg2Rad;
                    // Ángulo medido desde -X: 0 mira a la avenida; el lado decide si va al norte o al sur.
                    var outward = new Vector3(-Mathf.Cos(radians), 0f, side * Mathf.Sin(radians));
                    Vector3 front = center + outward * EtoileRadius;
                    float width = 2f * EtoileRadius * Mathf.Sin(0.5f * span * Mathf.Deg2Rad);
                    BuildingSpec spec = RandomSpec(width, 18f);
                    spec.Normal = -outward;
                    spec.Floors = 6;
                    spec.Wall = CityPalette.Crema;
                    spec.Trim = CityPalette.Cornisa;
                    spec.Crest = false;
                    spec.Pilasters = true; // Los «hôtels des Maréchaux»: todos iguales, con pilastras.
                    front.y = Baseline(front.x - 3f, front.x + 3f, front.z - 3f, front.z + 3f);
                    Centered(ref spec, front);
                    Place(spec);
                }
            }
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
            _builder.AutoBevel = detailed ? 0.1f : 0f; // De lejos el bisel no se ve: sin él, la mitad de caras.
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
