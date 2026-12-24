using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Los monumentos y piezas de París hechos con <see cref="CityMesh"/> (material de fachadas, estilo de
    /// Docs/GuiaDeEstilo.md: volúmenes gruesos, biseles, color plano de la paleta): el Arco del Triunfo, la Torre
    /// Eiffel, los setos de los jardines y las columnas Morris. Las medidas son las de verdad, algo engordadas;
    /// la torre, a tres cuartos de su altura para que quepa en la niebla de noche.
    /// </summary>
    public static class ParisLandmarks
    {
        // ---------------------------------------------------------------- Arco del Triunfo

        private const float ArcHalfWidth = 22.5f;   // 45 m de frente.
        private const float ArcHalfDepth = 11f;     // 22 m de fondo.
        private const float ArcEntablature = 36f;   // Donde acaban los machones y empieza el friso.
        private const float ArcTop = 50f;
        private const float MainHalf = 7.3f;        // Arco grande: 14,6 m de luz...
        private const float MainSpring = 21.7f;    // ...y la clave a 29 m.
        private const float SideHalf = 4.2f;        // Arcos de los costados: 8,4 m de luz...
        private const float SideSpring = 14.5f;     // ...y la clave a 18,7 m.

        /// <summary>
        /// El Arco del Triunfo con el pie en <paramref name="center"/> y el frente hacia <paramref name="forward"/>.
        /// Cuatro machones, bóveda grande y bóvedas de los costados con casetones, imposta, archivolta, los cuatro
        /// grupos escultóricos, paneles en relieve, friso, cornisa, ático con escudos y la bandera colgando del arco.
        /// De noche lo iluminan focos (piedra con uv1.w = 1).
        /// </summary>
        public static void ArcDeTriomphe(CityMesh mesh, Vector3 center, Vector3 forward, bool detailed)
        {
            // La misma piedra en todo: molduras claras, figuras del tono del muro y, detrás de ellas, el fondo en sombra.
            Color stone = Color.Lerp(CityPalette.Crema, CityPalette.Arena, 0.3f);
            Color trim = CityPalette.Cornisa;
            Color carve = Color.Lerp(stone, trim, 0.2f);
            Color hollow = Color.Lerp(stone, CityPalette.LosaOscura, 0.45f) * 0.88f;
            mesh.DefaultExtra = new Vector4(0f, 0f, 0f, 1f); // Focos de noche.
            int segments = detailed ? 18 : 8;

            Vector3 n = forward.normalized;
            Vector3 r = Vector3.Cross(n, Vector3.up);
            float hw = ArcHalfWidth, hd = ArcHalfDepth;
            var front = new CityFace(center + n * hd - r * hw, n);
            var back = new CityFace(center - n * hd + r * hw, -n);
            var left = new CityFace(center - r * hw - n * hd, -r);
            var right = new CityFace(center + r * hw + n * hd, r);

            // Muros con sus huecos, hasta el friso.
            ArchWall(mesh, front, 2f * hw, ArcEntablature, hw, MainHalf, MainSpring, stone, segments);
            ArchWall(mesh, back, 2f * hw, ArcEntablature, hw, MainHalf, MainSpring, stone, segments);
            ArchWall(mesh, left, 2f * hd, ArcEntablature, hd, SideHalf, SideSpring, stone, segments);
            ArchWall(mesh, right, 2f * hd, ArcEntablature, hd, SideHalf, SideSpring, stone, segments);

            // Bóveda grande y sus jambas (horadadas por las bóvedas de los costados).
            Vault(mesh, front, hw, MainHalf, MainSpring, 2f * hd, stone, segments, false);
            var jambLeft = new CityFace(center - r * MainHalf + n * hd, r);
            var jambRight = new CityFace(center + r * MainHalf - n * hd, -r);
            ArchWall(mesh, jambLeft, 2f * hd, MainSpring, hd, SideHalf, SideSpring, stone, segments);
            ArchWall(mesh, jambRight, 2f * hd, MainSpring, hd, SideHalf, SideSpring, stone, segments);
            Vault(mesh, left, hd, SideHalf, SideSpring, hw - MainHalf, stone, segments, true);
            Vault(mesh, right, hd, SideHalf, SideSpring, hw - MainHalf, stone, segments, true);

            // Del friso a lo alto: un bloque macizo, con la azotea.
            foreach (CityFace face in new[] { front, back, left, right })
            {
                float width = face.Normal == n || face.Normal == -n ? 2f * hw : 2f * hd;
                mesh.Panel(face, 0f, width, ArcEntablature, ArcTop, 0f, FacadeMaterial.Stone, stone);
            }

            mesh.QuadFacing(center + (n * hd - r * hw) + Vector3.up * ArcTop, center + (n * hd + r * hw) + Vector3.up * ArcTop,
                center + (-n * hd + r * hw) + Vector3.up * ArcTop, center + (-n * hd - r * hw) + Vector3.up * ArcTop,
                Vector3.up, FacadeMaterial.Stone, CityPalette.LosaOscura, Vector2.zero, Vector2.one);

            // Molduras que dan la vuelta: zócalo, friso, cornisa grande, ático con escudos y cornisa de remate.
            foreach (CityFace face in new[] { front, back, left, right })
            {
                bool wide = face.Normal == n || face.Normal == -n;
                float width = wide ? 2f * hw : 2f * hd;
                float half = wide ? MainHalf : SideHalf;
                float cu = 0.5f * width;
                mesh.Box(face, -0.3f, cu - half, 0f, 1.9f, 0f, 0.7f, FacadeMaterial.Stone, trim, false);
                mesh.Box(face, cu + half, width + 0.3f, 0f, 1.9f, 0f, 0.7f, FacadeMaterial.Stone, trim, false);
                float spring = wide ? MainSpring : SideSpring;
                mesh.Box(face, -0.2f, cu - half, spring - 0.9f, spring + 0.6f, 0f, 0.65f, FacadeMaterial.Stone, trim);
                mesh.Box(face, cu + half, width + 0.2f, spring - 0.9f, spring + 0.6f, 0f, 0.65f, FacadeMaterial.Stone, trim);
                Archivolt(mesh, face, cu, half, spring, trim, segments);

                mesh.Box(face, -0.3f, width + 0.3f, ArcEntablature - 0.7f, ArcEntablature + 0.3f, 0f, 0.75f, FacadeMaterial.Stone, trim);
                mesh.Box(face, -0.2f, width + 0.2f, ArcEntablature + 0.2f, 39.4f, 0f, 0.3f, FacadeMaterial.Stone, hollow);
                mesh.Box(face, -0.5f, width + 0.5f, 39.4f, 40.2f, 0f, 0.8f, FacadeMaterial.Stone, trim);
                mesh.Box(face, -0.8f, width + 0.8f, 40.2f, 41.2f, 0f, 1.35f, FacadeMaterial.Stone, trim);
                if (detailed)
                {
                    // Canecillos bajo la cornisa y figuras del friso (bultos que asoman).
                    int count = Mathf.RoundToInt(width / 2.8f);
                    for (int i = 0; i < count; i++)
                    {
                        float u = (i + 0.5f) * width / count;
                        mesh.Box(face, u - 0.6f, u + 0.6f, 39.2f, 40.2f, 0.6f, 1.28f, FacadeMaterial.Stone, trim);
                    }

                    for (float u = 1.4f; u < width - 2f; u += 3.3f)
                    {
                        mesh.Box(face, u, u + 2.1f, ArcEntablature + 0.7f, 38.8f, 0.3f, 0.75f, FacadeMaterial.Stone, carve);
                    }
                }

                // Ático con su fila de escudos.
                mesh.Box(face, 0f, width, 41.2f, 48.4f, 0f, 0.35f, FacadeMaterial.Stone, stone, false);
                int shields = Mathf.RoundToInt(width / 3.6f);
                for (int i = 0; i < shields; i++)
                {
                    float u = (i + 0.5f) * width / shields;
                    if (detailed)
                    {
                        mesh.Box(face, u - 1.05f, u + 1.05f, 43.9f, 46.6f, 0.35f, 0.8f, FacadeMaterial.Stone, carve);
                        mesh.Box(face, u - 0.62f, u + 0.62f, 43.1f, 43.9f, 0.35f, 0.7f, FacadeMaterial.Stone, carve);
                        mesh.Box(face, u - 0.6f, u + 0.6f, 44.5f, 46.1f, 0.8f, 1f, FacadeMaterial.Stone, hollow);
                    }
                }

                mesh.Box(face, -0.4f, width + 0.4f, 48f, 49.2f, 0f, 1.1f, FacadeMaterial.Stone, trim);
                mesh.Box(face, -0.2f, width + 0.2f, 49.2f, ArcTop + 0.2f, 0f, 0.5f, FacadeMaterial.Stone, trim);
            }

            // Grandes grupos escultóricos delante de los machones (en los dos frentes) y paneles en relieve encima.
            foreach (CityFace face in new[] { front, back })
            {
                for (int pier = 0; pier < 2; pier++)
                {
                    float u0 = pier == 0 ? 1.8f : 2f * hw - 13.4f;
                    float u1 = u0 + 11.6f;
                    mesh.Box(face, u0, u1, 1.4f, 4.6f, 0f, 2.4f, FacadeMaterial.Stone, trim);
                    float cu = 0.5f * (u0 + u1);
                    mesh.Panel(face, u0 + 0.6f, u1 - 0.6f, 4.6f, MainSpring - 1.5f, 0.12f, FacadeMaterial.Stone, hollow);
                    SculptureGroup(mesh, face, cu, 4.6f, carve, pier == 0 ? 1f : -1f, detailed);

                    // Panel hundido sobre la imposta: el marco sale, el fondo queda a la sombra y tres figuras lo llenan.
                    float p0 = u0 + 0.6f, p1 = u1 - 0.6f, q0 = MainSpring + 1.6f, q1 = MainSpring + 9.8f;
                    const float rim = 0.75f, lip = 0.8f;
                    if (detailed)
                    {
                        mesh.Panel(face, p0 + rim, p1 - rim, q0 + rim, q1 - rim, 0.1f, FacadeMaterial.Stone, hollow);
                        mesh.Box(face, p0, p1, q0, q0 + rim, 0f, lip, FacadeMaterial.Stone, trim);
                        mesh.Box(face, p0, p1, q1 - rim, q1, 0f, lip, FacadeMaterial.Stone, trim);
                        mesh.Box(face, p0, p0 + rim, q0 + rim, q1 - rim, 0f, lip, FacadeMaterial.Stone, trim, false);
                        mesh.Box(face, p1 - rim, p1, q0 + rim, q1 - rim, 0f, lip, FacadeMaterial.Stone, trim, false);
                    }
                    else
                    {
                        // De lejos, lo mismo pintado: el fondo delante del marco.
                        mesh.Box(face, p0, p1, q0, q1, 0f, 0.45f, FacadeMaterial.Stone, trim);
                        mesh.Panel(face, p0 + rim, p1 - rim, q0 + rim, q1 - rim, 0.62f, FacadeMaterial.Stone, hollow);
                    }

                    for (int i = -1; i <= 1; i++)
                    {
                        float scale = i == 0 ? 2.05f : 1.75f;
                        Figure(mesh, face, cu + i * 2.9f, q0 + rim, detailed ? 0.1f : 0.5f, scale, 0.75f, carve, i == 0 ? 1f : -i, i == 0, detailed);
                    }
                }

                // Clave.
                mesh.Box(face, hw - 1.2f, hw + 1.2f, MainSpring + MainHalf - 0.5f, MainSpring + MainHalf + 2.6f, 0f, 1f, FacadeMaterial.Stone, trim);
            }

            // La bandera, colgada de la clave en medio de la bóveda.
            mesh.DefaultExtra = Vector4.zero;
            var flagFace = new CityFace(center - r * 4.6f + Vector3.up * 0f, n);
            Color[] stripes = { CityPalette.CartelAzul, CityPalette.Cornisa, CityPalette.ToldoRojo };
            for (int i = 0; i < 3; i++)
            {
                float u0 = i * 3.07f, u1 = u0 + 3.07f;
                mesh.DoubleQuad(flagFace.At(u0, 12.5f, 0f), flagFace.At(u1, 12.5f, 0f), flagFace.At(u1, 28.4f, 0f), flagFace.At(u0, 28.4f, 0f),
                    FacadeMaterial.Iron, stripes[i], Vector2.zero, Vector2.one); // Color plano, sin sillares.
            }

            mesh.Box(new CityFace(center - r * 4.9f - n * 0.3f, n), 0f, 9.8f, 28.4f, 28.8f, 0f, 0.6f, FacadeMaterial.Gold, CityPalette.Laton);
        }

        /// <summary>Muro de ancho <paramref name="width"/> con un hueco de medio punto (centro u, medio ancho, arranque).</summary>
        private static void ArchWall(CityMesh mesh, in CityFace face, float width, float height, float cu, float half, float spring, Color color, int segments)
        {
            mesh.Panel(face, 0f, cu - half, 0f, height, 0f, FacadeMaterial.Stone, color);
            mesh.Panel(face, cu + half, width, 0f, height, 0f, FacadeMaterial.Stone, color);
            for (int i = 0; i < segments; i++)
            {
                float t0 = Mathf.PI * (1f - (float)i / segments);
                float t1 = Mathf.PI * (1f - (float)(i + 1) / segments);
                float u0 = cu + half * Mathf.Cos(t0), v0 = spring + half * Mathf.Sin(t0);
                float u1 = cu + half * Mathf.Cos(t1), v1 = spring + half * Mathf.Sin(t1);
                mesh.Quad(face.At(u0, v0, 0f), face.At(u1, v1, 0f), face.At(u1, height, 0f), face.At(u0, height, 0f),
                    face.Normal, FacadeMaterial.Stone, color, Vector2.zero, Vector2.one);
            }
        }

        /// <summary>Intradós de una bóveda de medio punto que entra <paramref name="depth"/> m en la cara, con casetones.</summary>
        private static void Vault(CityMesh mesh, in CityFace face, float cu, float half, float spring, float depth, Color color, int segments, bool jambs)
        {
            for (int i = 0; i < segments; i++)
            {
                float t0 = Mathf.PI * (1f - (float)i / segments);
                float t1 = Mathf.PI * (1f - (float)(i + 1) / segments);
                Vector3 f0 = face.At(cu + half * Mathf.Cos(t0), spring + half * Mathf.Sin(t0), 0f);
                Vector3 f1 = face.At(cu + half * Mathf.Cos(t1), spring + half * Mathf.Sin(t1), 0f);
                Vector3 back = -face.Normal * depth;
                Color tone = i % 2 == 0 ? color : color * 0.9f; // Casetones en bandas.
                mesh.QuadFacing(f1, f0, f0 + back, f1 + back, face.At(cu, spring, 0f) - 0.5f * (f0 + f1), FacadeMaterial.Stone, tone, Vector2.zero, Vector2.one);
            }

            if (!jambs)
            {
                return;
            }

            // Jambas: las caras de los machones a los dos lados del hueco.
            var leftJamb = new CityFace(face.At(cu - half, 0f, 0f), face.Right);
            var rightJamb = new CityFace(face.At(cu + half, 0f, -depth), -face.Right);
            mesh.Panel(leftJamb, 0f, depth, 0f, spring, 0f, FacadeMaterial.Stone, color * 0.95f);
            mesh.Panel(rightJamb, 0f, depth, 0f, spring, 0f, FacadeMaterial.Stone, color * 0.95f);
        }

        /// <summary>Rosca de dovelas alrededor de un arco: sale 30 cm y tiene 90 cm de ancho.</summary>
        private static void Archivolt(CityMesh mesh, in CityFace face, float cu, float half, float spring, Color color, int segments)
        {
            const float band = 1.5f;
            const float o = 0.5f;
            for (int i = 0; i < segments; i++)
            {
                float t0 = Mathf.PI * (1f - (float)i / segments);
                float t1 = Mathf.PI * (1f - (float)(i + 1) / segments);
                Vector2 d0 = new Vector2(Mathf.Cos(t0), Mathf.Sin(t0)), d1 = new Vector2(Mathf.Cos(t1), Mathf.Sin(t1));
                Vector3 in0 = face.At(cu + half * d0.x, spring + half * d0.y, o);
                Vector3 in1 = face.At(cu + half * d1.x, spring + half * d1.y, o);
                Vector3 out0 = face.At(cu + (half + band) * d0.x, spring + (half + band) * d0.y, o);
                Vector3 out1 = face.At(cu + (half + band) * d1.x, spring + (half + band) * d1.y, o);
                mesh.QuadFacing(in0, in1, out1, out0, face.Normal, FacadeMaterial.Stone, color, Vector2.zero, Vector2.one);
                Vector3 inward = -face.Normal * o;
                mesh.QuadFacing(out0, out1, out1 + inward, out0 + inward, 0.5f * (out0 + out1) - face.At(cu, spring, o), FacadeMaterial.Stone, color, Vector2.zero, Vector2.one);
                mesh.QuadFacing(in1, in0, in0 + inward, in1 + inward, face.At(cu, spring, o) - 0.5f * (in0 + in1), FacadeMaterial.Stone, color * 0.92f, Vector2.zero, Vector2.one);
            }
        }

        /// <summary>
        /// Grupo escultórico en altorrelieve: una figura alada que preside sobre un peñasco y otra a cada lado. Tres figuras
        /// grandes y separadas, para que se lean desde la avenida. <paramref name="side"/> (1 o -1) le da la vuelta.
        /// </summary>
        private static void SculptureGroup(CityMesh mesh, in CityFace face, float u, float v, Color color, float side, bool detailed)
        {
            if (detailed)
            {
                Limb(mesh, face, new Vector2(u, v), 3.1f, 1.6f, new Vector2(u, v + 2.4f), 1.7f, 1.3f, 0.12f, color * 0.93f);
            }

            const float scale = 3.25f;
            float shoulder = v + 2.2f + 1.9f * scale;
            for (int s = -1; s <= 1; s += 2)
            {
                // Cada ala, dos paletas que se ensanchan hacia la punta.
                Vector2 root = new Vector2(u + s * 0.8f, shoulder - 1.2f), tip = new Vector2(u + s * 3.9f, shoulder + 2.2f);
                if (!detailed)
                {
                    Flat(mesh, face, root, 0.5f, tip, 1.05f, 0.5f, color);
                    continue;
                }

                Limb(mesh, face, root, 0.5f, 0.7f, tip, 1.05f, 0.5f, 0.12f, color);
                Limb(mesh, face, new Vector2(u + s * 0.8f, shoulder - 2f), 0.45f, 0.55f, new Vector2(u + s * 4.3f, shoulder - 0.5f), 0.75f, 0.35f, 0.12f, color * 0.93f);
            }

            // De lejos no hay peñasco: la túnica llega hasta el pedestal.
            Figure(mesh, face, u, detailed ? v + 2.2f : v, 0.12f, detailed ? scale : 4f, 0.75f, color, side, true, detailed);
            Figure(mesh, face, u - 3.6f, v, 0.12f, 2.35f, 0.9f, color, 1f, side < 0f, detailed);
            Figure(mesh, face, u + 3.6f, v, 0.12f, 2.35f, 0.9f, color, -1f, side > 0f, detailed);
        }

        /// <summary>
        /// Una figura de piedra pegada a la cara, de 3 * <paramref name="scale"/> m: túnica, pecho, hombros, cabeza y brazos,
        /// cada uno en tres facetas que cogen luces distintas. <paramref name="depth"/>: cuánto sale. Levanta el brazo del lado
        /// <paramref name="side"/> o, si no, lleva un escudo delante.
        /// </summary>
        private static void Figure(CityMesh mesh, in CityFace face, float u, float v, float o, float scale, float depth, Color color, float side, bool raised, bool detailed)
        {
            Vector2 P(float x, float y) => new Vector2(u + x * scale, v + y * scale);
            float k = scale * depth;
            if (!detailed)
            {
                Flat(mesh, face, P(0f, 0f), 0.55f * scale, P(0f, 2.15f), 0.4f * scale, o + 0.4f * k, color);
                Flat(mesh, face, P(0f, 2.15f), 0.18f * scale, P(0f, 2.8f), 0.18f * scale, o + 0.4f * k, color);
                return;
            }

            Limb(mesh, face, P(0f, 0f), 0.64f * scale, 0.72f * k, P(0f, 1.3f), 0.33f * scale, 0.46f * k, o, color);
            Limb(mesh, face, P(0f, 1.3f), 0.33f * scale, 0.46f * k, P(0f, 1.95f), 0.48f * scale, 0.62f * k, o, color);
            Limb(mesh, face, P(0f, 1.95f), 0.48f * scale, 0.62f * k, P(0f, 2.28f), 0.15f * scale, 0.36f * k, o, color);
            Limb(mesh, face, P(0f, 2.22f), 0.24f * scale, 0.56f * k, P(0f, 2.8f), 0.19f * scale, 0.5f * k, o, color);
            if (raised)
            {
                Limb(mesh, face, P(0.38f * side, 1.85f), 0.15f * scale, 0.6f * k, P(0.86f * side, 2.75f), 0.12f * scale, 0.5f * k, o, color);
            }
            else
            {
                Limb(mesh, face, P(0.42f * side, 0.75f), 0.3f * scale, 0.86f * k, P(0.42f * side, 1.65f), 0.36f * scale, 0.86f * k, o, color * 0.93f);
            }

            Limb(mesh, face, P(-0.46f * side, 1.85f), 0.15f * scale, 0.6f * k, P(-0.62f * side, 0.95f), 0.13f * scale, 0.62f * k, o, color);
        }

        /// <summary>
        /// Un bulto en relieve de <paramref name="a"/> a <paramref name="b"/> (u, v de la cara): sección de trapecio con su medio
        /// ancho y lo que sale en cada punta, y tapa en la segunda. La espalda, contra el muro, no se hace.
        /// </summary>
        private static void Limb(CityMesh mesh, in CityFace face, Vector2 a, float halfA, float outA, Vector2 b, float halfB, float outB, float o, Color color)
        {
            Vector2 axis = (b - a).normalized;
            var across = new Vector2(axis.y, -axis.x);
            CityFace plane = face;
            Vector3 At(Vector2 p, float half, float x, float outward) => plane.At(p.x + across.x * half * x, p.y + across.y * half * x, o + outward);
            Vector3 a0 = At(a, halfA, -1f, 0f), a1 = At(a, halfA, -0.5f, outA), a2 = At(a, halfA, 0.5f, outA), a3 = At(a, halfA, 1f, 0f);
            Vector3 b0 = At(b, halfB, -1f, 0f), b1 = At(b, halfB, -0.5f, outB), b2 = At(b, halfB, 0.5f, outB), b3 = At(b, halfB, 1f, 0f);
            Vector3 right = face.Right * across.x + Vector3.up * across.y;
            Vector3 along = face.Right * axis.x + Vector3.up * axis.y;
            mesh.QuadFacing(a0, a1, b1, b0, face.Normal - right, FacadeMaterial.Stone, color, Vector2.zero, Vector2.one);
            mesh.QuadFacing(a1, a2, b2, b1, face.Normal, FacadeMaterial.Stone, color, Vector2.zero, Vector2.one);
            mesh.QuadFacing(a2, a3, b3, b2, face.Normal + right, FacadeMaterial.Stone, color, Vector2.zero, Vector2.one);
            mesh.QuadFacing(b0, b1, b2, b3, along, FacadeMaterial.Stone, color, Vector2.zero, Vector2.one);
        }

        /// <summary>La silueta de un bulto, para el modelo de lejos: una sola cara a <paramref name="o"/> del muro.</summary>
        private static void Flat(CityMesh mesh, in CityFace face, Vector2 a, float halfA, Vector2 b, float halfB, float o, Color color)
        {
            Vector2 axis = (b - a).normalized;
            Vector2 sideA = new Vector2(axis.y, -axis.x) * halfA, sideB = new Vector2(axis.y, -axis.x) * halfB;
            mesh.QuadFacing(face.At(a.x - sideA.x, a.y - sideA.y, o), face.At(a.x + sideA.x, a.y + sideA.y, o),
                face.At(b.x + sideB.x, b.y + sideB.y, o), face.At(b.x - sideB.x, b.y - sideB.y, o),
                face.Normal, FacadeMaterial.Stone, color, Vector2.zero, Vector2.one);
        }

        // ---------------------------------------------------------------- Torre Eiffel

        // Alturas a escala 0,75: primera planta, segunda y tercera; y el medio lado exterior de la torre a cada altura.
        private const float FirstFloor = 43f;
        private const float SecondFloor = 86f;
        private const float ThirdFloor = 207f;

        /// <summary>Medio lado exterior de la torre a la altura h: la curva de sus aristas.</summary>
        public static float EiffelOuter(float h) => 6.5f + (ParisPlan.EiffelHalfBase - 6.5f) * Mathf.Pow(Mathf.Clamp01(1f - h / ThirdFloor), 1.9f);

        /// <summary>Medio hueco entre las patas: se cierran del todo en la segunda planta.</summary>
        private static float EiffelInner(float h) => Mathf.Max(0f, 28f * (1f - h / SecondFloor));

        /// <summary>
        /// La Torre Eiffel, centrada en <paramref name="center"/> (a ras de suelo) y alineada con los ejes. Cuatro patas
        /// curvas de celosía sobre pedestales de piedra, los cuatro arcos de abajo, la primera planta con su pabellón
        /// de cristal, la segunda, el fuste hasta la tercera, el campanil y la antena. De noche se enciende en oro y
        /// centellea un rato cada tanto (Facade.shader, M_LATTICE).
        /// </summary>
        public static void EiffelTower(CityMesh mesh, Vector3 center, bool detailed)
        {
            Color iron = CityPalette.BronceEiffel;
            var lattice = new Vector4(0.37f, 6f, 0f, 1f);
            var solid = new Vector4(0.37f, 3f, 1f, 1f);
            Color deck = Color.Lerp(iron, CityPalette.Arena, 0.28f); // Las plantas, en un hierro más claro: la torre se lee en bloques.

            // Pedestales de piedra de las cuatro patas.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float mid = 0.5f * (EiffelInner(0f) + EiffelOuter(0f));
                    Vector3 foot = center + new Vector3(sx * mid, -0.5f, sz * mid);
                    mesh.Frustum(foot, 11f, 10f, 3.2f, FacadeMaterial.Stone, CityPalette.Granito);
                }
            }

            // Lo que no trae uv1 propio (canto del pabellón, campanil), macizo: como celosía saldrían barras de 2 cm.
            mesh.DefaultExtra = solid;

            float[] legLevels = detailed ? new[] { 2.7f, 12f, 23f, 33f, FirstFloor, 55f, 70f, SecondFloor } : new[] { 2.7f, 23f, FirstFloor, 66f, SecondFloor };
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Leg(mesh, center, sx, sz, legLevels, iron, lattice, solid, detailed);
                }
            }

            // Los arcos de abajo, uno por cara, en el plano medio de las patas.
            for (int face = 0; face < 4; face++)
            {
                Arch(mesh, center, face, iron, detailed);
            }

            // Primera planta: anillo macizo, pabellón de cristal y barandilla de celosía.
            Platform(mesh, center, FirstFloor, EiffelOuter(FirstFloor) + 1.8f, 13f, 3f, 3.6f, deck, solid, detailed);
            Platform(mesh, center, SecondFloor, EiffelOuter(SecondFloor) + 1.5f, 0f, 2.6f, 3.2f, deck, solid, detailed);

            // Fuste hasta la tercera planta.
            float[] shaft = detailed
                ? new[] { SecondFloor + 5f, 104f, 122f, 140f, 158f, 176f, 192f, ThirdFloor }
                : new[] { SecondFloor + 5f, 130f, 170f, ThirdFloor };
            for (int i = 0; i < shaft.Length - 1; i++)
            {
                float h0 = shaft[i], h1 = shaft[i + 1];
                float b0 = EiffelOuter(h0), b1 = EiffelOuter(h1);
                Vector3[] low = Square(center, h0, b0), high = Square(center, h1, b1);
                var cell = new Vector4(0.61f, Mathf.Lerp(6f, 4.2f, h0 / ThirdFloor), 0f, 1f);
                for (int k = 0; k < 4; k++)
                {
                    int j = (k + 1) % 4;
                    LitDouble(mesh, center, low[k], low[j], high[j], high[k], FacadeMaterial.Lattice, iron, Vector2.zero,
                        WholeCells(Vector3.Distance(low[k], low[j]), h1 - h0, cell.y), cell);
                    Beam(mesh, center, low[k], high[k], 1.15f, iron, solid);
                    if (detailed || i % 2 == 0)
                    {
                        Beam(mesh, center, high[k], high[j], 0.8f, iron, solid);
                    }
                }
            }

            // Tercera planta, campanil y antena.
            float top = ThirdFloor;
            Slab(mesh, center, EiffelOuter(top) + 1.8f, top, top + 2.4f, deck, solid);
            float cabin = EiffelOuter(top) - 1f;
            for (int k = 0; k < 4; k++)
            {
                Vector3 normal = Quaternion.Euler(0f, 90f * k, 0f) * Vector3.forward;
                Vector3 rightDir = Vector3.Cross(normal, Vector3.up);
                var face = new CityFace(center + normal * cabin - rightDir * cabin + Vector3.up * (top + 2.4f), normal);
                mesh.Panel(face, 0f, 2f * cabin, 0f, 4.2f, 0f, FacadeMaterial.Curtain, iron,
                    Vector2.zero, new Vector2(2f * cabin, 4.2f), new Vector4(0.83f, 1.4f, 4.2f, 0f));
            }

            Slab(mesh, center, cabin + 0.8f, top + 6.6f, top + 7.6f, iron, solid);
            Slab(mesh, center, 3.6f, top + 7.6f, top + 12.5f, iron, solid);
            mesh.Frustum(center + Vector3.up * (top + 12.5f), 3.6f, 1.6f, 3.4f, FacadeMaterial.Lattice, iron);
            mesh.Revolve(center + Vector3.up * (top + 15.9f), new[]
            {
                new Vector2(1.3f, 0f), new Vector2(1.3f, 1.4f), new Vector2(0.55f, 1.6f), new Vector2(0.5f, 9f),
                new Vector2(0.32f, 9.2f), new Vector2(0.3f, 17f), new Vector2(0.18f, 17.2f), new Vector2(0f, 22f),
            }, 6, FacadeMaterial.Iron, CityPalette.Zinc, true);
            mesh.Revolve(center + Vector3.up * (top + 15.9f), new[]
            {
                new Vector2(1.45f, 0.2f), new Vector2(1.55f, 0.5f), new Vector2(1.55f, 1.0f), new Vector2(1.45f, 1.3f),
            }, 8, FacadeMaterial.Gold, CityPalette.Laton, true);
            mesh.DefaultExtra = Vector4.zero;
        }

        // Luz de noche de la torre (uv1.w de la celosía; no cuenta de día). Va escrita en la malla: no cuesta nada por fotograma.
        private const float FloorLight = 1.15f;   // Los cantos de las plantas, lo más claro.
        private const float LatticeLight = 0.8f;  // Las aspas, algo menos que las vigas que las enmarcan.
        private const float InnerLight = 0.16f;   // Lo que mira hacia dentro: patas del fondo y envés de las celosías.

        /// <summary>
        /// <paramref name="extra"/> con la luz de una cara: entera si mira hacia fuera de la torre y casi apagada si mira
        /// hacia su eje. Así, se mire desde donde se mire, las patas de delante quedan claras y las de detrás oscuras.
        /// Los costados (z) van algo por debajo de los frentes que dan a la avenida (x) para que se note la esquina.
        /// </summary>
        private static Vector4 Lit(Vector4 extra, Vector3 tower, Vector3 at, Vector3 normal, float level)
        {
            Vector3 outward = at - tower;
            outward.y = 0f;
            float open = Mathf.Clamp01(0.4f + 0.9f * Vector3.Dot(normal, outward.normalized));
            float side = 1f - 0.4f * Mathf.Abs(normal.z);
            extra.w = level * side * Mathf.Lerp(InnerLight, 1f, open);
            return extra;
        }

        /// <summary>Como <see cref="CityMesh.DoubleQuad"/>, con cada cara iluminada según hacia dónde mira.</summary>
        private static void LitDouble(CityMesh mesh, Vector3 tower, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            FacadeMaterial material, Color color, Vector2 uvMin, Vector2 uvMax, Vector4 extra)
        {
            Vector3 normal = Vector3.Cross(d - a, c - a).normalized;
            Vector3 at = 0.25f * (a + b + c + d);
            mesh.Quad(a, b, c, d, normal, material, color, uvMin, uvMax, Lit(extra, tower, at, normal, LatticeLight));
            mesh.Quad(b, a, d, c, -normal, material, color, new Vector2(uvMax.x, uvMin.y), new Vector2(uvMin.x, uvMax.y),
                Lit(extra, tower, at, -normal, LatticeLight));
        }

        /// <summary>uv de un paño de celosía ajustada para que quepan aspas enteras, cerca de <paramref name="cell"/> m cada una.</summary>
        private static Vector2 WholeCells(float width, float height, float cell)
        {
            return new Vector2(Mathf.Max(1, Mathf.RoundToInt(width / cell)) * cell, Mathf.Max(1, Mathf.RoundToInt(height / cell)) * cell);
        }

        /// <summary>Una pata: tronco de celosía de sección cuadrada entre el hueco interior y la arista exterior.</summary>
        private static void Leg(CityMesh mesh, Vector3 center, int sx, int sz, float[] levels, Color iron, Vector4 lattice, Vector4 solid, bool detailed)
        {
            Vector3[] previous = null;
            for (int i = 0; i < levels.Length; i++)
            {
                float h = levels[i];
                float a = EiffelInner(h), b = EiffelOuter(h);
                var corners = new[]
                {
                    center + new Vector3(sx * a, h, sz * a), center + new Vector3(sx * b, h, sz * a),
                    center + new Vector3(sx * b, h, sz * b), center + new Vector3(sx * a, h, sz * b),
                };
                if (previous != null)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        int j = (k + 1) % 4;
                        float width = Vector3.Distance(previous[k], previous[j]);
                        if (width < 0.4f)
                        {
                            continue; // Arriba las patas ya se han juntado: no hay cara interior.
                        }

                        LitDouble(mesh, center, previous[k], previous[j], corners[j], corners[k], FacadeMaterial.Lattice, iron,
                            Vector2.zero, WholeCells(width, h - levels[i - 1], lattice.y), lattice);
                        Beam(mesh, center, previous[k], corners[k], k == 2 ? 1.7f : 1.2f, iron, solid);
                        if (detailed || i % 2 == 0)
                        {
                            Beam(mesh, center, corners[k], corners[j], 0.9f, iron, solid);
                        }
                    }
                }

                previous = corners;
            }
        }

        /// <summary>El arco de una cara: una banda de celosía en semielipse entre dos patas, con su viga por dentro.</summary>
        private static void Arch(CityMesh mesh, Vector3 center, int face, Color iron, bool detailed)
        {
            Vector3 normal = Quaternion.Euler(0f, 90f * face, 0f) * Vector3.forward;
            Vector3 along = Vector3.Cross(normal, Vector3.up);
            const float spring = 9f, rise = 30f, half = 26f, band = 2.6f;
            float plane = 0.5f * (EiffelInner(25f) + EiffelOuter(25f)) - 2f;
            int segments = detailed ? 16 : 8;
            var cell = new Vector4(0.12f, band, 0f, 1f); // Un aspa a todo lo ancho de la banda.
            var solid = new Vector4(0.12f, 1f, 1f, 1f);
            for (int i = 0; i < segments; i++)
            {
                float t0 = Mathf.PI * i / segments, t1 = Mathf.PI * (i + 1) / segments;
                Vector3 Point(float t, float grow) => center + normal * plane
                    + along * ((half + grow) * Mathf.Cos(t)) + Vector3.up * (spring + (rise + grow) * Mathf.Sin(t));
                Vector3 in0 = Point(t0, 0f), in1 = Point(t1, 0f), out0 = Point(t0, band), out1 = Point(t1, band);
                LitDouble(mesh, center, in0, in1, out1, out0, FacadeMaterial.Lattice, iron, Vector2.zero,
                    WholeCells(Vector3.Distance(in0, in1), band, band), cell);
                Beam(mesh, center, in0, in1, 0.9f, iron, solid);
                if (detailed)
                {
                    Beam(mesh, center, out0, out1, 0.7f, iron, solid);
                }
            }
        }

        /// <summary>Planta: anillo (o losa entera si <paramref name="hole"/> = 0), pabellón de cristal y barandilla.</summary>
        private static void Platform(CityMesh mesh, Vector3 center, float y, float half, float hole, float thick, float pavilion, Color iron, Vector4 solid, bool detailed)
        {
            if (hole <= 0f)
            {
                Slab(mesh, center, half, y, y + thick, iron, solid);
            }
            else
            {
                // Cuatro piezas del anillo, sin solaparse.
                float mid = 0.5f * (half + hole);
                float w = 0.5f * (half - hole);
                SlabXZ(mesh, center, center + new Vector3(0f, 0f, mid), half, w, y, y + thick, iron, solid);
                SlabXZ(mesh, center, center + new Vector3(0f, 0f, -mid), half, w, y, y + thick, iron, solid);
                SlabXZ(mesh, center, center + new Vector3(mid, 0f, 0f), w, hole, y, y + thick, iron, solid);
                SlabXZ(mesh, center, center + new Vector3(-mid, 0f, 0f), w, hole, y, y + thick, iron, solid);
            }

            // Pabellón acristalado retranqueado y barandilla de celosía al borde.
            float inner = half - 2.2f;
            for (int k = 0; k < 4; k++)
            {
                Vector3 normal = Quaternion.Euler(0f, 90f * k, 0f) * Vector3.forward;
                Vector3 rightDir = Vector3.Cross(normal, Vector3.up);
                var face = new CityFace(center + normal * inner - rightDir * inner + Vector3.up * (y + thick), normal);
                mesh.Panel(face, 0f, 2f * inner, 0f, pavilion, 0f, FacadeMaterial.Curtain, iron,
                    Vector2.zero, new Vector2(2f * inner, pavilion), new Vector4(0.29f + k * 0.1f, 1.6f, pavilion, 0f));
                mesh.Box(face, -0.3f, 2f * inner + 0.3f, pavilion, pavilion + 0.5f, -0.5f, 0.6f, FacadeMaterial.Lattice, iron);
                var edge = new CityFace(center + normal * half - rightDir * half + Vector3.up * (y + thick), normal);
                Vector3 a = edge.At(0f, 0f, 0f), b = edge.At(2f * half, 0f, 0f);
                LitDouble(mesh, center, a, b, b + Vector3.up * 1.5f, a + Vector3.up * 1.5f, FacadeMaterial.Lattice, iron,
                    Vector2.zero, WholeCells(2f * half, 1.5f, 1.5f), new Vector4(0.5f, 1.5f, 0f, 1f));
                if (detailed)
                {
                    // Frontón de arquillos en el canto del anillo (el friso con los nombres de los sabios).
                    Vector3 lo = edge.At(0f, -thick, 0.05f), hi = edge.At(2f * half, -thick, 0.05f);
                    mesh.QuadFacing(lo, hi, hi + Vector3.up * thick, lo + Vector3.up * thick, normal, FacadeMaterial.Lattice, iron,
                        Vector2.zero, WholeCells(2f * half, thick, thick), Lit(new Vector4(0.9f, thick, 0f, 1f), center, edge.At(half, 0f, 0f), normal, LatticeLight));
                }
            }

            // Techo del pabellón.
            Vector3 roof = center + Vector3.up * (y + thick + pavilion);
            mesh.QuadFacing(roof + new Vector3(-inner, 0f, -inner), roof + new Vector3(-inner, 0f, inner), roof + new Vector3(inner, 0f, inner),
                roof + new Vector3(inner, 0f, -inner), Vector3.up, FacadeMaterial.Roof, CityPalette.Zinc, Vector2.zero, Vector2.one);
        }

        private static Vector3[] Square(Vector3 center, float h, float half)
        {
            return new[]
            {
                center + new Vector3(half, h, half), center + new Vector3(-half, h, half),
                center + new Vector3(-half, h, -half), center + new Vector3(half, h, -half),
            };
        }

        /// <summary>Losa cuadrada maciza con sus seis caras (se ve desde abajo).</summary>
        private static void Slab(CityMesh mesh, Vector3 center, float half, float y0, float y1, Color color, Vector4 extra)
        {
            SlabXZ(mesh, center, center, half, half, y0, y1, color, extra);
        }

        private static void SlabXZ(CityMesh mesh, Vector3 tower, Vector3 center, float halfX, float halfZ, float y0, float y1, Color color, Vector4 extra)
        {
            Vector3 c = center;
            Vector3 p000 = c + new Vector3(-halfX, y0, -halfZ), p100 = c + new Vector3(halfX, y0, -halfZ);
            Vector3 p001 = c + new Vector3(-halfX, y0, halfZ), p101 = c + new Vector3(halfX, y0, halfZ);
            Vector3 p010 = c + new Vector3(-halfX, y1, -halfZ), p110 = c + new Vector3(halfX, y1, -halfZ);
            Vector3 p011 = c + new Vector3(-halfX, y1, halfZ), p111 = c + new Vector3(halfX, y1, halfZ);
            var uv = new Vector2(1f, 1f);
            // Cada cara vista desde fuera: abajo-izquierda, abajo-derecha, arriba-derecha, arriba-izquierda.
            mesh.QuadFacing(p001, p101, p111, p011, Vector3.forward, FacadeMaterial.Lattice, color, Vector2.zero, uv, Lit(extra, tower, c + new Vector3(0f, 0f, halfZ), Vector3.forward, FloorLight));
            mesh.QuadFacing(p100, p000, p010, p110, Vector3.back, FacadeMaterial.Lattice, color, Vector2.zero, uv, Lit(extra, tower, c + new Vector3(0f, 0f, -halfZ), Vector3.back, FloorLight));
            mesh.QuadFacing(p101, p100, p110, p111, Vector3.right, FacadeMaterial.Lattice, color, Vector2.zero, uv, Lit(extra, tower, c + new Vector3(halfX, 0f, 0f), Vector3.right, FloorLight));
            mesh.QuadFacing(p000, p001, p011, p010, Vector3.left, FacadeMaterial.Lattice, color, Vector2.zero, uv, Lit(extra, tower, c + new Vector3(-halfX, 0f, 0f), Vector3.left, FloorLight));
            mesh.QuadFacing(p010, p011, p111, p110, Vector3.up, FacadeMaterial.Lattice, color, Vector2.zero, uv, Lit(extra, tower, c, Vector3.up, FloorLight));
            mesh.QuadFacing(p001, p000, p100, p101, Vector3.down, FacadeMaterial.Lattice, color, Vector2.zero, uv, Lit(extra, tower, c, Vector3.down, FloorLight));
        }

        /// <summary>Viga de sección cuadrada entre dos puntos.</summary>
        private static void Beam(CityMesh mesh, Vector3 tower, Vector3 p0, Vector3 p1, float thickness, Color color, Vector4 extra)
        {
            Vector3 axis = (p1 - p0).normalized;
            Vector3 reference = Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 e1 = Vector3.Cross(axis, reference).normalized;
            Vector3 e2 = Vector3.Cross(e1, axis);
            float t = 0.5f * thickness;
            var corners = new Vector3[4];
            for (int k = 0; k < 4; k++)
            {
                float angle = (k * 90f + 45f) * Mathf.Deg2Rad;
                corners[k] = (e1 * Mathf.Cos(angle) + e2 * Mathf.Sin(angle)) * (t * 1.41421356f);
            }

            for (int k = 0; k < 4; k++)
            {
                int j = (k + 1) % 4;
                Vector3 a = p0 + corners[k], b = p0 + corners[j], c = p1 + corners[j], d = p1 + corners[k];
                Vector3 facing = (corners[k] + corners[j]).normalized;
                mesh.QuadFacing(a, b, c, d, facing, FacadeMaterial.Lattice, color, Vector2.zero, Vector2.one,
                    Lit(extra, tower, 0.5f * (p0 + p1), facing, 1f));
            }
        }

        // ---------------------------------------------------------------- Jardines y mobiliario

        /// <summary>Seto recortado de <paramref name="from"/> a <paramref name="to"/> (a ras de suelo), con la cara de arriba algo abombada.</summary>
        public static void Hedge(CityMesh mesh, Vector3 from, Vector3 to, float height, float thickness, Color color)
        {
            Vector3 along = to - from;
            along.y = 0f;
            float length = along.magnitude;
            if (length < 0.1f)
            {
                return;
            }

            Vector3 forward = Vector3.Cross(Vector3.up, along / length);
            Vector3 foot = 0.5f * (from + to) + Vector3.down * 0.3f;
            mesh.Solid(foot, forward, length, height + 0.3f, thickness, FacadeMaterial.Hedge, color);
        }

        /// <summary>
        /// Columna Morris, con el pie en el origen: zócalo, fuste de ocho caras con carteles del atlas, friso y cúpula
        /// verde de forja con su remate.
        /// </summary>
        public static void MorrisColumn(CityMesh mesh, bool detailed)
        {
            Color green = CityPalette.VerdeForja;
            mesh.Revolve(Vector3.zero, new[] { new Vector2(0.82f, 0f), new Vector2(0.82f, 0.32f), new Vector2(0.7f, 0.4f), new Vector2(0.68f, 0.4f) },
                8, FacadeMaterial.Iron, green, true);
            const int sides = 8;
            const float radius = 0.66f;
            const float v0 = 0.4f, v1 = 3.0f;
            for (int s = 0; s < sides; s++)
            {
                float a0 = (s + 0.5f) * Mathf.PI * 2f / sides, a1 = (s + 1.5f) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius;
                var p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
                // Dos caras por cartel: cada cartel (1:2) del atlas envuelve dos caras.
                int poster = (s / 2 * 3 + 1) % 8;
                float half = s % 2;
                var uvMin = new Vector2((poster + half * 0.5f) / 8f + 0.002f, 0.25f + 0.002f);
                var uvMax = new Vector2((poster + half * 0.5f + 0.5f) / 8f - 0.002f, 0.5f - 0.002f);
                Vector3 outward = (p0 + p1).normalized;
                // Vistas desde fuera, a1 queda a la derecha.
                mesh.QuadFacing(p0 + Vector3.up * v0, p1 + Vector3.up * v0, p1 + Vector3.up * v1, p0 + Vector3.up * v1, outward,
                    FacadeMaterial.Sign, Color.white, uvMin, uvMax, new Vector4(0.2f + 0.08f * s, 0f, 0f, 0f));
            }

            mesh.Revolve(Vector3.zero, new[]
            {
                new Vector2(0.7f, v1), new Vector2(0.8f, v1 + 0.08f), new Vector2(0.8f, v1 + 0.5f), new Vector2(0.86f, v1 + 0.58f),
                new Vector2(0.86f, v1 + 0.68f), new Vector2(0.76f, v1 + 0.72f), new Vector2(0.62f, v1 + 1.05f),
                new Vector2(0.32f, v1 + 1.3f), new Vector2(0.1f, v1 + 1.38f), new Vector2(0.12f, v1 + 1.5f),
                new Vector2(0.06f, v1 + 1.75f), new Vector2(0f, v1 + 1.82f),
            }, 8, FacadeMaterial.Iron, green, true);
            if (detailed)
            {
                mesh.Revolve(Vector3.up * (v1 + 0.86f), new[] { new Vector2(0.7f, 0f), new Vector2(0.74f, 0.05f), new Vector2(0.74f, 0.12f), new Vector2(0.66f, 0.15f) },
                    8, FacadeMaterial.Gold, CityPalette.Laton, true);
            }
        }
    }
}
