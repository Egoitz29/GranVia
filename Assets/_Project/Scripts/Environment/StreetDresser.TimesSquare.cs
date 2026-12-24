using GranVia.Core;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Times Square (<see cref="StreetTheme.TimesSquare"/>): la plaza peatonal del centro con mesas, macetones y
    /// bolardos de granito; la escalinata roja al principio (-X); aceras de hormigón con farolas, papeleras, bocas de
    /// hidrante, bocas de metro y carritos de perritos; en la calzada, taxis amarillos parados, chimeneas de vapor y
    /// semáforos en los cruces. Las medidas fijas están en <see cref="TimesPlan"/>.
    /// </summary>
    public sealed partial class StreetDresser
    {
        private const float TimesSidewalk = 31.4f;   // Línea de farolas y papeleras, junto al bordillo.
        private const float TimesPlazaEdge = 14.6f;  // Macetones y bolardos del borde de la plaza.

        private GameObject _cab, _stack, _hydrant, _signal;

        private void DressTimesSquare()
        {
            Rect walkable = _layout.Walkable;
            if (_pieces != null)
            {
                _cab = _pieces.Template("Taxi", Cab);
                _stack = _pieces.Template("Chimenea de vapor", SteamStack);
                _hydrant = _pieces.Template("Hidrante", Hydrant);
                _signal = _pieces.Template("Semáforo", TrafficSignal);
            }

            TimesLandmarks(walkable);
            TimesPlaza(walkable);
            TimesSidewalks(walkable);
            TimesRoads(walkable);
            TimesCorners(walkable);
        }

        // ---------------------------------------------------------------- Lo que se mira

        private void TimesLandmarks(Rect walkable)
        {
            // La escalinata roja, en la plaza cerca de -X, mirando a la torre de la bola.
            float stepsX = walkable.xMin + 46f;
            const float width = 20f, run = 15.4f;
            if (_pieces != null)
            {
                Vector3 front = Ground(stepsX, 0f);
                _pieces.Place("Escalinata roja", (mesh, detailed) => RedSteps(mesh, front, width, run, detailed), 0.1f);
            }

            // La gente la rodea; el jugador y los cuerpos chocan con sus peldaños (cajas que suben).
            foreach (Vector3 circle in StepsRing)
            {
                for (int corner = 0; corner < 4; corner++)
                {
                    float sideX = corner % 2 == 0 ? 1f : -1f;
                    float sideZ = corner < 2 ? 1f : -1f;
                    if ((circle.x > 0f || sideX > 0f) && (circle.y > 0f || sideZ > 0f))
                    {
                        Occupy(stepsX - 0.5f * run + sideX * circle.x, sideZ * circle.y, circle.z);
                    }
                }
            }

            for (int k = 0; k < 4; k++)
            {
                float depth = run / 4f;
                float cx = stepsX - depth * (k + 0.5f);
                float h = 0.95f * (k + 1);
                Block(Ground(cx, 0f), 0f, new Vector3(0f, 0.5f * h, 0f), new Vector3(depth, h, width), ~Bodies);
            }

            // Los muertos, con cada peldaño: sobre esas cuatro cajas quedarían en el aire.
            for (int k = 0; k < StepCount; k++)
            {
                float depth = run / StepCount;
                float h = StepRise * (k + 1);
                Block(Ground(stepsX - depth * (k + 0.5f), 0f), 0f, new Vector3(0f, 0.5f * h, 0f), new Vector3(depth, h, width), Bodies);
            }

            Spot("La escalinata roja", stepsX + 4.5f, 0f);
            Spot("La torre de la bola", walkable.xMax - 3f, 0f);

            // Quioscos en la plaza y carritos de perritos (con su vapor) en la plaza y en las aceras.
            float[] kiosks = { -190f, 30f, 300f };
            for (int i = 0; i < kiosks.Length; i++)
            {
                float z = (i % 2 == 0 ? 1f : -1f) * 9f;
                if (Free(kiosks[i], z, 3f) && Place(_kit.kiosk, kiosks[i], z, 90f) != null)
                {
                    Occupy(kiosks[i], z, 1.9f);
                    Spot("El quiosco de prensa", kiosks[i], z);
                }
            }

            (float x, float z)[] carts = { (-300f, -10f), (-122f, 36.5f), (-12f, 10f), (150f, -36.5f), (205f, 9f), (370f, 36.5f) };
            foreach ((float x, float z) in carts)
            {
                if (Free(x, z, 2.5f) && Place(_kit.coffeeCart, x, z, Range(0f, 360f)) != null)
                {
                    Occupy(x, z, 1.5f);
                    Spot("El carrito de perritos", x, z);
                    Carts.Add(Ground(x, z));
                }
            }

            // Bocas del metro en las aceras.
            (float x, int side)[] metros = { (-330f, 1), (-160f, -1), (122f, 1), (320f, -1) };
            foreach ((float x, int side) in metros)
            {
                float z = side * 38.5f;
                if (Place(_kit.metroEntrance, x, z, 90f) != null)
                {
                    Spot("La boca del metro", x, z);
                    for (int i = -2; i <= 2; i++)
                    {
                        Occupy(x + i * 1.15f, z, 1.6f);
                    }
                }
            }
        }

        /// <summary>
        /// Lo último, donde quedaba hueco: bancos y macetones salteados junto a las fachadas y un rincón para sentarse
        /// detrás de la escalinata.
        /// </summary>
        private void TimesCorners(Rect walkable)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float yaw = side > 0 ? 180f : 0f;
                for (float x = walkable.xMin + Range(20f, 34f); x < walkable.xMax - 16f; x += Range(36f, 56f))
                {
                    float z = side * Range(44.6f, 45.8f);
                    Bench(x, z, yaw + Range(-3f, 3f));
                    Planter(x + (_random.NextDouble() < 0.5 ? -2.3f : 2.3f), z, Range(-7f, 7f), 0.6f);
                }
            }

            float back = walkable.xMin + 17f;
            for (int side = -1; side <= 1; side += 2)
            {
                Bench(back, side * 5.5f, 270f + Range(-4f, 4f));
                Planter(back, side * 8.3f, 90f + Range(-7f, 7f), 0.6f);
            }
        }

        // ---------------------------------------------------------------- La plaza

        private void TimesPlaza(Rect walkable)
        {
            // El borde, de macetones con bolardos de granito entre ellos (menos en los pasos de cebra).
            for (int side = -1; side <= 1; side += 2)
            {
                int index = 0;
                for (float x = walkable.xMin + 6f; x < walkable.xMax - 6f; x += 4f, index++)
                {
                    if (_layout.CrossingDistanceAt(x) < 5f || _layout.SideStreetDistance(x) < 1f)
                    {
                        continue;
                    }

                    if (index % 3 == 0)
                    {
                        Planter(x, side * TimesPlazaEdge, Range(-7f, 7f), 0.6f); // Ninguno a escuadra perfecta.
                    }
                    else
                    {
                        Single(_kit.bollard, x, side * (TimesPlazaEdge + 0.9f), 0f, 0.16f);
                    }
                }
            }

            // Mesas con sombrilla en corros por la plaza, y farolas en el eje.
            for (float x = walkable.xMin + 75f; x < walkable.xMax - 30f; x += Range(34f, 52f))
            {
                if (_layout.CrossingDistanceAt(x) < 10f)
                {
                    continue;
                }

                PlazaTables(x, Range(-7f, 7f));
            }

            for (float x = walkable.xMin + 30f; x < walkable.xMax - 10f; x += 26f)
            {
                if (_layout.CrossingDistanceAt(x) >= 4f)
                {
                    Lamp(x, 0f);
                }
            }

            // Algún árbol en macetón, pocos: aquí manda el hormigón.
            for (float x = walkable.xMin + 120f; x < walkable.xMax - 60f; x += 95f)
            {
                Tree(x, Range(-1f, 1f) > 0f ? 11.5f : -11.5f, 0.7f);
            }
        }

        private void PlazaTables(float x, float z)
        {
            int sets = 2 + _random.Next(3);
            for (int i = 0; i < sets; i++)
            {
                float px = x + (i % 2) * 3.4f;
                float pz = z + (i / 2) * 3.4f - 1.7f;
                float yaw = Range(0f, 360f);
                GameObject table = Free(px, pz, 1.4f) ? Place(_kit.terraceSet, px, pz, yaw) : null;
                if (table == null)
                {
                    continue;
                }

                Places.Terrace(table.transform.position, yaw);
                Occupy(px, pz, 1.25f);
                Furniture(table.transform.position, yaw, new Vector3(0f, 0.38f, 0f), new Vector3(0.5f, 0.76f, 0.5f));
                for (int chair = Places.All.Count - 3; chair < Places.All.Count; chair++)
                {
                    StreetPlace place = Places.All[chair];
                    Vector3 foot = new Vector3(place.Position.x, table.transform.position.y, place.Position.z);
                    Seating(foot, Mathf.Atan2(place.Facing.x, place.Facing.y) * Mathf.Rad2Deg, 0f, new Vector2(0.46f, 0.43f));
                }

                if (_random.NextDouble() < 0.6)
                {
                    Place(_kit.parasol, px, pz, Range(0f, 360f), solid: false);
                }
            }
        }

        // ---------------------------------------------------------------- Aceras

        private void TimesSidewalks(Rect walkable)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                int index = 0;
                for (float x = walkable.xMin + 8f; x < walkable.xMax - 6f; x += 8f, index++)
                {
                    if (_layout.SideStreetDistance(x) < 12f || _layout.CrossingDistanceAt(x) < 5f)
                    {
                        continue;
                    }

                    float z = side * TimesSidewalk;
                    switch (index % 6)
                    {
                        case 0:
                        case 3:
                            Lamp(x, z);
                            break;
                        case 1:
                            Single(_kit.litterBin, x, z, 0f, 0.32f);
                            break;
                        case 4:
                            if (_hydrant != null && Free(x, z, 0.4f))
                            {
                                _pieces.Spawn(_hydrant, Ground(x, z), side > 0 ? 180f : 0f);
                                Occupy(x, z, 0.3f);
                                Block(Ground(x, z), 0f, new Vector3(0f, 0.42f, 0f), new Vector3(0.45f, 0.84f, 0.45f), ~0);
                            }

                            break;
                        case 5:
                            if (_random.NextDouble() < 0.45)
                            {
                                Single(_kit.utilityBox, x, z, side > 0 ? 0f : 180f, 0.5f);
                            }

                            break;
                    }
                }

                // Bolardos en las bocas de las calles transversales.
                foreach (float street in _layout.SideStreets)
                {
                    for (int i = -1; i <= 1; i += 2)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            Single(_kit.bollard, street + i * 6.4f, side * (_layout.Road + 1f + k * 1.7f), 0f, 0.16f);
                        }
                    }
                }

                // Marquesinas de autobús, pocas.
                float stopX = side > 0 ? -40f : 180f;
                float stopZ = side * 33.4f;
                float yaw = side > 0 ? 180f : 0f;
                GameObject stop = Free(stopX, stopZ, 2.6f) ? Place(_kit.busStop, stopX, stopZ, yaw) : null;
                if (stop != null)
                {
                    Spot("La parada del autobús", stopX, stopZ);
                    Places.BusStop(stop.transform.position, yaw);
                    for (int i = -2; i <= 2; i++)
                    {
                        Occupy(stopX + i * 0.95f, stopZ, 0.75f);
                    }

                    Seating(stop.transform.position, yaw, -0.32f, new Vector2(2.6f, 0.4f));
                }
            }
        }

        // ---------------------------------------------------------------- Calzadas

        private void TimesRoads(Rect walkable)
        {
            if (_pieces == null)
            {
                return;
            }

            // Taxis parados en el atasco (la ciudad se ha quedado quieta), por parejas y en fila.
            float lane0 = 0.5f * (_layout.Promenade + _layout.Road);
            for (float x = walkable.xMin + 60f; x < walkable.xMax - 40f; x += Range(30f, 70f))
            {
                int side = _random.NextDouble() < 0.5 ? -1 : 1;
                int count = 1 + _random.Next(3);
                float lane = lane0 + (_random.NextDouble() < 0.5 ? -3.4f : 3.4f);
                for (int i = 0; i < count; i++)
                {
                    float cx = x + i * 6.2f;
                    float cz = side * lane;
                    if (_layout.CrossingDistanceAt(cx) < 7f || _layout.SideStreetDistance(cx) < 11f || !Free(cx, cz, 2.6f))
                    {
                        continue;
                    }

                    float heading = (side > 0 ? 90f : -90f) + Range(-4f, 4f); // Cada calzada, en un sentido.
                    GameObject cab = _pieces.Spawn(_cab, Ground(cx, cz), heading);
                    Vector3 along = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
                    Occupy(cx + along.x * 1.25f, cz + along.z * 1.25f, 1.2f);
                    Occupy(cx - along.x * 1.25f, cz - along.z * 1.25f, 1.2f);
                    Block(cab.transform.position, heading, new Vector3(0f, 0.75f, 0f), new Vector3(1.9f, 1.5f, 4.9f), ~Bodies);

                    // Los muertos, con el capó y el techo a su altura: sobre esa caja flotarían medio metro por encima del capó.
                    Block(cab.transform.position, heading, new Vector3(0f, 0.52f, 0f), new Vector3(1.9f, 1.04f, 4.8f), Bodies);
                    Block(cab.transform.position, heading, new Vector3(0f, 0.84f, -0.25f), new Vector3(1.7f, 1.68f, 2.4f), Bodies);
                    if (i == 0)
                    {
                        Spot("El taxi amarillo", cx, cz);
                    }
                }
            }

            // Chimeneas de vapor en la calzada (echan vapor como los carritos).
            (float x, int side)[] stacks = { (-350f, -1), (-205f, 1), (-35f, -1), (110f, 1), (265f, -1), (395f, 1) };
            foreach ((float x, int side) in stacks)
            {
                float z = side * (lane0 + 1.2f);
                if (!Free(x, z, 0.8f))
                {
                    continue;
                }

                _pieces.Spawn(_stack, Ground(x, z), 0f);
                Occupy(x, z, 0.6f);
                Block(Ground(x, z), 0f, new Vector3(0f, 0.75f, 0f), new Vector3(0.9f, 1.5f, 0.9f), ~0);
                Carts.Add(Ground(x, z));
                Spot("La chimenea de vapor", x, z);
            }

            // Semáforos en las cuatro esquinas de cada paso de cebra.
            foreach (float crossing in _layout.StreetCrossings)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    foreach (float edge in new[] { _layout.Road + 0.8f, _layout.Promenade - 0.8f })
                    {
                        float x = crossing + side * 3.4f;
                        float z = side * edge;
                        if (!Free(x, z, 0.4f))
                        {
                            continue;
                        }

                        _pieces.Spawn(_signal, Ground(x, z), side > 0 ? 90f : -90f);
                        Occupy(x, z, 0.25f);
                        Block(Ground(x, z), 0f, new Vector3(0f, 2f, 0f), new Vector3(0.3f, 4f, 0.3f), ~0);
                    }
                }
            }
        }

        // ---------------------------------------------------------------- Piezas

        private const int StepCount = 12;
        private const float StepRise = 0.33f;

        /// <summary>
        /// Lo que ocupa la escalinata para la gente: círculos (x, z, radio) desde su centro, repetidos a los cuatro lados.
        /// A cada uno lo empuja solo el más cercano, hasta su borde: con estos, quien aparece encima al empezar acaba fuera.
        /// Con una rejilla de círculos iguales iba a parar a los huecos de en medio y ahí seguía toda la partida, sin que se le
        /// viera. Ninguno llega a 5 m: las hileras se abrirían como ante la fuente (CrowdLanes).
        /// </summary>
        private static readonly Vector3[] StepsRing =
        {
            new Vector3(0f, 0f, 4.9f), new Vector3(3.15f, 0f, 4.9f), new Vector3(2.85f, 4.4f, 4.9f),
            new Vector3(1.85f, 5.35f, 4.9f), new Vector3(5.3f, 7.65f, 2.8f),
        };

        /// <summary>La escalinata roja: peldaños de cristal rojo que se encienden de noche, de cara a +X.</summary>
        private static void RedSteps(CityMesh mesh, Vector3 front, float width, float run, bool detailed)
        {
            const int steps = StepCount;
            float depth = run / steps;
            const float rise = StepRise;
            mesh.DefaultExtra = new Vector4(0f, 0f, 0f, 1f); // De noche, encendida.
            Color red = Color.Lerp(CityPalette.ToldoRojo, CityPalette.NeonRosa, 0.15f);
            for (int k = 0; k < steps; k++)
            {
                Vector3 foot = front + Vector3.left * (depth * (k + 0.5f)) + Vector3.down * 0.2f;
                mesh.Solid(foot, Vector3.right, width, 0.2f + rise * (k + 1), depth, FacadeMaterial.Stone, k % 2 == 0 ? red : red * 0.93f);
            }

            mesh.DefaultExtra = Vector4.zero;

            // Antepechos de cristal oscuro a los lados y la caseta de las taquillas debajo, por detrás.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a = front + Vector3.forward * (side * (0.5f * width + 0.1f));
                Vector3 b = a + Vector3.left * run;
                Vector3 top = Vector3.up * (rise * steps + 1.1f);
                mesh.DoubleQuad(a + Vector3.up * 0.9f, b, b + top, a + Vector3.up * 1.2f, FacadeMaterial.Curtain, CityPalette.Pizarra,
                    Vector2.zero, new Vector2(run, 3f), new Vector4(0.6f, 2f, 9f, 0f));
            }

            var back = new CityFace(front + Vector3.left * run + Vector3.forward * (0.5f * width - 2f), Vector3.left);
            mesh.Box(back, 0f, width - 4f, 0f, 3.2f, 0f, 0.4f, FacadeMaterial.Shop, CityPalette.Fundicion, false);
            if (detailed)
            {
                mesh.Box(back, 0f, width - 4f, 3.2f, 3.9f, 0f, 0.6f, FacadeMaterial.Iron, CityPalette.Fundicion);
            }
        }

        /// <summary>Taxi amarillo, con el pie en el origen y el morro hacia +Z.</summary>
        private static void Cab(CityMesh mesh, bool detailed)
        {
            Color yellow = CityPalette.CartelAmarillo;
            Color glass = Color.Lerp(CityPalette.Pizarra, CityPalette.Fundicion, 0.5f);
            mesh.Solid(new Vector3(0f, 0.32f, 0f), Vector3.forward, 1.9f, 0.72f, 4.8f, FacadeMaterial.Wall, yellow);
            mesh.Solid(new Vector3(0f, 1.04f, -0.25f), Vector3.forward, 1.72f, 0.56f, 2.5f, FacadeMaterial.Wall, glass);
            mesh.Solid(new Vector3(0f, 1.6f, -0.25f), Vector3.forward, 1.66f, 0.08f, 2.3f, FacadeMaterial.Wall, yellow);
            mesh.DefaultExtra = new Vector4(0f, 0f, 0f, 1f);
            mesh.Solid(new Vector3(0f, 1.68f, -0.15f), Vector3.forward, 0.8f, 0.26f, 0.3f, FacadeMaterial.Stone, CityPalette.Cornisa);
            mesh.DefaultExtra = Vector4.zero;
            if (detailed)
            {
                // Franja a cuadros y parachoques.
                mesh.Solid(new Vector3(0f, 0.74f, 0f), Vector3.forward, 1.98f, 0.12f, 3.2f, FacadeMaterial.Wall, CityPalette.Fundicion);
                mesh.Solid(new Vector3(0f, 0.3f, 2.38f), Vector3.forward, 1.95f, 0.22f, 0.12f, FacadeMaterial.Iron, CityPalette.Granito);
                mesh.Solid(new Vector3(0f, 0.3f, -2.38f), Vector3.forward, 1.95f, 0.22f, 0.12f, FacadeMaterial.Iron, CityPalette.Granito);
                mesh.DefaultExtra = new Vector4(0f, 0f, 0f, 1f);
                for (int s = -1; s <= 1; s += 2)
                {
                    mesh.Solid(new Vector3(s * 0.66f, 0.72f, 2.38f), Vector3.forward, 0.34f, 0.18f, 0.06f, FacadeMaterial.Stone, CityPalette.Cornisa);
                    mesh.Solid(new Vector3(s * 0.66f, 0.72f, -2.38f), Vector3.forward, 0.34f, 0.18f, 0.06f, FacadeMaterial.Stone, CityPalette.ToldoRojo);
                }

                mesh.DefaultExtra = Vector4.zero;
            }

            // Ruedas: prismas de ocho caras con el eje en X.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Wheel(mesh, new Vector3(sx * 0.86f, 0.34f, sz * 1.5f), 0.34f, 0.26f, detailed ? 8 : 6);
                }
            }
        }

        private static void Wheel(CityMesh mesh, Vector3 center, float radius, float halfWidth, int sides)
        {
            Color tyre = CityPalette.Fundicion;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(0f, Mathf.Sin(a0), Mathf.Cos(a0)) * radius;
                var p1 = new Vector3(0f, Mathf.Sin(a1), Mathf.Cos(a1)) * radius;
                Vector3 l = Vector3.left * halfWidth, r = Vector3.right * halfWidth;
                mesh.QuadFacing(center + p0 + l, center + p0 + r, center + p1 + r, center + p1 + l, p0 + p1, FacadeMaterial.Iron, tyre, Vector2.zero, Vector2.one);
                mesh.Triangle(center + r, center + p1 + r, center + p0 + r, Vector3.right, FacadeMaterial.Iron, CityPalette.Granito, Vector2.zero, Vector2.zero, Vector2.zero);
                mesh.Triangle(center + l, center + p0 + l, center + p1 + l, Vector3.left, FacadeMaterial.Iron, CityPalette.Granito, Vector2.zero, Vector2.zero, Vector2.zero);
            }
        }

        /// <summary>Chimenea de vapor a rayas naranjas y blancas (por arriba sale el vapor de CityLife).</summary>
        private static void SteamStack(CityMesh mesh, bool detailed)
        {
            Color orange = Color.Lerp(CityPalette.ToldoRojo, CityPalette.CartelAmarillo, 0.45f);
            const float r = 0.42f;
            for (int band = 0; band < 4; band++)
            {
                float y0 = band * 0.36f, y1 = y0 + 0.36f;
                mesh.Revolve(Vector3.zero, new[] { new Vector2(r, y0), new Vector2(r * (1f - 0.04f * band), y1) },
                    detailed ? 12 : 8, FacadeMaterial.Wall, band % 2 == 0 ? orange : CityPalette.Cornisa, true);
            }

            mesh.Revolve(Vector3.zero, new[] { new Vector2(0.36f, 1.44f), new Vector2(0.26f, 1.5f), new Vector2(0f, 1.5f) },
                detailed ? 12 : 8, FacadeMaterial.Iron, CityPalette.Fundicion, true);
        }

        /// <summary>Boca de riego roja de las aceras de Nueva York.</summary>
        private static void Hydrant(CityMesh mesh, bool detailed)
        {
            Color red = CityPalette.ToldoRojo;
            mesh.Revolve(Vector3.zero, new[]
            {
                new Vector2(0.2f, 0f), new Vector2(0.2f, 0.08f), new Vector2(0.14f, 0.12f), new Vector2(0.14f, 0.6f),
                new Vector2(0.18f, 0.63f), new Vector2(0.18f, 0.68f), new Vector2(0.12f, 0.76f), new Vector2(0.05f, 0.84f), new Vector2(0f, 0.86f),
            }, detailed ? 10 : 6, FacadeMaterial.Iron, red, true);
            if (detailed)
            {
                mesh.Solid(new Vector3(0f, 0.38f, 0f), Vector3.right, 0.12f, 0.12f, 0.46f, FacadeMaterial.Iron, red * 0.9f);
                mesh.Solid(new Vector3(0f, 0.36f, 0.08f), Vector3.forward, 0.14f, 0.14f, 0.24f, FacadeMaterial.Iron, red * 0.9f);
            }
        }

        /// <summary>Semáforo: poste negro con un cabezal a cada lado de la calle (+Z y -Z de la plantilla).</summary>
        private static void TrafficSignal(CityMesh mesh, bool detailed)
        {
            Color black = CityPalette.Fundicion;
            mesh.Revolve(Vector3.zero, new[]
            {
                new Vector2(0.16f, 0f), new Vector2(0.11f, 0.3f), new Vector2(0.08f, 0.32f), new Vector2(0.07f, 4.1f), new Vector2(0f, 4.15f),
            }, 6, FacadeMaterial.Iron, black, true);
            for (int s = -1; s <= 1; s += 2)
            {
                var forward = new Vector3(0f, 0f, s);
                mesh.Solid(new Vector3(0f, 2.75f, s * 0.24f), forward, 0.38f, 1.12f, 0.3f, FacadeMaterial.Iron, black);
                if (!detailed)
                {
                    continue;
                }

                // Las tres luces (rojo, ámbar y verde), que se encienden de noche.
                mesh.DefaultExtra = new Vector4(0f, 0f, 0f, 1f);
                Color[] lights = { CityPalette.NeonRosa, CityPalette.CartelAmarillo, Color.Lerp(CityPalette.Hoja, CityPalette.NeonCian, 0.5f) };
                for (int i = 0; i < 3; i++)
                {
                    mesh.Solid(new Vector3(0f, 3.6f - i * 0.34f, s * 0.4f), forward, 0.24f, 0.24f, 0.08f, FacadeMaterial.Stone, lights[i]);
                }

                mesh.DefaultExtra = Vector4.zero;
            }

            // El letrero de la calle.
            if (detailed)
            {
                mesh.Solid(new Vector3(0f, 3.9f, 0f), Vector3.right, 0.08f, 0.24f, 1.1f, FacadeMaterial.Wall, Color.Lerp(CityPalette.Hoja, CityPalette.VerdeForja, 0.6f));
            }
        }
    }
}
