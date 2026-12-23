using System;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>Qué es cada uno para sus vecinos (ver <see cref="AgentSnapshot"/>).</summary>
    public enum AgentPresence : byte
    {
        /// <summary>Anda, o está de pie en medio de la calle: esquiva y lo esquivan.</summary>
        Walking = 0,

        /// <summary>Sentado o entre muebles: lo esquivan, pero a él no lo mueve nadie.</summary>
        Placed = 1,

        /// <summary>Muerto en el suelo: no es un obstáculo sólido sino un bulto que se pisa.</summary>
        Corpse = 2,
    }

    /// <summary>Copia compacta de un agente para consultas de vecindad (amigable con la caché).</summary>
    public struct AgentSnapshot
    {
        public float2 Position;
        public float2 Velocity;

        /// <summary>
        /// Vivo: hacia dónde quiere ir (unitario). Muerto: su cuerpo es el segmento <see cref="Position"/> ± esto (de los
        /// pies a la cabeza).
        /// </summary>
        public float2 Axis;

        public float Radius;

        /// <summary>Número fijo del agente (ver <see cref="AgentSlot"/>).</summary>
        public int Slot;

        /// <summary>De 0 a 1, cuánto tiene que colarse entre los demás porque no consigue avanzar (ver <see cref="AgentIntent"/>).</summary>
        public float Squeeze;

        public AgentPresence Presence;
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
    /// La ordenación se reparte entre los hilos (ver <see cref="ScheduleBuild"/>) y deja exactamente el mismo
    /// orden que hecha en un solo hilo.
    /// Se puede reutilizar para cualquier otro tipo de entidad móvil (coches, bicis...).
    /// </summary>
    public struct CrowdSpatialGrid : IDisposable
    {
        /// <summary>Holgura al redimensionar para no reasignar con pequeñas variaciones de población.</summary>
        private const float CapacityGrowthFactor = 1.25f;

        /// <summary>Agentes por bloque al repartirlos por franjas: con 50.000 salen 25 bloques.</summary>
        private const int AgentsPerBlock = 2048;

        /// <summary>Tope de bloques de agentes.</summary>
        public const int MaxBlocks = 32;

        /// <summary>Franjas de celdas (seguidas) en que se divide la rejilla: cada una la ordena un hilo.</summary>
        public const int MaxBands = 64;

        public SpatialGridLayout Layout;

        /// <summary>Datos de cada agente, por su índice dentro de la consulta (escritos en paralelo).</summary>
        public NativeArray<AgentSnapshot> Snapshots;

        /// <summary>Celda de cada agente, por el mismo índice.</summary>
        public NativeArray<int> AgentCells;

        /// <summary>Agentes ordenados por celda.</summary>
        public NativeArray<AgentSnapshot> SortedSnapshots;

        /// <summary>Inicio de cada celda en <see cref="SortedSnapshots"/>; longitud CellCount + 1.</summary>
        public NativeArray<int> CellStart;

        /// <summary>Cuántos agentes de cada bloque caen en cada franja: [bloque × <see cref="MaxBands"/> + franja].</summary>
        public NativeArray<int> BlockBandCounts;

        /// <summary>Celda de cada agente, agrupados por franja (y, dentro de cada una, por índice).</summary>
        public NativeArray<int> BandCells;

        /// <summary>Datos de cada agente, en el mismo orden que <see cref="BandCells"/>.</summary>
        public NativeArray<AgentSnapshot> BandSnapshots;

        /// <summary>Auxiliar de cada franja al ordenar sus celdas: el siguiente hueco libre de cada celda.</summary>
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

            if (!BlockBandCounts.IsCreated)
            {
                BlockBandCounts = new NativeArray<int>(MaxBlocks * MaxBands, Allocator.Persistent);
            }

            if (needsAgentCapacity || !Snapshots.IsCreated)
            {
                int capacity = math.max(1, (int)math.ceil(agentCount * CapacityGrowthFactor));
                DisposeIfCreated(ref Snapshots);
                DisposeIfCreated(ref SortedSnapshots);
                DisposeIfCreated(ref AgentCells);
                DisposeIfCreated(ref BandCells);
                DisposeIfCreated(ref BandSnapshots);
                Snapshots = new NativeArray<AgentSnapshot>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                SortedSnapshots = new NativeArray<AgentSnapshot>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                AgentCells = new NativeArray<int>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                BandCells = new NativeArray<int>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                BandSnapshots = new NativeArray<AgentSnapshot>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }

            return true;
        }

        /// <summary>
        /// Programa la reconstrucción (counting sort) de los primeros <paramref name="agentCount"/> agentes, repartida
        /// entre los hilos en tres pasos cortos. La rejilla se parte en franjas de celdas seguidas, y los agentes, en
        /// bloques por índice:
        ///  1. <see cref="CountGridBandsJob"/>: cada bloque cuenta cuántos de los suyos caen en cada franja.
        ///  2. <see cref="ScatterGridBandsJob"/>: cada bloque copia a los suyos a su tramo de cada franja.
        ///  3. <see cref="SortGridBandsJob"/>: cada franja ordena a los suyos por celda en su propio tramo del array.
        /// Así cada hilo escribe en una zona suya (sin pelearse por la caché con los demás) y en cada celda los agentes
        /// quedan por índice, como en un solo hilo. Antes era un único job de un hilo de casi 1 ms con 50.000 peatones,
        /// y la dirección lo tenía que esperar.
        /// </summary>
        public JobHandle ScheduleBuild(int agentCount, JobHandle dependency)
        {
            int cellCount = Layout.CellCount;
            int cellsPerBand = (cellCount + MaxBands - 1) / MaxBands;
            int bands = (cellCount + cellsPerBand - 1) / cellsPerBand;
            int blocks = math.clamp((agentCount + AgentsPerBlock - 1) / AgentsPerBlock, 1, MaxBlocks);
            int agentsPerBlock = (agentCount + blocks - 1) / blocks;

            dependency = new CountGridBandsJob
            {
                AgentCount = agentCount,
                AgentsPerBlock = agentsPerBlock,
                CellsPerBand = cellsPerBand,
                Bands = bands,
                AgentCells = AgentCells,
                BlockBandCounts = BlockBandCounts,
            }.Schedule(blocks, 1, dependency);

            dependency = new ScatterGridBandsJob
            {
                AgentCount = agentCount,
                AgentsPerBlock = agentsPerBlock,
                CellsPerBand = cellsPerBand,
                Bands = bands,
                Blocks = blocks,
                AgentCells = AgentCells,
                Snapshots = Snapshots,
                BlockBandCounts = BlockBandCounts,
                BandCells = BandCells,
                BandSnapshots = BandSnapshots,
            }.Schedule(blocks, 1, dependency);

            return new SortGridBandsJob
            {
                CellCount = cellCount,
                CellsPerBand = cellsPerBand,
                Blocks = blocks,
                BlockBandCounts = BlockBandCounts,
                BandCells = BandCells,
                BandSnapshots = BandSnapshots,
                CellStart = CellStart,
                CellCursor = CellCursor,
                SortedSnapshots = SortedSnapshots,
            }.Schedule(bands, 1, dependency);
        }

        public void Dispose()
        {
            DisposeIfCreated(ref Snapshots);
            DisposeIfCreated(ref SortedSnapshots);
            DisposeIfCreated(ref AgentCells);
            DisposeIfCreated(ref BandCells);
            DisposeIfCreated(ref BandSnapshots);
            DisposeIfCreated(ref CellStart);
            DisposeIfCreated(ref CellCursor);
            DisposeIfCreated(ref BlockBandCounts);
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

    /// <summary>Rejilla, paso 1/3: cada bloque de agentes cuenta cuántos de los suyos caen en cada franja de celdas.</summary>
    [BurstCompile]
    public struct CountGridBandsJob : IJobParallelFor
    {
        public int AgentCount;
        public int AgentsPerBlock;
        public int CellsPerBand;
        public int Bands;
        [ReadOnly] public NativeArray<int> AgentCells;
        [NativeDisableParallelForRestriction] public NativeArray<int> BlockBandCounts;

        public unsafe void Execute(int block)
        {
            int* counts = (int*)BlockBandCounts.GetUnsafePtr() + block * CrowdSpatialGrid.MaxBands;
            UnsafeUtility.MemClear(counts, Bands * sizeof(int));

            int* cells = (int*)AgentCells.GetUnsafeReadOnlyPtr();
            int end = math.min(AgentCount, (block + 1) * AgentsPerBlock);
            for (int i = block * AgentsPerBlock; i < end; i++)
            {
                counts[cells[i] / CellsPerBand]++;
            }
        }
    }

    /// <summary>
    /// Rejilla, paso 2/3: cada bloque copia a sus agentes, con su celda, a su tramo de cada franja. Los lee en orden
    /// (los saltos van en las escrituras, que no hacen esperar). Las franjas van seguidas y, dentro de cada una, los
    /// bloques en orden, así que en cada franja los agentes quedan por índice.
    /// </summary>
    [BurstCompile]
    public struct ScatterGridBandsJob : IJobParallelFor
    {
        public int AgentCount;
        public int AgentsPerBlock;
        public int CellsPerBand;
        public int Bands;
        public int Blocks;
        [ReadOnly] public NativeArray<int> AgentCells;
        [ReadOnly] public NativeArray<AgentSnapshot> Snapshots;
        [ReadOnly] public NativeArray<int> BlockBandCounts;
        [NativeDisableParallelForRestriction] public NativeArray<int> BandCells;
        [NativeDisableParallelForRestriction] public NativeArray<AgentSnapshot> BandSnapshots;

        public unsafe void Execute(int block)
        {
            int* counts = (int*)BlockBandCounts.GetUnsafeReadOnlyPtr();
            int* next = stackalloc int[CrowdSpatialGrid.MaxBands];
            int start = 0;
            for (int band = 0; band < Bands; band++)
            {
                for (int other = 0; other < Blocks; other++)
                {
                    if (other == block)
                    {
                        next[band] = start;
                    }

                    start += counts[other * CrowdSpatialGrid.MaxBands + band];
                }
            }

            int* cells = (int*)AgentCells.GetUnsafeReadOnlyPtr();
            var source = (AgentSnapshot*)Snapshots.GetUnsafeReadOnlyPtr();
            int* bandCells = (int*)BandCells.GetUnsafePtr();
            var bandSnapshots = (AgentSnapshot*)BandSnapshots.GetUnsafePtr();
            int end = math.min(AgentCount, (block + 1) * AgentsPerBlock);
            for (int i = block * AgentsPerBlock; i < end; i++)
            {
                int cell = cells[i];
                int slot = next[cell / CellsPerBand]++;
                bandCells[slot] = cell;
                bandSnapshots[slot] = source[i];
            }
        }
    }

    /// <summary>
    /// Rejilla, paso 3/3: cada franja ordena a sus agentes por celda (counting sort estable) en su propio tramo del array
    /// ordenado y deja dónde empieza cada una de sus celdas. Lee y escribe solo su tramo.
    /// </summary>
    [BurstCompile]
    public struct SortGridBandsJob : IJobParallelFor
    {
        public int CellCount;
        public int CellsPerBand;
        public int Blocks;
        [ReadOnly] public NativeArray<int> BlockBandCounts;
        [ReadOnly] public NativeArray<int> BandCells;
        [ReadOnly] public NativeArray<AgentSnapshot> BandSnapshots;
        [NativeDisableParallelForRestriction] public NativeArray<int> CellStart;
        [NativeDisableParallelForRestriction] public NativeArray<int> CellCursor;
        [NativeDisableParallelForRestriction] public NativeArray<AgentSnapshot> SortedSnapshots;

        public unsafe void Execute(int band)
        {
            // Tramo de la franja: los de las franjas anteriores van delante.
            int* counts = (int*)BlockBandCounts.GetUnsafeReadOnlyPtr();
            int start = 0;
            int size = 0;
            for (int block = 0; block < Blocks; block++)
            {
                int* row = counts + block * CrowdSpatialGrid.MaxBands;
                for (int previous = 0; previous < band; previous++)
                {
                    start += row[previous];
                }

                size += row[band];
            }

            int firstCell = band * CellsPerBand;
            int endCell = math.min(CellCount, firstCell + CellsPerBand);
            int* bandCells = (int*)BandCells.GetUnsafeReadOnlyPtr() + start;
            var bandSnapshots = (AgentSnapshot*)BandSnapshots.GetUnsafeReadOnlyPtr() + start;
            int* cellStart = (int*)CellStart.GetUnsafePtr();
            int* cursor = (int*)CellCursor.GetUnsafePtr();

            UnsafeUtility.MemClear(cursor + firstCell, (long)(endCell - firstCell) * sizeof(int));
            for (int k = 0; k < size; k++)
            {
                cursor[bandCells[k]]++;
            }

            int slot = start;
            for (int c = firstCell; c < endCell; c++)
            {
                int count = cursor[c];
                cellStart[c] = slot;
                cursor[c] = slot;
                slot += count;
            }

            if (endCell == CellCount)
            {
                cellStart[CellCount] = slot; // Fin de la última celda: el número de agentes.
            }

            var sorted = (AgentSnapshot*)SortedSnapshots.GetUnsafePtr();
            for (int k = 0; k < size; k++)
            {
                sorted[cursor[bandCells[k]]++] = bandSnapshots[k];
            }
        }
    }
}
