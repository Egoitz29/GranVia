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
            float2 origin, float cellSize, int2 resolution, NativeArray<float> heights)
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

                return builder.CreateBlobAssetReference<WalkableHeightField>(Allocator.Persistent);
            }
            finally
            {
                builder.Dispose();
            }
        }
    }
}
