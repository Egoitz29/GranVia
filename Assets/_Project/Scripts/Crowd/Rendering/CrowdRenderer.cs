using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Crowd
{
    /// <summary>Lo que hay que dibujar de un peatón en este frame, para las cámaras (ver <see cref="CrowdRenderer"/>).</summary>
    public struct CrowdDrawable
    {
        public const ushort Nothing = ushort.MaxValue;

        /// <summary>Su caja en el mundo.</summary>
        public float3 Center;
        public float3 Extents;

        /// <summary>Su sitio en la memoria de la gráfica (<see cref="AgentSlot"/>).</summary>
        public int Slot;

        /// <summary>Su cuerpo y lo que lleva en la mano, entre las parejas de malla y material del dibujante; o <see cref="Nothing"/>.</summary>
        public ushort Body;
        public ushort Prop;
    }

    /// <summary>El aspecto de un peatón, tal como lo lee CrowdInstances.compute (64 bytes).</summary>
    public struct CrowdPaint
    {
        public int Slot;
        public float Look;
        public float2 Unused;
        public float4 Tint;
        public float4 Grey;
        public float4 Cut;
    }

    /// <summary>La caja en la que cabe un trozo de la multitud.</summary>
    public struct CrowdBounds
    {
        public float3 Min;
        public float3 Max;

        public static CrowdBounds Empty => new CrowdBounds { Min = float.PositiveInfinity, Max = float.NegativeInfinity };

        public void Include(float3 center, float3 extents)
        {
            Min = math.min(Min, center - extents);
            Max = math.max(Max, center + extents);
        }
    }

    /// <summary>
    /// Dónde se escribe lo que se va a dibujar en un frame. Lo rellena <see cref="CrowdDetailLevelSystem"/>. Parte es memoria
    /// de la gráfica: escribir en ella es rápido, pero leerla es lentísimo.
    /// </summary>
    public unsafe struct CrowdDrawFrame
    {
        /// <summary>Uno por peatón, en el orden de la consulta.</summary>
        [NativeDisableUnsafePtrRestriction] public CrowdDrawable* Drawables;

        /// <summary>Por <see cref="AgentSlot"/>: dónde está cada uno, y su fase de animación y su visibilidad.</summary>
        [NativeDisableUnsafePtrRestriction] public LocalTransform* Transforms;
        [NativeDisableUnsafePtrRestriction] public float2* Phases;

        /// <summary>Los que han cambiado de aspecto, seguidos, y cuántos son.</summary>
        [NativeDisableUnsafePtrRestriction] public CrowdPaint* Paints;
        [NativeDisableUnsafePtrRestriction] public int* PaintCount;

        /// <summary>La memoria de la gráfica es nueva: hay que mandar el aspecto de todos.</summary>
        public bool PaintAll;
    }

    /// <summary>
    /// Dibuja la multitud, instanciada en la gráfica.
    ///
    /// Antes la dibujaba Entities Graphics. Junta a la gente en trozos de memoria según su ropa, y los de un mismo trozo
    /// andan repartidos por toda la calle: nunca podía descartar un trozo entero, así que para cada cámara y cada sombra
    /// repasaba a los 50 000 uno a uno, en catorce tandas de trabajos encadenadas, y el hilo principal paraba a esperarlas
    /// varias veces por frame. Aquí se sabe de antemano que todos son peatones y todo cabe en tres pasos:
    ///  1. <see cref="CrowdDetailLevelSystem"/> deja en una sola pasada qué se dibuja de cada uno y sus datos.
    ///  2. CrowdInstances.compute los pone en la memoria de la gráfica, donde cada peatón tiene siempre el mismo sitio. Lo que
    ///     casi nunca cambia (la ropa, el color) solo se manda cuando cambia.
    ///  3. Por cámara o sombra, <see cref="CullCrowdJob"/> aparta a los que se ven y <see cref="EmitCrowdJob"/> los junta por malla.
    /// Se dibuja lo mismo, con las mismas mallas, materiales y shader.
    /// </summary>
    public sealed unsafe class CrowdRenderer : IDisposable
    {
        /// <summary>Copias de los datos que se mandan, por turnos: la gráfica puede estar leyendo aún las de frames anteriores.</summary>
        private const int UploadTurns = 5;

        private const int GroupSize = 64; // El numthreads de CrowdInstances.compute.
        private const int WordsPerMove = 10; // Un LocalTransform, la fase y la visibilidad.
        private const int MatrixBytes = 48;

        private readonly BatchRendererGroup _group;
        private readonly ComputeShader _compute;
        private readonly int _move;
        private readonly int _paint;
        private readonly BatchFilterSettings _filter;
        private readonly List<CrowdView> _views = new List<CrowdView>();
        private readonly GraphicsBuffer[] _moves = new GraphicsBuffer[UploadTurns];
        private readonly GraphicsBuffer[] _paints = new GraphicsBuffer[UploadTurns];
        private NativeArray<CrowdDrawPair> _pairs;
        private NativeArray<int> _paintCount;
        private NativeArray<CrowdDrawable> _drawables;
        private GraphicsBuffer _instances;
        private BatchID _batch;
        private int _capacity;
        private int _turn;
        private int _usedViews;
        private int _count;
        private bool _paintAll;
        private bool _open;
        private NativeArray<CrowdBounds> _bounds;
        private NativeReference<CrowdBounds> _whole;
        private JobHandle _written;
        private JobHandle _culling;

        /// <summary>La caja, respecto a sus pies, en la que cabe un peatón en cualquier postura.</summary>
        public Bounds LocalBounds { get; }

        /// <param name="draws">Todo lo que se puede dibujar (ver <see cref="CrowdDrawCatalog"/>).</param>
        public CrowdRenderer(IReadOnlyList<(Mesh Mesh, Material Material)> draws, Bounds localBounds, ShadowCastingMode shadows, bool receiveShadows)
        {
            _compute = Resources.Load<ComputeShader>("Crowd/CrowdInstances");
            _move = _compute.FindKernel("Move");
            _paint = _compute.FindKernel("Paint");
            LocalBounds = localBounds;
            _filter = new BatchFilterSettings
            {
                renderingLayerMask = uint.MaxValue,
                motionMode = MotionVectorGenerationMode.Camera,
                shadowCastingMode = shadows,
                receiveShadows = receiveShadows,
            };

            _group = new BatchRendererGroup(OnPerformCulling, IntPtr.Zero);
            _group.SetEnabledViewTypes(CrowdView.SeenBy);
            var meshes = new Dictionary<Mesh, BatchMeshID>();
            var materials = new Dictionary<Material, BatchMaterialID>();
            _pairs = new NativeArray<CrowdDrawPair>(draws.Count, Allocator.Persistent);
            for (int i = 0; i < draws.Count; i++)
            {
                (Mesh mesh, Material material) = draws[i];
                if (!meshes.TryGetValue(mesh, out BatchMeshID meshId))
                {
                    meshes[mesh] = meshId = _group.RegisterMesh(mesh);
                }

                if (!materials.TryGetValue(material, out BatchMaterialID materialId))
                {
                    materials[material] = materialId = _group.RegisterMaterial(material);
                }

                _pairs[i] = new CrowdDrawPair { Mesh = meshId, Material = materialId };
            }

            _paintCount = new NativeArray<int>(1, Allocator.Persistent);
            _whole = new NativeReference<CrowdBounds>(Allocator.Persistent);
            RenderPipelineManager.beginContextRendering += OnBeginRendering;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginContextRendering -= OnBeginRendering;
            _culling.Complete();
            Close();
            ReleaseBuffers();
            _group.Dispose();
            _pairs.Dispose();
            _paintCount.Dispose();
            _whole.Dispose();
        }

        /// <summary>
        /// Empieza un frame: deja sitio para <paramref name="slots"/> peatones, de los que se van a dibujar <paramref name="count"/>.
        /// Hay que llamar después a <see cref="End"/> con el trabajo que lo rellena.
        /// </summary>
        public CrowdDrawFrame Begin(int slots, int count)
        {
            Upload(); // Si no se ha dibujado desde la última vez, lo de entonces sigue pendiente.
            _culling.Complete();
            _culling = default;
            if (slots > _capacity)
            {
                Reserve(slots);
            }

            _turn = (_turn + 1) % UploadTurns;
            _open = true;
            _usedViews = 0;
            _count = count;
            _paintCount[0] = 0;
            var moves = (uint*)_moves[_turn].LockBufferForWrite<uint>(0, _capacity * WordsPerMove).GetUnsafePtr();
            var frame = new CrowdDrawFrame
            {
                Drawables = (CrowdDrawable*)_drawables.GetUnsafePtr(),
                Transforms = (LocalTransform*)moves,
                Phases = (float2*)((LocalTransform*)moves + _capacity),
                Paints = (CrowdPaint*)_paints[_turn].LockBufferForWrite<CrowdPaint>(0, _capacity).GetUnsafePtr(),
                PaintCount = (int*)_paintCount.GetUnsafePtr(),
                PaintAll = _paintAll,
            };
            _paintAll = false;
            return frame;
        }

        /// <summary>El trabajo que rellena el frame ya está en marcha. Aquí no se le espera: se hace justo antes de dibujar.</summary>
        /// <param name="bounds">Las cajas de todos los peatones, por trozos. Las calcula ese mismo trabajo.</param>
        public void End(JobHandle written, NativeArray<CrowdBounds> bounds)
        {
            _written = written;
            _bounds = bounds;
        }

        private void OnBeginRendering(ScriptableRenderContext context, List<Camera> cameras)
        {
            // Con el editor en pausa se vuelve a dibujar el mismo frame una y otra vez, sin pasar por Begin.
            _culling.Complete();
            _culling = default;
            _usedViews = 0;
            Upload();
        }

        /// <summary>Manda a la gráfica los datos de este frame, si no se han mandado ya.</summary>
        private void Upload()
        {
            if (!Close())
            {
                return;
            }

            if (_count > 0)
            {
                new JoinBoundsJob { Parts = _bounds, Whole = _whole }.Run();
                CrowdBounds whole = _whole.Value;
                _group.SetGlobalBounds(new Bounds(0.5f * (whole.Min + whole.Max), whole.Max - whole.Min));
                Dispatch(_move, _moves[_turn], _capacity);
            }

            if (_paintCount[0] > 0)
            {
                Dispatch(_paint, _paints[_turn], _paintCount[0]);
            }
        }

        /// <summary>Espera a que estén escritos los datos del frame y los suelta. false si ya se había hecho.</summary>
        private bool Close()
        {
            if (!_open)
            {
                return false;
            }

            _open = false;
            _written.Complete();
            _moves[_turn].UnlockBufferAfterWrite<uint>(_capacity * WordsPerMove);
            _paints[_turn].UnlockBufferAfterWrite<CrowdPaint>(_paintCount[0]);
            return true;
        }

        private void Dispatch(int kernel, GraphicsBuffer source, int count)
        {
            _compute.SetInt(Ids.Count, count);
            _compute.SetBuffer(kernel, Ids.Source, source);
            _compute.SetBuffer(kernel, Ids.Instances, _instances);
            _compute.Dispatch(kernel, (count + GroupSize - 1) / GroupSize, 1, 1);
        }

        private void Reserve(int slots)
        {
            ReleaseBuffers();
            _capacity = math.max(slots, 64);
            _drawables = new NativeArray<CrowdDrawable>(_capacity, Allocator.Persistent);
            for (int i = 0; i < UploadTurns; i++)
            {
                _moves[i] = new GraphicsBuffer(GraphicsBuffer.Target.Raw, GraphicsBuffer.UsageFlags.LockBufferForWrite, _capacity * WordsPerMove, sizeof(uint));
                _paints[i] = new GraphicsBuffer(GraphicsBuffer.Target.Raw, GraphicsBuffer.UsageFlags.LockBufferForWrite, _capacity * sizeof(CrowdPaint) / sizeof(uint), sizeof(uint));
            }

            // Al principio, una matriz de ceros: lo que lee el shader de una propiedad que no está.
            int end = 64;
            var metadata = new NativeList<MetadataValue>(8, Allocator.Temp);
            void Place(int computeId, string property, int bytes)
            {
                _compute.SetInt(computeId, end);
                metadata.Add(PerInstance(property, end));
                end = (end + bytes * _capacity + 15) & ~15;
            }

            Place(Ids.ObjectToWorld, "unity_ObjectToWorld", MatrixBytes);
            Place(Ids.WorldToObject, "unity_WorldToObject", MatrixBytes);
            Place(Ids.Phases, "_AnimPhase", 4);
            Place(Ids.Fades, "_Fade", 4);
            Place(Ids.Looks, "_Look", 4);
            Place(Ids.Tints, "_BaseColor", 16);
            Place(Ids.Greys, "_Grey", 16);
            Place(Ids.Cuts, "_Cut", 16);
            _compute.SetInt(Ids.SourcePhases, _capacity * sizeof(LocalTransform));

            _instances = new GraphicsBuffer(GraphicsBuffer.Target.Raw, end / 4, 4);
            _instances.SetData(new uint[16], 0, 0, 16);
            _batch = _group.AddBatch(metadata.AsArray(), _instances.bufferHandle);
            metadata.Dispose();
            for (int i = 0; i < _pairs.Length; i++)
            {
                CrowdDrawPair pair = _pairs[i];
                pair.Batch = _batch;
                _pairs[i] = pair;
            }

            _paintAll = true;
        }

        /// <summary>Un dato del que hay uno por peatón, a partir de ese byte de la memoria del lote.</summary>
        internal static MetadataValue PerInstance(string property, int start)
        {
            const uint perInstance = 0x80000000; // kPerInstanceDataBit en los shaders de Unity.
            return new MetadataValue { NameID = Shader.PropertyToID(property), Value = perInstance | (uint)start };
        }

        private void ReleaseBuffers()
        {
            if (_capacity == 0)
            {
                return;
            }

            _group.RemoveBatch(_batch);
            _instances.Dispose();
            _drawables.Dispose();
            for (int i = 0; i < UploadTurns; i++)
            {
                _moves[i].Dispose();
                _paints[i].Dispose();
            }

            foreach (CrowdView view in _views)
            {
                view.Dispose();
            }

            _views.Clear();
            _capacity = 0;
        }

        private JobHandle OnPerformCulling(BatchRendererGroup group, BatchCullingContext context, BatchCullingOutput output, IntPtr userContext)
        {
            if (_count == 0 || !CrowdView.Sees(context, _filter.layer))
            {
                return default;
            }

            if (_usedViews == _views.Count)
            {
                _views.Add(new CrowdView(_capacity / CullCrowdJob.BlockSize + 1, 2 * CullCrowdJob.BlockSize));
            }

            CrowdView view = _views[_usedViews++];
            int blocks = (_count + CullCrowdJob.BlockSize - 1) / CullCrowdJob.BlockSize;
            var frustum = new NativeReference<CrowdFrustum>(Allocator.TempJob, NativeArrayOptions.UninitializedMemory)
            {
                Value = new CrowdFrustum(context, QualitySettings.shadowProjection),
            };
            int splitBits = context.viewType == BatchCullingViewType.Light ? context.cullingSplits.Length : 0;
            JobHandle culled = new CullCrowdJob
            {
                Frustum = frustum,
                Drawables = _drawables,
                Count = _count,
                SplitBits = splitBits,
                Visible = view.Visible,
                Counts = view.Counts,
            }.ScheduleParallel(blocks, 1, _written);
            JobHandle emitted = new EmitCrowdJob
            {
                Pairs = _pairs,
                Visible = view.Visible,
                Counts = view.Counts,
                Blocks = blocks,
                BlockSize = 2 * CullCrowdJob.BlockSize,
                SplitBits = splitBits,
                Filter = _filter,
                Output = (BatchCullingOutputDrawCommands*)output.drawCommands.GetUnsafePtr(),
            }.Schedule(culled);
            frustum.Dispose(culled);
            _culling = JobHandle.CombineDependencies(_culling, emitted);
            return emitted;
        }

        private static class Ids
        {
            public static readonly int Source = Shader.PropertyToID("_Source");
            public static readonly int Instances = Shader.PropertyToID("_Instances");
            public static readonly int Count = Shader.PropertyToID("_Count");
            public static readonly int SourcePhases = Shader.PropertyToID("_SourcePhases");
            public static readonly int ObjectToWorld = Shader.PropertyToID("_ObjectToWorld");
            public static readonly int WorldToObject = Shader.PropertyToID("_WorldToObject");
            public static readonly int Phases = Shader.PropertyToID("_Phases");
            public static readonly int Fades = Shader.PropertyToID("_Fades");
            public static readonly int Looks = Shader.PropertyToID("_Looks");
            public static readonly int Tints = Shader.PropertyToID("_Tints");
            public static readonly int Greys = Shader.PropertyToID("_Greys");
            public static readonly int Cuts = Shader.PropertyToID("_Cuts");
        }
    }

    /// <summary>
    /// La memoria del recorte de una cámara o una sombra: lo que se ve, por bloques. Se guarda de un frame para otro.
    /// </summary>
    internal sealed class CrowdView : IDisposable
    {
        public static readonly BatchCullingViewType[] SeenBy = { BatchCullingViewType.Camera, BatchCullingViewType.Light };

        public readonly NativeArray<CrowdVisible> Visible;
        public readonly NativeArray<int> Counts;

        public CrowdView(int blocks, int blockSize)
        {
            Visible = new NativeArray<CrowdVisible>(blocks * blockSize, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            Counts = new NativeArray<int>(blocks, Allocator.Persistent);
        }

        public void Dispose()
        {
            Visible.Dispose();
            Counts.Dispose();
        }

        /// <summary>¿Es una cámara o una luz que mira esa capa de la calle? La de los brazos, por ejemplo, no.</summary>
        public static bool Sees(in BatchCullingContext context, int layer)
        {
#if UNITY_EDITOR
            if ((context.sceneCullingMask & UnityEditor.SceneManagement.EditorSceneManager.DefaultSceneCullingMask) == 0)
            {
                return false; // La vista de un prefab, una miniatura...
            }
#endif

            return (context.cullingLayerMask & (1u << layer)) != 0;
        }
    }

    /// <summary>Una malla con su material, y en qué lote están los datos de quienes la llevan.</summary>
    public struct CrowdDrawPair
    {
        public BatchMeshID Mesh;
        public BatchMaterialID Material;
        public BatchID Batch;
    }

    /// <summary>Algo que se ve en una cámara o sombra: qué pareja, en qué cascadas (juntas en la clave) y de quién es.</summary>
    public struct CrowdVisible
    {
        public int Key;
        public int Slot;
    }

    /// <summary>Junta las cajas de todos los trozos de la multitud en una.</summary>
    [BurstCompile]
    public struct JoinBoundsJob : IJob
    {
        [ReadOnly] public NativeArray<CrowdBounds> Parts;
        [WriteOnly] public NativeReference<CrowdBounds> Whole;

        public void Execute()
        {
            CrowdBounds whole = CrowdBounds.Empty;
            foreach (CrowdBounds part in Parts)
            {
                whole.Min = math.min(whole.Min, part.Min);
                whole.Max = math.max(whole.Max, part.Max);
            }

            Whole.Value = whole;
        }
    }

    /// <summary>Aparta a los que se ven desde una cámara o en una sombra. Cada bloque de peatones escribe en su trozo.</summary>
    [BurstCompile]
    public unsafe struct CullCrowdJob : IJobFor
    {
        public const int BlockSize = 2048;

        [ReadOnly] public NativeReference<CrowdFrustum> Frustum;
        [ReadOnly] public NativeArray<CrowdDrawable> Drawables;
        public int Count;

        /// <summary>Bits de la clave para las cascadas de sombra (0 en las cámaras).</summary>
        public int SplitBits;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<CrowdVisible> Visible;
        [WriteOnly] public NativeArray<int> Counts;

        public void Execute(int block)
        {
            ref readonly CrowdFrustum frustum = ref *(CrowdFrustum*)Frustum.GetUnsafeReadOnlyPtr();
            var drawable = (CrowdDrawable*)Drawables.GetUnsafeReadOnlyPtr() + block * BlockSize;
            var visible = (CrowdVisible*)Visible.GetUnsafePtr() + 2 * block * BlockSize;
            int found = 0;
            for (int left = math.min(BlockSize, Count - block * BlockSize); left > 0; left--, drawable++)
            {
                if (drawable->Body == CrowdDrawable.Nothing)
                {
                    continue;
                }

                int splits = frustum.Test(drawable->Center, drawable->Extents);
                if (splits == 0)
                {
                    continue;
                }

                splits &= (1 << SplitBits) - 1;
                visible[found++] = new CrowdVisible { Key = drawable->Body << SplitBits | splits, Slot = drawable->Slot };
                if (drawable->Prop != CrowdDrawable.Nothing)
                {
                    visible[found++] = new CrowdVisible { Key = drawable->Prop << SplitBits | splits, Slot = drawable->Slot };
                }
            }

            Counts[block] = found;
        }
    }

    /// <summary>Junta los que se ven por malla, material y cascadas, y escribe las órdenes de dibujado de Unity.</summary>
    [BurstCompile]
    public unsafe struct EmitCrowdJob : IJob
    {
        // Los mismos topes que Entities Graphics.
        private const int MaxInstancesPerCommand = 4096;
        private const int MaxInstancesPerRange = 4096;
        private const int MaxCommandsPerRange = 512;

        [ReadOnly] public NativeArray<CrowdDrawPair> Pairs;
        [ReadOnly] public NativeArray<CrowdVisible> Visible;
        [ReadOnly] public NativeArray<int> Counts;
        public int Blocks;

        /// <summary>El sitio que tiene cada bloque en <see cref="Visible"/>.</summary>
        public int BlockSize;
        public int SplitBits;
        public BatchFilterSettings Filter;
        [NativeDisableUnsafePtrRestriction] public BatchCullingOutputDrawCommands* Output;

        public void Execute()
        {
            var visible = (CrowdVisible*)Visible.GetUnsafeReadOnlyPtr();
            int keys = Pairs.Length << SplitBits;
            var next = (int*)UnsafeUtility.Malloc(keys * sizeof(int), sizeof(int), Allocator.Temp);
            UnsafeUtility.MemClear(next, keys * sizeof(int));
            int total = 0;
            for (int block = 0; block < Blocks; block++)
            {
                CrowdVisible* item = visible + block * BlockSize;
                total += Counts[block];
                for (int left = Counts[block]; left > 0; left--, item++)
                {
                    next[item->Key]++;
                }
            }

            if (total == 0)
            {
                return;
            }

            int commandCount = 0;
            for (int key = 0; key < keys; key++)
            {
                commandCount += (next[key] + MaxInstancesPerCommand - 1) / MaxInstancesPerCommand;
            }

            // Los libera Unity después de dibujar.
            var instances = (int*)UnsafeUtility.Malloc(total * sizeof(int), sizeof(int), Allocator.TempJob);
            var commands = (BatchDrawCommand*)UnsafeUtility.Malloc(commandCount * sizeof(BatchDrawCommand), 16, Allocator.TempJob);
            var ranges = (BatchDrawRange*)UnsafeUtility.Malloc(commandCount * sizeof(BatchDrawRange), 16, Allocator.TempJob);
            int command = 0, range = -1, start = 0, instancesInRange = 0;
            for (int key = 0; key < keys; key++)
            {
                int count = next[key];
                next[key] = start;
                CrowdDrawPair pair = Pairs[key >> SplitBits];
                while (count > 0)
                {
                    int instancesInCommand = math.min(count, MaxInstancesPerCommand);
                    commands[command] = new BatchDrawCommand
                    {
                        visibleOffset = (uint)start,
                        visibleCount = (uint)instancesInCommand,
                        batchID = pair.Batch,
                        materialID = pair.Material,
                        meshID = pair.Mesh,
                        splitVisibilityMask = (ushort)(SplitBits == 0 ? 1 : key & ((1 << SplitBits) - 1)),
                    };

                    instancesInRange += instancesInCommand;
                    if (range < 0 || instancesInRange > MaxInstancesPerRange || ranges[range].drawCommandsCount == MaxCommandsPerRange)
                    {
                        ranges[++range] = new BatchDrawRange { filterSettings = Filter, drawCommandsBegin = (uint)command };
                        instancesInRange = instancesInCommand;
                    }

                    ranges[range].drawCommandsCount++;
                    command++;
                    start += instancesInCommand;
                    count -= instancesInCommand;
                }
            }

            for (int block = 0; block < Blocks; block++)
            {
                CrowdVisible* item = visible + block * BlockSize;
                for (int left = Counts[block]; left > 0; left--, item++)
                {
                    instances[next[item->Key]++] = item->Slot;
                }
            }

            Output->visibleInstances = instances;
            Output->visibleInstanceCount = total;
            Output->drawCommands = commands;
            Output->drawCommandCount = commandCount;
            Output->drawRanges = ranges;
            Output->drawRangeCount = range + 1;
        }
    }
}
