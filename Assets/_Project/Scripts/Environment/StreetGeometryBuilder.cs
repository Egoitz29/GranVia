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
                    block.GetComponent<MeshRenderer>().sharedMaterial = config.BuildingMaterial;
                }
            }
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
