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
        private EntityQuery _limpQuery;
        private EntityQuery _killQuery;
        private EntityQuery _dyingQuery;
        private EntityQuery _settingsQuery;
        private EntityQuery _stateQuery;
        private EntityQuery _commandBufferSystemQuery;
        private EntityQuery _ragdollModeQuery;
        private ComponentLookup<AgentAnimationPhase> _phaseLookup;
        private ComponentLookup<AgentAnimationGait> _gaitLookup;
        private ComponentLookup<AgentGrey> _greyLookup;
        private ComponentLookup<AgentCut> _cutLookup;
        private ComponentLookup<AgentLimp> _limpLookup;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _aliveQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent>()
                .WithDisabled<AgentDeath>()
                .WithNone<AgentUntouchable>()
                .Build(ref state);

            // Los que lleva un agujero negro: aún vivos (ver AgentLimp).
            _limpQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentLimp>()
                .Build(ref state);

            _killQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithPresentRW<AgentDeath, AgentLimp>()
                .WithNone<AgentUntouchable>()
                .Build(ref state);

            _dyingQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent>()
                .WithAllRW<AgentDeath, AgentFade>()
                .WithAllRW<AgentTint, LocalTransform>()
                .WithNone<AgentRagdolled>() // De esos se encarga CrowdRagdollSystem.
                .WithNone<AgentSettled>() // Ya en el suelo y gris: nada que hacer (ver AgentSettled).
                .Build(ref state);

            _settingsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdSimulationSettings>()
                .Build(ref state);

            // De solo lectura aunque el recuento se escriba (con EntityManager, en el hilo principal): si se declarase
            // de escritura, los jobs de este sistema contarían como escritores de CrowdPopulation y quien lo leyera
            // después (DeathList en LateUpdate) tendría que esperar a que acabara toda la multitud.
            _stateQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdPopulation>()
                .Build(ref state);

            // Las órdenes (quitar a los que ya se han desvanecido) se aplican al principio del frame siguiente. Con
            // EndSimulation el hilo principal se quedaba esperando a la multitud al final de la simulación.
            _commandBufferSystemQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<BeginSimulationEntityCommandBufferSystem.Singleton>()
                .WithOptions(EntityQueryOptions.IncludeSystems)
                .Build(ref state);

            _ragdollModeQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdRagdollMode>()
                .Build(ref state);

            _phaseLookup = state.GetComponentLookup<AgentAnimationPhase>();
            _gaitLookup = state.GetComponentLookup<AgentAnimationGait>(true);
            _greyLookup = state.GetComponentLookup<AgentGrey>();
            _cutLookup = state.GetComponentLookup<AgentCut>();
            _limpLookup = state.GetComponentLookup<AgentLimp>();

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
            population.Alive = alive + _limpQuery.CalculateEntityCount();
            entityManager.SetComponentData(stateEntity, population);

            // 1. Órdenes de muerte pendientes.
            if (entityManager.HasBuffer<CrowdKillCommand>(stateEntity))
            {
                DynamicBuffer<CrowdKillCommand> commandBuffer = entityManager.GetBuffer<CrowdKillCommand>(stateEntity);
                if (commandBuffer.Length > 0 && alive > 0)
                {
                    var commands = commandBuffer.ToNativeArray(state.WorldUpdateAllocator);
                    commandBuffer.Clear();

                    // Las que llevan tope necesitan antes una pasada para saber quiénes son los más a mano.
                    int maxVictims = 0;
                    foreach (CrowdKillCommand command in commands)
                    {
                        maxVictims = math.max(maxVictims, command.Mode == CrowdKillMode.Random ? 0 : command.Count);
                    }

                    NativeArray<float> best = CollectionHelper.CreateNativeArray<float>(
                        commands.Length * maxVictims, state.WorldUpdateAllocator, NativeArrayOptions.UninitializedMemory);
                    if (maxVictims > 0)
                    {
                        for (int i = 0; i < best.Length; i++)
                        {
                            best[i] = float.MaxValue;
                        }

                        state.Dependency = new RankVictimsJob
                        {
                            Commands = commands,
                            Best = best,
                            Stride = maxVictims,
                        }.Schedule(_killQuery, state.Dependency);
                    }

                    state.Dependency = new ApplyKillCommandsJob
                    {
                        Commands = commands,
                        Best = best,
                        Stride = maxVictims,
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
            SystemAPI.TryGetSingleton(out CrowdViewpoint viewpoint); // Sin cámara: Valid = false (nadie cuenta como cercano).
            EntityCommandBuffer.ParallelWriter commandsWriter = _commandBufferSystemQuery
                .GetSingleton<BeginSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged)
                .AsParallelWriter();

            _phaseLookup.Update(ref state);
            _gaitLookup.Update(ref state);
            _greyLookup.Update(ref state);
            _cutLookup.Update(ref state);
            _limpLookup.Update(ref state);

            state.Dependency = new AdvanceDyingAgentsJob
            {
                Phases = _phaseLookup,
                Gaits = _gaitLookup,
                Greys = _greyLookup,
                Cuts = _cutLookup,
                Limps = _limpLookup,
                DeltaTime = deltaTime,
                FadeDuration = math.max(settings.DeathFadeDuration, 0.01f),
                FallDuration = math.max(settings.DeathFallDuration, 0.01f),
                KeepBodies = settings.KeepBodies,
                DeadTint = settings.DeadTint,
                Seed = settings.RandomSeed,
                Commands = commandsWriter,
                RagdollMode = !_ragdollModeQuery.IsEmptyIgnoreFilter,
                Viewpoint = viewpoint.Position,
                HasViewpoint = viewpoint.Valid,
            }.ScheduleParallel(_dyingQuery, state.Dependency);
        }
    }

    /// <summary>
    /// Para las órdenes con tope (<see cref="CrowdKillCommand.Count"/> en área o sector): apunta lo a mano que quedan sus
    /// mejores víctimas, de menor a mayor. La última de la lista es la nota de corte de <see cref="ApplyKillCommandsJob"/>.
    /// </summary>
    [BurstCompile]
    [WithAll(typeof(CrowdAgent))]
    [WithPresent(typeof(AgentDeath))]
    [WithNone(typeof(AgentUntouchable))]
    public partial struct RankVictimsJob : IJobEntity
    {
        [ReadOnly] public NativeArray<CrowdKillCommand> Commands;

        /// <summary><see cref="Stride"/> huecos por orden; los que no se llenan se quedan en float.MaxValue.</summary>
        public NativeArray<float> Best;
        public int Stride;

        private void Execute(EnabledRefRO<AgentDeath> isDying, in LocalTransform transform)
        {
            if (isDying.ValueRO)
            {
                return;
            }

            for (int i = 0; i < Commands.Length; i++)
            {
                CrowdKillCommand command = Commands[i];
                if (command.Mode == CrowdKillMode.Random || command.Count <= 0
                    || !command.Reaches(transform.Position.xz, out float score))
                {
                    continue;
                }

                // Inserción en orden: la lista es corta (unos pocos por golpe).
                int start = i * Stride;
                int slot = start + command.Count - 1;
                if (score >= Best[slot])
                {
                    continue;
                }

                for (; slot > start && Best[slot - 1] > score; slot--)
                {
                    Best[slot] = Best[slot - 1];
                }

                Best[slot] = score;
            }
        }
    }

    /// <summary>Marca como muertos a los vivos afectados por alguna orden.</summary>
    [BurstCompile]
    [WithAll(typeof(CrowdAgent))]
    [WithPresent(typeof(AgentDeath), typeof(AgentLimp))]
    [WithNone(typeof(AgentUntouchable))] // Ni las explosiones le alcanzan (el político y el líder).
    public partial struct ApplyKillCommandsJob : IJobEntity
    {
        [ReadOnly] public NativeArray<CrowdKillCommand> Commands;

        /// <summary>Las mejores víctimas de cada orden con tope (ver <see cref="RankVictimsJob"/>).</summary>
        [ReadOnly] public NativeArray<float> Best;
        public int Stride;
        public int AliveCount;
        public uint Seed;

        private void Execute(
            Entity entity,
            ref AgentDeath death,
            EnabledRefRW<AgentDeath> isDying,
            EnabledRefRW<AgentLimp> isLimp,
            in LocalTransform transform)
        {
            if (isDying.ValueRO)
            {
                return;
            }

            float2 position = transform.Position.xz;
            bool killed = false;
            bool limp = false;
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
                    case CrowdKillMode.Arc:
                        killed = command.Reaches(position, out float score)
                                 && (command.Count <= 0 || score <= Best[i * Stride + command.Count - 1]);
                        break;
                }

                if (killed && command.Impulse > 0f)
                {
                    SetImpact(command, transform, new Random(math.hash(new uint3((uint)entity.Index, Seed, 77u)) | 1u), ref death);
                }

                if (killed)
                {
                    death.Bloodless = command.Bloodless;
                    death.Infects = command.Infects;
                    limp = command.Swallowed; // Todavía no muere (ver AgentLimp).
                    death.Swallowed |= command.Swallowed;
                    death.OwnSplash |= command.Swallowed; // No le han dado ningún golpe: la sangre, al reventar.
                    death.Shot |= command.Shot;
                    death.Blasted |= command.Shot; // Solo la onda de una bala maldita manda órdenes de muerte «de bala».
                }
            }

            if (killed)
            {
                // El resto del estado (tiempo y visibilidad inicial) lo fija AdvanceDyingAgentsJob.
                isDying.ValueRW = true;
                isLimp.ValueRW = limp;
            }
        }

        private static void SetImpact(in CrowdKillCommand command, in LocalTransform transform, Random random, ref AgentDeath death)
        {
            float2 outward = transform.Position.xz - command.Center;
            float distance = math.length(outward);
            float2 away = math.normalizesafe(outward, random.NextFloat2Direction());
            float strength = command.Impulse * random.NextFloat(0.85f, 1.15f);
            float2 planar;
            if (command.Mode == CrowdKillMode.Arc)
            {
                planar = math.normalizesafe(command.Sweep + 0.45f * away, away);
            }
            else
            {
                planar = away;
                strength *= 1f - 0.55f * math.saturate(distance / math.max(command.Radius, 0.01f));
            }

            float bottom = transform.Position.y;
            death.HasImpact = true;
            death.ImpactVelocity = new float3(planar.x, command.Lift * random.NextFloat(0.8f, 1.3f), planar.y) * strength;
            float height = command.Height;
            death.CutNormal = float3.zero;
            death.Gibbed = command.Mode == CrowdKillMode.Area && distance < command.GibRadius;
            float lowest = bottom + 0.3f;
            float highest = bottom + 1.5f * transform.Scale;
            if (command.Mode == CrowdKillMode.Arc && math.lengthsq(command.CutNormal) > 0.5f)
            {
                float3 blade = command.BladeNormal;
                if (math.lengthsq(blade) > 0.5f && math.abs(blade.y) > 0.2f)
                {
                    // Donde la hoja cruza su cuerpo: la altura del plano de la hoja en su sitio. Puede ir de los tobillos al
                    // cuello (ver DismemberPlanner: qué se corta sale de ahí).
                    float2 offset = transform.Position.xz - command.BladePoint.xz;
                    height = command.BladePoint.y - math.dot(blade.xz, offset) / blade.y;
                    lowest = bottom + 0.25f * transform.Scale;
                    highest = bottom + 1.68f * transform.Scale;
                }
                else
                {
                    // Sin plano: a cada uno a una altura algo distinta, del vientre al pecho.
                    height += random.NextFloat(-0.14f, 0.16f) * transform.Scale;
                }

                // La raya del corte, con una inclinación algo distinta en cada uno (unos 8°).
                death.CutNormal = math.normalize(command.CutNormal + random.NextFloat3(-0.14f, 0.14f));
            }

            death.ImpactPoint = new float3(transform.Position.x, math.clamp(height, lowest, highest), transform.Position.z);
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
    [WithNone(typeof(AgentRagdolled), typeof(AgentSettled))]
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
        public float4 DeadTint;
        public uint Seed;
        public EntityCommandBuffer.ParallelWriter Commands;

        /// <summary>
        /// Muertes con ragdoll: se prepara al muerto (pose, dirección de caída) y espera a que
        /// <see cref="CrowdRagdollSystem"/> le ponga el suyo. Si no llega en <see cref="RagdollPatience"/>
        /// (está lejos o no quedan libres), cae rígido como si no hubiera ragdolls.
        /// </summary>
        public bool RagdollMode;

        /// <summary>Cámara este frame (ver <see cref="CrowdViewpoint"/>): cerca de ella nadie cae con la animación horneada.</summary>
        public float3 Viewpoint;
        public bool HasViewpoint;

        /// <summary>
        /// Velocidad de las animaciones de muerte horneadas (sin ragdoll): a su ritmo (2,4 a 4,3 s) parecían a
        /// cámara lenta al lado de los ragdolls.
        /// </summary>
        public const float DeathAnimationSpeed = 4f;

        /// <summary>Segundos que un muerto espera su ragdoll antes de caer sin él.</summary>
        private const float RagdollPatience = 0.1f;

        /// <summary>
        /// Lo mismo para un muerto de bala: va antes que los demás y casi siempre lo tiene en un frame, pero con el pool
        /// lleno de cuerpos partidos (que no ceden el suyo) podría no llegar nunca y se quedaría de pie.
        /// </summary>
        private const float ShotRagdollPatience = 0.5f;

        /// <summary>
        /// Ley del juego: de cerca (a menos de <see cref="CrowdRagdollSystem.RagdollDistance"/> de la cámara) se muere siempre
        /// con ragdoll; la animación horneada es solo para los lejanos. Uno cercano espera a su ragdoll (CrowdRagdollSystem le
        /// hace sitio aunque tenga que crecer el pool); solo si en todo este tiempo no llegara, cae sin él para no quedarse de
        /// pie para siempre.
        /// </summary>
        private const float NearRagdollPatience = 3f;

        /// <summary>Fase de animación (solo modelos animados). Cada agente escribe solo la suya.</summary>
        [NativeDisableParallelForRestriction] public ComponentLookup<AgentAnimationPhase> Phases;
        [ReadOnly] public ComponentLookup<AgentAnimationGait> Gaits;

        /// <summary>El gris del toque (ver <see cref="AgentGrey"/>). Cada agente escribe solo el suyo.</summary>
        [NativeDisableParallelForRestriction] public ComponentLookup<AgentGrey> Greys;

        /// <summary>El plano del tajo (ver <see cref="AgentCut"/>). Cada agente escribe solo el suyo.</summary>
        [NativeDisableParallelForRestriction] public ComponentLookup<AgentCut> Cuts;

        /// <summary>Los que lleva un agujero negro (ver <see cref="AgentLimp"/>). Cada agente escribe solo el suyo.</summary>
        [NativeDisableParallelForRestriction] public ComponentLookup<AgentLimp> Limps;

        /// <summary>
        /// Toda muerte abre la mancha de tinta (<see cref="AgentGrey"/>). El toque del dedo ya trae su punto; si
        /// no, sale de donde pegó el golpe (armas, explosiones, siega) o, sin golpe, de un sitio del pecho o la
        /// espalda distinto en cada uno.
        /// </summary>
        private void StartInk(Entity entity, in AgentDeath death, in LocalTransform transform)
        {
            if (!Greys.HasComponent(entity) || Greys[entity].Value.w > 0f)
            {
                return;
            }

            Greys[entity] = new AgentGrey { Value = InkStart(entity, death, transform, Cuts.HasComponent(entity), out float4 cut) };
            if (cut.w > 0f)
            {
                Cuts[entity] = new AgentCut { Value = cut };
            }
        }

        /// <summary>
        /// Dónde empieza la mancha de tinta de un muerto (ver <see cref="StartInk"/>). Si es un tajo y el peatón puede
        /// cortarse (<paramref name="canCut"/>: tiene <see cref="AgentCut"/>), <paramref name="cut"/> trae el plano del
        /// corte; si no, sale a cero.
        /// </summary>
        public static float4 InkStart(Entity entity, in AgentDeath death, in LocalTransform transform, bool canCut, out float4 cut)
        {
            cut = float4.zero;
            float scale = transform.Scale;
            var feet = new float3(transform.Position.x, death.StartHeight, transform.Position.z);
            if (death.HasImpact && math.lengthsq(death.CutNormal) > 0.5f && canCut)
            {
                // Tajo de la guadaña: la tinta sale de la línea del corte, que cruza el cuerpo por donde pasó la hoja.
                cut = new float4(death.CutNormal, 1f);
                return new float4(feet.x, death.ImpactPoint.y, feet.z, 0.01f);
            }

            Random random = Random.CreateFromIndex((uint)entity.Index);
            float3 side;
            float height;
            if (death.HasImpact)
            {
                // Hacia el golpe, sobre la ropa, a la altura a la que pegó (dentro del cuerpo).
                side = death.ImpactPoint - feet;
                height = math.clamp(side.y, 0.35f * scale, 1.55f * scale);
                side.y = 0f;
                side = math.normalizesafe(side, math.forward(transform.Rotation));
            }
            else
            {
                float angle = random.NextFloat(0f, 2f * math.PI);
                side = new float3(math.sin(angle), 0f, math.cos(angle));
                height = random.NextFloat(0.95f, 1.4f) * scale;
            }

            float3 point = feet + new float3(0f, height, 0f) + side * (0.14f * scale);
            return new float4(point, 0.01f);
        }

        /// <summary>
        /// Deja a un muerto recién caído listo para caer: la pose de la que sale (<paramref name="phase"/>, su fase de
        /// animación al morir), la dirección de caída y la animación de muerte. Lo hace este job en el primer frame o,
        /// con las muertes que se ordenan desde el hilo principal, <see cref="CrowdCommands"/> en el acto: así
        /// <see cref="CrowdRagdollSystem"/> (que va antes que este sistema) le pone el ragdoll ese mismo frame en vez
        /// de dejarlo congelado esperando al siguiente.
        /// </summary>
        public static void Prepare(Entity entity, float phase, int clipCount, uint seed, ref AgentDeath death, in AgentFade fade, in LocalTransform transform)
        {
            death.WalkPhase = AgentAnimationPhase.IsGesture(phase) ? phase : math.frac(math.max(phase, 0f));
            StartFalling(entity, clipCount, seed, ref death, fade, transform);
            death.Elapsed = 1e-4f; // Marca de "ya preparado".
        }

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
                float phase = Phases.HasComponent(entity) ? Phases[entity].Value : 0f;
                Prepare(entity, phase, clipCount, Seed, ref death, fade, transform);
                if (!death.Swallowed) // Ese aún vive: su tinta, cuando muera.
                {
                    StartInk(entity, death, transform);
                }
            }

            // La tinta de la Muerte crece desde su punto y, hasta que le cubre, no se apaga entero.
            bool greying = false;
            if (Greys.HasComponent(entity) && Greys[entity].Value.w > 0f)
            {
                float4 grey = Greys[entity].Value;
                grey.w = AgentGrey.Grow(grey.w, DeltaTime);
                greying = grey.w < AgentGrey.SettleRadius;
                if (greying && grey.w >= AgentGrey.MaxRadius)
                {
                    // Ya cubierto entero: lleva el gris del todo y el shader funde la tinta hacia él (ver AgentGrey.SettleDuration).
                    tint.Value = DeadTint;
                }

                if (!greying)
                {
                    grey.w = 0f;
                    tint.Value = DeadTint;
                    if (Cuts.HasComponent(entity))
                    {
                        Cuts[entity] = default;
                    }
                }

                Greys[entity] = new AgentGrey { Value = grey };
            }

            if (RagdollMode && !death.Rigid)
            {
                death.Elapsed += DeltaTime;
                // Un cortado nunca cae rígido ni con la animación horneada: espera a su ragdoll (siempre lo tiene). Uno de
                // bala espera más que los demás, pero no siempre: sin ragdoll libre acaba cayendo con la animación. Uno cercano
                // a la cámara tampoco cae con la animación (ver NearRagdollPatience).
                bool near = HasViewpoint
                            && math.distancesq(transform.Position, Viewpoint) < CrowdRagdollSystem.RagdollDistance * CrowdRagdollSystem.RagdollDistance;
                float patience = near ? NearRagdollPatience : death.Shot || death.Swallowed ? ShotRagdollPatience : RagdollPatience;
                if (death.Elapsed < patience || death.IsBroken)
                {
                    return;
                }

                death.Rigid = true;
                death.Elapsed = 1e-4f;
            }

            if (death.Swallowed && Limps.HasComponent(entity) && Limps.IsComponentEnabled(entity))
            {
                // Se ha quedado sin ragdoll, así que el agujero no puede llevarlo: cae y muere aquí.
                Limps.SetComponentEnabled(entity, false);
                StartInk(entity, death, transform);
            }

            // Con animaciones de muerte horneadas, la caída la hace la animación; si no, cae rígido.
            AgentAnimationGait gait = Gaits.HasComponent(entity) ? Gaits[entity] : default;
            bool animated = gait.DeathClipCount > 0 && Phases.HasComponent(entity);
            float deathAnimationDuration = animated ? math.max(gait.DeathDurations[math.clamp(death.DeathClip, 0, 3)] / DeathAnimationSpeed, 0.01f) : 0f;
            float fallDuration = animated ? deathAnimationDuration : FallDuration;

            bool alreadySettled = KeepBodies && death.Elapsed >= math.max(fallDuration, FadeDuration);
            if (alreadySettled)
            {
                // Cuerpo ya en el suelo: nada que hacer. Si además la tinta ya le ha cubierto, no va a cambiar nunca: se
                // aparta (AgentSettled) para que nadie vuelva a tocar su chunk.
                if (!greying)
                {
                    Commands.AddComponent<AgentSettled>(chunkIndex, entity);
                }

                return;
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
                LocalTransform before = transform;
                float angle = FallAngle(fallProgress);
                transform.Rotation = math.mul(quaternion.AxisAngle(death.FallAxis, angle), death.StartRotation);
                float lift = LyingLift * transform.Scale * math.sin(math.min(angle, 0.5f * math.PI));
                transform.Position.y = death.StartHeight + lift;
                if (greying)
                {
                    CarryInk(entity, before, transform);
                }
            }

            float fadeProgress = math.saturate(death.Elapsed / FadeDuration);
            if (KeepBodies)
            {
                // Se apaga y, si estaba a medio desvanecer al morir, vuelve a verse entero.
                tint.Value = greying ? tint.Value : math.lerp(tint.Value, DeadTint, fadeProgress);
                fade.Value = math.lerp(death.StartFade, 1f, fadeProgress);
                return;
            }

            float darken = math.saturate(fadeProgress / DarkenFraction);
            tint.Value = greying ? tint.Value : math.lerp(tint.Value, DeadTint, darken);
            float vanish = math.saturate((fadeProgress - DarkenFraction) / (1f - DarkenFraction));
            fade.Value = death.StartFade * (1f - vanish);

            if (fadeProgress >= 1f && fallProgress >= 1f)
            {
                Commands.DestroyEntity(chunkIndex, entity);
            }
        }

        /// <summary>
        /// La mancha de tinta acompaña al cuerpo que cae rígido: si se quedase quieta en el mundo, lo ya gris saldría
        /// de ella, recuperaría el color y la tinta lo volvería a alcanzar. (Con animación de muerte lo hace el shader.)
        /// </summary>
        private void CarryInk(Entity entity, in LocalTransform before, in LocalTransform after)
        {
            float4 grey = Greys[entity].Value;
            float3 point = after.TransformPoint(before.InverseTransformPoint(grey.xyz));
            Greys[entity] = new AgentGrey { Value = new float4(point, grey.w) };
            if (Cuts.HasComponent(entity) && Cuts[entity].Value.w > 0f)
            {
                float4 cut = Cuts[entity].Value;
                float3 normal = math.mul(math.mul(after.Rotation, math.inverse(before.Rotation)), cut.xyz);
                Cuts[entity] = new AgentCut { Value = new float4(normal, cut.w) };
            }
        }

        private static void StartFalling(Entity entity, int clipCount, uint seed, ref AgentDeath death, in AgentFade fade, in LocalTransform transform)
        {
            death.StartFade = fade.Value;
            death.StartRotation = transform.Rotation;
            death.StartHeight = transform.Position.y;

            // Dirección de caída al azar, con preferencia por caer hacia atrás o hacia delante.
            var random = Random.CreateFromIndex(seed ^ math.hash(new int2(entity.Index, entity.Version)));
            death.DeathClip = clipCount > 0 ? random.NextInt(math.min(clipCount, 4)) : 0;
            float3 forward = math.mul(transform.Rotation, new float3(0f, 0f, 1f));
            float2 facing = math.normalizesafe(forward.xz, new float2(0f, 1f));
            float side = random.NextFloat(-0.6f, 0.6f);
            float2 direction = random.NextBool() ? facing : -facing;
            direction = math.normalizesafe(direction + side * new float2(direction.y, -direction.x), facing);
            if (death.HasImpact)
            {
                direction = math.normalizesafe(death.ImpactVelocity.xz, direction); // Cae hacia donde lo empujan.
            }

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
