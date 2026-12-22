using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Environment
{
    /// <summary>
    /// Genera la geometría estática del entorno procedural: malla del suelo con relieve
    /// y bloques de edificios a ambos lados. No contiene lógica de simulación.
    /// </summary>
    public static class StreetGeometryBuilder
    {
        /// <summary>Margen extra de los cimientos para que los edificios no "floten" en las pendientes.</summary>
        private const float BuildingFoundationDepth = 4f;

        /// <summary>Hueco entre bloques contiguos para que se lean como edificios distintos.</summary>
        private const float BuildingGap = 0.6f;

        /// <summary>Crea una malla rectangular cuyos vértices siguen la función de altura.</summary>
        public static Mesh BuildGroundMesh(StreetTerrainProfile profile, Rect area, float vertexSpacing)
        {
            int columns = Mathf.Max(1, Mathf.CeilToInt(area.width / vertexSpacing));
            int rows = Mathf.Max(1, Mathf.CeilToInt(area.height / vertexSpacing));
            int vertexCountX = columns + 1;
            int vertexCountZ = rows + 1;

            var vertices = new Vector3[vertexCountX * vertexCountZ];
            for (int z = 0; z < vertexCountZ; z++)
            {
                float worldZ = Mathf.Lerp(area.yMin, area.yMax, (float)z / rows);
                for (int x = 0; x < vertexCountX; x++)
                {
                    float worldX = Mathf.Lerp(area.xMin, area.xMax, (float)x / columns);
                    vertices[z * vertexCountX + x] = new Vector3(worldX, profile.SampleHeight(worldX, worldZ), worldZ);
                }
            }

            var triangles = new int[columns * rows * 6];
            int t = 0;
            for (int z = 0; z < rows; z++)
            {
                for (int x = 0; x < columns; x++)
                {
                    int bottomLeft = z * vertexCountX + x;
                    int topLeft = bottomLeft + vertexCountX;
                    triangles[t++] = bottomLeft;
                    triangles[t++] = topLeft;
                    triangles[t++] = topLeft + 1;
                    triangles[t++] = bottomLeft;
                    triangles[t++] = topLeft + 1;
                    triangles[t++] = bottomLeft + 1;
                }
            }

            var mesh = new Mesh
            {
                name = "StreetGround",
                indexFormat = vertices.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Suelo de la avenida con sus bordillos: como <see cref="BuildGroundMesh"/>, pero con un escalón
        /// vertical donde cambian paseo, calzada y acera. La normal sale del relieve, no del escalón.
        /// </summary>
        public static Mesh BuildStreetMesh(StreetTerrainProfile profile, StreetLayout layout, Rect area, float spacing)
        {
            // Filas a lo ancho: cada bordillo son dos filas en el mismo z, una por lado.
            var rows = new List<(float z, float probe)>();
            // Sin paseo central (Campos Elíseos), la calzada va de bordillo a bordillo: solo dos.
            float[] kerbs = layout.Promenade > 0f
                ? new[]
                {
                    layout.AxisZ - layout.Road, layout.AxisZ - layout.Promenade,
                    layout.AxisZ + layout.Promenade, layout.AxisZ + layout.Road,
                }
                : new[] { layout.AxisZ - layout.Road, layout.AxisZ + layout.Road };
            float from = area.yMin;
            for (int k = 0; k <= kerbs.Length; k++)
            {
                float to = k < kerbs.Length ? kerbs[k] : area.yMax;
                int steps = Mathf.Max(1, Mathf.RoundToInt((to - from) / spacing));
                for (int i = 0; i <= steps; i++)
                {
                    float z = Mathf.Lerp(from, to, (float)i / steps);
                    float inward = i == 0 ? 0.01f : i == steps ? -0.01f : 0f;
                    rows.Add((z, z + inward));
                }

                from = to;
            }

            int columns = Mathf.Max(1, Mathf.RoundToInt(area.width / spacing));
            int stride = columns + 1;
            var vertices = new List<Vector3>(stride * rows.Count);
            var normals = new List<Vector3>(stride * rows.Count);
            var triangles = new List<int>(columns * rows.Count * 6);
            const float e = 0.5f;
            for (int r = 0; r < rows.Count; r++)
            {
                for (int c = 0; c <= columns; c++)
                {
                    float x = Mathf.Lerp(area.xMin, area.xMax, (float)c / columns);
                    float z = rows[r].z;
                    vertices.Add(new Vector3(x, layout.GroundHeight(x, rows[r].probe), z));
                    float slopeX = (profile.SampleHeight(x + e, z) - profile.SampleHeight(x - e, z)) / (2f * e);
                    float slopeZ = (profile.SampleHeight(x, z + e) - profile.SampleHeight(x, z - e)) / (2f * e);
                    normals.Add(new Vector3(-slopeX, 1f, -slopeZ).normalized);
                }
            }

            void AddQuad(int a, int b, int c, int d)
            {
                triangles.Add(a);
                triangles.Add(d);
                triangles.Add(c);
                triangles.Add(a);
                triangles.Add(c);
                triangles.Add(b);
            }

            int gridRows = rows.Count;
            for (int r = 0; r < gridRows - 1; r++)
            {
                int lower = r * stride;
                int upper = lower + stride;
                bool kerb = Mathf.Approximately(rows[r].z, rows[r + 1].z);
                for (int c = 0; c < columns; c++)
                {
                    if (!kerb)
                    {
                        AddQuad(lower + c, lower + c + 1, upper + c + 1, upper + c);
                        continue;
                    }

                    // Cara vertical del bordillo, con su propia normal.
                    Vector3 a = vertices[lower + c], b = vertices[lower + c + 1];
                    Vector3 d = vertices[upper + c], f = vertices[upper + c + 1];
                    float step = d.y - a.y + f.y - b.y;
                    if (Mathf.Abs(step) < 0.01f)
                    {
                        continue;
                    }

                    int start = vertices.Count;
                    vertices.Add(a);
                    vertices.Add(b);
                    vertices.Add(f);
                    vertices.Add(d);
                    Vector3 normal = step > 0f ? Vector3.back : Vector3.forward;
                    for (int i = 0; i < 4; i++)
                    {
                        normals.Add(normal);
                    }

                    AddQuad(start, start + 1, start + 2, start + 3);
                }
            }

            var mesh = new Mesh { name = "StreetGround", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Crea filas de bloques de edificios en ambos laterales, dejando huecos para calles laterales.</summary>
        public static void BuildBuildings(
            Transform parent, StreetEnvironmentConfig config, StreetTerrainProfile profile, Rect walkableBounds)
        {
            var random = new System.Random(config.BuildingRandomSeed);
            float startX = walkableBounds.xMin - config.SurroundingMargin;
            float endX = walkableBounds.xMax + config.SurroundingMargin;

            var gaps = new List<Vector2>();
            foreach (float normalizedPosition in config.SideStreetPositions)
            {
                float centerX = walkableBounds.xMin + normalizedPosition * walkableBounds.width;
                gaps.Add(new Vector2(centerX - 0.5f * config.SideStreetWidth, centerX + 0.5f * config.SideStreetWidth));
            }

            float northFacadeZ = walkableBounds.yMax + config.BuildingSetback;
            float southFacadeZ = walkableBounds.yMin - config.BuildingSetback;
            BuildBuildingRow(parent, config, profile, random, gaps, startX, endX, northFacadeZ, +1f);
            BuildBuildingRow(parent, config, profile, random, gaps, startX, endX, southFacadeZ, -1f);
        }

        private static void BuildBuildingRow(
            Transform parent, StreetEnvironmentConfig config, StreetTerrainProfile profile, System.Random random,
            List<Vector2> gaps, float startX, float endX, float facadeZ, float outwardSign)
        {
            float cursor = startX;
            while (cursor < endX)
            {
                float blockLength = Lerp(random, config.BuildingBlockLengthRange);
                float blockStart = cursor;
                float blockEnd = Mathf.Min(cursor + blockLength, endX);
                cursor = blockEnd + BuildingGap;

                if (TryClipAgainstGaps(gaps, ref blockStart, ref blockEnd, out float resumeAt))
                {
                    cursor = Mathf.Max(cursor, resumeAt);
                }

                if (blockEnd - blockStart < config.BuildingBlockLengthRange.x * 0.25f)
                {
                    continue;
                }

                float innerZ = facadeZ;
                float outerZ = facadeZ + outwardSign * config.BuildingDepth;
                float groundHeight = Mathf.Min(
                    Mathf.Min(profile.SampleHeight(blockStart, innerZ), profile.SampleHeight(blockEnd, innerZ)),
                    Mathf.Min(profile.SampleHeight(blockStart, outerZ), profile.SampleHeight(blockEnd, outerZ)));

                float baseY = groundHeight - BuildingFoundationDepth;
                float topY = groundHeight + Lerp(random, config.BuildingHeightRange);

                GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = "Building";
                block.transform.SetParent(parent, false);
                block.transform.position = new Vector3(
                    0.5f * (blockStart + blockEnd), 0.5f * (baseY + topY), 0.5f * (innerZ + outerZ));
                block.transform.localScale = new Vector3(blockEnd - blockStart, topY - baseY, config.BuildingDepth);
                block.isStatic = true;

                if (config.BuildingMaterial != null)
                {
                    var blockRenderer = block.GetComponent<MeshRenderer>();
                    blockRenderer.sharedMaterial = config.BuildingMaterial;
                    TintFacade(blockRenderer, block.transform.position);
                }
            }
        }

        // Fachadas de la Gran Vía: piedra clara, crema, ocre, albero, terracota, salmón, ladrillo.
        private static readonly Color32[] FacadeColors =
        {
            new Color32(232, 222, 200, 255),
            new Color32(240, 226, 186, 255),
            new Color32(222, 178, 112, 255),
            new Color32(236, 196, 120, 255),
            new Color32(204, 124, 88, 255),
            new Color32(232, 160, 136, 255),
            new Color32(176, 92, 66, 255),
            new Color32(214, 206, 190, 255),
            new Color32(196, 210, 214, 255),
            new Color32(244, 214, 150, 255),
        };

        private static MaterialPropertyBlock _facadeProperties;

        /// <summary>
        /// Cada bloque con un tono de fachada. Se elige por su posición (no con el azar del trazado,
        /// para no mover los edificios al cambiar la paleta).
        /// </summary>
        private static void TintFacade(Renderer renderer, Vector3 position)
        {
            Material material = renderer.sharedMaterial;
            string property = material.HasProperty("_BaseColor") ? "_BaseColor" : material.HasProperty("_Color") ? "_Color" : null;
            if (property == null)
            {
                return;
            }

            uint hash = (uint)Mathf.RoundToInt(position.x * 7f) * 73856093u ^ (uint)Mathf.RoundToInt(position.z) * 19349663u;
            hash ^= hash >> 13;
            hash *= 0x5bd1e995u;
            hash ^= hash >> 15;
            _facadeProperties ??= new MaterialPropertyBlock();
            _facadeProperties.Clear();
            _facadeProperties.SetColor(property, FacadeColors[hash % (uint)FacadeColors.Length]);
            renderer.SetPropertyBlock(_facadeProperties);
        }

        /// <summary>Recorta un bloque si invade el hueco de una calle lateral.</summary>
        private static bool TryClipAgainstGaps(List<Vector2> gaps, ref float blockStart, ref float blockEnd, out float resumeAt)
        {
            resumeAt = blockEnd;
            foreach (Vector2 gap in gaps)
            {
                bool overlaps = blockStart < gap.y && blockEnd > gap.x;
                if (!overlaps)
                {
                    continue;
                }

                if (blockStart >= gap.x)
                {
                    // El bloque empieza dentro del hueco: lo descartamos y seguimos tras él.
                    blockEnd = blockStart;
                }
                else
                {
                    blockEnd = gap.x - BuildingGap * 0.5f;
                }

                resumeAt = gap.y + BuildingGap * 0.5f;
                return true;
            }

            return false;
        }

        private static float Lerp(System.Random random, Vector2 range)
        {
            return Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
        }
    }
}
