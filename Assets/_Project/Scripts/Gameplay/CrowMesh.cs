using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El cuervo de la Muerte, de caras planas y con el color en los vértices (sRGB, de la paleta): pico grueso y ganchudo, ojo de
    /// brasa, golilla erizada, patas recogidas, cola en cuña y alas con el brazo macizo y las plumas de la punta separadas como dedos.
    /// Mide casi lo mismo que la paloma (CityLife.Birds.cs) y lo mueve el mismo shader. uv.x: cuánto sube al aletear (la distancia
    /// al hombro); uv.y: 1 en la punta del ala, que va con retraso.
    /// </summary>
    internal static class CrowMesh
    {
        private const float Shoulder = 0.035f;

        internal static Mesh Create()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var uv = new List<Vector2>();
            Build(vertices, normals, colors, uv);

            var triangles = new int[vertices.Count];
            for (int i = 0; i < triangles.Length; i++)
            {
                triangles[i] = i;
            }

            var mesh = new Mesh { name = "Cuervo" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.triangles = triangles;
            // El aleteo sube las alas fuera de la malla quieta.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.2f);
            return mesh;
        }

        /// <summary>Los triángulos sueltos, cada uno con sus tres vértices.</summary>
        internal static void Build(List<Vector3> vertices, List<Vector3> normals, List<Color> colors, List<Vector2> uv)
        {
            // Todo es tinta: los tonos solo separan unas plumas de otras. Hueso y brasa, únicamente en pico, patas y ojos.
            Color ink = Color.Lerp(InkFx.Ink, InkFx.Asphalt, 0.14f);
            Color deep = InkFx.Ink;
            Color sheen = Color.Lerp(InkFx.Ink, InkFx.ShadowViolet, 0.17f);
            Color soft = Color.Lerp(InkFx.Ink, InkFx.ShadowViolet, 0.1f);
            Color horn = Color.Lerp(InkFx.InkBrown, InkFx.BoneDim, 0.8f);
            Color hornDark = Color.Lerp(InkFx.InkBrown, InkFx.BoneDim, 0.5f);

            void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color color, bool wing)
            {
                foreach (Vector3 p in new[] { a, b, c })
                {
                    vertices.Add(p);
                    normals.Add(normal);
                    colors.Add(color);
                    float reach = Mathf.Abs(p.x) - Shoulder;
                    uv.Add(wing && reach > 0f ? new Vector2(reach, Mathf.Clamp01((Mathf.Abs(p.x) - 0.2f) / 0.24f)) : Vector2.zero);
                }
            }

            // Cara de un volumen: la normal mira hacia fuera de un punto de dentro.
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Color color, bool wing = false)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                Triangle(a, b, c, Vector3.Dot(normal, (a + b + c) / 3f - inside) < 0f ? -normal : normal, color, wing);
            }

            // Pirámide: la base (cerrada, sin tapa) y la punta.
            void Spike(Vector3[] foot, Vector3 tip, Color color, bool wing = false)
            {
                Vector3 inside = tip;
                foreach (Vector3 p in foot)
                {
                    inside += p;
                }

                inside /= foot.Length + 1;
                for (int k = 0; k < foot.Length; k++)
                {
                    Face(foot[k], foot[(k + 1) % foot.Length], tip, inside, color, wing);
                }
            }

            // Pluma: estrecha en la raíz, ancha pasada la mitad y acabada en punta. La normal, algo ladeada, para que cada una
            // coja la luz a su manera.
            void Feather(Vector3 root, Vector3 tip, float rootWidth, float width, float tilt, Color color, bool wing)
            {
                Vector3 along = tip - root;
                Vector3 side = new Vector3(along.z, 0f, -along.x).normalized;
                Vector3 belly = root + along * 0.72f;
                Vector3 normal = (Vector3.up + side * (along.x < 0f ? -tilt : tilt)).normalized;
                Vector3 r0 = root - side * rootWidth, r1 = root + side * rootWidth, b0 = belly - side * width, b1 = belly + side * width;
                Triangle(r0, r1, b1, normal, color, wing);
                Triangle(r0, b1, b0, normal, color, wing);
                Triangle(b0, b1, tip, normal, color, wing);
            }

            // Cuerpo: seis lados, de la frente a la rabadilla (z, altura del centro, medio ancho, medio alto).
            float[,] rings =
            {
                { 0.178f, 0.058f, 0.021f, 0.02f },
                { 0.15f, 0.064f, 0.036f, 0.037f },
                { 0.108f, 0.055f, 0.037f, 0.039f },
                { 0.055f, 0.026f, 0.06f, 0.06f },
                { -0.035f, 0.016f, 0.056f, 0.05f },
                { -0.115f, 0.026f, 0.032f, 0.026f },
                { -0.165f, 0.033f, 0.012f, 0.008f },
            };
            Vector3 On(int ring, int k)
            {
                float angle = (k + 0.5f) * Mathf.PI / 3f;
                return new Vector3(Mathf.Sin(angle) * rings[ring, 2] * 1.1f, rings[ring, 1] + Mathf.Cos(angle) * rings[ring, 3] * 1.1f, rings[ring, 0]);
            }

            for (int r = 0; r + 1 < rings.GetLength(0); r++)
            {
                var inside = new Vector3(0f, 0.5f * (rings[r, 1] + rings[r + 1, 1]), 0.5f * (rings[r, 0] + rings[r + 1, 0]));
                for (int k = 0; k < 6; k++)
                {
                    int n = (k + 1) % 6;
                    Color color = k == 5 ? sheen : k == 0 || k == 4 ? soft : k == 2 ? deep : ink; // El lomo, con brillo; la tripa, la más oscura.
                    Face(On(r, k), On(r, n), On(r + 1, n), inside, color);
                    Face(On(r, k), On(r + 1, n), On(r + 1, k), inside, color);
                }
            }

            // Pico: la parte de arriba, gruesa y curvada hacia abajo en la punta; la de abajo, más corta.
            Vector3[] beak = { new(0f, 0.082f, 0.17f), new(0.019f, 0.057f, 0.174f), new(-0.019f, 0.057f, 0.174f) };
            Vector3[] bend = { new(0f, 0.071f, 0.226f), new(0.011f, 0.05f, 0.222f), new(-0.011f, 0.05f, 0.222f) };
            var beakInside = new Vector3(0f, 0.06f, 0.198f);
            for (int k = 0; k < 3; k++)
            {
                int n = (k + 1) % 3;
                Face(beak[k], beak[n], bend[n], beakInside, horn);
                Face(beak[k], bend[n], bend[k], beakInside, horn);
            }

            Spike(bend, new Vector3(0f, 0.036f, 0.257f), hornDark);
            Spike(new Vector3[] { new(0f, 0.032f, 0.172f), new(0.014f, 0.053f, 0.174f), new(-0.014f, 0.053f, 0.174f) }, new Vector3(0f, 0.041f, 0.228f), hornDark);

            // Golilla: tres mechones que cuelgan de la garganta hacia atrás.
            for (int k = -1; k <= 1; k++)
            {
                float x = k * 0.022f;
                float z = k == 0 ? 0.118f : 0.1f;
                Spike(new Vector3[] { new(x - 0.015f, 0.024f, z), new(x + 0.015f, 0.024f, z), new(x, 0.018f, z - 0.045f) },
                    new Vector3(x * 1.5f, -0.034f, z - 0.03f), k == 0 ? soft : ink);
            }

            // Cola en cuña: las plumas de fuera, más cortas y algo más bajas.
            for (int k = -2; k <= 2; k++)
            {
                int outer = Mathf.Abs(k);
                Feather(new Vector3(k * 0.007f, 0.036f - outer * 0.003f, -0.12f), new Vector3(k * 0.04f, 0.03f - outer * 0.005f, -0.34f + outer * 0.032f),
                    0.01f, 0.025f, 0.25f * k, outer == 1 ? soft : outer == 0 ? sheen : deep, false);
            }

            // Lo que va por parejas: ojos, patas y alas.
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 W(float x, float y, float z) => new(x * s, y, z);

                // Ojo: un rombo que sobresale de la cabeza.
                Vector3[] eye = { W(0.033f, 0.083f, 0.155f), W(0.034f, 0.073f, 0.168f), W(0.038f, 0.064f, 0.155f), W(0.038f, 0.074f, 0.141f) };
                Spike(eye, W(0.045f, 0.075f, 0.156f), InkFx.Ember);

                // Pata recogida, con tres garras.
                Vector3 ankle = W(0.024f, -0.05f, -0.07f);
                Spike(new[] { W(0.014f, -0.025f, -0.03f), W(0.036f, -0.022f, -0.03f), W(0.025f, -0.02f, -0.055f) }, ankle, hornDark);
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 toe = ankle + new Vector3(k * 0.007f, 0.004f, 0.006f);
                    Spike(new[] { toe + new Vector3(0.004f, 0f, 0f), toe - new Vector3(0.004f, 0f, 0f), toe + new Vector3(0f, 0.008f, 0f) },
                        ankle + new Vector3(k * 0.016f, -0.006f, -0.036f), horn);
                }

                // Brazo del ala, macizo: del hombro al codo y a la muñeca, cada vez más fino.
                Vector3[][] arm =
                {
                    new[] { W(0.03f, 0.058f, 0.04f), W(0.03f, 0.044f, 0.078f), W(0.03f, 0.026f, 0.04f) },
                    new[] { W(0.165f, 0.064f, 0.055f), W(0.165f, 0.052f, 0.09f), W(0.165f, 0.036f, 0.055f) },
                    new[] { W(0.27f, 0.058f, 0.035f), W(0.275f, 0.05f, 0.066f), W(0.27f, 0.041f, 0.035f) },
                };
                for (int j = 0; j < 2; j++)
                {
                    Vector3 inside = (arm[j][0] + arm[j][1] + arm[j][2] + arm[j + 1][0] + arm[j + 1][1] + arm[j + 1][2]) / 6f;
                    for (int k = 0; k < 3; k++)
                    {
                        int n = (k + 1) % 3;
                        Color color = k == 0 ? sheen : k == 1 ? ink : deep;
                        Face(arm[j][k], arm[j][n], arm[j + 1][n], inside, color, true);
                        Face(arm[j][k], arm[j + 1][n], arm[j + 1][k], inside, color, true);
                    }
                }

                Spike(arm[2], W(0.315f, 0.049f, 0.04f), ink, true);

                // Cobertoras: el manto que tapa la raíz de las plumas, con el borde en picos.
                Vector3[] top = { W(0.03f, 0.056f, 0.045f), W(0.1f, 0.06f, 0.052f), W(0.165f, 0.062f, 0.058f), W(0.22f, 0.059f, 0.048f), W(0.275f, 0.056f, 0.038f) };
                Vector3[] hem = { W(0.06f, 0.053f, -0.03f), W(0.13f, 0.055f, -0.026f), W(0.195f, 0.055f, -0.022f), W(0.255f, 0.053f, -0.02f) };
                for (int k = 0; k < 4; k++)
                {
                    Triangle(top[k], top[k + 1], hem[k], new Vector3(0f, 1f, k % 2 == 0 ? 0.12f : -0.12f).normalized, k % 2 == 0 ? soft : sheen, true);
                }

                // Secundarias: del cuerpo a la muñeca, casi juntas.
                for (int k = 0; k < 5; k++)
                {
                    float x = 0.055f + k * 0.048f;
                    Feather(W(x, 0.05f - 0.0015f * (k % 2), 0.06f), W(x + 0.008f + k * 0.006f, 0.046f, -0.1f - 0.008f * k), 0.029f, 0.029f,
                        k % 2 == 0 ? 0.2f : -0.1f, k % 2 == 0 ? ink : deep, true);
                }

                // Primarias: cinco dedos abiertos desde la muñeca, separados en la punta.
                for (int k = 0; k < 5; k++)
                {
                    float angle = Mathf.Lerp(-76f, 2f, k / 4f) * Mathf.Deg2Rad;
                    float length = k == 0 ? 0.165f : k == 4 ? 0.17f : 0.2f;
                    Vector3 root = W(0.268f + 0.006f * k, 0.051f - 0.0015f * k, 0.026f + 0.005f * k);
                    Feather(root, root + W(Mathf.Cos(angle) * length, -0.002f, Mathf.Sin(angle) * length), 0.014f, 0.024f,
                        k % 2 == 0 ? 0.25f : -0.1f, k % 2 == 0 ? soft : deep, true);
                }
            }
        }
    }
}
