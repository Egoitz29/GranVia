using System.Collections.Generic;
using GranVia.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Hornea una <see cref="WalkableHeightField"/> lanzando rayos verticales contra los
    /// colliders de la escena (en lote, con RaycastCommand). Es independiente de cómo se
    /// generó la geometría: sirve igual para el entorno procedural que para calles modeladas.
    /// </summary>
    public static class WalkableSurfaceBaker
    {
        /// <summary>Número mínimo de rayos por job del lote de raycasts.</summary>
        private const int RaycastsPerJob = 256;

        public static BlobAssetReference<WalkableHeightField> Bake(
            Rect bounds, float cellSize, LayerMask walkableLayers, float rayStartHeight, float fallbackHeight,
            IReadOnlyList<WalkableObstacle> obstacles = null)
        {
            // Una celda extra por lado para que el muestreo bilineal en el borde sea correcto.
            float2 origin = new float2(bounds.xMin - cellSize, bounds.yMin - cellSize);
            int2 resolution = new int2(
                Mathf.CeilToInt(bounds.width / cellSize) + 3,
                Mathf.CeilToInt(bounds.height / cellSize) + 3);
            int sampleCount = resolution.x * resolution.y;
            float rayLength = rayStartHeight * 2f;

            Physics.SyncTransforms();

            var commands = new NativeArray<RaycastCommand>(sampleCount, Allocator.TempJob);
            var hits = new NativeArray<RaycastHit>(sampleCount, Allocator.TempJob);
            var heights = new NativeArray<float>(sampleCount, Allocator.Temp);
            try
            {
                var query = new QueryParameters(walkableLayers, false, QueryTriggerInteraction.Ignore, false);
                for (int z = 0; z < resolution.y; z++)
                {
                    for (int x = 0; x < resolution.x; x++)
                    {
                        var start = new Vector3(origin.x + x * cellSize, rayStartHeight, origin.y + z * cellSize);
                        commands[z * resolution.x + x] = new RaycastCommand(start, Vector3.down, query, rayLength);
                    }
                }

                RaycastCommand.ScheduleBatch(commands, hits, RaycastsPerJob, 1).Complete();

                for (int i = 0; i < sampleCount; i++)
                {
                    RaycastHit hit = hits[i];
                    heights[i] = hit.collider != null ? hit.point.y : fallbackHeight;
                }

                var shapes = new NativeArray<WalkableObstacle>(obstacles?.Count ?? 0, Allocator.Temp);
                for (int i = 0; i < shapes.Length; i++)
                {
                    shapes[i] = obstacles[i];
                }

                return WalkableHeightField.Create(origin, cellSize, resolution, heights, shapes);
            }
            finally
            {
                commands.Dispose();
                hits.Dispose();
                heights.Dispose();
            }
        }
    }
}
