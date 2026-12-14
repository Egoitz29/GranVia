using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Gestiona la muerte de los peatones:
    ///  1. Aplica las órdenes de muerte encoladas (<see cref="CrowdKillCommand"/>) a los vivos.
    ///  2. Hace avanzar a los que están muriendo: se oscurecen, se desvanecen y se destruyen.
    ///  3. Mantiene el recuento de vivos en <see cref="CrowdPopulation"/>.
    /// Los muertos ya no navegan (ver <see cref="AgentNavigationSystem"/>) ni se mueven
    /// (ver <see cref="CrowdLocomotionSystem"/>), pero siguen siendo obstáculos mientras se desvanecen.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(CrowdLocomotionSystem))]
    [BurstCompile]
    public partial struct AgentDeathSystem : ISystem
    {
        // Todas las consultas son explícitas (sin SystemAPI): con los jobs de componentes activables
        // de este sistema, las consultas generadas por SystemAPI se cruzaban entre sí en Entities 6.5.
        private EntityQuery _aliveQuery;
        private EntityQuery _killQuery;
        private EntityQuery _dyingQuery;
        private EntityQuery _settingsQuery;
        private EntityQuery _stateQuery;
        private EntityQuery _commandBufferSystemQuery;
        private EntityQuery _ragdollModeQuery;
        private ComponentLookup<AgentAnimationPhase> _phaseLookup;
        private ComponentLookup<AgentAnimationGait> _gaitLookup;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _aliveQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent>()
                .WithDisabled<AgentDeath>()
                .Build(ref state);

            _killQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithPresentRW<AgentDeath>()
                .Build(ref state);

            _dyingQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent>()
                .WithAllRW<AgentDeath, AgentFade>()
                .WithAllRW<AgentTint, LocalTransform>()
                .WithNone<AgentRagdolled>() // De esos se encarga CrowdRagdollSystem.
                .Build(ref state);

            _settingsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdSimulationSettings>()
                .Build(ref state);

            _stateQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<CrowdPopulation>()
                .Build(ref state);

            _commandBufferSystemQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<EndSimulationEntityCommandBufferSystem.Singleton>()
                .WithOptions(EntityQueryOptions.IncludeSystems)
                .Build(ref state);

            _ragdollModeQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdRagdollMode>()
                .Build(ref state);

            _phaseLookup = state.GetComponentLookup<AgentAnimationPhase>();
            _gaitLookup = state.GetComponentLookup<AgentAnimationGait>(true);

            state.RequireForUpdate(_settingsQuery);
            state.RequireForUpdate(_stateQuery);
            state.RequireForUpdate(_commandBufferSystemQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdSimulationSettings settings = _settingsQuery.GetSingleton<CrowdSimulationSettings>();
            float deltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime);
            EntityManager entityManager = state.EntityManager;

            // Recuento de vivos (incluye las muertes ordenadas en el frame anterior).
            int alive = _aliveQuery.CalculateEntityCount();
            Entity stateEntity = _stateQuery.GetSingletonEntity();
            CrowdPopulation population = entityManager.GetComponentData<CrowdPopulation>(stateEntity);
            population.Alive = alive;
            entityManager.SetComponentData(stateEntity, population);

            // 1. Órdenes de muerte pendientes.
            if (entityManager.HasBuffer<CrowdKillCommand>(stateEntity))
            {
                DynamicBuffer<CrowdKillCommand> commandBuffer = entityManager.GetBuffer<CrowdKillCommand>(stateEntity);
                if (commandBuffer.Length > 0 && alive > 0)
                {
                    var commands = commandBuffer.ToNativeArray(state.WorldUpdateAllocator);
                    commandBuffer.Clear();

                    state.Dependency = new ApplyKillCommandsJob
                    {
                        Commands = commands,
                        AliveCount = alive,
                        Seed = settings.RandomSeed ^ math.hash(new double2(SystemAPI.Time.ElapsedTime, 0.0)),
                    }.ScheduleParallel(_killQuery, state.Dependency);
                }
                else
                {
                    commandBuffer.Clear();
                }
            }

            // 2. Avanzar a los que están muriendo.
            EntityCommandBuffer.ParallelWriter commandsWriter = _commandBufferSystemQuery
                .GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged)
                .AsParallelWriter();

            _phaseLookup.Update(ref state);
            _gaitLookup.Update(ref state);

            state.Dependency = new AdvanceDyingAgentsJob
            {
                Phases = _phaseLookup,
                Gaits = _gaitLookup,
                DeltaTime = deltaTime,
                FadeDuration = math.max(settings.DeathFadeDuration, 0.01f),
                FallDuration = math.max(settings.DeathFallDuration, 0.01f),
                KeepBodies = settings.KeepBodies,
                DeathTint = settings.DeathTint,
                Seed = settings.RandomSeed,
                Commands = commandsWriter,
                RagdollMode = !_ragdollModeQuery.IsEmptyIgnoreFilter,
            }.ScheduleParallel(_dyingQuery, state.Dependency);
        }
    }

    /// <summary>Marca como muertos a los vivos afectados por alguna orden.</summary>
    [BurstCompile]
    [WithAll(typeof(CrowdAgent))]
    [WithPresent(typeof(AgentDeath))]
    public partial struct ApplyKillCommandsJob : IJobEntity
    {
        [ReadOnly] public NativeArray<CrowdKillCommand> Commands;
        public int AliveCount;
        public uint Seed;

        private void Execute(
            Entity entity,
            EnabledRefRW<AgentDeath> isDying,
            in LocalTransform transform)
        {
            if (isDying.ValueRO)
            {
                return;
            }

            float2 position = transform.Position.xz;
            bool killed = false;
            for (int i = 0; i < Commands.Length && !killed; i++)
            {
                CrowdKillCommand command = Commands[i];
                switch (command.Mode)
                {
                    case CrowdKillMode.Random:
                    {
                        // Cada vivo muere con probabilidad Count / Vivos: en media mueren Count.
                        float probability = (float)command.Count / math.max(AliveCount, 1);
                        uint hash = math.hash(new uint3((uint)entity.Index, (uint)entity.Version, Seed + (uint)i));
                        killed = (hash & 0xFFFFFF) / (float)0x1000000 < probability;
                        break;
                    }
                    case CrowdKillMode.Area:
                        killed = math.distancesq(position, command.Center) <= command.Radius * command.Radius;
                        break;
                }
            }

            if (killed)
            {
                // El resto del estado (tiempo y visibilidad inicial) lo fija AdvanceDyingAgentsJob.
                isDying.ValueRW = true;
            }
        }
    }

    /// <summary>
    /// Hace caer a los muertos y los apaga. No es un ragdoll físico (inviable con decenas de miles
    /// de peatones): el cuerpo pivota sobre los pies hacia un lado al azar, acelerando como en una
    /// caída, con un pequeño rebote al tocar el suelo, y la animación se congela.
    /// Después se quedan tumbados o, si <see cref="KeepBodies"/> está desactivado, se desvanecen y se destruyen.
    /// </summary>
    [BurstCompile]
    [WithAll(typeof(CrowdAgent))]
    [WithNone(typeof(AgentRagdolled))]
    public partial struct AdvanceDyingAgentsJob : IJobEntity
    {
        /// <summary>Parte del tiempo de apagado dedicada a oscurecerse antes de desvanecerse (si no se conservan los cuerpos).</summary>
        private const float DarkenFraction = 0.35f;

        /// <summary>Fracción final de la caída dedicada al rebote contra el suelo.</summary>
        private const float BounceFraction = 0.25f;

        /// <summary>Ángulo máximo del rebote (radianes).</summary>
        private const float BounceAngle = 0.12f;

        /// <summary>Elevación (m, a escala 1) para que el cuerpo tumbado no se hunda en el suelo por su grosor.</summary>
        public const float LyingLift = 0.22f;

        public float DeltaTime;
        public float FadeDuration;
        public float FallDuration;
        public bool KeepBodies;
        public float4 DeathTint;
        public uint Seed;
        public EntityCommandBuffer.ParallelWriter Commands;

        /// <summary>
        /// Todas las muertes son con ragdoll: solo se prepara al muerto (pose, dirección de caída) y se
        /// queda quieto, sin animación de muerte, hasta que <see cref="CrowdRagdollSystem"/> le pone su ragdoll.
        /// </summary>
        public bool RagdollMode;

        /// <summary>Fase de animación (solo modelos animados). Cada agente escribe solo la suya.</summary>
        [NativeDisableParallelForRestriction] public ComponentLookup<AgentAnimationPhase> Phases;
        [ReadOnly] public ComponentLookup<AgentAnimationGait> Gaits;

        private void Execute(
            Entity entity,
            [ChunkIndexInQuery] int chunkIndex,
            ref AgentDeath death,
            ref AgentFade fade,
            ref AgentTint tint,
            ref LocalTransform transform)
        {
            if (death.Elapsed <= 0f)
            {
                int clipCount = Gaits.HasComponent(entity) ? Gaits[entity].DeathClipCount : 0;
                death.WalkPhase = Phases.HasComponent(entity) ? math.frac(math.max(Phases[entity].Value, 0f)) : 0f;
                StartFalling(entity, clipCount, ref death, fade, transform);
                death.Elapsed = 1e-4f; // Marca de "ya preparado".
            }

            if (RagdollMode)
            {
                return;
            }

            // Con animaciones de muerte horneadas, la caída la hace la animación; si no, cae rígido.
            AgentAnimationGait gait = Gaits.HasComponent(entity) ? Gaits[entity] : default;
            bool animated = gait.DeathClipCount > 0 && Phases.HasComponent(entity);
            float deathAnimationDuration = animated ? math.max(gait.DeathDurations[math.clamp(death.DeathClip, 0, 3)], 0.01f) : 0f;
            float fallDuration = animated ? deathAnimationDuration : FallDuration;

            bool alreadySettled = KeepBodies && death.Elapsed >= math.max(fallDuration, FadeDuration);
            if (alreadySettled)
            {
                return; // Cuerpo ya en el suelo: nada que hacer.
            }

            death.Elapsed += DeltaTime;
            float fallProgress = math.saturate(death.Elapsed / fallDuration);

            if (animated)
            {
                // Fase = 1 + 2 * clip + progreso (ver shader VAT).
                Phases[entity] = new AgentAnimationPhase { Value = 1f + 2f * death.DeathClip + fallProgress };
            }
            else
            {
                // Sin animación: pivota sobre los pies, levantado lo justo para no hundirse en el suelo.
                float angle = FallAngle(fallProgress);
                transform.Rotation = math.mul(quaternion.AxisAngle(death.FallAxis, angle), death.StartRotation);
                float lift = LyingLift * transform.Scale * math.sin(math.min(angle, 0.5f * math.PI));
                transform.Position.y = death.StartHeight + lift;
            }

            float fadeProgress = math.saturate(death.Elapsed / FadeDuration);
            if (KeepBodies)
            {
                // Se apaga y, si estaba a medio desvanecer al morir, vuelve a verse entero.
                tint.Value = math.lerp(tint.Value, DeathTint, fadeProgress);
                fade.Value = math.lerp(death.StartFade, 1f, fadeProgress);
                return;
            }

            float darken = math.saturate(fadeProgress / DarkenFraction);
            tint.Value = math.lerp(tint.Value, DeathTint, darken);
            float vanish = math.saturate((fadeProgress - DarkenFraction) / (1f - DarkenFraction));
            fade.Value = death.StartFade * (1f - vanish);

            if (fadeProgress >= 1f && fallProgress >= 1f)
            {
                Commands.DestroyEntity(chunkIndex, entity);
            }
        }

        private void StartFalling(Entity entity, int clipCount, ref AgentDeath death, in AgentFade fade, in LocalTransform transform)
        {
            death.StartFade = fade.Value;
            death.StartRotation = transform.Rotation;
            death.StartHeight = transform.Position.y;

            // Dirección de caída al azar, con preferencia por caer hacia atrás o hacia delante.
            var random = Random.CreateFromIndex(Seed ^ math.hash(new int2(entity.Index, entity.Version)));
            death.DeathClip = clipCount > 0 ? random.NextInt(math.min(clipCount, 4)) : 0;
            float3 forward = math.mul(transform.Rotation, new float3(0f, 0f, 1f));
            float2 facing = math.normalizesafe(forward.xz, new float2(0f, 1f));
            float side = random.NextFloat(-0.6f, 0.6f);
            float2 direction = random.NextBool() ? facing : -facing;
            direction = math.normalizesafe(direction + side * new float2(direction.y, -direction.x), facing);

            // Girar "arriba" hacia la dirección de caída: eje = arriba × dirección.
            death.FallAxis = math.normalizesafe(math.cross(new float3(0f, 1f, 0f), new float3(direction.x, 0f, direction.y)));
        }

        /// <summary>Ángulo de inclinación (0 de pie, π/2 tumbado): cae acelerando y rebota un poco al llegar al suelo.</summary>
        private static float FallAngle(float progress)
        {
            const float halfPi = 0.5f * math.PI;
            float fallEnd = 1f - BounceFraction;
            if (progress < fallEnd)
            {
                float t = progress / fallEnd;
                return halfPi * t * t;
            }

            float bounce = (progress - fallEnd) / BounceFraction;
            return halfPi - BounceAngle * math.sin(math.PI * bounce) * (1f - bounce);
        }
    }
}
