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
    /// Miedo (T13). Quien ve caer a alguien a menos de <see cref="CrowdSimulationSettings.FearWitnessRadius"/>
    /// se asusta y huye corriendo en dirección contraria; quien tiene cerca a la Muerte se aparta un
    /// poco (sin correr, para que se pueda seguir tocando a la gente). El miedo baja solo con el tiempo.
    /// La huida la aplica <see cref="CrowdLocomotionSystem"/> con <see cref="AgentFear"/>.
    ///
    /// Igual que el contagio: se recogen los muertos nuevos del frame (pocos) y cada vivo se compara
    /// con ellos. Con siegas masivas se reparten en varios frames (<see cref="MaxSourcesPerFrame"/>).
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentContagionSystem))]
    [BurstCompile]
    public partial struct AgentFearSystem : ISystem
    {
        private const int MaxSourcesPerFrame = 256;

        private EntityQuery _dyingQuery;
        private EntityQuery _aliveQuery;
        private EntityQuery _settingsQuery;
        private EntityQuery _playerQuery;
        private NativeList<float2> _sources;
        private EntityQuery _scareQuery;
        private NativeList<CrowdScare> _scares;

        /// <summary>El frame anterior hubo sustos: este hay que vaciar la lista aunque no lleguen nuevos.</summary>
        private bool _hadScares;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _dyingQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent>()
                .WithAllRW<AgentDeath>()
                .WithNone<AgentLimp>() // Los que lleva un agujero negro aún no han muerto.
                .WithAll<LocalTransform>()
                .Build(ref state);

            _aliveQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithAllRW<AgentFear>()
                .WithDisabled<AgentDeath>()
                .Build(ref state);

            _settingsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdSimulationSettings>()
                .Build(ref state);

            _playerQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdPlayerObstacle>()
                .Build(ref state);

            _scareQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<CrowdScare>()
                .Build(ref state);

            _sources = new NativeList<float2>(64, Allocator.Persistent);
            _scares = new NativeList<CrowdScare>(8, Allocator.Persistent);
            state.RequireForUpdate(_settingsQuery);
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            state.Dependency.Complete();
            if (_scares.IsCreated)
            {
                _scares.Dispose();
            }

            if (_sources.IsCreated)
            {
                _sources.Dispose();
            }
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdSimulationSettings settings = _settingsQuery.GetSingleton<CrowdSimulationSettings>();
            CrowdPlayerObstacle player = default;
            if (!_playerQuery.IsEmptyIgnoreFilter)
            {
                player = _playerQuery.GetSingleton<CrowdPlayerObstacle>();
            }

            // Los sustos del frame anterior los puede estar leyendo aún su job, así que los nuevos se copian en otro job
            // detrás de él. Esperarlo aquí paraba el hilo principal hasta que acababa toda la multitud, en cada disparo.
            bool hasScares = !_scareQuery.IsEmptyIgnoreFilter && _scareQuery.GetSingletonBuffer<CrowdScare>().Length > 0;
            if (hasScares || _hadScares)
            {
                NativeArray<CrowdScare> pending;
                if (hasScares)
                {
                    DynamicBuffer<CrowdScare> buffer = _scareQuery.GetSingletonBuffer<CrowdScare>();
                    pending = new NativeArray<CrowdScare>(buffer.AsNativeArray(), Allocator.TempJob);
                    buffer.Clear();
                }
                else
                {
                    pending = new NativeArray<CrowdScare>(0, Allocator.TempJob);
                }

                JobHandle copy = new CopyScaresJob { Pending = pending, Scares = _scares }.Schedule(state.Dependency);
                state.Dependency = pending.Dispose(copy);
                _hadScares = hasScares;
            }

            state.Dependency = new ClearFearSourcesJob { Sources = _sources }.Schedule(state.Dependency);
            state.Dependency = new CollectFearSourcesJob
            {
                Sources = _sources,
                DeathHandle = SystemAPI.GetComponentTypeHandle<AgentDeath>(),
                TransformHandle = SystemAPI.GetComponentTypeHandle<LocalTransform>(true),
                MaxSources = settings.FearEnabled ? MaxSourcesPerFrame : 0,
                Enabled = settings.FearEnabled,
            }.Schedule(_dyingQuery, state.Dependency);

            state.Dependency = new UpdateFearJob
            {
                Sources = _sources.AsDeferredJobArray(),
                Scares = _scares.AsDeferredJobArray(),
                Settings = settings,
                Player = player,
                DeltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime),
            }.ScheduleParallel(_aliveQuery, state.Dependency);
        }
    }

    [BurstCompile]
    public struct ClearFearSourcesJob : IJob
    {
        public NativeList<float2> Sources;

        public void Execute() => Sources.Clear();
    }

    /// <summary>Cambia los sustos del frame anterior por los nuevos (que pueden ser ninguno).</summary>
    [BurstCompile]
    public struct CopyScaresJob : IJob
    {
        [ReadOnly] public NativeArray<CrowdScare> Pending;
        public NativeList<CrowdScare> Scares;

        public void Execute()
        {
            Scares.Clear();
            Scares.AddRange(Pending);
        }
    }

    /// <summary>Muertos que aún no han asustado a nadie (y se dan por vistos).</summary>
    [BurstCompile]
    public struct CollectFearSourcesJob : IJobChunk
    {
        public NativeList<float2> Sources;
        public ComponentTypeHandle<AgentDeath> DeathHandle;
        [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
        public int MaxSources;
        public bool Enabled;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            NativeArray<AgentDeath> deaths = chunk.GetNativeArray(ref DeathHandle);
            NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref TransformHandle);
            var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
            while (enumerator.NextEntityIndex(out int i))
            {
                AgentDeath death = deaths[i];
                if (death.FearSpread)
                {
                    continue;
                }

                if (Enabled)
                {
                    if (Sources.Length >= MaxSources)
                    {
                        continue; // El frame siguiente.
                    }

                    Sources.Add(transforms[i].Position.xz);
                }

                death.FearSpread = true;
                deaths[i] = death;
            }
        }
    }

    /// <summary>Sube el miedo de los vivos que han visto caer a alguien o tienen cerca a la Muerte; si no, lo baja.</summary>
    [BurstCompile]
    public partial struct UpdateFearJob : IJobEntity
    {
        /// <summary>Lo que baja por segundo el tirón del imán cuando el miedo está apagado.</summary>
        private const float CalmAfterPull = 2f;

        [ReadOnly] public NativeArray<float2> Sources;
        [ReadOnly] public NativeArray<CrowdScare> Scares;
        public CrowdSimulationSettings Settings;
        public CrowdPlayerObstacle Player;
        public float DeltaTime;

        private void Execute(ref AgentFear fear, in LocalTransform transform)
        {
            // Con el miedo apagado solo mueve a la gente el imán: al soltarla se le pasa enseguida.
            float decay = Settings.FearEnabled ? Settings.FearDecay : CalmAfterPull;
            fear.Value = math.max(0f, fear.Value - decay * DeltaTime);
            float2 position = transform.Position.xz;

            // Baile (laboratorio): quien lo oye se para a bailar y, mientras, no se asusta de nada.
            fear.Dance = math.max(0f, fear.Dance - DeltaTime);
            for (int s = 0; s < Scares.Length; s++)
            {
                if (Scares[s].Kind == CrowdScareKind.Dance && math.distance(position, Scares[s].Center) < Scares[s].Radius)
                {
                    fear.Dance = math.max(fear.Dance, Scares[s].Duration);
                }
            }

            if (fear.Dance > 0f)
            {
                fear.Value = 0f;
                return;
            }

            // Disparos y explosiones: todos los que los oyen cerca echan a correr. El imán los llama hacia el centro.
            for (int s = 0; s < Scares.Length; s++)
            {
                float2 offset = position - Scares[s].Center;
                float distance = math.length(offset);
                if (Scares[s].Kind == CrowdScareKind.Pull)
                {
                    if (distance < Scares[s].Radius)
                    {
                        // Hacia dentro y algo de lado: se arremolinan en espiral.
                        float2 inward = math.normalizesafe(-offset);
                        float2 around = new float2(-inward.y, inward.x);
                        fear.Value = 1f;
                        fear.Away = math.normalizesafe(inward + around * 0.7f, inward);
                    }

                    continue;
                }

                if (!Settings.FearEnabled || Scares[s].Kind == CrowdScareKind.Dance)
                {
                    continue;
                }

                if (distance < Scares[s].Radius)
                {
                    float intensity = 1f - 0.35f * distance / Scares[s].Radius;
                    if (intensity > fear.Value)
                    {
                        fear.Value = intensity;
                        fear.Away = math.normalizesafe(offset, fear.Away);
                    }
                }
            }

            if (!Settings.FearEnabled)
            {
                return;
            }

            // Ver caer a alguien: más miedo cuanto más cerca.
            float witnessRadius = Settings.FearWitnessRadius;
            if (witnessRadius > 0f)
            {
                float radiusSq = witnessRadius * witnessRadius;
                for (int s = 0; s < Sources.Length; s++)
                {
                    float2 offset = position - Sources[s];
                    float distanceSq = math.lengthsq(offset);
                    if (distanceSq > radiusSq)
                    {
                        continue;
                    }

                    float intensity = 1f - 0.6f * math.sqrt(distanceSq) / witnessRadius;
                    if (intensity > fear.Value)
                    {
                        fear.Value = intensity;
                        fear.Away = math.normalizesafe(offset, fear.Away);
                    }
                }
            }

            // La Muerte cerca: incomoda, no aterra.
            if (Player.Active && Settings.FearPlayerRadius > 0f)
            {
                float2 offset = position - Player.Position;
                float distance = math.length(offset);
                if (distance < Settings.FearPlayerRadius)
                {
                    float intensity = Settings.FearPlayerMax * (1f - distance / Settings.FearPlayerRadius);
                    if (intensity >= fear.Value)
                    {
                        fear.Value = intensity;
                        fear.Away = math.normalizesafe(offset, fear.Away);
                    }
                }
            }
        }
    }
}
