using System;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>Copia compacta de un agente para consultas de vecindad (amigable con la caché).</summary>
    public struct AgentSnapshot
    {
        public float2 Position;
        public float2 Velocity;
        public float Radius;

        /// <summary>Índice del agente dentro de la consulta de agentes (no el Entity).</summary>
        public int AgentIndex;

        /// <summary>
        /// Muerto en el suelo: no es un obstáculo sólido sino un bulto que se pisa. Su cuerpo es el
        /// segmento <see cref="Position"/> ± <see cref="CorpseHalfAxis"/> (de los pies a la cabeza).
        /// </summary>
        public bool IsCorpse;
        public float2 CorpseHalfAxis;
    }

    /// <summary>Geometría de una rejilla uniforme acotada en el plano XZ.</summary>
    public struct SpatialGridLayout
    {
        public float2 Origin;
        public float InverseCellSize;
        public int2 Dimensions;

        public int CellCount => Dimensions.x * Dimensions.y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int2 CellCoordinates(float2 position)
        {
            int2 cell = (int2)math.floor((position - Origin) * InverseCellSize);
            return math.clamp(cell, int2.zero, Dimensions - 1);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CellIndex(int2 cell) => cell.y * Dimensions.x + cell.x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CellIndex(float2 position) => CellIndex(CellCoordinates(position));
    }

    /// <summary>
    /// Rejilla espacial uniforme reconstruida cada frame mediante "counting sort":
    /// los agentes se reordenan por celda en un array contiguo y cada celda guarda el
    /// rango [CellStart[c], CellStart[c+1]). Coste O(N), sin hashing ni colisiones,
    /// y con todos los buffers persistentes: cero asignaciones en régimen estable.
    /// Se puede reutilizar para cualquier otro tipo de entidad móvil (coches, bicis...).
    /// </summary>
    public struct CrowdSpatialGrid : IDisposable
    {
        /// <summary>Holgura al redimensionar para no reasignar con pequeñas variaciones de población.</summary>
        private const float CapacityGrowthFactor = 1.25f;

        public SpatialGridLayout Layout;

        /// <summary>Datos de cada agente indexados por AgentIndex (escritos en paralelo).</summary>
        public NativeArray<AgentSnapshot> Snapshots;

        /// <summary>Celda de cada agente, indexada por AgentIndex.</summary>
        public NativeArray<int> AgentCells;

        /// <summary>Agentes ordenados por celda.</summary>
        public NativeArray<AgentSnapshot> SortedSnapshots;

        /// <summary>Inicio de cada celda en <see cref="SortedSnapshots"/>; longitud CellCount + 1.</summary>
        public NativeArray<int> CellStart;

        /// <summary>Buffer auxiliar de escritura del counting sort.</summary>
        public NativeArray<int> CellCursor;

        public bool IsCreated => Snapshots.IsCreated;
        public int AgentCapacity => Snapshots.IsCreated ? Snapshots.Length : 0;

        /// <summary>Indica si hay que reservar memoria o cambiar la geometría antes de usar la rejilla.</summary>
        public bool RequiresReconfiguration(float2 boundsMin, float2 boundsMax, float cellSize, int agentCount)
        {
            return !IsCreated || agentCount > AgentCapacity || LayoutChanged(ComputeLayout(boundsMin, boundsMax, cellSize));
        }

        /// <summary>
        /// Asegura que los buffers caben <paramref name="agentCount"/> agentes y la rejilla cubre el área.
        /// Solo reserva memoria cuando algo cambia. Los jobs que usan la rejilla deben haber terminado.
        /// Devuelve true si hubo reconfiguración.
        /// </summary>
        public bool EnsureConfigured(float2 boundsMin, float2 boundsMax, float cellSize, int agentCount)
        {
            SpatialGridLayout layout = ComputeLayout(boundsMin, boundsMax, cellSize);
            bool layoutChanged = LayoutChanged(layout);
            bool needsAgentCapacity = agentCount > AgentCapacity;

            if (!layoutChanged && !needsAgentCapacity && IsCreated)
            {
                return false;
            }

            Layout = layout;

            if (layoutChanged || !CellStart.IsCreated)
            {
                DisposeIfCreated(ref CellStart);
                DisposeIfCreated(ref CellCursor);
                CellStart = new NativeArray<int>(Layout.CellCount + 1, Allocator.Persistent);
                CellCursor = new NativeArray<int>(Layout.CellCount, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }

            if (needsAgentCapacity || !Snapshots.IsCreated)
            {
                int capacity = math.max(1, (int)math.ceil(agentCount * CapacityGrowthFactor));
                DisposeIfCreated(ref Snapshots);
                DisposeIfCreated(ref SortedSnapshots);
                DisposeIfCreated(ref AgentCells);
                Snapshots = new NativeArray<AgentSnapshot>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                SortedSnapshots = new NativeArray<AgentSnapshot>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                AgentCells = new NativeArray<int>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }

            return true;
        }

        /// <summary>Programa la reconstrucción (counting sort) de los primeros <paramref name="agentCount"/> agentes.</summary>
        public JobHandle ScheduleBuild(int agentCount, JobHandle dependency)
        {
            return new BuildSpatialGridJob
            {
                AgentCount = agentCount,
                Snapshots = Snapshots,
                AgentCells = AgentCells,
                CellStart = CellStart,
                CellCursor = CellCursor,
                SortedSnapshots = SortedSnapshots,
            }.Schedule(dependency);
        }

        public void Dispose()
        {
            DisposeIfCreated(ref Snapshots);
            DisposeIfCreated(ref SortedSnapshots);
            DisposeIfCreated(ref AgentCells);
            DisposeIfCreated(ref CellStart);
            DisposeIfCreated(ref CellCursor);
            Layout = default;
        }

        private static SpatialGridLayout ComputeLayout(float2 boundsMin, float2 boundsMax, float cellSize)
        {
            // Una celda de margen por lado: los agentes en el borde también encuentran vecinos.
            return new SpatialGridLayout
            {
                Origin = boundsMin - cellSize,
                InverseCellSize = 1f / cellSize,
                Dimensions = math.max(1, (int2)math.ceil((boundsMax - boundsMin) / cellSize) + 2),
            };
        }

        private bool LayoutChanged(in SpatialGridLayout layout)
        {
            return !math.all(layout.Dimensions == Layout.Dimensions)
                   || !math.all(layout.Origin == Layout.Origin)
                   || layout.InverseCellSize != Layout.InverseCellSize;
        }

        private static void DisposeIfCreated<T>(ref NativeArray<T> array) where T : unmanaged
        {
            if (array.IsCreated)
            {
                array.Dispose();
            }

            array = default;
        }
    }

    /// <summary>
    /// Counting sort de agentes por celda. Monohilo pero lineal y muy barato con Burst
    /// (~0,1 ms para decenas de miles de agentes). Si en el futuro fuese un cuello de botella,
    /// se puede paralelizar el conteo con un prefix-sum por bloques.
    /// </summary>
    [BurstCompile]
    public struct BuildSpatialGridJob : IJob
    {
        public int AgentCount;
        [ReadOnly] public NativeArray<AgentSnapshot> Snapshots;
        [ReadOnly] public NativeArray<int> AgentCells;
        public NativeArray<int> CellStart;
        public NativeArray<int> CellCursor;
        [WriteOnly] public NativeArray<AgentSnapshot> SortedSnapshots;

        public void Execute()
        {
            int cellCount = CellCursor.Length;

            // 1. Contar agentes por celda (desplazado en 1 para el prefix sum).
            for (int c = 0; c <= cellCount; c++)
            {
                CellStart[c] = 0;
            }

            for (int i = 0; i < AgentCount; i++)
            {
                CellStart[AgentCells[i] + 1]++;
            }

            // 2. Prefix sum: CellStart[c] = primer índice de la celda c.
            for (int c = 1; c <= cellCount; c++)
            {
                CellStart[c] += CellStart[c - 1];
            }

            // 3. Dispersar cada agente en su hueco.
            for (int c = 0; c < cellCount; c++)
            {
                CellCursor[c] = CellStart[c];
            }

            for (int i = 0; i < AgentCount; i++)
            {
                int cell = AgentCells[i];
                int slot = CellCursor[cell];
                CellCursor[cell] = slot + 1;
                SortedSnapshots[slot] = Snapshots[i];
            }
        }
    }
}
