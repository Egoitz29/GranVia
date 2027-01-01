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
    /// Marca de la muerte (T7), el pacto de la magia. Cada muerto por la magia (<see cref="AgentDeath.Infects"/>), una sola
    /// vez, puede infectar a los vivos que tiene a menos de <see cref="CrowdContagionSettings.Radius"/> (con
    /// <see cref="CrowdContagionSettings.Chance"/> de probabilidad cada uno). El infectado cae en ese mismo instante, con sus
    /// colores; solo si <see cref="CrowdContagionSettings.Delay"/> no es cero queda marcado, gris y andando, hasta que se le
    /// acaba. Los que caen así no infectan a nadie: un solo salto, para que no se vacíe la calle sola.
    ///
    /// Tres jobs con Burst y sin cambios estructurales (todo son componentes activables):
    ///  1. <see cref="CollectSourcesJob"/>: recoge los muertos nuevos que aún no han contagiado.
    ///  2. <see cref="CountdownMarksJob"/> (paralelo, solo chunks con marcados): cada marcado descuenta su
    ///     tiempo y, al acabar, muere. Sin espera no hay marcados y no hace nada.
    ///  3. <see cref="SpreadJob"/> (paralelo): si hay muertos nuevos, cada vivo sin marcar mira si alguno está
    ///     cerca, tira el dado y, si le toca, cae. Si no los hay (casi siempre), no hace nada.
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
                .WithNone<AgentLimp>() // Los que lleva un agujero negro aún no han muerto.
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
                DeathHandle = SystemAPI.GetComponentTypeHandle<AgentDeath>(),
                MarkHandle = SystemAPI.GetComponentTypeHandle<AgentMark>(),
                TintHandle = SystemAPI.GetComponentTypeHandle<AgentTint>(),
                TransformHandle = SystemAPI.GetComponentTypeHandle<LocalTransform>(true),
                Settings = contagion,
                Seed = math.hash(new uint2(settings.RandomSeed, _frame)),
            }.ScheduleParallel(_agentQuery, state.Dependency);
        }

        /// <summary>Cómo muere un infectado.</summary>
        internal static AgentDeath Infected(AgentDeath death)
        {
            death.ContagionGeneration = 1;
            death.Infects = false; // Un solo salto: el infectado no infecta.
            death.Bloodless = true; // La marca mata por dentro: ni salpicadura ni mancha.
            return death;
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
    }

    /// <summary>Recoge los muertos que aún no han contagiado (y los da por contagiados).</summary>
    [BurstCompile]
    public struct CollectSourcesJob : IJobChunk
    {
        public NativeList<ContagionSource> Sources;
        public ComponentTypeHandle<AgentDeath> DeathHandle;
        [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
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

                if (CanSpread && death.Infects)
                {
                    if (Sources.Length >= MaxSources)
                    {
                        continue; // Lo intentará el frame siguiente.
                    }

                    Sources.Add(new ContagionSource { Position = transforms[i].Position.xz });
                }

                death.ContagionSpread = true;
                deaths[i] = death;
            }
        }
    }

    /// <summary>
    /// Descuenta el tiempo de los marcados y, al acabar, los hace caer (sin contagiar a nadie). Su consulta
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
                    deaths[i] = AgentContagionSystem.Infected(deaths[i]);
                    chunk.SetComponentEnabled(ref DeathHandle, i, true);
                    chunk.SetComponentEnabled(ref MarkHandle, i, false);
                }
            }
        }
    }

    /// <summary>Infecta a los vivos sin marcar que están cerca de los muertos nuevos: caen ya o, si hay espera, quedan marcados.</summary>
    [BurstCompile]
    public struct SpreadJob : IJobChunk
    {
        [ReadOnly] public NativeArray<ContagionSource> Sources;
        public ComponentTypeHandle<AgentDeath> DeathHandle;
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
            NativeArray<AgentDeath> deaths = default; // Estos dos, solo si le toca a alguien: pedir el color vuelve a mandarlo a la gráfica.
            NativeArray<AgentTint> tints = default;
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

                    float delay = random.NextFloat(Settings.Delay.x, math.max(Settings.Delay.x, Settings.Delay.y)) * math.max(Settings.DelayScale, 0f);
                    if (delay <= 0f)
                    {
                        if (!deaths.IsCreated)
                        {
                            deaths = chunk.GetNativeArray(ref DeathHandle);
                        }

                        deaths[i] = AgentContagionSystem.Infected(deaths[i]);
                        chunk.SetComponentEnabled(ref DeathHandle, i, true);
                        break;
                    }

                    marks[i] = new AgentMark { TimeLeft = delay };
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
