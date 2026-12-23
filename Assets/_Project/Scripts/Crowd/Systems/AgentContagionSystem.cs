using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Marca de la muerte (T7). Cada muerto, una sola vez, puede marcar a los vivos que tiene a
    /// menos de <see cref="CrowdContagionSettings.Radius"/> (con <see cref="CrowdContagionSettings.Chance"/>
    /// de probabilidad cada uno). Un marcado se vuelve gris, sigue andando unos segundos y cae; si su
    /// generación lo permite, al morir marca a su vez: así la muerte se propaga por la multitud.
    ///
    /// Tres jobs con Burst y sin cambios estructurales (todo son componentes activables):
    ///  1. <see cref="CollectSourcesJob"/>: recoge los muertos nuevos que aún no han contagiado.
    ///  2. <see cref="CountdownMarksJob"/> (paralelo, solo chunks con marcados): cada marcado descuenta su
    ///     tiempo y, al acabar, muere.
    ///  3. <see cref="SpreadJob"/> (paralelo): si hay muertos nuevos, cada vivo sin marcar mira si alguno está
    ///     cerca y tira el dado. Si no los hay (casi siempre), no hace nada.
    /// Los muertos nuevos por frame son pocos (decenas), así que comparar cada vivo con ellos sale
    /// más barato que mantener otra rejilla espacial.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentDeathSystem))]
    [BurstCompile]
    public partial struct AgentContagionSystem : ISystem
    {
        /// <summary>Muertos que contagian como mucho por frame; el resto lo hace en los siguientes.</summary>
        private const int MaxSourcesPerFrame = 512;

        private EntityQuery _dyingQuery;
        private EntityQuery _agentQuery;
        private EntityQuery _markedQuery;
        private EntityQuery _contagionQuery;
        private EntityQuery _settingsQuery;
        private EntityQuery _upgradesQuery;
        private NativeList<ContagionSource> _sources;
        private uint _frame;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            // Solo los que están muriendo (AgentDeath activado).
            _dyingQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithAllRW<AgentDeath>()
                .Build(ref state);

            // Todos, vivos y muertos, marcados o no: el job mira los bits de activación él mismo.
            _agentQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithAllRW<AgentTint>()
                .WithPresentRW<AgentDeath, AgentMark>()
                .WithNone<AgentUntouchable>()
                .Build(ref state);

            // Solo los marcados (AgentMark activado), vivos o muertos: el job mira la muerte él mismo.
            _markedQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent>()
                .WithAllRW<AgentMark>()
                .WithPresentRW<AgentDeath>()
                .WithNone<AgentUntouchable>()
                .Build(ref state);

            _contagionQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdContagionSettings>()
                .Build(ref state);
            _settingsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdSimulationSettings>()
                .Build(ref state);

            _upgradesQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdContagionUpgrades>()
                .Build(ref state);

            _sources = new NativeList<ContagionSource>(64, Allocator.Persistent);

            state.RequireForUpdate(_contagionQuery);
            state.RequireForUpdate(_settingsQuery);
            state.RequireForUpdate(_agentQuery);
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            state.Dependency.Complete();
            if (_sources.IsCreated)
            {
                _sources.Dispose();
            }
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdContagionSettings contagion = _contagionQuery.GetSingleton<CrowdContagionSettings>();
            if (_upgradesQuery.TryGetSingleton(out CrowdContagionUpgrades upgrades))
            {
                contagion.Chance = upgrades.Chance;
                contagion.Radius = upgrades.Radius;
                contagion.DelayScale = upgrades.DelayScale;
                contagion.MaxGeneration = upgrades.MaxGeneration;
            }

            CrowdSimulationSettings settings = _settingsQuery.GetSingleton<CrowdSimulationSettings>();
            float deltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime);
            _frame++;

            state.Dependency = new ClearSourcesJob { Sources = _sources }.Schedule(state.Dependency);
            state.Dependency = new CollectSourcesJob
            {
                Sources = _sources,
                DeathHandle = SystemAPI.GetComponentTypeHandle<AgentDeath>(),
                TransformHandle = SystemAPI.GetComponentTypeHandle<LocalTransform>(true),
                MaxGeneration = contagion.MaxGeneration,
                CanSpread = contagion.Chance > 0f && contagion.Radius > 0f,
                MaxSources = MaxSourcesPerFrame,
            }.Schedule(_dyingQuery, state.Dependency);

            state.Dependency = new CountdownMarksJob
            {
                DeathHandle = SystemAPI.GetComponentTypeHandle<AgentDeath>(),
                MarkHandle = SystemAPI.GetComponentTypeHandle<AgentMark>(),
                DeltaTime = deltaTime,
            }.ScheduleParallel(_markedQuery, state.Dependency);

            state.Dependency = new SpreadJob
            {
                Sources = _sources.AsDeferredJobArray(),
                DeathHandle = SystemAPI.GetComponentTypeHandle<AgentDeath>(true),
                MarkHandle = SystemAPI.GetComponentTypeHandle<AgentMark>(),
                TintHandle = SystemAPI.GetComponentTypeHandle<AgentTint>(),
                TransformHandle = SystemAPI.GetComponentTypeHandle<LocalTransform>(true),
                Settings = contagion,
                Seed = math.hash(new uint2(settings.RandomSeed, _frame)),
            }.ScheduleParallel(_agentQuery, state.Dependency);
        }
    }

    /// <summary>Vacía la lista de muertos que contagian (los del frame anterior ya lo hicieron).</summary>
    [BurstCompile]
    public struct ClearSourcesJob : IJob
    {
        public NativeList<ContagionSource> Sources;

        public void Execute() => Sources.Clear();
    }

    /// <summary>Un muerto que puede contagiar este frame.</summary>
    public struct ContagionSource
    {
        public float2 Position;
        public byte Generation;
    }

    /// <summary>Recoge los muertos que aún no han contagiado (y los da por contagiados).</summary>
    [BurstCompile]
    public struct CollectSourcesJob : IJobChunk
    {
        public NativeList<ContagionSource> Sources;
        public ComponentTypeHandle<AgentDeath> DeathHandle;
        [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
        public int MaxGeneration;
        public bool CanSpread;
        public int MaxSources;



        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            NativeArray<AgentDeath> deaths = chunk.GetNativeArray(ref DeathHandle);
            NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref TransformHandle);
            var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
            while (enumerator.NextEntityIndex(out int i))
            {
                AgentDeath death = deaths[i];
                if (death.ContagionSpread)
                {
                    continue;
                }

                if (CanSpread && death.ContagionGeneration < MaxGeneration)
                {
                    if (Sources.Length >= MaxSources)
                    {
                        continue; // Lo intentará el frame siguiente.
                    }

                    Sources.Add(new ContagionSource
                    {
                        Position = transforms[i].Position.xz,
                        Generation = death.ContagionGeneration,
                    });
                }

                death.ContagionSpread = true;
                deaths[i] = death;
            }
        }
    }

    /// <summary>
    /// Descuenta el tiempo de los marcados y, al acabar, los hace caer (y contagiarán según su generación). Su consulta
    /// pide la marca activada, así que solo visita los chunks con alguien marcado: casi nunca hay ninguno.
    /// </summary>
    [BurstCompile]
    public struct CountdownMarksJob : IJobChunk
    {
        public ComponentTypeHandle<AgentDeath> DeathHandle;
        public ComponentTypeHandle<AgentMark> MarkHandle;
        public float DeltaTime;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            NativeArray<AgentDeath> deaths = chunk.GetNativeArray(ref DeathHandle);
            NativeArray<AgentMark> marks = chunk.GetNativeArray(ref MarkHandle);
            var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
            while (enumerator.NextEntityIndex(out int i))
            {
                if (chunk.IsComponentEnabled(ref DeathHandle, i))
                {
                    continue; // Ya muerto.
                }

                AgentMark mark = marks[i];
                mark.TimeLeft -= DeltaTime;
                marks[i] = mark;
                if (mark.TimeLeft <= 0f)
                {
                    AgentDeath death = deaths[i];
                    death.ContagionGeneration = mark.Generation;
                    death.ContagionSpread = false;
                    death.Bloodless = true; // La marca mata por dentro: ni salpicadura ni mancha.
                    deaths[i] = death;
                    chunk.SetComponentEnabled(ref DeathHandle, i, true);
                    chunk.SetComponentEnabled(ref MarkHandle, i, false);
                }
            }
        }
    }

    /// <summary>Marca a los vivos sin marcar que están cerca de los muertos nuevos.</summary>
    [BurstCompile]
    public struct SpreadJob : IJobChunk
    {
        [ReadOnly] public NativeArray<ContagionSource> Sources;
        [ReadOnly] public ComponentTypeHandle<AgentDeath> DeathHandle;
        public ComponentTypeHandle<AgentMark> MarkHandle;
        public ComponentTypeHandle<AgentTint> TintHandle;
        [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
        public CrowdContagionSettings Settings;
        public uint Seed;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            // Casi todos los frames no muere nadie que contagie: entonces no hay que mirar a nadie.
            if (Sources.Length == 0)
            {
                return;
            }

            NativeArray<AgentMark> marks = chunk.GetNativeArray(ref MarkHandle);
            NativeArray<AgentTint> tints = default; // Solo se pide si se marca a alguien: pedirlo vuelve a mandar su color a la gráfica.
            NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref TransformHandle);
            float radiusSq = Settings.Radius * Settings.Radius;

            for (int i = 0; i < chunk.Count; i++)
            {
                if (chunk.IsComponentEnabled(ref DeathHandle, i) || chunk.IsComponentEnabled(ref MarkHandle, i))
                {
                    continue; // Muerto, o ya marcado.
                }

                float2 position = transforms[i].Position.xz;
                for (int s = 0; s < Sources.Length; s++)
                {
                    ContagionSource source = Sources[s];
                    if (math.distancesq(position, source.Position) > radiusSq)
                    {
                        continue;
                    }

                    var random = Random.CreateFromIndex(math.hash(new uint4(Seed, (uint)unfilteredChunkIndex, (uint)i, (uint)s)));
                    if (random.NextFloat() >= Settings.Chance)
                    {
                        continue;
                    }

                    marks[i] = new AgentMark
                    {
                        TimeLeft = random.NextFloat(Settings.Delay.x, math.max(Settings.Delay.x, Settings.Delay.y)) * math.max(Settings.DelayScale, 0f),
                        Generation = (byte)math.min(source.Generation + 1, 255),
                    };
                    chunk.SetComponentEnabled(ref MarkHandle, i, true);
                    if (!tints.IsCreated)
                    {
                        tints = chunk.GetNativeArray(ref TintHandle);
                    }

                    tints[i] = new AgentTint { Value = Settings.MarkedTint };
                    break;
                }
            }
        }
    }
}
