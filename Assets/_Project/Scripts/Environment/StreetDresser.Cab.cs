using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// El taxi amarillo de Times Square: berlina de 4,8 x 1,9 m con el pie en el origen y el morro hacia +Z. La
    /// carrocería son tiras de caras planas entre cortes a lo largo de Z, con los pasos de rueda recortados; la cabina,
    /// anillos de ocho puntos (las esquinas achaflanadas son los montantes) con los cristales un pelo por fuera.
    /// Las cajas donde descansan los muertos (<see cref="TimesRoads"/>) siguen estas medidas: si cambian aquí, allí también.
    /// </summary>
    public sealed partial class StreetDresser
    {
        private const float CabSide = 0.95f;       // Medio ancho de las puertas.
        private const float CabSill = 0.28f;       // Bajos.
        private const float CabBulge = 0.46f;      // De aquí a la cintura, la chapa es vertical.
        private const float CabBelt = 0.8f;
        private const float CabNose = 2.4f;
        private const float CabAxle = 1.5f;
        private const float CabArch = 0.42f;       // Radio del paso de rueda.
        private const float CabWheel = 0.34f;
        private const float CabDecal = 0.006f;     // Lo pintado, este pelo por fuera de la chapa.

        private static void Cab(CityMesh mesh, bool detailed)
        {
            CabBody(mesh, detailed);
            CabCabin(mesh, detailed);
            CabEnds(mesh, detailed);
            CabLivery(mesh, detailed);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                CabTyre(mesh, sx, CabAxle, detailed);
                CabTyre(mesh, sx, -CabAxle, detailed);
            }
        }

        /// <summary>Cuadrilátero plano vuelto hacia <paramref name="facing"/>; vale con dos vértices juntos (triángulo).</summary>
        private static void CabFace(CityMesh mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, Color color,
            FacadeMaterial material = FacadeMaterial.Iron)
        {
            Vector3 normal = Vector3.Cross(d - b, c - a);
            if (normal.sqrMagnitude < 1e-9f)
            {
                return;
            }

            normal.Normalize();
            if (Vector3.Dot(normal, facing) < 0f)
            {
                mesh.Quad(b, a, d, c, -normal, material, color, Vector2.zero, Vector2.one);
            }
            else
            {
                mesh.Quad(a, b, c, d, normal, material, color, Vector2.zero, Vector2.one);
            }
        }

        // ---------------------------------------------------------------- Carrocería

        /// <summary>Alto de la chapa de arriba (capó, cintura y maletero) en cada corte.</summary>
        private static float CabTop(float z)
        {
            if (z > 0.95f)
            {
                return z > 2.25f ? Mathf.Lerp(0.93f, 0.84f, (z - 2.25f) / 0.15f) : Mathf.Lerp(1.01f, 0.93f, (z - 0.95f) / 1.3f);
            }

            return z < -2.25f ? Mathf.Lerp(0.98f, 0.9f, (-2.25f - z) / 0.15f) : 1.01f - 0.03f * Mathf.Clamp01((-1.4f - z) / 0.85f);
        }

        /// <summary>El morro y la trasera se cierran en planta: esquinas redondeadas, no un cajón.</summary>
        private static float CabTaper(float z)
        {
            float end = Mathf.Abs(z);
            return end > 2.25f ? Mathf.Lerp(0.955f, 0.86f, (end - 2.25f) / 0.15f) : Mathf.Lerp(1f, 0.955f, (end - 1.95f) / 0.3f);
        }

        private static float CabLow(float z)
        {
            float d = Mathf.Abs(z) - CabAxle;
            float arch = CabArch * CabArch - d * d;
            return arch > 0f ? Mathf.Max(CabSill, CabWheel + Mathf.Sqrt(arch)) : CabSill;
        }

        private static float CabSideX(float y)
        {
            if (y < CabBulge)
            {
                return Mathf.Lerp(0.88f, CabSide, (y - CabSill) / (CabBulge - CabSill));
            }

            return y < CabBelt ? CabSide : Mathf.Lerp(CabSide, 0.88f, (y - CabBelt) / 0.21f);
        }

        private static float[] CabCuts(bool detailed)
        {
            int arc = detailed ? 8 : 4;
            var cuts = new float[2 * (arc + 1) + 6];
            int n = 0;
            cuts[n++] = CabNose;
            cuts[n++] = 2.25f;
            float reach = Mathf.Sqrt(CabArch * CabArch - (CabWheel - CabSill) * (CabWheel - CabSill));
            for (int i = 0; i <= arc; i++)
            {
                cuts[n++] = CabAxle + reach * Mathf.Cos(Mathf.PI * i / arc);
            }

            cuts[n++] = 0.95f;
            cuts[n++] = -1.0f;
            for (int i = 0; i <= arc; i++)
            {
                cuts[n++] = -CabAxle + reach * Mathf.Cos(Mathf.PI * i / arc);
            }

            cuts[n++] = -2.25f;
            cuts[n] = -CabNose;
            return cuts;
        }

        private static void CabBody(CityMesh mesh, bool detailed)
        {
            Color yellow = CityPalette.CartelAmarillo;
            Color dark = CityPalette.Fundicion;
            float[] cuts = CabCuts(detailed);
            for (int i = 0; i < cuts.Length - 1; i++)
            {
                float z0 = cuts[i], z1 = cuts[i + 1];
                float low0 = CabLow(z0), low1 = CabLow(z1), top0 = CabTop(z0), top1 = CabTop(z1);
                bool arch = low0 > CabSill + 0.01f || low1 > CabSill + 0.01f;
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 side = Vector3.right * s;
                    Vector3 Skin(float y, float z) => new Vector3(s * CabSideX(y) * CabTaper(z), y, z);
                    float mid0 = Mathf.Max(CabBulge, low0), mid1 = Mathf.Max(CabBulge, low1);
                    CabFace(mesh, Skin(low0, z0), Skin(low1, z1), Skin(mid1, z1), Skin(mid0, z0), side, yellow * 0.9f);
                    CabFace(mesh, Skin(mid0, z0), Skin(mid1, z1), Skin(CabBelt, z1), Skin(CabBelt, z0), side, yellow);
                    var edge0 = new Vector3(s * 0.88f * CabTaper(z0), top0, z0);
                    var edge1 = new Vector3(s * 0.88f * CabTaper(z1), top1, z1);
                    CabFace(mesh, Skin(CabBelt, z0), Skin(CabBelt, z1), edge1, edge0, side, yellow);

                    // Arriba: un canto achaflanado y el paño, algo abombado hacia el centro.
                    var crease0 = new Vector3(s * 0.74f * CabTaper(z0), top0 + 0.03f, z0);
                    var crease1 = new Vector3(s * 0.74f * CabTaper(z1), top1 + 0.03f, z1);
                    CabFace(mesh, edge0, edge1, crease1, crease0, Vector3.up, yellow);
                    CabFace(mesh, crease0, crease1, new Vector3(0f, top1 + 0.045f, z1), new Vector3(0f, top0 + 0.045f, z0), Vector3.up, yellow);

                    if (!arch)
                    {
                        continue;
                    }

                    // El hueco de la rueda: el forro y el fondo, oscuros.
                    Vector3 inner = Vector3.left * (s * 0.36f);
                    float axle = z0 > 0f ? CabAxle : -CabAxle;
                    Vector3 toAxle = new Vector3(0f, CabWheel, axle) - new Vector3(0f, 0.5f * (low0 + low1), 0.5f * (z0 + z1));
                    CabFace(mesh, Skin(low0, z0), Skin(low1, z1), Skin(low1, z1) + inner, Skin(low0, z0) + inner, toAxle, dark);
                    var floor0 = new Vector3(s * 0.58f, CabSill - 0.06f, z0);
                    var floor1 = new Vector3(s * 0.58f, CabSill - 0.06f, z1);
                    CabFace(mesh, floor0, floor1, new Vector3(floor1.x, low1, z1), new Vector3(floor0.x, low0, z0), side, dark);
                }
            }

            // Frente y trasera, y los bajos.
            for (int e = -1; e <= 1; e += 2)
            {
                float z = e * CabNose, k = CabTaper(z), top = CabTop(z);
                Vector3 forward = Vector3.forward * e;
                Vector3 P(float x, float y) => new Vector3(x * k, y, z);
                CabFace(mesh, P(-0.88f, CabSill), P(0.88f, CabSill), P(CabSide, CabBulge), P(-CabSide, CabBulge), forward, yellow * 0.9f);
                CabFace(mesh, P(-CabSide, CabBulge), P(CabSide, CabBulge), P(CabSide, CabBelt), P(-CabSide, CabBelt), forward, yellow);
                CabFace(mesh, P(-CabSide, CabBelt), P(CabSide, CabBelt), P(0.88f, top), P(-0.88f, top), forward, yellow);
                CabFace(mesh, P(-0.88f, top), P(0.88f, top), P(0.74f, top + 0.03f), P(-0.74f, top + 0.03f), forward, yellow);
                CabFace(mesh, P(-0.74f, top + 0.03f), P(0.74f, top + 0.03f), P(0f, top + 0.045f), P(0f, top + 0.045f), forward, yellow);
            }

            CabFace(mesh, new Vector3(-0.6f, CabSill - 0.05f, 2.3f), new Vector3(0.6f, CabSill - 0.05f, 2.3f),
                new Vector3(0.6f, CabSill - 0.05f, -2.3f), new Vector3(-0.6f, CabSill - 0.05f, -2.3f), Vector3.down, dark);
        }

        // ---------------------------------------------------------------- Cabina

        /// <summary>Anillo de la cabina: rectángulo con las esquinas cortadas. Las caras pares son frente, derecha, trasera e izquierda.</summary>
        private static Vector3[] CabRing(float y, float half, float front, float back, float cut)
        {
            return new[]
            {
                new Vector3(-half + cut, y, front), new Vector3(half - cut, y, front),
                new Vector3(half, y, front - cut), new Vector3(half, y, back + cut),
                new Vector3(half - cut, y, back), new Vector3(-half + cut, y, back),
                new Vector3(-half, y, back + cut), new Vector3(-half, y, front - cut),
            };
        }

        private static void CabCabin(CityMesh mesh, bool detailed)
        {
            Color yellow = CityPalette.CartelAmarillo;
            Color glass = Color.Lerp(CityPalette.Pizarra, CityPalette.Fundicion, 0.55f);
            Color shine = Color.Lerp(CityPalette.Pizarra, CityPalette.Cristal, 0.45f);
            Vector3[] sill = CabRing(0.99f, 0.84f, 1.02f, -1.5f, 0.07f);
            Vector3[] eave = CabRing(1.57f, 0.69f, 0.36f, -1.0f, 0.07f);
            Vector3[] roof = CabRing(1.65f, 0.6f, 0.24f, -0.88f, 0.07f);
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8;
                Vector3 away = 0.5f * (sill[i] + sill[j]) - new Vector3(0f, 0.99f, -0.24f);
                CabFace(mesh, sill[i], sill[j], eave[j], eave[i], away, yellow);
                CabFace(mesh, eave[i], eave[j], roof[j], roof[i], away + Vector3.up, yellow);
                Vector3 crown = new Vector3(0f, 1.68f, -0.32f);
                CabFace(mesh, roof[i], roof[j], crown, crown, Vector3.up, yellow);
            }

            // Un trozo de la cara i, en fracciones de su ancho y su alto, un pelo por fuera.
            void Pane(int i, float u0, float u1, float v0, float v1, float lean, float lift, Color color)
            {
                Vector3 a = sill[i], b = sill[(i + 1) % 8], c = eave[(i + 1) % 8], d = eave[i];
                Vector3 normal = Vector3.Cross(d - b, c - a).normalized;
                if (Vector3.Dot(normal, 0.5f * (a + b) - new Vector3(0f, 0.99f, -0.24f)) < 0f)
                {
                    normal = -normal;
                }

                Vector3 At(float u, float v) => Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), v) + normal * lift;
                CabFace(mesh, At(u0, v0), At(u1, v0), At(u1 + lean, v1), At(u0 + lean, v1), normal, color);
            }

            for (int i = 0; i < 8; i += 2)
            {
                bool flank = i == 2 || i == 6;
                if (!flank)
                {
                    Pane(i, 0.03f, 0.97f, 0.1f, 0.94f, 0f, CabDecal, glass);
                    if (detailed)
                    {
                        Pane(i, 0.16f, 0.3f, 0.1f, 0.94f, 0.12f, 2f * CabDecal, shine);
                        Pane(i, 0.34f, 0.38f, 0.1f, 0.94f, 0.12f, 2f * CabDecal, shine);
                    }

                    continue;
                }

                // Costados: ventanilla de delante y de detrás, con el montante en medio (las caras 2 y 6 van en sentido contrario).
                float post = i == 2 ? 0.43f : 0.57f;
                Pane(i, 0.04f, post - 0.025f, 0.1f, 0.9f, 0f, CabDecal, glass);
                Pane(i, post + 0.025f, 0.96f, 0.1f, 0.9f, 0f, CabDecal, glass);
                if (detailed)
                {
                    Pane(i, 0.15f, 0.23f, 0.1f, 0.9f, 0.06f, 2f * CabDecal, shine);
                    Pane(i, post + 0.12f, post + 0.2f, 0.1f, 0.9f, 0.06f, 2f * CabDecal, shine);
                }
            }

            // El rótulo del techo: peana negra y caja que se enciende de noche.
            mesh.Solid(new Vector3(0f, 1.64f, -0.3f), Vector3.forward, 0.86f, 0.07f, 0.3f, FacadeMaterial.Iron, CityPalette.Fundicion);
            mesh.DefaultExtra = new Vector4(0f, 0f, 0f, 1f);
            mesh.Solid(new Vector3(0f, 1.71f, -0.3f), Vector3.forward, 0.78f, 0.24f, 0.22f, FacadeMaterial.Stone, CityPalette.Cornisa);
            mesh.DefaultExtra = Vector4.zero;
            for (int e = -1; e <= 1; e += 2)
            {
                var face = new CityFace(new Vector3(0f, 0f, -0.3f + e * 0.11f), Vector3.forward * e);
                CabWord(mesh, face, "TAXI", 0f, 1.755f, 0.15f, 0.12f, 0.03f, CityPalette.Fundicion);
            }

            if (!detailed)
            {
                return;
            }

            // Retrovisores y limpiaparabrisas.
            for (int s = -1; s <= 1; s += 2)
            {
                mesh.Solid(new Vector3(s * 0.9f, 1.02f, 0.72f), Vector3.forward, 0.14f, 0.05f, 0.06f, FacadeMaterial.Iron, CityPalette.Fundicion);
                mesh.Solid(new Vector3(s * 1.0f, 1.0f, 0.72f), Vector3.forward, 0.2f, 0.15f, 0.12f, FacadeMaterial.Iron, yellow);
                var mirror = new CityFace(new Vector3(s * 1.0f, 1.0f, 0.66f), Vector3.back);
                mesh.Panel(mirror, -0.07f, 0.07f, 0.03f, 0.12f, CabDecal, FacadeMaterial.Iron, shine);
            }

            Pane(0, 0.14f, 0.5f, 0.11f, 0.15f, 0f, 3f * CabDecal, CityPalette.Fundicion);
            Pane(0, 0.54f, 0.9f, 0.11f, 0.15f, 0f, 3f * CabDecal, CityPalette.Fundicion);
        }

        // ---------------------------------------------------------------- Morro y trasera

        private static void CabEnds(CityMesh mesh, bool detailed)
        {
            Color steel = CityPalette.Granito;
            Color dark = CityPalette.Fundicion;
            var lit = new Vector4(0f, 0f, 0f, 1f);
            for (int e = -1; e <= 1; e += 2)
            {
                // Paragolpes: la barra y sus puntas, que doblan la esquina.
                mesh.Solid(new Vector3(0f, 0.3f, e * 2.4f), Vector3.forward, 1.72f, 0.2f, 0.2f, FacadeMaterial.Iron, steel);
                for (int s = -1; s <= 1; s += 2)
                {
                    mesh.Solid(new Vector3(s * 0.84f, 0.3f, e * 2.25f), Vector3.forward, 0.2f, 0.2f, 0.34f, FacadeMaterial.Iron, steel);
                }

                var face = new CityFace(new Vector3(0f, 0f, e * CabNose), Vector3.forward * e);
                for (int s = -1; s <= 1; s += 2)
                {
                    // Faro con su marco oscuro; detrás, el piloto rojo, más ancho. Por fuera, el intermitente.
                    float inner = e > 0 ? 0.47f : 0.36f;
                    float u0 = s > 0 ? inner : -0.79f, u1 = s > 0 ? 0.79f : -inner;
                    mesh.Box(face, u0, u1, 0.56f, 0.8f, 0f, 0.025f, FacadeMaterial.Iron, dark);
                    mesh.DefaultExtra = lit;
                    float amber0 = s > 0 ? 0.7f : -0.77f, amber1 = s > 0 ? 0.77f : -0.7f;
                    float lens0 = s > 0 ? inner + 0.02f : -0.68f, lens1 = s > 0 ? 0.68f : -inner - 0.02f;
                    mesh.Box(face, lens0, lens1, 0.58f, 0.78f, 0.02f, 0.06f, FacadeMaterial.Stone,
                        e > 0 ? CityPalette.Cornisa : CityPalette.ToldoRojo);
                    mesh.Box(face, amber0, amber1, 0.58f, 0.78f, 0.02f, 0.05f, FacadeMaterial.Stone,
                        Color.Lerp(CityPalette.ToldoRojo, CityPalette.CartelAmarillo, 0.45f));
                    mesh.DefaultExtra = Vector4.zero;
                }

                if (e > 0)
                {
                    // Calandra: marco de acero, fondo oscuro y lamas.
                    mesh.Box(face, -0.43f, 0.43f, 0.56f, 0.81f, 0f, 0.035f, FacadeMaterial.Iron, steel);
                    mesh.Panel(face, -0.39f, 0.39f, 0.595f, 0.775f, 0.035f + CabDecal, FacadeMaterial.Iron, dark);
                    if (detailed)
                    {
                        for (int i = -4; i <= 4; i++)
                        {
                            mesh.Box(face, i * 0.08f - 0.012f, i * 0.08f + 0.012f, 0.595f, 0.775f, 0.03f, 0.06f, FacadeMaterial.Iron, steel);
                        }
                    }
                }

                if (!detailed)
                {
                    continue;
                }

                // Goma del paragolpes y matrícula.
                mesh.Box(face, -0.84f, 0.84f, 0.38f, 0.43f, 0.09f, 0.115f, FacadeMaterial.Iron, dark);
                float plate = e > 0 ? 0.31f : 0.6f, stand = e > 0 ? 0.125f : 0.01f;
                mesh.Panel(face, -0.17f, 0.17f, plate, plate + 0.16f, stand, FacadeMaterial.Iron, CityPalette.CartelAzul);
                mesh.Panel(face, -0.155f, 0.155f, plate + 0.015f, plate + 0.145f, stand + CabDecal, FacadeMaterial.Iron, CityPalette.Cornisa);
                for (int i = 0; i < 5; i++)
                {
                    float u = -0.12f + i * 0.053f;
                    mesh.Panel(face, u, u + 0.03f, plate + 0.045f, plate + 0.115f, stand + 2f * CabDecal, FacadeMaterial.Iron, dark);
                }
            }
        }

        // ---------------------------------------------------------------- Lo pintado

        private static void CabLivery(CityMesh mesh, bool detailed)
        {
            Color yellow = CityPalette.CartelAmarillo;
            Color dark = CityPalette.Fundicion;
            const float from = -1.02f, to = 1.02f, low = 0.65f, high = 0.79f;
            const int checks = 28;
            for (int s = -1; s <= 1; s += 2)
            {
                var face = new CityFace(new Vector3(s * CabSide, 0f, 0f), Vector3.right * s);
                if (!detailed)
                {
                    // De lejos los cuadros parpadearían: una franja con su color medio.
                    mesh.Panel(face, from, to, low, high, CabDecal, FacadeMaterial.Iron, Color.Lerp(yellow, dark, 0.6f));
                    continue;
                }

                // Franja de cuadros, a dos filas.
                const float step = (to - from) / checks;
                for (int i = 0; i < checks; i++)
                {
                    float v = i % 2 == 0 ? low : 0.5f * (low + high);
                    mesh.Panel(face, from + i * step, from + (i + 1) * step, v, v + 0.5f * (high - low), CabDecal, FacadeMaterial.Iron, dark);
                }

                // «NYC» en la puerta de delante y «TAXI» en la de detrás.
                float ahead = face.Right.z; // +1 si la derecha de quien mira es el morro.
                CabWord(mesh, face, "NYC", 0.5f * ahead, 0.455f, 0.15f, 0.12f, 0.028f, dark);
                CabWord(mesh, face, "TAXI", -0.5f * ahead, 0.455f, 0.15f, 0.12f, 0.028f, dark);

                // Juntas de las puertas, siguiendo la chapa, y los tiradores.
                Vector3 side = Vector3.right * s;
                foreach (float z in new[] { 0.99f, 0.0f, -1.03f })
                {
                    float[] heights = { CabSill + 0.04f, CabBulge, CabBelt, 0.99f };
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 At(float y, float dz) => new Vector3(s * (CabSideX(y) + 1.5f * CabDecal), y, z + dz);
                        CabFace(mesh, At(heights[k], -0.008f), At(heights[k], 0.008f), At(heights[k + 1], 0.008f), At(heights[k + 1], -0.008f),
                            side, dark);
                    }
                }

                foreach (float z in new[] { 0.16f, -0.87f })
                {
                    mesh.Box(face, ahead * z - 0.08f, ahead * z + 0.08f, 0.835f, 0.87f, -0.03f, 0.02f, FacadeMaterial.Iron, CityPalette.Granito);
                }
            }
        }

        /// <summary>Palabra de palo seco, centrada en u y con el pie en v, hecha de trazos (solo las letras del taxi).</summary>
        private static void CabWord(CityMesh mesh, in CityFace face, string word, float u, float v, float height, float width, float stroke, Color color)
        {
            const float gap = 0.035f;
            float left = u - 0.5f * (word.Length * width + (word.Length - 1) * gap);
            foreach (char letter in word)
            {
                // Cada trazo: de (x0, y0) a (x1, y1) en fracciones de la letra.
                Vector4[] strokes = letter switch
                {
                    'T' => new[] { new Vector4(0f, 1f, 1f, 1f), new Vector4(0.5f, 0f, 0.5f, 1f) },
                    'A' => new[] { new Vector4(0f, 0f, 0.5f, 1f), new Vector4(1f, 0f, 0.5f, 1f), new Vector4(0.2f, 0.3f, 0.8f, 0.3f) },
                    'X' => new[] { new Vector4(0f, 0f, 1f, 1f), new Vector4(1f, 0f, 0f, 1f) },
                    'N' => new[] { new Vector4(0f, 0f, 0f, 1f), new Vector4(1f, 0f, 1f, 1f), new Vector4(1f, 0f, 0f, 1f) },
                    'Y' => new[] { new Vector4(0f, 1f, 0.5f, 0.5f), new Vector4(1f, 1f, 0.5f, 0.5f), new Vector4(0.5f, 0f, 0.5f, 0.5f) },
                    'C' => new[] { new Vector4(0f, 0f, 0f, 1f), new Vector4(0f, 1f, 1f, 1f), new Vector4(0f, 0f, 1f, 0f) },
                    _ => new[] { new Vector4(0.5f, 0f, 0.5f, 1f) }, // I
                };
                foreach (Vector4 line in strokes)
                {
                    // El trazo entero cabe en la caja de la letra; los inclinados y verticales, con el corte horizontal.
                    float half = 0.5f * stroke, w = width - stroke;
                    float x0 = left + half + line.x * w, x1 = left + half + line.z * w;
                    if (Mathf.Approximately(line.y, line.w))
                    {
                        float y = v + half + line.y * (height - stroke);
                        mesh.Panel(face, x0 - half, x1 + half, y - half, y + half, CabDecal, FacadeMaterial.Iron, color);
                        continue;
                    }

                    float y0 = v + line.y * height, y1 = v + line.w * height;
                    CabFace(mesh, face.At(x0 - half, y0, CabDecal), face.At(x0 + half, y0, CabDecal),
                        face.At(x1 + half, y1, CabDecal), face.At(x1 - half, y1, CabDecal), face.Normal, color);
                }

                left += width + gap;
            }
        }

        // ---------------------------------------------------------------- Ruedas

        /// <summary>Rueda: banda y flanco negros, llanta de acero con radios y tapacubos.</summary>
        private static void CabTyre(CityMesh mesh, int side, float axle, bool detailed)
        {
            Color tyre = Color.Lerp(CityPalette.Fundicion, CityPalette.Tinta, 0.5f);
            Color rim = CityPalette.Granito, slot = CityPalette.GranitoOscuro;
            int sides = detailed ? 14 : 8;
            var center = new Vector3(0f, CabWheel - 0.006f, axle);
            Vector3 outward = Vector3.right * side;
            for (int i = 0; i < sides; i++)
            {
                float a0 = (i + 0.5f) * Mathf.PI * 2f / sides, a1 = (i + 1.5f) * Mathf.PI * 2f / sides;
                var d0 = new Vector3(0f, Mathf.Sin(a0), Mathf.Cos(a0));
                var d1 = new Vector3(0f, Mathf.Sin(a1), Mathf.Cos(a1));
                Vector3 At(Vector3 d, float radius, float x) => center + d * radius + outward * x;
                void Band(float r0, float x0, float r1, float x1, Vector3 facing, Color color) =>
                    CabFace(mesh, At(d0, r0, x0), At(d1, r0, x0), At(d1, r1, x1), At(d0, r1, x1), facing, color);

                Band(CabWheel, 0.66f, CabWheel, 0.87f, d0 + d1, tyre);
                Band(CabWheel, 0.87f, 0.3f, 0.91f, d0 + d1 + outward, tyre);
                Band(0.3f, 0.91f, 0.225f, 0.91f, outward, tyre);
                if (!detailed)
                {
                    Band(0.225f, 0.91f, 0f, 0.91f, outward, rim);
                    continue;
                }

                Band(0.225f, 0.91f, 0.2f, 0.88f, outward, rim);
                Band(0.2f, 0.88f, 0.085f, 0.895f, outward, i % 2 == 0 ? rim : slot);
                Band(0.085f, 0.895f, 0.06f, 0.92f, d0 + d1 + outward, rim);
                Band(0.06f, 0.92f, 0f, 0.925f, outward, rim);
            }
        }
    }
}
