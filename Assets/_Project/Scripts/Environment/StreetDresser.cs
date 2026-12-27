using System.Collections.Generic;
using GranVia.Core;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Viste la avenida: arbolado y farolas en el paseo y en las aceras, bancos, terrazas, quioscos,
    /// marquesinas, bocas de metro, la fuente de la plaza y el monumento ecuestre. El reparto es siempre
    /// el mismo para la misma semilla. Apunta lo que ocupa cada pieza para que la gente lo rodee.
    /// </summary>
    public sealed partial class StreetDresser
    {
        private const float TreeLine = 8.1f;
        private const float SidewalkLine = 31.9f;

        private readonly StreetKit _kit;
        private readonly StreetLayout _layout;
        private readonly Transform _root;
        private readonly System.Random _random;
        private readonly System.Random _placeRandom; // Aparte, para que los sitios de la gente no muevan el mobiliario.
        private readonly List<Vector3> _obstacles = new List<Vector3>(); // Sitio reservado: x, z, radio.
        private readonly List<WalkableObstacle> _shapes = new List<WalkableObstacle>();
        private readonly List<Vector3> _lamps = new List<Vector3>();
        private readonly List<Vector3> _trees = new List<Vector3>();
        private readonly List<Collider> _colliders = new List<Collider>();
        private readonly CityPieces _pieces;

        public StreetDresser(StreetKit kit, StreetLayout layout, Transform root, int seed, CityPieces pieces = null)
        {
            _pieces = pieces;
            _kit = kit;
            _layout = layout;
            _root = root;
            _random = new System.Random(seed * 31 + 5);
            _placeRandom = new System.Random(seed * 31 + 6);
            Places = new StreetPlaces(layout);
        }

        /// <summary>Sitios que usa la gente: asientos, corrillos, escaparates.</summary>
        public StreetPlaces Places { get; }

        /// <summary>Lo que ocupa cada pieza en el suelo, con su forma: es lo que rodea la gente.</summary>
        public IReadOnlyList<WalkableObstacle> Obstacles => _shapes;

        /// <summary>Pie de cada farola.</summary>
        public IReadOnlyList<Vector3> Lamps => _lamps;

        /// <summary>Pie de cada árbol.</summary>
        public IReadOnlyList<Vector3> Trees => _trees;

        /// <summary>Centro de la fuente, a ras de suelo.</summary>
        public Vector3 FountainPosition
        {
            get => _fountain;
            private set
            {
                _fountain = value;
                HasFountain = true;
            }
        }

        /// <summary>¿Hay fuente? (En Times Square no.)</summary>
        public bool HasFountain { get; private set; }

        private Vector3 _fountain;

        /// <summary>Sitios con nombre, para los encargos de la Lista.</summary>
        public List<(string name, Vector3 position)> Spots { get; } = new List<(string, Vector3)>();

        /// <summary>Vapor: dónde está cada carrito de café.</summary>
        public List<Vector3> Carts { get; } = new List<Vector3>();

        public void Dress()
        {
            if (_layout.Theme == StreetTheme.CamposEliseos)
            {
                DressParis();
                Sightseeing();
                Gatherings();
                return;
            }

            if (_layout.Theme == StreetTheme.TimesSquare)
            {
                DressTimesSquare();
                Sightseeing();
                Gatherings();
                return;
            }

            ClosingTower(CityBlocks.ClockTowerReach, CityBlocks.ClockTowerWidth);
            Monuments();
            Landmarks();
            Promenade();
            Sidewalks();
            Ends();
            Sightseeing();
            Gatherings();
        }

        public void EnableColliders()
        {
            // Los de la forma de cada pieza (StreetArtPreparer) solo paran disparos: no chocan con nada.
            if (ShotLayer >= 0)
            {
                for (int layer = 0; layer < 32; layer++)
                {
                    Physics.IgnoreLayerCollision(ShotLayer, layer, true);
                }
            }

            foreach (Collider collider in _colliders)
            {
                collider.enabled = true;
            }
        }

        // ---------------------------------------------------------------- Piezas únicas

        private void Monuments()
        {
            Rect walkable = _layout.Street;
            float plazaX = walkable.xMin + 0.84f * walkable.width;
            GameObject fountain = Place(_kit.fountain, plazaX, 0f, 0f);
            if (fountain != null)
            {
                FountainPosition = fountain.transform.position;
                Occupy(plazaX, 0f, 6.5f);
                Spots.Add(("La fuente de la plaza", FountainPosition));
            }

            // En el paseo central, entre las dos filas de árboles (no en la calzada) y lejos de los pasos de cebra.
            float mound = walkable.xMin + 0.15f * walkable.width;
            if (StreetLayout.CrossingDistance(mound) < 8f)
            {
                mound += 12f;
            }

            if (Place(_kit.horseMonument, mound, 0f, 90f) != null)
            {
                Occupy(mound, 0f, 2.9f);
                Spot("El monumento al jinete", mound, 0f);
            }

            // Un cerco de macetas y bancos alrededor de la fuente.
            for (int i = 0; i < 12; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI / 6f;
                if (Mathf.Abs(Mathf.Cos(angle)) < 0.4f)
                {
                    continue; // Por los lados se pasa: ahí la calzada queda cerca.
                }

                float x = plazaX + Mathf.Cos(angle) * 14f;
                float z = Mathf.Sin(angle) * 9.2f;
                float yaw = Mathf.Atan2(-Mathf.Cos(angle), -Mathf.Sin(angle)) * Mathf.Rad2Deg;
                if (i % 2 == 0)
                {
                    Bench(x, z, yaw);
                }
                else
                {
                    Planter(x, z, yaw, 0.7f);
                }
            }
        }

        private void Landmarks()
        {
            // Quioscos en el paseo, marquesinas junto al bordillo y bocas de metro en la acera.
            foreach (float x in new[] { -305f, -118f, 92f, 350f })
            {
                if (Free(x, 0f, 3f) && Place(_kit.kiosk, x, 0f, 90f) != null)
                {
                    Occupy(x, 0f, 1.9f);
                    Spot("El quiosco de prensa", x, 0f);
                }
            }

            foreach (float x in new[] { -342f, -60f, 205f })
            {
                if (Free(x, 2.5f, 2.5f) && Place(_kit.coffeeCart, x, 2.5f, Range(150f, 210f)) != null)
                {
                    Occupy(x, 2.5f, 1.5f);
                    Spot("El carrito del café", x, 2.5f);
                    Carts.Add(new Vector3(x, _layout.GroundHeight(x, _layout.AxisZ + 2.5f), _layout.AxisZ + 2.5f));
                }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float x in new[] { -235f, -85f, 235f })
                {
                    float shifted = x + side * 12f;
                    float z = side * 33.2f;
                    GameObject stop = Place(_kit.busStop, shifted, z, side > 0 ? 180f : 0f); // El lado abierto, a la calzada.
                    if (stop != null)
                    {
                        Spot("La parada del autobús", shifted, z);
                        Places.BusStop(stop.transform.position, side > 0 ? 180f : 0f);
                        BusStopFootprint(shifted, z);

                        Seating(stop.transform.position, side > 0 ? 180f : 0f, -0.32f, new Vector2(2.6f, 0.4f));
                    }
                }

                float metroX = side > 0 ? -200f : 112f;
                float metroZ = side * 36.5f;
                if (Place(_kit.metroEntrance, metroX, metroZ, 90f) != null)
                {
                    Spot("La boca del metro", metroX, metroZ);
                    MetroFootprint(metroX, metroZ);
                }
            }
        }

        // ---------------------------------------------------------------- Hileras

        private void Promenade()
        {
            Rect walkable = _layout.Street;
            int index = 0;
            for (float x = walkable.xMin + 6f; x < walkable.xMax - 4f; x += 6.5f, index++)
            {
                if (StreetLayout.CrossingDistance(x) < 5f || InPlaza(x))
                {
                    continue;
                }

                for (int side = -1; side <= 1; side += 2)
                {
                    float z = side * TreeLine;
                    switch (index % 4)
                    {
                        case 0:
                        case 2:
                            Tree(x, z, 1f);
                            break;
                        case 1:
                            Lamp(x, z);
                            break;
                        default:
                            Bench(x, side * 6.7f, side > 0 ? 180f : 0f);
                            if (index % 8 == 3)
                            {
                                Single(_kit.litterBin, x + 2f, z, 0f, 0.32f);
                            }
                            else
                            {
                                Planter(x - 2.1f, z, 0f, 0.6f);
                            }

                            break;
                    }
                }
            }
        }

        private void Sidewalks()
        {
            Rect walkable = _layout.Street;
            for (int side = -1; side <= 1; side += 2)
            {
                int index = 0;
                for (float x = walkable.xMin + 9f; x < walkable.xMax - 4f; x += 7.5f, index++)
                {
                    if (_layout.SideStreetDistance(x) < 11f || StreetLayout.CrossingDistance(x) < 5f)
                    {
                        continue;
                    }

                    float z = side * SidewalkLine;
                    if (index % 2 == 0)
                    {
                        Tree(x, z, 0.85f);
                    }
                    else if (index % 4 == 1)
                    {
                        Lamp(x, z);
                    }
                    else if (_random.NextDouble() < 0.4)
                    {
                        UtilityBox(x, z, side > 0 ? 0f : 180f);
                    }
                    else
                    {
                        Single(_kit.litterBin, x, z, 0f, 0.32f);
                    }
                }

                Terraces(side);
            }

            // Bolardos a los dos lados de cada paso de cebra y en las bocas de las calles laterales.
            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float crossing in StreetLayout.Crossings)
                {
                    for (int i = -1; i <= 1; i += 2)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            Single(_kit.bollard, crossing + i * (3.1f + k * 1.5f), side * 9.35f, 0f, 0.16f);
                            if (_layout.SideStreetDistance(crossing) > 1f)
                            {
                                Single(_kit.bollard, crossing + i * (3.1f + k * 1.5f), side * 30.7f, 0f, 0.16f);
                            }
                        }
                    }
                }

                foreach (float street in _layout.SideStreets)
                {
                    for (int i = -1; i <= 1; i += 2)
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            Single(_kit.bollard, street + i * 6.4f, side * (31f + k * 1.7f), 0f, 0.16f);
                        }
                    }
                }
            }
        }

        private void Terraces(int side)
        {
            // Grupos de mesas con sombrillas, pegados a los cafés.
            Rect walkable = _layout.Street;
            for (float x = walkable.xMin + 22f; x < walkable.xMax - 20f; x += Range(36f, 58f))
            {
                if (_layout.SideStreetDistance(x) < 24f)
                {
                    continue;
                }

                Terrace(x, side);
            }
        }

        private void Terrace(float x, int side)
        {
            int sets = 3 + _random.Next(2);
            for (int i = 0; i < sets; i++)
            {
                float px = x + i * 3.5f;
                float z = side * (44.2f + 0.4f * (i % 2));
                float yaw = 0f;
                GameObject table = Free(px, z, 1.4f) ? Place(_kit.terraceSet, px, z, yaw = Range(0f, 360f)) : null;
                if (table == null)
                {
                    continue;
                }

                Places.Terrace(table.transform.position, yaw);
                Occupy(px, z, 1.25f);
                Furniture(table.transform.position, yaw, new Vector3(0f, 0.38f, 0f), new Vector3(0.5f, 0.76f, 0.5f));
                for (int chair = Places.All.Count - 3; chair < Places.All.Count; chair++)
                {
                    StreetPlace place = Places.All[chair];
                    Vector3 foot = new Vector3(place.Position.x, table.transform.position.y, place.Position.z);
                    Seating(foot, Mathf.Atan2(place.Facing.x, place.Facing.y) * Mathf.Rad2Deg, 0f, new Vector2(0.46f, 0.43f));
                }
                Place(_kit.parasol, px, z, Range(0f, 360f), solid: false); // Nadie se queda encima de la sombrilla.
            }

            Planter(x - 2.4f, side * 44.2f, 90f, 0.6f);
            Planter(x + sets * 3.5f - 1.1f, side * 44.2f, 90f, 0.6f);
        }

        /// <summary>
        /// Las plazoletas de las puntas: siguen las hileras del paseo y de las aceras hasta cerca de las casas que
        /// cierran la avenida. Se visten al final para que el resto de la calle quede como estaba.
        /// </summary>
        private void Ends()
        {
            foreach (int end in new[] { -1, 1 })
            {
                float edge = end < 0 ? _layout.Street.xMin : _layout.Street.xMax;
                for (int side = -1; side <= 1; side += 2)
                {
                    // Los últimos 13 m, libres: por ahí da la vuelta la gente.
                    for (int i = 0; i < 5; i++)
                    {
                        float x = edge + end * (3f + 6.5f * i);
                        if (i % 4 == 1)
                        {
                            Lamp(x, side * TreeLine);
                        }
                        else if (i % 4 == 3)
                        {
                            Bench(x, side * 6.7f, side > 0 ? 180f : 0f);
                            Planter(x - 2.1f, side * TreeLine, 0f, 0.6f);
                        }
                        else
                        {
                            Tree(x, side * TreeLine, 1f);
                        }
                    }

                    for (int i = 0; i < 4; i++)
                    {
                        float x = edge + end * (3f + 7.5f * i);
                        if (i % 2 == 0)
                        {
                            Tree(x, side * SidewalkLine, 0.85f);
                        }
                        else if (i == 1)
                        {
                            Lamp(x, side * SidewalkLine);
                        }
                        else
                        {
                            Single(_kit.litterBin, x, side * SidewalkLine, 0f, 0.32f);
                        }
                    }

                    Terrace(edge + (end > 0 ? 12f : -24f), side);
                }
            }
        }

        // ---------------------------------------------------------------- Gente que se para

        /// <summary>Lo que se mira de pie: los monumentos, los quioscos, los carritos y los escaparates.</summary>
        private void Sightseeing()
        {
            Rect walkable = _layout.Walkable;
            foreach ((string name, Vector3 position) in Spots)
            {
                if (name.Contains("fuente"))
                {
                    Around(position, 7.1f, 12);
                }
                else if (name.Contains("jinete"))
                {
                    Around(position, 3.9f, 9);
                }
                else if (name.Contains("quiosco"))
                {
                    Around(position, 2.7f, 5);
                }
                else if (name.Contains("carrito"))
                {
                    Around(position, 2.3f, 4);
                }
                else if (name.Contains("columna"))
                {
                    Around(position, 1.9f, 4);
                }
                else if (name.Contains("estatua"))
                {
                    Around(position, 7.3f, 10); // Por fuera de su cuadro de setos.
                }
                else if (name.Contains("escalinata"))
                {
                    Around(position, 6.5f, 10);
                }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                for (float x = walkable.xMin + 8f; x < walkable.xMax - 8f; x += Mathf.Lerp(6f, 15f, (float)_placeRandom.NextDouble()))
                {
                    float z = side * (0.5f * walkable.height - 1.1f);
                    int group = Places.NextGroup();
                    int people = 1 + _placeRandom.Next(2);
                    for (int i = 0; i < people; i++)
                    {
                        Stand(StreetPlaceKind.Look, x + 0.75f * i, z, new Vector3(0.25f - 0.5f * i, 0f, side), group);
                    }
                }
            }

            // Y los de las casas que cierran la avenida, de acera a acera.
            foreach (int end in new[] { -1, 1 })
            {
                float edge = (end < 0 ? walkable.xMin : walkable.xMax) - end * 1.1f;
                for (float z = walkable.height * -0.5f + 6f; z < 0.5f * walkable.height - 6f; z += Mathf.Lerp(5f, 11f, (float)_placeRandom.NextDouble()))
                {
                    int group = Places.NextGroup();
                    int people = 1 + _placeRandom.Next(2);
                    bool tower = end > 0 && Mathf.Abs(z) < _towerHalfWidth;
                    float x = tower ? _towerFront - 1.1f : edge;
                    for (int i = 0; i < people; i++)
                    {
                        Stand(StreetPlaceKind.Look, x, z + 0.75f * i, new Vector3(end, 0f, 0.25f - 0.5f * i), group);
                    }
                }
            }
        }

        private void Around(Vector3 center, float radius, int people)
        {
            float start = (float)_placeRandom.NextDouble();
            for (int i = 0; i < people; i++)
            {
                // De dos en dos, más o menos: así algunos comentan lo que ven.
                float angle = 2f * Mathf.PI * (start + (i / 2 + (i % 2) * 0.32f) / Mathf.Ceil(0.5f * people));
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                int group = i % 2 == 0 ? Places.NextGroup() : _lastGroup;
                _lastGroup = group;
                Stand(StreetPlaceKind.Look, center.x + outward.x * radius, center.z - _layout.AxisZ + outward.z * radius, -outward, group);
            }
        }

        private int _lastGroup;

        /// <summary>Metros desde el centro del cuerpo de quien está en un corrillo hasta donde ya se puede pasar.</summary>
        private const float GatheringEdge = 0.3f;

        /// <summary>Corrillos de dos a cuatro personas en el paseo y en las aceras, nunca en la calzada.</summary>
        private void Gatherings()
        {
            const float Spacing = 13f;
            Rect walkable = _layout.Walkable;
            foreach (float band in GatheringBands())
            {
                for (float x = walkable.xMin + 14f; x < walkable.xMax - 14f; x += Spacing)
                {
                    float cx = x + Mathf.Lerp(-5f, 5f, (float)_placeRandom.NextDouble());
                    float cz = band + Mathf.Lerp(-1.8f, 1.8f, (float)_placeRandom.NextDouble());
                    int people = 2 + _placeRandom.Next(3);
                    float turn = 2f * Mathf.PI * (float)_placeRandom.NextDouble();
                    if (_placeRandom.NextDouble() < 0.45 || _layout.CrossingDistanceAt(cx) < 6f || !Free(cx, cz, 1.1f))
                    {
                        continue;
                    }

                    float radius = people == 2 ? 0.42f : 0.40f + 0.08f * people;
                    int group = Places.NextGroup();
                    bool used = false;
                    for (int i = 0; i < people; i++)
                    {
                        float angle = turn + 2f * Mathf.PI * (i + 0.16f * ((float)_placeRandom.NextDouble() - 0.5f)) / people;
                        var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                        used |= Stand(StreetPlaceKind.Chat, cx + outward.x * radius, cz + outward.z * radius, -outward, group, GatheringEdge + 0.5f);
                    }

                    if (used)
                    {
                        // Los que pasan lo rodean como a un árbol, sin meterse entre los que hablan ni frenarse contra
                        // ellos. Sin colisión: la Muerte y los disparos sí pasan.
                        Occupy(cx, cz, radius + GatheringEdge);
                    }
                }
            }
        }

        /// <summary>Distancias al eje donde se forman corrillos: el paseo (si lo hay) y las aceras, nunca la calzada.</summary>
        private float[] GatheringBands()
        {
            switch (_layout.Theme)
            {
                case StreetTheme.CamposEliseos:
                    return new[] { -40f, -35.5f, -25.2f, 25.2f, 35.5f, 40f };
                case StreetTheme.TimesSquare:
                    return new[] { -40f, -35.5f, -8f, 0f, 8f, 35.5f, 40f };
                default:
                    return new[] { -40f, -35.5f, 0f, 35.5f, 40f };
            }
        }

        private bool Stand(StreetPlaceKind kind, float x, float z, Vector3 facing, int group, float access = 0f) =>
            Free(x, z, 0.1f) && Clear(x, z, 0.25f) && Places.Standing(kind, x, _layout.AxisZ + z, facing, group, access);

        // ---------------------------------------------------------------- Ayudas

        private void Spot(string name, float x, float z)
        {
            float worldZ = _layout.AxisZ + z;
            Spots.Add((name, new Vector3(x, _layout.GroundHeight(x, worldZ), worldZ)));
        }

        private bool InPlaza(float x)
        {
            Rect walkable = _layout.Street;
            return Mathf.Abs(x - (walkable.xMin + 0.84f * walkable.width)) < 33f;
        }

        private void Tree(float x, float z, float size)
        {
            if (_kit.trees == null || _kit.trees.Length == 0 || !Free(x, z, 0.8f))
            {
                return;
            }

            GameObject tree = Place(_kit.trees[_random.Next(_kit.trees.Length)], x, z, Range(0f, 360f));
            if (tree == null)
            {
                return;
            }

            tree.transform.localScale = Vector3.one * (size * Range(0.86f, 1.14f));
            _trees.Add(tree.transform.position);
            Occupy(x, z, 0.32f);
        }

        private void Lamp(float x, float z)
        {
            if (!Free(x, z, 0.6f))
            {
                return;
            }

            GameObject lamp = Place(_kit.streetLamp, x, z, 0f);
            if (lamp != null)
            {
                _lamps.Add(lamp.transform.position);
                Occupy(x, z, 0.25f);
            }
        }

        private void Bench(float x, float z, float yaw)
        {
            GameObject bench = Free(x, z, 1f) ? Place(_kit.bench, x, z, yaw) : null;
            if (bench == null)
            {
                return;
            }

            Places.Bench(bench.transform.position, yaw);
            Seating(bench.transform.position, yaw, 0.05f, new Vector2(1.9f, 0.4f));
            Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            for (int i = -1; i <= 1; i++)
            {
                Reserve(x + along.x * 0.6f * i, z + along.z * 0.6f * i, 0.42f);
            }

            Footprint(x, z, yaw, new Vector2(2.04f, 0.84f), 0.1f);
        }

        private void Single(GameObject prefab, float x, float z, float yaw, float radius)
        {
            if (Free(x, z, radius) && Place(prefab, x, z, yaw) != null)
            {
                Occupy(x, z, radius);
            }
        }

        /// <summary>Armario de la luz: 0,98 × 0,52 m con el tejadillo (props.py). Con un círculo, las esquinas quedaban fuera.</summary>
        private void UtilityBox(float x, float z, float yaw)
        {
            if (Free(x, z, 0.5f) && Place(_kit.utilityBox, x, z, yaw) != null)
            {
                Reserve(x, z, 0.5f);
                Footprint(x, z, yaw, new Vector2(1f, 0.54f), 0.1f);
            }
        }

        /// <summary>
        /// Jardinera (Tools/Blender/City/props.py): caja de piedra de 1,18 × 0,62 m y 0,53 m de alto con la mata
        /// encima hasta 1,14 m. <paramref name="radius"/>: el sitio que se le guarda. Lo que choca (jugador, muertos,
        /// granadas) son dos cajas con su forma: el cilindro de <see cref="Occupy"/> sobresalía
        /// 0,3 m por delante y por detrás y subía hasta 3 m, y los cuerpos se quedaban flotando sobre la mata.
        /// </summary>
        private void Planter(float x, float z, float yaw, float radius)
        {
            GameObject planter = Free(x, z, radius) ? Place(_kit.planter, x, z, yaw, solid: false) : null; // Choca con sus dos cajas.
            if (planter == null)
            {
                return;
            }

            Reserve(x, z, radius);
            Footprint(x, z, yaw, new Vector2(1.34f, 0.8f), 0.1f);
            Vector3 foot = planter.transform.position;
            Block(foot, yaw, new Vector3(0f, 0.265f, 0f), new Vector3(1.18f, 0.53f, 0.62f), ~0); // Piedra.
            Block(foot, yaw, new Vector3(0f, 0.84f, 0f), new Vector3(1.2f, 0.6f, 0.56f), ~0);    // Mata.
        }

        /// <summary>
        /// Coloca una pieza; z se mide desde el eje de la avenida. Con <paramref name="solid"/>, la forma de la pieza
        /// (la malla de StreetArtPreparer) también choca: jugador, muertos y granadas dan con la pieza tal cual es, y no
        /// con un cilindro más gordo y más alto que ella (los cuerpos se quedaban flotando encima, en el aire).
        /// </summary>
        private GameObject Place(GameObject prefab, float x, float z, float yaw, bool solid = true)
        {
            if (prefab == null)
            {
                return null;
            }

            float worldZ = _layout.AxisZ + z;
            var position = new Vector3(x, _layout.GroundHeight(x, worldZ), worldZ);
            GameObject piece = Object.Instantiate(prefab, position, Quaternion.Euler(0f, yaw, 0f), _root);
            foreach (MeshCollider shape in piece.GetComponentsInChildren<MeshCollider>(true))
            {
                shape.enabled = false; // Hasta hornear el suelo, como los demás.
                shape.excludeLayers = ~0;
                if (ShotLayer >= 0)
                {
                    shape.gameObject.layer = ShotLayer;
                }

                _colliders.Add(shape);
                if (solid && Solid(shape.transform.parent))
                {
                    Body(shape);
                }
            }

            return piece;
        }

        /// <summary>
        /// ¿Choca esta parte? Las copas de los árboles y las luces (el globo de la farola, el letrero del metro) no:
        /// un cuerpo que cae no se queda colgado de las hojas a cinco metros.
        /// </summary>
        private static bool Solid(Transform part) =>
            part == null || (!part.name.Contains("Copa") && !part.name.Contains("Luz"));

        /// <summary>Copia de la forma que sí choca con todo, en una capa que los disparos se saltan (ya los para la otra).</summary>
        private void Body(MeshCollider shape)
        {
            var holder = new GameObject("Choque") { layer = UnseenLayer };
            holder.transform.SetParent(shape.transform.parent, false);
            holder.transform.SetLocalPositionAndRotation(shape.transform.localPosition, shape.transform.localRotation);
            holder.transform.localScale = shape.transform.localScale;
            var body = holder.AddComponent<MeshCollider>();
            body.sharedMesh = shape.sharedMesh;
            body.enabled = false;
            _colliders.Add(body);
        }

        /// <summary>¿Cabe algo de ese radio sin pisar lo ya puesto ni el sitio donde aparece el jugador?</summary>
        private bool Free(float x, float z, float radius)
        {
            float worldZ = _layout.AxisZ + z;
            if (Mathf.Abs(x - (_layout.Street.xMin + 30f)) < 5f && Mathf.Abs(z) < 5f)
            {
                return false;
            }

            foreach (Vector3 other in _obstacles)
            {
                float reach = other.z + radius + 0.3f;
                float dx = other.x - x;
                float dz = other.y - worldZ;
                if (dx * dx + dz * dz < reach * reach)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Lo que ocupa una pieza para la gente, que rodea ese círculo. No choca: con lo que se choca es con la forma
        /// de la pieza (<see cref="Place"/>) o con sus cajas (<see cref="Furniture"/>). Antes era un cilindro de
        /// 3,5 m de alto y tan gordo como el círculo, y los muertos se quedaban encima, flotando.
        /// </summary>
        private void Occupy(float x, float z, float radius)
        {
            Reserve(x, z, radius);
            _shapes.Add(WalkableObstacle.Circle(new float2(x, _layout.AxisZ + z), radius));
        }

        /// <summary>Guarda el sitio para que no se ponga nada encima. La gente no lo nota: ella rodea <see cref="Footprint"/>.</summary>
        private void Reserve(float x, float z, float radius)
        {
            _obstacles.Add(new Vector3(x, _layout.AxisZ + z, radius));
        }

        /// <summary>
        /// Lo que ocupa para la gente una pieza alargada: un rectángulo de <paramref name="size"/> (a lo ancho y a lo
        /// hondo de la pieza), con un poco de holgura.
        /// </summary>
        private void Footprint(float x, float z, float yaw, Vector2 size, float rounding, float island = 0f)
        {
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            WalkableObstacle shape = WalkableObstacle.Box(
                new float2(x, _layout.AxisZ + z), new float2(right.x, right.z), new float2(size.x, size.y), rounding);
            shape.Island = island;
            _shapes.Add(shape);
        }

        /// <summary>Marquesina, a lo largo de X: con el mupi de un lado y el poste de la parada del otro (landmarks.py).</summary>
        private void BusStopFootprint(float x, float z)
        {
            for (int i = -2; i <= 2; i++)
            {
                Reserve(x + i * 0.95f, z, 0.75f);
            }

            Footprint(x, z, 0f, new Vector2(5.3f, 1.6f), 0.1f);
        }

        /// <summary>Boca de metro, a lo largo de X: el pretil, los pilares de la entrada y el poste del cartel (landmarks.py).</summary>
        private void MetroFootprint(float x, float z)
        {
            for (int i = -2; i <= 2; i++)
            {
                Reserve(x + i * 1.15f, z, 1.6f);
            }

            Footprint(x, z, 0f, new Vector2(7.1f, 3.7f), 0.1f);
        }

        private float _towerFront, _towerHalfWidth;

        /// <summary>
        /// La torre que cierra la calle en +X se mete en ella más que las casas de al lado: ahí no se entra (ni la gente, ni
        /// la Muerte, ni los cuerpos).
        /// </summary>
        /// <param name="reach">Metros que sobresale de la línea de las casas.</param>
        private void ClosingTower(float reach, float width)
        {
            const float Depth = 40f; // De sobra: a quien aparezca dentro se le saca por delante o por un lado, no por detrás.
            _towerFront = _layout.Street.xMax + StreetLayout.EndLength - reach;
            _towerHalfWidth = 0.5f * width;
            float middle = _towerFront + 0.5f * Depth;
            Footprint(middle, 0f, 0f, new Vector2(Depth, width), 0.1f);
            Block(Ground(_towerFront, 0f), 0f, new Vector3(0.5f * Depth, 5f, 0f), new Vector3(Depth, 12f, width), ~0);
        }

        /// <summary>¿Está fuera de todas las piezas, al menos a <paramref name="margin"/>?</summary>
        private bool Clear(float x, float z, float margin)
        {
            var point = new float2(x, _layout.AxisZ + z);
            foreach (WalkableObstacle shape in _shapes)
            {
                if (shape.Gap(point, out _) < margin)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Capa que se saltan los rayos (disparos, mirilla) pero contra la que sí se choca.</summary>
        private static int UnseenLayer => LayerMask.NameToLayer("Ignore Raycast");

        /// <summary>Capa de la forma de cada pieza (TagManager): la ven los rayos y no choca con nada.</summary>
        private static int ShotLayer => LayerMask.NameToLayer("Impactos");

        /// <summary>Los muertos (TagManager), para las cajas que solo son para ellos.</summary>
        private static int Bodies => 1 << LayerMask.NameToLayer("Muertos");

        /// <summary>Asiento y respaldo: centrado a <paramref name="z"/> del origen y mirando a +Z.</summary>
        private void Seating(Vector3 position, float yaw, float z, Vector2 size)
        {
            const float Back = 0.16f; // Más gordo que el de verdad, para que nadie lo atraviese.
            Furniture(position, yaw, new Vector3(0f, 0.235f, z), new Vector3(size.x, 0.47f, size.y));
            Furniture(position, yaw, new Vector3(0f, 0.5f, z - 0.5f * size.y - 0.5f * Back), new Vector3(size.x, 1f, Back));
        }

        /// <summary>
        /// Caja con la forma del mueble (bancos, terrazas, marquesinas: no llevan forma propia que choque, ver
        /// StreetArtPreparer). Choca con todo: quien muere sentado se queda en el asiento.
        /// </summary>
        private void Furniture(Vector3 position, float yaw, Vector3 center, Vector3 size)
        {
            Block(position, yaw, center, size, ~0);
        }

        /// <summary>
        /// Caja invisible con la forma de una pieza que choca solo con las capas de <paramref name="hits"/>.
        /// Los disparos pasan: los para la forma de la pieza (StreetArtPreparer).
        /// </summary>
        private void Block(Vector3 position, float yaw, Vector3 center, Vector3 size, int hits)
        {
            var holder = new GameObject("Mueble");
            holder.transform.SetParent(_root, false);
            holder.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var box = holder.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            box.excludeLayers = ~hits;
            holder.layer = UnseenLayer; // Los disparos pasan: si no, la silla de enfrente protege a quien está sentado.
            box.enabled = false;
            _colliders.Add(box);
        }

        private float Range(float min, float max)
        {
            return Mathf.Lerp(min, max, (float)_random.NextDouble());
        }
    }
}
