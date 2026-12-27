using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace GranVia.Core
{
    /// <summary>
    /// Rejilla regular de alturas del suelo transitable, almacenada como BlobAsset
    /// (inmutable, contigua en memoria y accesible desde jobs Burst).
    /// Permite que cualquier sistema (peatones hoy, coches mañana) siga la superficie
    /// sin depender de la física de Unity en tiempo de ejecución.
    /// </summary>
    public struct WalkableHeightField
    {
        /// <summary>Esquina mínima (XZ) de la rejilla en coordenadas de mundo.</summary>
        public float2 Origin;

        /// <summary>Distancia en metros entre dos muestras consecutivas.</summary>
        public float CellSize;

        /// <summary>Número de muestras en X (x) y en Z (y).</summary>
        public int2 Resolution;

        /// <summary>Alturas en orden fila a fila: índice = z * Resolution.x + x.</summary>
        public BlobArray<float> Heights;

        /// <summary>Obstáculos fijos: árboles, farolas, quioscos, coches...</summary>
        public BlobArray<WalkableObstacle> Obstacles;

        /// <summary>El que más abre las hileras (la fuente de la plaza): x, z, radio. Radio 0 = no hay ninguno.</summary>
        public float3 LargestObstacle;

        /// <summary>Por muestra, el obstáculo más cercano (-1 = ninguno a menos de <see cref="ObstacleReach"/>).</summary>
        public BlobArray<short> NearestObstacle;

        /// <summary>A qué distancia de su borde se empieza a notar un obstáculo, en metros.</summary>
        public const float ObstacleReach = 2.5f;

        /// <summary>
        /// El obstáculo más cercano a una posición, si hay alguno a menos de <see cref="ObstacleReach"/>, como el círculo
        /// (x, z, radio) que estorba lo mismo visto desde ahí. Vale para esa posición: desde otra, es otro círculo.
        /// </summary>
        public bool TryGetObstacle(float2 worldPosition, out float3 circle)
        {
            bool found = TryGetObstacle(worldPosition, out WalkableObstacle obstacle);
            circle = found ? obstacle.CircleFrom(worldPosition) : default;
            return found;
        }

        /// <summary>El obstáculo más cercano a una posición, con su forma.</summary>
        public bool TryGetObstacle(float2 worldPosition, out WalkableObstacle obstacle)
        {
            obstacle = default;
            if (Obstacles.Length == 0)
            {
                return false;
            }

            int2 cell = math.clamp((int2)math.round((worldPosition - Origin) / CellSize), int2.zero, Resolution - 1);
            int index = NearestObstacle[cell.y * Resolution.x + cell.x];
            if (index < 0)
            {
                return false;
            }

            obstacle = Obstacles[index];
            return true;
        }

        /// <summary>Altura del suelo en una posición XZ mediante interpolación bilineal.</summary>
        public float SampleHeight(float2 worldPosition)
        {
            float2 gridPosition = (worldPosition - Origin) / CellSize;
            float2 maxIndex = new float2(Resolution - 1);
            gridPosition = math.clamp(gridPosition, float2.zero, maxIndex);

            int2 cell = math.min((int2)math.floor(gridPosition), Resolution - 2);
            cell = math.max(cell, int2.zero);
            float2 t = gridPosition - cell;

            int rowStride = Resolution.x;
            int i00 = cell.y * rowStride + cell.x;
            int i10 = i00 + 1;
            int i01 = i00 + rowStride;
            int i11 = i01 + 1;

            float bottom = math.lerp(Heights[i00], Heights[i10], t.x);
            float top = math.lerp(Heights[i01], Heights[i11], t.x);
            return math.lerp(bottom, top, t.y);
        }

        /// <summary>
        /// Gradiente de altura (dh/dx, dh/dz) por diferencias centrales.
        /// Su producto escalar con una dirección da la pendiente en esa dirección.
        /// </summary>
        public float2 SampleGradient(float2 worldPosition)
        {
            float2 dx = new float2(CellSize, 0f);
            float2 dz = new float2(0f, CellSize);
            float inverseSpan = 0.5f / CellSize;
            return new float2(
                (SampleHeight(worldPosition + dx) - SampleHeight(worldPosition - dx)) * inverseSpan,
                (SampleHeight(worldPosition + dz) - SampleHeight(worldPosition - dz)) * inverseSpan);
        }

        /// <summary>
        /// Crea el BlobAsset a partir de un array de alturas. El llamador es dueño
        /// de la referencia devuelta y debe liberarla con Dispose().
        /// </summary>
        public static BlobAssetReference<WalkableHeightField> Create(
            float2 origin, float cellSize, int2 resolution, NativeArray<float> heights, NativeArray<WalkableObstacle> obstacles)
        {
            var builder = new BlobBuilder(Allocator.Temp);
            try
            {
                ref WalkableHeightField root = ref builder.ConstructRoot<WalkableHeightField>();
                root.Origin = origin;
                root.CellSize = cellSize;
                root.Resolution = resolution;

                BlobBuilderArray<float> blobHeights = builder.Allocate(ref root.Heights, heights.Length);
                for (int i = 0; i < heights.Length; i++)
                {
                    blobHeights[i] = heights[i];
                }

                WriteObstacles(ref builder, ref root, obstacles);
                return builder.CreateBlobAssetReference<WalkableHeightField>(Allocator.Persistent);
            }
            finally
            {
                builder.Dispose();
            }
        }

        private static void WriteObstacles(ref BlobBuilder builder, ref WalkableHeightField root, NativeArray<WalkableObstacle> obstacles)
        {
            BlobBuilderArray<WalkableObstacle> shapes = builder.Allocate(ref root.Obstacles, obstacles.Length);
            int2 resolution = root.Resolution;
            BlobBuilderArray<short> nearest = builder.Allocate(ref root.NearestObstacle, resolution.x * resolution.y);
            var gaps = new NativeArray<float>(nearest.Length, Allocator.Temp);
            for (int i = 0; i < nearest.Length; i++)
            {
                nearest[i] = -1;
                gaps[i] = ObstacleReach;
            }

            for (int i = 0; i < obstacles.Length; i++)
            {
                WalkableObstacle shape = obstacles[i];
                shapes[i] = shape;
                if (shape.Island > root.LargestObstacle.z)
                {
                    root.LargestObstacle = new float3(shape.Center, shape.Island);
                }

                float2 reach = shape.Extents + ObstacleReach;
                int2 min = math.clamp((int2)math.floor((shape.Center - reach - root.Origin) / root.CellSize), int2.zero, resolution - 1);
                int2 max = math.clamp((int2)math.ceil((shape.Center + reach - root.Origin) / root.CellSize), int2.zero, resolution - 1);
                for (int z = min.y; z <= max.y; z++)
                {
                    for (int x = min.x; x <= max.x; x++)
                    {
                        int index = z * resolution.x + x;
                        float gap = shape.Gap(root.Origin + new float2(x, z) * root.CellSize, out _);
                        if (gap < gaps[index])
                        {
                            gaps[index] = gap;
                            nearest[index] = (short)i;
                        }
                    }
                }
            }

            gaps.Dispose();
        }
    }
}
