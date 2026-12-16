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
        /// <summary>Hasta dónde llega la avenida más allá del área transitable.</summary>
        private const float EndMargin = 42f;

        private static readonly Color[] Walls =
        {
            new Color(0.93f, 0.87f, 0.76f), new Color(0.90f, 0.80f, 0.62f), new Color(0.84f, 0.62f, 0.48f),
            new Color(0.95f, 0.92f, 0.86f), new Color(0.80f, 0.52f, 0.40f), new Color(0.88f, 0.74f, 0.66f),
            new Color(0.78f, 0.78f, 0.74f), new Color(0.92f, 0.83f, 0.70f), new Color(0.72f, 0.44f, 0.34f),
            new Color(0.74f, 0.80f, 0.80f),
        };

        private static readonly Color[] Trims =
        {
            new Color(0.95f, 0.92f, 0.85f), new Color(0.88f, 0.84f, 0.76f), new Color(0.82f, 0.79f, 0.74f),
        };

        // Low poly: menos tonos tierra y más color, en el mismo orden que Walls.
        private static readonly Color[] LowPolyWalls =
        {
            new Color(0.97f, 0.86f, 0.64f), new Color(0.95f, 0.73f, 0.36f), new Color(0.90f, 0.50f, 0.36f),
            new Color(0.98f, 0.92f, 0.80f), new Color(0.80f, 0.38f, 0.29f), new Color(0.94f, 0.64f, 0.56f),
            new Color(0.56f, 0.73f, 0.70f), new Color(0.98f, 0.81f, 0.50f), new Color(0.70f, 0.33f, 0.30f),
            new Color(0.68f, 0.76f, 0.56f),
        };

        private static readonly Color[] LowPolyTrims =
        {
            new Color(1f, 0.96f, 0.88f), new Color(0.97f, 0.90f, 0.79f), new Color(0.92f, 0.87f, 0.81f),
        };

        private readonly StreetEnvironmentConfig _config;
        private readonly StreetLayout _layout;
        private readonly Transform _root;
        private readonly Material _material;
        private readonly bool _lowPoly;
        private readonly Color[] _walls;
        private readonly Color[] _trims;
        private readonly System.Random _random;
        private readonly CityMesh _builder = new CityMesh();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private int _count;
        private int _neon;

        public CityBlocks(StreetEnvironmentConfig config, StreetLayout layout, Transform root, Material material, bool lowPoly)
        {
            _lowPoly = lowPoly;
            _walls = lowPoly ? LowPolyWalls : Walls;
            _trims = lowPoly ? LowPolyTrims : Trims;
            _builder.Faceted = lowPoly;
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
            float start = walkable.xMin - EndMargin;
            float end = walkable.xMax + EndMargin;

            // Tramos entre calles laterales.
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
                spec.Wall = _walls[0];
                spec.Trim = _trims[0];
                spec.Neon = -1;
                Centered(ref spec, new Vector3(x, y, axis + side * (0.5f * gap + 0.5f * width)));
                Place(spec);
            }

            BuildingSpec middle = RandomSpec(gap, 22f);
            middle.Normal = normal;
            middle.Wall = _walls[3];
            middle.Trim = _trims[0];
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
                Wall = _walls[_random.Next(_walls.Length)],
                Trim = _trims[_random.Next(_trims.Length)],
                Pilasters = _random.NextDouble() < 0.4,
                Balconies = _random.Next(4),
                Neon = -1,
                LowPoly = _lowPoly,
            };
            if (neon)
            {
                spec.Neon = _neon++ % 4;
                spec.Roof = RoofStyle.Terrace;
            }

            return spec;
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
