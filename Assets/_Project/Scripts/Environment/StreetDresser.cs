using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Viste la avenida: arbolado y farolas en el paseo y en las aceras, bancos, terrazas, quioscos,
    /// marquesinas, bocas de metro, la fuente de la plaza y el monumento ecuestre. El reparto es siempre
    /// el mismo para la misma semilla. Apunta lo que ocupa cada pieza para que la gente lo rodee.
    /// </summary>
    public sealed class StreetDresser
    {
        private const float TreeLine = 8.1f;
        private const float SidewalkLine = 31.9f;

        private readonly StreetKit _kit;
        private readonly StreetLayout _layout;
        private readonly Transform _root;
        private readonly System.Random _random;
        private readonly List<Vector3> _obstacles = new List<Vector3>();
        private readonly List<Vector3> _lamps = new List<Vector3>();
        private readonly List<Vector3> _trees = new List<Vector3>();
        private readonly List<Collider> _colliders = new List<Collider>();

        public StreetDresser(StreetKit kit, StreetLayout layout, Transform root, int seed)
        {
            _kit = kit;
            _layout = layout;
            _root = root;
            _random = new System.Random(seed * 31 + 5);
        }

        /// <summary>Lo que ocupa cada pieza: x, z, radio.</summary>
        public IReadOnlyList<Vector3> Obstacles => _obstacles;

        /// <summary>Pie de cada farola.</summary>
        public IReadOnlyList<Vector3> Lamps => _lamps;

        /// <summary>Pie de cada árbol.</summary>
        public IReadOnlyList<Vector3> Trees => _trees;

        /// <summary>Centro de la fuente, a ras de suelo.</summary>
        public Vector3 FountainPosition { get; private set; }

        /// <summary>Sitios con nombre, para los encargos de la Lista.</summary>
        public List<(string name, Vector3 position)> Spots { get; } = new List<(string, Vector3)>();

        /// <summary>Vapor: dónde está cada carrito de café.</summary>
        public List<Vector3> Carts { get; } = new List<Vector3>();

        public void Dress()
        {
            Monuments();
            Landmarks();
            Promenade();
            Sidewalks();
        }

        public void EnableColliders()
        {
            foreach (Collider collider in _colliders)
            {
                collider.enabled = true;
            }
        }

        // ---------------------------------------------------------------- Piezas únicas

        private void Monuments()
        {
            Rect walkable = _layout.Walkable;
            float plazaX = walkable.xMin + 0.84f * walkable.width;
            GameObject fountain = Place(_kit.fountain, plazaX, 0f, 0f);
            if (fountain != null)
            {
                FountainPosition = fountain.transform.position;
                Occupy(plazaX, 0f, 6.5f);
                Spots.Add(("La fuente de la plaza", FountainPosition));
            }

            float mound = walkable.xMin + 0.15f * walkable.width;
            if (Place(_kit.horseMonument, mound, -0.25f * walkable.height, 90f) != null)
            {
                Occupy(mound, -0.25f * walkable.height, 2.9f);
                Spot("El monumento al jinete", mound, -0.25f * walkable.height);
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
                else if (Place(_kit.planter, x, z, yaw) != null)
                {
                    Occupy(x, z, 0.7f);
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
                    if (Place(_kit.busStop, shifted, z, side > 0 ? 180f : 0f) != null) // El lado abierto, a la calzada.
                    {
                        Spot("La parada del autobús", shifted, z);
                        for (int i = -2; i <= 2; i++)
                        {
                            Occupy(shifted + i * 0.95f, z, 0.75f);
                        }
                    }
                }

                float metroX = side > 0 ? -200f : 112f;
                float metroZ = side * 36.5f;
                if (Place(_kit.metroEntrance, metroX, metroZ, 90f) != null)
                {
                    Spot("La boca del metro", metroX, metroZ);
                    for (int i = -2; i <= 2; i++)
                    {
                        Occupy(metroX + i * 1.15f, metroZ, 1.6f);
                    }
                }
            }
        }

        // ---------------------------------------------------------------- Hileras

        private void Promenade()
        {
            Rect walkable = _layout.Walkable;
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
                                Single(_kit.planter, x - 2.1f, z, 0f, 0.6f);
                            }

                            break;
                    }
                }
            }
        }

        private void Sidewalks()
        {
            Rect walkable = _layout.Walkable;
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
                        Single(_kit.utilityBox, x, z, side > 0 ? 0f : 180f, 0.5f);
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
            Rect walkable = _layout.Walkable;
            for (float x = walkable.xMin + 22f; x < walkable.xMax - 20f; x += Range(36f, 58f))
            {
                if (_layout.SideStreetDistance(x) < 24f)
                {
                    continue;
                }

                int sets = 3 + _random.Next(2);
                for (int i = 0; i < sets; i++)
                {
                    float px = x + i * 3.5f;
                    float z = side * (44.2f + 0.4f * (i % 2));
                    if (!Free(px, z, 1.4f) || Place(_kit.terraceSet, px, z, Range(0f, 360f)) == null)
                    {
                        continue;
                    }

                    Occupy(px, z, 1.25f);
                    Place(_kit.parasol, px, z, Range(0f, 360f));
                }

                Single(_kit.planter, x - 2.4f, side * 44.2f, 90f, 0.6f);
                Single(_kit.planter, x + sets * 3.5f - 1.1f, side * 44.2f, 90f, 0.6f);
            }
        }

        // ---------------------------------------------------------------- Ayudas

        private void Spot(string name, float x, float z)
        {
            float worldZ = _layout.AxisZ + z;
            Spots.Add((name, new Vector3(x, _layout.GroundHeight(x, worldZ), worldZ)));
        }

        private bool InPlaza(float x)
        {
            Rect walkable = _layout.Walkable;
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
            if (!Free(x, z, 1f) || Place(_kit.bench, x, z, yaw) == null)
            {
                return;
            }

            Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            for (int i = -1; i <= 1; i++)
            {
                Occupy(x + along.x * 0.6f * i, z + along.z * 0.6f * i, 0.42f);
            }
        }

        private void Single(GameObject prefab, float x, float z, float yaw, float radius)
        {
            if (Free(x, z, radius) && Place(prefab, x, z, yaw) != null)
            {
                Occupy(x, z, radius);
            }
        }

        /// <summary>Coloca una pieza; z se mide desde el eje de la avenida.</summary>
        private GameObject Place(GameObject prefab, float x, float z, float yaw)
        {
            if (prefab == null)
            {
                return null;
            }

            float worldZ = _layout.AxisZ + z;
            var position = new Vector3(x, _layout.GroundHeight(x, worldZ), worldZ);
            return Object.Instantiate(prefab, position, Quaternion.Euler(0f, yaw, 0f), _root);
        }

        /// <summary>¿Cabe algo de ese radio sin pisar lo ya puesto ni el sitio donde aparece el jugador?</summary>
        private bool Free(float x, float z, float radius)
        {
            float worldZ = _layout.AxisZ + z;
            if (Mathf.Abs(x - (_layout.Walkable.xMin + 30f)) < 5f && Mathf.Abs(z) < 5f)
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

        private void Occupy(float x, float z, float radius)
        {
            float worldZ = _layout.AxisZ + z;
            _obstacles.Add(new Vector3(x, worldZ, radius));
            var holder = new GameObject("Obstáculo");
            holder.transform.SetParent(_root, false);
            holder.transform.position = new Vector3(x, _layout.GroundHeight(x, worldZ) + 1.25f, worldZ);
            var capsule = holder.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = Mathf.Max(3.5f, 2f * radius + 1f);
            capsule.enabled = false;
            _colliders.Add(capsule);
        }

        private float Range(float min, float max)
        {
            return Mathf.Lerp(min, max, (float)_random.NextDouble());
        }
    }
}
