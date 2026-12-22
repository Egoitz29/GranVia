using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Los Campos Elíseos (<see cref="StreetTheme.CamposEliseos"/>): aceras anchas con dos hileras de árboles a cada
    /// lado, farolas junto al bordillo, bancos, columnas Morris, quioscos, marquesinas, bocas de metro, carritos de
    /// crepes y terrazas pegadas a los cafés. En la punta oeste, los jardines: setos, césped con bosquetes, la fuente
    /// y la estatua, y la alameda que lleva hasta la Torre Eiffel. En la este, el Arco del Triunfo.
    /// Las medidas fijas están en <see cref="ParisPlan"/> (el suelo pinta los alcorques en los mismos sitios).
    /// </summary>
    public sealed partial class StreetDresser
    {
        private const float ParisLampLine = 18.6f;
        private const float ParisBenchLine = 25.2f;
        private const float ParisHedgeLine = 51.4f;

        private void DressParis()
        {
            Rect street = _layout.Street;
            Rect walkable = _layout.Walkable;
            float gardenEnd = ParisPlan.GardenEnd(street);

            // Primero lo grande y lo que va en un sitio fijo; luego las hileras rellenan lo que queda libre.
            ParisMonuments(street, walkable, gardenEnd);
            ParisSights(walkable, gardenEnd);
            ParisRows(walkable, gardenEnd);
            ParisTerraces(walkable, gardenEnd);
            ParisBollards(walkable);
            ParisGardens(street, walkable, gardenEnd);
        }

        // ---------------------------------------------------------------- Monumentos

        private void ParisMonuments(Rect street, Rect walkable, float gardenEnd)
        {
            // La fuente del jardín, en la acera norte, con su corro de bancos y macetas.
            float fountainX = gardenEnd - 55f;
            const float fountainZ = 34f;
            GameObject fountain = Place(_kit.fountain, fountainX, fountainZ, 0f);
            if (fountain != null)
            {
                FountainPosition = fountain.transform.position;
                Occupy(fountainX, fountainZ, 6.5f);
                Spots.Add(("La fuente del jardín", FountainPosition));
                for (int i = 0; i < 10; i++)
                {
                    float angle = (i + 0.5f) * Mathf.PI / 5f;
                    float x = fountainX + Mathf.Cos(angle) * 10.5f;
                    float z = fountainZ + Mathf.Sin(angle) * 9.4f;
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

            // Enfrente, la estatua del jardín en su cuadro de setos bajos.
            const float statueZ = -34f;
            if (Place(_kit.horseMonument, fountainX, statueZ, 90f) != null)
            {
                Occupy(fountainX, statueZ, 6.6f); // Todo el cuadro: la gente lo rodea por fuera.
                Spot("La estatua del jardín", fountainX, statueZ);
                if (_pieces != null)
                {
                    Vector3 c = Ground(fountainX, statueZ);
                    _pieces.Place("Setos de la estatua", (mesh, detailed) =>
                    {
                        for (int s = 0; s < 4; s++)
                        {
                            Quaternion turn = Quaternion.Euler(0f, 90f * s, 0f);
                            // Cada lado con un hueco en medio, por donde se entra a mirarla.
                            ParisLandmarks.Hedge(mesh, c + turn * new Vector3(-6f, 0f, 6f), c + turn * new Vector3(-1.6f, 0f, 6f), 0.75f, 0.7f, CityPalette.HojaOscura);
                            ParisLandmarks.Hedge(mesh, c + turn * new Vector3(1.6f, 0f, 6f), c + turn * new Vector3(6f, 0f, 6f), 0.75f, 0.7f, CityPalette.HojaOscura);
                        }
                    }, 0.05f);
                }
            }
        }

        private void ParisSights(Rect walkable, float gardenEnd)
        {
            Rect street = _layout.Street;
            if (_pieces != null)
            {
                // El Arco, en medio de la plaza de la Estrella, mirando a la avenida; el sol se pone detrás.
                float arcX = ParisPlan.ArcX(street);
                var arc = new Vector3(arcX, _layout.GroundHeight(arcX, _layout.AxisZ + 20f) - 0.25f, _layout.AxisZ);
                _pieces.Place("Arco del Triunfo", (mesh, detailed) => ParisLandmarks.ArcDeTriomphe(mesh, arc, Vector3.left, detailed), 0.3f, 0.0015f);

                // La Torre Eiffel, al fondo de los jardines.
                float eiffelX = ParisPlan.EiffelX(street);
                var tower = new Vector3(eiffelX, _layout.GroundHeight(eiffelX, _layout.AxisZ + 30f), _layout.AxisZ);
                _pieces.Place("Torre Eiffel", (mesh, detailed) => ParisLandmarks.EiffelTower(mesh, tower, detailed), 0.35f, 0.001f, 0.05f);
            }

            Spot("El Arco del Triunfo", walkable.xMax - 3f, 0f);
            Spot("La Torre Eiffel", walkable.xMin + 3f, 0f);

            // Quioscos de prensa entre las hileras de árboles.
            float[] kiosks = { gardenEnd - 95f, -128f, 196f };
            for (int i = 0; i < kiosks.Length; i++)
            {
                float x = kiosks[i];
                float z = (i % 2 == 0 ? 1f : -1f) * ParisBenchLine;
                if (Free(x, z, 3f) && Place(_kit.kiosk, x, z, 90f) != null)
                {
                    Occupy(x, z, 1.9f);
                    Spot("El quiosco de prensa", x, z);
                }
            }

            // Columnas Morris, que se miran de cerca.
            if (_pieces != null)
            {
                GameObject morris = _pieces.Template("Columna Morris", ParisLandmarks.MorrisColumn);
                float[] columns = { walkable.xMin + 28f, gardenEnd - 20f, -52f, 92f, 252f, walkable.xMax - 30f };
                for (int i = 0; i < columns.Length; i++)
                {
                    float x = columns[i];
                    float z = (i % 2 == 0 ? -1f : 1f) * ParisBenchLine;
                    if (!Free(x, z, 1.2f))
                    {
                        x += 4f;
                    }

                    if (!Free(x, z, 1.2f))
                    {
                        continue;
                    }

                    GameObject copy = _pieces.Spawn(morris, Ground(x, z), Range(0f, 360f));
                    Occupy(x, z, 0.95f);
                    Block(copy.transform.position, 0f, new Vector3(0f, 2.4f, 0f), new Vector3(1.4f, 4.8f, 1.4f), ~0);
                    Spot("La columna de carteles", x, z);
                }
            }

            // Carritos de crepes (el de café, con su vapor).
            float[] carts = { gardenEnd - 120f, -14f, 228f };
            for (int i = 0; i < carts.Length; i++)
            {
                float x = carts[i];
                float z = (i % 2 == 0 ? 1f : -1f) * 35f;
                if (Free(x, z, 2.5f) && Place(_kit.coffeeCart, x, z, Range(60f, 120f)) != null)
                {
                    Occupy(x, z, 1.5f);
                    Spot("El carrito de crepes", x, z);
                    Carts.Add(Ground(x, z));
                }
            }

            // Marquesinas junto al bordillo, con el lado abierto a la calzada.
            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float x in new[] { -160f, 132f, 318f })
                {
                    float shifted = x + side * 14f;
                    float z = side * 20.1f;
                    float yaw = side > 0 ? 180f : 0f;
                    GameObject stop = Free(shifted, z, 2.6f) ? Place(_kit.busStop, shifted, z, yaw) : null;
                    if (stop == null)
                    {
                        continue;
                    }

                    Spot("La parada del autobús", shifted, z);
                    Places.BusStop(stop.transform.position, yaw);
                    for (int i = -2; i <= 2; i++)
                    {
                        Occupy(shifted + i * 0.95f, z, 0.75f);
                    }

                    Seating(stop.transform.position, yaw, -0.32f, new Vector2(2.6f, 0.4f));
                }
            }

            // Bocas de metro entre la hilera de fuera y las terrazas (y una en el jardín).
            (float x, int side)[] metros = { (gardenEnd - 30f, -1), (-28f, 1), (286f, -1) };
            foreach ((float x, int side) in metros)
            {
                float z = side * 37.2f;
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

        // ---------------------------------------------------------------- Hileras

        private void ParisRows(Rect walkable, float gardenEnd)
        {
            float pitch = ParisPlan.TreePitch;
            int first = Mathf.CeilToInt((walkable.xMin + 3f) / pitch);
            int last = Mathf.FloorToInt((walkable.xMax - 3f) / pitch);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = first; k <= last; k++)
                {
                    float x = k * pitch;
                    float treeX = x + 0.5f * pitch;
                    bool garden = x < gardenEnd;
                    bool crossing = _layout.CrossingDistanceAt(x) < 6f;
                    bool sideStreet = _layout.SideStreetDistance(x) < 11f;

                    // Las dos hileras de plátanos, en sus alcorques.
                    if (_layout.CrossingDistanceAt(treeX) >= 5f && _layout.SideStreetDistance(treeX) >= 11f && treeX < walkable.xMax - 3f)
                    {
                        Tree(treeX, side * ParisPlan.InnerTrees, 1.05f);
                        Tree(treeX, side * ParisPlan.OuterTrees, 0.95f);
                    }

                    if (crossing || sideStreet)
                    {
                        continue;
                    }

                    // Farolas junto al bordillo, cada cuatro árboles; bancos y papeleras entre las hileras.
                    int slot = ((k % 12) + 12) % 12;
                    if (slot % 4 == 0)
                    {
                        Lamp(x, side * ParisLampLine);
                    }

                    if (slot == 2 || slot == 7)
                    {
                        Bench(x, side * ParisBenchLine, side > 0 ? 180f : 0f);
                    }
                    else if (slot == 10)
                    {
                        Single(_kit.litterBin, x, side * ParisBenchLine, 0f, 0.32f);
                    }

                    // En el jardín, bancos de espaldas al seto, mirando al paseo.
                    if (garden && slot % 3 == 1)
                    {
                        Bench(x, side * 48.6f, side > 0 ? 180f : 0f);
                    }

                    // Y alguna farola más junto a las fachadas (el jardín ya tiene las del seto).
                    if (!garden && slot == 6)
                    {
                        Lamp(x, side * 41.2f);
                    }
                }
            }
        }

        private void ParisTerraces(Rect walkable, float gardenEnd)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (float x = gardenEnd + 12f; x < walkable.xMax - 24f; x += Range(30f, 48f))
                {
                    if (_layout.SideStreetDistance(x) < 24f)
                    {
                        continue;
                    }

                    Terrace(x, side);
                }
            }
        }

        private void ParisBollards(Rect walkable)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float crossing in _layout.StreetCrossings)
                {
                    for (int i = -1; i <= 1; i += 2)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            Single(_kit.bollard, crossing + i * (3.1f + k * 1.5f), side * (_layout.Road + 0.6f), 0f, 0.16f);
                        }
                    }
                }

                foreach (float sideStreet in _layout.SideStreets)
                {
                    for (int i = -1; i <= 1; i += 2)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            Single(_kit.bollard, sideStreet + i * 6.4f, side * (_layout.Road + 1f + k * 1.7f), 0f, 0.16f);
                        }
                    }
                }
            }

            // Donde acaba la calzada, en los jardines: una fila de bolardos de bordillo a bordillo.
            for (float z = -_layout.Road + 1.2f; z < _layout.Road - 1f; z += 2.2f)
            {
                Single(_kit.bollard, walkable.xMin - 0.6f, z, 0f, 0.16f);
            }
        }

        // ---------------------------------------------------------------- Jardines

        private void ParisGardens(Rect street, Rect walkable, float gardenEnd)
        {
            float eiffelX = ParisPlan.EiffelX(street);
            float groundWest = street.xMin - Mathf.Max(60f, StreetLayout.EndLength + 1f) - ParisPlan.WestGround;
            float groundEast = street.xMax + Mathf.Max(60f, StreetLayout.EndLength + 1f) + ParisPlan.EastGround;
            const float allee = 18.6f;   // Borde de la alameda de arena que lleva a la torre.
            const float square = 58f;    // Medio lado de la explanada de la torre.

            if (_pieces != null)
            {
                float axis = _layout.AxisZ;
                float endX = walkable.xMin - 1.6f;
                _pieces.Place("Setos del jardín", (mesh, detailed) =>
                {
                    Color hedge = CityPalette.HojaOscura;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float z = axis + side * ParisHedgeLine;

                        // Junto a las aceras del jardín, con un paso cada 40 m hacia el césped.
                        for (float x = endX; x < gardenEnd - 2f; x += 40f)
                        {
                            float to = Mathf.Min(x + 36f, gardenEnd - 2f);
                            ParisLandmarks.Hedge(mesh, Ground3(x, z), Ground3(to, z), 1.15f, 1.1f, hedge);
                        }

                        // Cierre del jardín donde acaba la avenida, dejando abierta la alameda.
                        ParisLandmarks.Hedge(mesh, Ground3(endX, axis + side * (allee + 0.4f)), Ground3(endX, z), 1.15f, 1.1f, hedge);

                        // A lo largo de la alameda, hasta la explanada de la torre.
                        float zAllee = axis + side * allee;
                        for (float x = endX - 2f; x > eiffelX + square + 2f; x -= 34f)
                        {
                            float to = Mathf.Max(x - 30f, eiffelX + square + 2f);
                            ParisLandmarks.Hedge(mesh, Ground3(x, zAllee), Ground3(to, zAllee), 0.9f, 0.9f, CityPalette.Hoja);
                        }
                    }
                }, 0.02f, 0.0015f, 0.06f);
            }

            // Bosquetes de los jardines: castaños más altos que los de la avenida, tras los setos.
            for (float x = groundWest + 8f; x < gardenEnd - 4f; x += 10.5f)
            {
                for (float z = 62f; z < 106f; z += 10.5f)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float jx = x + Range(-2.5f, 2.5f);
                        float jz = side * (z + Range(-2.5f, 2.5f));
                        if (Mathf.Abs(jx - eiffelX) < square + 4f && Mathf.Abs(jz) < square + 6f)
                        {
                            continue; // La explanada de la torre, despejada.
                        }

                        if (_random.NextDouble() < 0.22)
                        {
                            continue;
                        }

                        Tree(jx, jz, Range(1.15f, 1.45f));
                    }
                }
            }

            // Hileras a lo largo de la alameda, hasta la explanada.
            for (float x = walkable.xMin - 8f; x > eiffelX + square + 6f; x -= 9f)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Tree(x, side * 26f, 1.1f);
                    Tree(x, side * 38f, 1.2f);
                }
            }

            // Farolas en la alameda (se ven de noche camino de la torre).
            for (float x = walkable.xMin - 14f; x > eiffelX + square; x -= 27f)
            {
                Lamp(x, allee - 1.4f);
                Lamp(x, -allee + 1.4f);
            }

            // Un telón de árboles detrás de la torre y otro detrás del Arco: donde se acaba el suelo no se ve el vacío.
            for (float z = -104f; z <= 104f; z += 9f)
            {
                Tree(groundWest + 10f + Range(-2f, 2f), z, Range(1.3f, 1.6f));
                Tree(groundWest + 20f + Range(-2f, 2f), z + 4.5f, Range(1.3f, 1.6f));
            }

            for (float z = -46f; z <= 46f; z += 8f)
            {
                Tree(groundEast - 12f + Range(-1.5f, 1.5f), z, Range(1.2f, 1.45f));
                Tree(groundEast - 24f + Range(-1.5f, 1.5f), z + 4f, Range(1.2f, 1.45f));
            }
        }

        /// <summary>Punto a ras de suelo; z desde el eje de la avenida.</summary>
        private Vector3 Ground(float x, float z)
        {
            float worldZ = _layout.AxisZ + z;
            return new Vector3(x, _layout.GroundHeight(x, worldZ), worldZ);
        }

        /// <summary>Punto a ras de suelo; z en coordenadas de mundo.</summary>
        private Vector3 Ground3(float x, float worldZ)
        {
            return new Vector3(x, _layout.GroundHeight(x, worldZ), worldZ);
        }
    }
}
