using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Puerta de entrada del juego (MonoBehaviours, interfaz, jugador) a la multitud ECS:
    /// encola órdenes de muerte y consulta la población. Solo desde el hilo principal.
    /// </summary>
    public static class CrowdCommands
    {
        /// <summary>Mata aproximadamente <paramref name="count"/> peatones vivos al azar.</summary>
        public static bool KillRandom(int count, World world = null)
        {
            return count > 0 && Enqueue(world, new CrowdKillCommand { Mode = CrowdKillMode.Random, Count = count });
        }

        /// <summary>
        /// Mata a todos los peatones vivos a menos de <paramref name="radius"/> metros de <paramref name="center"/> (plano XZ).
        /// Con <paramref name="bloodless"/> mueren sin salpicar ni dejar mancha. Con <paramref name="maxVictims"/> mayor que 0,
        /// solo los más cercanos al centro, hasta ese tope. Con <paramref name="infects"/> (la magia) marcan a los de al lado.
        /// </summary>
        public static bool KillInRadius(float3 center, float radius, bool bloodless = false, World world = null, int maxVictims = 0, bool infects = false)
        {
            return radius > 0f && Enqueue(world, new CrowdKillCommand
            {
                Mode = CrowdKillMode.Area,
                Center = center.xz,
                Radius = radius,
                Count = maxVictims,
                Bloodless = bloodless,
                Infects = infects,
            });
        }

        /// <summary>Altura aproximada de un peatón a escala 1 (m), para la selección con el ratón.</summary>
        private const float PickBodyHeight = 1.75f;

        /// <summary>Margen sobre el radio del cuerpo para que sea fácil acertar con el ratón.</summary>
        private const float PickRadiusFactor = 1.3f;

        /// <summary>
        /// Busca el peatón vivo más cercano que atraviesa el rayo (cada peatón se trata como un
        /// cilindro vertical de su radio y altura). Ignora a los que estén detrás de
        /// <paramref name="maxDistance"/> (p. ej. tapados por un edificio).
        /// Recorre todos los vivos en el hilo principal, sin copiarlos: pensado para un clic, no para cada frame.
        /// </summary>
        public static bool TryPickAgent(Ray ray, float maxDistance, out Entity agent, out float3 hitPoint, World world = null)
        {
            agent = Entity.Null;
            hitPoint = default;
            if (!TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            float3 origin = ray.origin;
            float3 direction = math.normalizesafe((float3)ray.direction);
            using var bodies = new NativeList<BodyNearRay>(64, Allocator.TempJob);
            _bodyQuery.CompleteDependency();
            new BodiesNearRayInOrderJob
            {
                Entities = entityManager.GetEntityTypeHandle(),
                Activities = entityManager.GetComponentTypeHandle<AgentActivity>(true),
                Transforms = entityManager.GetComponentTypeHandle<LocalTransform>(true),
                Bodies = entityManager.GetComponentTypeHandle<AgentLocomotion>(true),
                Origin = origin.xz,
                Along = direction.xz,
                Found = bodies,
            }.Run(_bodyQuery);

            float bestDistance = maxDistance;
            for (int i = 0; i < bodies.Length; i++)
            {
                BodyNearRay body = bodies[i];
                float radius = body.Radius * PickRadiusFactor;
                float3 feet = PickBody(body.Transform, body.Activity, out float height);
                if (RayHitsVerticalCylinder(origin, direction, feet, radius, height, out float distance)
                    && distance < bestDistance)
                {
                    bestDistance = distance;
                    agent = body.Agent;
                }
            }

            if (agent == Entity.Null)
            {
                return false;
            }

            hitPoint = origin + direction * bestDistance;
            return true;
        }

        /// <summary>Base y altura del cuerpo para acertarle: quien está sentado queda por detrás de sus pies y más bajo.</summary>
        private static float3 PickBody(in LocalTransform transform, in AgentActivity activity, out float height)
        {
            height = PickBodyHeight * transform.Scale;
            if (!activity.IsSeated)
            {
                return transform.Position;
            }

            height *= 0.83f;
            return transform.Position - math.forward(transform.Rotation) * (AgentActivity.SeatBack * transform.Scale);
        }

        /// <summary>Mata a un peatón concreto (si sigue vivo).</summary>
        public static bool Kill(Entity agent, World world = null)
        {
            return Kill(agent, false, world);
        }

        /// <summary>
        /// Mata a un peatón concreto (si sigue vivo). Con <paramref name="bloodless"/> muere sin salpicar
        /// ni dejar mancha (el toque del dedo de la Muerte). Con <paramref name="infects"/> (la magia) marca a los de al lado.
        /// </summary>
        public static bool Kill(Entity agent, bool bloodless, World world = null, bool infects = false)
        {
            return KillNow(world, agent, bloodless, null, default, default, infects: infects);
        }

        /// <summary>
        /// El toque de la Muerte: muere sin sangre y el gris le crece desde <paramref name="point"/> (donde llegó el
        /// dedo) hasta cubrirle entero; con <see cref="AgentCut.TouchFade"/>, todo él pasa a la vez al gris y acaba con
        /// un pulso violeta (ver <see cref="AgentCut.TouchMode"/>).
        /// </summary>
        public static bool KillWithTouch(Entity agent, float3 point, World world = null, bool infects = false)
        {
            return KillNow(world, agent, true, point, default, default, infects: infects);
        }

        /// <summary>
        /// Mata a un peatón con un golpe: <paramref name="velocity"/> (m/s) es el empujón que recibe la parte
        /// del cuerpo más cercana a <paramref name="point"/> cuando pasa a ser un muñeco. Con <paramref name="gib"/>
        /// (una bala que estalla) sale en trozos, como con una granada (ver <see cref="AgentDeath.Gibbed"/>). Con
        /// <paramref name="massive"/> (la oleada de cuervos: decenas por segundo) cuenta como la onda de una explosión: de cerca
        /// siempre es un muñeco; lejos, solo si no hay ya muchos cayendo (ver <see cref="AgentDeath.Blasted"/>).
        /// </summary>
        public static bool KillWithImpact(Entity agent, float3 point, float3 velocity, bool gib = false, World world = null, bool ownSplash = false, bool massive = false, bool infects = false)
        {
            return KillNow(world, agent, false, null, point, velocity, true, gib: gib, ownSplash: ownSplash, massive: massive, infects: infects);
        }

        /// <summary>
        /// Lo corta algo afilado que pasa por <paramref name="point"/> (el disco de tinta): cae como muñeco sin el miembro
        /// que había a esa altura, o partido en dos si era el tronco (ver <see cref="AgentDeath.Severed"/>).
        /// </summary>
        public static bool KillWithSever(Entity agent, float3 point, float3 velocity, World world = null)
        {
            return KillNow(world, agent, false, null, point, velocity, true, true);
        }

        /// <summary>
        /// Lo parte de arriba abajo una hoja vertical (la motosierra): cae en dos muñecos, la mitad izquierda y la derecha
        /// (ver <see cref="AgentDeath.Halved"/>). <paramref name="cutNormal"/> es la normal del plano de la hoja
        /// (horizontal): de esa raya se abre la tinta.
        /// </summary>
        public static bool KillWithHalve(Entity agent, float3 point, float3 velocity, float3 cutNormal, World world = null)
        {
            return KillNow(world, agent, false, null, point, velocity, true, false, math.normalizesafe(cutNormal, new float3(1f, 0f, 0f)));
        }

        /// <summary>
        /// Lo corta una hoja cuyo plano pasa por <paramref name="point"/> con normal <paramref name="cutNormal"/> (la motosierra,
        /// a uno solo): cae como muñeco sin lo que cruza ese plano (ver DismemberPlanner: la cabeza, la cintura, un brazo, las
        /// piernas...) y la tinta se abre desde esa raya.
        /// </summary>
        public static bool KillWithSlash(Entity agent, float3 point, float3 velocity, float3 cutNormal, World world = null)
        {
            return KillNow(world, agent, false, null, point, velocity, true, false, default, math.normalizesafe(cutNormal, new float3(0f, 1f, 0f)));
        }

        /// <summary>
        /// Mata a un peatón concreto en el acto y lo deja ya preparado para caer (ver
        /// <see cref="AdvanceDyingAgentsJob.Prepare"/>). Sin eso, <see cref="CrowdRagdollSystem"/>, que va el primero
        /// de la simulación, no lo veía hasta el frame siguiente y entre tanto se quedaba congelado de pie.
        /// </summary>
        private static bool KillNow(World world, Entity agent, bool bloodless, float3? touch, float3 impactPoint, float3 impactVelocity, bool hasImpact = false, bool sever = false,
            float3 halveNormal = default, float3 slashNormal = default, bool gib = false, bool ownSplash = false, bool massive = false, bool infects = false)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            EntityManager entityManager = world.EntityManager;
            if (!entityManager.Exists(agent) || !entityManager.HasComponent<AgentDeath>(agent)
                || entityManager.IsComponentEnabled<AgentDeath>(agent) || entityManager.HasComponent<AgentUntouchable>(agent))
            {
                return false;
            }

            AgentDeath death = entityManager.GetComponentData<AgentDeath>(agent);
            death.Bloodless |= bloodless;
            death.Infects = infects;
            if (hasImpact)
            {
                death.HasImpact = true;
                death.ImpactPoint = impactPoint;
                death.ImpactVelocity = impactVelocity;
                death.Shot = true;
                death.Blasted = massive;
                death.OwnSplash = ownSplash;
                death.Severed = sever;
                death.Gibbed = gib;
                death.Halved = math.lengthsq(halveNormal) > 0.5f;
                if (death.Halved)
                {
                    death.CutNormal = halveNormal;
                }
                else if (math.lengthsq(slashNormal) > 0.5f)
                {
                    death.CutNormal = slashNormal; // Cortado por ese plano (ver AgentDeath.IsCut).
                }
            }

            KeepQueries(world);
            bool prepared = death.Elapsed <= 0f
                            && entityManager.HasComponent<AgentFade>(agent)
                            && _settingsQuery.TryGetSingleton(out CrowdSimulationSettings settings)
                            && Prepare(entityManager, agent, settings.RandomSeed, ref death);
            entityManager.SetComponentData(agent, death);
            entityManager.SetComponentEnabled<AgentDeath>(agent, true);

            // La tinta: el toque la trae de donde llegó el dedo; si no, sale de donde la pondría AgentDeathSystem
            // (que ya no lo hará, porque el muerto llega preparado).
            if (entityManager.HasComponent<AgentGrey>(agent)
                && (touch.HasValue || (prepared && entityManager.GetComponentData<AgentGrey>(agent).Value.w <= 0f)))
            {
                float4 grey;
                float4 cut = float4.zero;
                if (touch.HasValue)
                {
                    grey = new float4(touch.Value, 0.01f);
                    if (AgentCut.TouchFade)
                    {
                        cut = AgentCut.Touch; // Sin mancha: todo el cuerpo a la vez, con pulso violeta.
                    }
                }
                else
                {
                    grey = AdvanceDyingAgentsJob.InkStart(agent, death, entityManager.GetComponentData<LocalTransform>(agent),
                        entityManager.HasComponent<AgentCut>(agent), out cut);
                }

                entityManager.SetComponentData(agent, new AgentGrey { Value = grey });
                if (cut.w > 0f && entityManager.HasComponent<AgentCut>(agent))
                {
                    entityManager.SetComponentData(agent, new AgentCut { Value = cut });
                }
            }

            return true;
        }

        private static bool Prepare(EntityManager entityManager, Entity agent, uint seed, ref AgentDeath death)
        {
            float phase = entityManager.HasComponent<AgentAnimationPhase>(agent) ? entityManager.GetComponentData<AgentAnimationPhase>(agent).Value : 0f;
            int clipCount = entityManager.HasComponent<AgentAnimationGait>(agent) ? entityManager.GetComponentData<AgentAnimationGait>(agent).DeathClipCount : 0;
            AdvanceDyingAgentsJob.Prepare(agent, phase, clipCount, seed, ref death,
                entityManager.GetComponentData<AgentFade>(agent), entityManager.GetComponentData<LocalTransform>(agent));
            return true;
        }

        /// <summary>Un agujero negro atrapa a los que están a menos de <paramref name="radius"/> metros: flotan sin fuerzas (ver <see cref="CrowdHole"/>) y no mueren hasta que los suelta (<see cref="AgentLimp"/>).</summary>
        public static bool Swallow(float3 center, float radius, World world = null)
        {
            return radius > 0f && Enqueue(world, new CrowdKillCommand
            {
                Mode = CrowdKillMode.Area,
                Center = center.xz,
                Radius = radius,
                Swallowed = true,
            });
        }

        /// <summary>
        /// Explosión: mata en círculo y los cuerpos salen despedidos desde el centro a <paramref name="speed"/> m/s.
        /// Con <paramref name="shot"/> (la onda de una bala) los muertos cuentan como de bala (<see cref="AgentDeath.Shot"/>):
        /// caen como ragdoll mientras no haya demasiados cayendo (ver <see cref="AgentDeath.Blasted"/>).
        /// </summary>
        public static bool KillInBlast(float3 center, float radius, float speed, float lift, bool shot = false, World world = null)
            => KillInBlast(center, radius, speed, lift, 0f, shot, world);

        /// <summary>Como la otra, y los que están a menos de <paramref name="gibRadius"/> del centro salen en trozos.</summary>
        public static bool KillInBlast(float3 center, float radius, float speed, float lift, float gibRadius, bool shot = false, World world = null)
        {
            return radius > 0f && Enqueue(world, new CrowdKillCommand
            {
                GibRadius = gibRadius,
                Mode = CrowdKillMode.Area,
                Center = center.xz,
                Radius = radius,
                Impulse = speed,
                Lift = lift,
                Height = center.y + 0.4f,
                Shot = shot,
            });
        }

        /// <summary>
        /// Granada (o bala maldita, con <paramref name="shot"/>): los cadáveres enteros a menos de <paramref name="radius"/> del centro salen en trozos, con un tope por
        /// explosión (ver <see cref="CrowdRagdollSystem.GibBodies"/>). No mata a nadie: eso es <see cref="KillInBlast(float3, float, float, float, float, bool, World)"/>.
        /// </summary>
        public static void GibBodies(float3 center, float radius, float speed, float lift, bool shot = false, World world = null)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated)
            {
                world.GetExistingSystemManaged<CrowdRagdollSystem>()?.GibBodies(center, radius, speed, lift, shot);
            }
        }

        /// <summary>
        /// Tajo: mata a los que están delante, a menos de <paramref name="reach"/> y dentro de
        /// <paramref name="halfAngleDegrees"/>, y los arrastra en la dirección <paramref name="sweep"/>.
        /// Con <paramref name="cutNormal"/> (normal del plano del barrido) les queda la raya del corte y la tinta se abre
        /// desde ella (ver <see cref="AgentCut"/>).
        /// </summary>
        public static bool KillInArc(float3 origin, float3 forward, float reach, float halfAngleDegrees, float3 sweep, float speed, float height, float3 cutNormal = default, World world = null)
            => KillInArc(origin, forward, reach, halfAngleDegrees, sweep, speed, height, cutNormal, default, default, world);

        /// <summary>
        /// Como el otro, y a cada uno le corta donde le cruza el plano de la hoja (<paramref name="bladePoint"/>,
        /// <paramref name="bladeNormal"/>): el punto de impacto decide qué se corta (ver <see cref="CrowdKillCommand.BladeNormal"/>).
        /// Con <paramref name="maxVictims"/> mayor que 0, solo los más cercanos y centrados, hasta ese tope.
        /// </summary>
        public static bool KillInArc(float3 origin, float3 forward, float reach, float halfAngleDegrees, float3 sweep, float speed, float height,
            float3 cutNormal, float3 bladePoint, float3 bladeNormal, World world = null, int maxVictims = 0)
        {
            return reach > 0f && Enqueue(world, new CrowdKillCommand
            {
                Mode = CrowdKillMode.Arc,
                Count = maxVictims,
                Center = origin.xz,
                Radius = reach,
                Direction = math.normalizesafe(forward.xz, new float2(0f, 1f)),
                MinCos = math.cos(math.radians(halfAngleDegrees)),
                Sweep = math.normalizesafe(sweep.xz),
                Impulse = speed,
                Lift = 0.3f,
                Height = height,
                CutNormal = math.normalizesafe(cutNormal),
                BladePoint = bladePoint,
                BladeNormal = math.normalizesafe(bladeNormal),
            });
        }

        /// <summary>Asusta a los vivos a menos de <paramref name="radius"/>: huyen corriendo de <paramref name="center"/>.</summary>
        public static bool Scare(float3 center, float radius, World world = null)
        {
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity))
            {
                return false;
            }

            DynamicBuffer<CrowdScare> buffer = entityManager.HasBuffer<CrowdScare>(stateEntity)
                ? entityManager.GetBuffer<CrowdScare>(stateEntity)
                : entityManager.AddBuffer<CrowdScare>(stateEntity); // Solo la primera vez.
            buffer.Add(new CrowdScare { Center = center.xz, Radius = radius });
            return true;
        }

        /// <summary>Los vivos a menos de <paramref name="radius"/> corren hacia <paramref name="center"/>, girando. Hay que pedirlo cada frame.</summary>
        public static bool Pull(float3 center, float radius, World world = null)
        {
            return AddScare(world, new CrowdScare { Center = center.xz, Radius = radius, Kind = CrowdScareKind.Pull });
        }

        /// <summary>Los vivos a menos de <paramref name="radius"/> se paran a bailar <paramref name="seconds"/> segundos.</summary>
        public static bool Dance(float3 center, float radius, float seconds, World world = null)
        {
            return AddScare(world, new CrowdScare { Center = center.xz, Radius = radius, Kind = CrowdScareKind.Dance, Duration = seconds });
        }

        private static bool AddScare(World world, CrowdScare scare)
        {
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity))
            {
                return false;
            }

            DynamicBuffer<CrowdScare> buffer = entityManager.HasBuffer<CrowdScare>(stateEntity)
                ? entityManager.GetBuffer<CrowdScare>(stateEntity)
                : entityManager.AddBuffer<CrowdScare>(stateEntity);
            buffer.Add(scare);
            return true;
        }

        /// <summary>Un peatón atravesado por un rayo.</summary>
        public struct RayHit
        {
            public Entity Agent;
            public float Distance;

            /// <summary>Base y altura del cuerpo (quien está sentado queda por detrás de sus pies y más bajo).</summary>
            public float3 Feet;
            public float Height;
        }

        /// <summary>
        /// Los peatones vivos que atraviesa el rayo antes de <paramref name="maxDistance"/>, del más cercano al
        /// más lejano (las balas atraviesan a varios). Recorre a todos, repartidos entre los núcleos: una vez por disparo, no
        /// por frame. Los mira donde están, sin copiarlos antes: con 50 000, las copias costaban 1,5 ms por bala, y la minigun
        /// dispara 40 por segundo. Con <paramref name="width"/> el rayo es así de grueso (m, del centro al borde: un láser).
        /// </summary>
        public static void PickAgentsAlongRay(Ray ray, float maxDistance, System.Collections.Generic.List<RayHit> hits, World world = null, float width = 0f)
        {
            hits.Clear();
            if (!TryGetState(world, out EntityManager entityManager, out _))
            {
                return;
            }

            using var found = new NativeQueue<RayHit>(Allocator.TempJob);
            _bodyQuery.CompleteDependency();
            new PickAlongRayJob
            {
                Entities = entityManager.GetEntityTypeHandle(),
                Activities = entityManager.GetComponentTypeHandle<AgentActivity>(true),
                Transforms = entityManager.GetComponentTypeHandle<LocalTransform>(true),
                Bodies = entityManager.GetComponentTypeHandle<AgentLocomotion>(true),
                Origin = ray.origin,
                Direction = math.normalizesafe((float3)ray.direction),
                MaxDistance = maxDistance,
                Width = width,
                Found = found.AsParallelWriter(),
            }.ScheduleParallel(_bodyQuery, default).Complete();

            while (found.TryDequeue(out RayHit hit))
            {
                hits.Add(hit);
            }

            // A igual distancia, siempre en el mismo orden: los núcleos los encuentran en cualquiera.
            hits.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Agent.Index.CompareTo(b.Agent.Index));
        }

        /// <summary>
        /// A esta distancia (m, en planta) de la línea de tiro no hay cuerpo que valga: ni el más ancho sentado en un banco llega a
        /// medio metro. A los de más allá no se les mira nada más que dónde están.
        /// </summary>
        private const float RayCorridor = 3f;

        [Unity.Burst.BurstCompile]
        private struct PickAlongRayJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle Entities;
            [ReadOnly] public ComponentTypeHandle<AgentActivity> Activities;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> Transforms;
            [ReadOnly] public ComponentTypeHandle<AgentLocomotion> Bodies;
            public float3 Origin;
            public float3 Direction;
            public float MaxDistance;
            public float Width;
            public NativeQueue<RayHit>.ParallelWriter Found;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(Entities);
                NativeArray<AgentActivity> activities = chunk.GetNativeArray(ref Activities);
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref Transforms);
                NativeArray<AgentLocomotion> bodies = chunk.GetNativeArray(ref Bodies);
                var alive = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                float2 along = Direction.xz;
                float corridor = (RayCorridor + Width) * (RayCorridor + Width) * math.lengthsq(along);
                while (alive.NextEntityIndex(out int i))
                {
                    float2 offset = transforms[i].Position.xz - Origin.xz;
                    float aside = offset.x * along.y - offset.y * along.x;
                    if (aside * aside > corridor)
                    {
                        continue;
                    }

                    float3 feet = PickBody(transforms[i], activities[i], out float height);
                    var low = new float3(feet.x, feet.y - Width, feet.z);
                    if (RayHitsVerticalCylinder(Origin, Direction, low, bodies[i].Radius * PickRadiusFactor + Width, height + 2f * Width, out float distance)
                        && distance < MaxDistance)
                    {
                        Found.Enqueue(new RayHit { Agent = entities[i], Distance = distance, Feet = feet, Height = height });
                    }
                }
            }
        }

        /// <summary>Un peatón cerca de un punto (ver <see cref="CollectNearby"/>).</summary>
        private struct Nearby
        {
            public Entity Agent;
            public LocalTransform Transform;
        }

        /// <summary>
        /// Los peatones de <paramref name="query"/> a menos de <paramref name="radius"/> m de <paramref name="center"/> en planta,
        /// en cualquier orden: quien pregunta mira luego solo a esos pocos. Antes se copiaba a los 50 000 en cada golpe y en
        /// cada bala que estalla, y eran 3-4 ms por frame con la minigun.
        /// </summary>
        private static void CollectNearby(EntityManager entityManager, EntityQuery query, float2 center, float radius,
            NativeQueue<Nearby> found)
        {
            query.CompleteDependency();
            new CollectNearbyJob
            {
                Entities = entityManager.GetEntityTypeHandle(),
                Transforms = entityManager.GetComponentTypeHandle<LocalTransform>(true),
                Center = center,
                RadiusSq = radius * radius,
                Found = found.AsParallelWriter(),
            }.ScheduleParallel(query, default).Complete();
        }

        [Unity.Burst.BurstCompile]
        private struct CollectNearbyJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle Entities;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> Transforms;
            public float2 Center;
            public float RadiusSq;
            public NativeQueue<Nearby>.ParallelWriter Found;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(Entities);
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref Transforms);
                var matching = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (matching.NextEntityIndex(out int i))
                {
                    if (math.distancesq(transforms[i].Position.xz, Center) <= RadiusSq)
                    {
                        Found.Enqueue(new Nearby { Agent = entities[i], Transform = transforms[i] });
                    }
                }
            }
        }

        /// <summary>
        /// Como <see cref="CollectNearby"/>, pero en el orden en que la multitud los tiene guardados, el mismo que daba copiarla
        /// entera: de él depende quién va antes a igual distancia. Lo hace este hilo solo, sin esperar a los demás núcleos.
        /// Trae alguno de más, justo en el borde: quien llama vuelve a medir, con sus propias cuentas.
        /// </summary>
        private static void CollectNearbyInOrder(EntityManager entityManager, EntityQuery query, float2 center, float radius,
            NativeList<Nearby> found)
        {
            query.CompleteDependency(); // Los mismos trabajos a los que ya esperaban las copias, ni uno más.
            float reach = radius * 1.001f + 0.01f;
            new CollectNearbyInOrderJob
            {
                Entities = entityManager.GetEntityTypeHandle(),
                Transforms = entityManager.GetComponentTypeHandle<LocalTransform>(true),
                Center = center,
                RadiusSq = reach * reach,
                Found = found,
            }.Run(query);
        }

        [Unity.Burst.BurstCompile]
        private struct CollectNearbyInOrderJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle Entities;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> Transforms;
            public float2 Center;
            public float RadiusSq;
            public NativeList<Nearby> Found;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(Entities);
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref Transforms);
                var matching = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (matching.NextEntityIndex(out int i))
                {
                    if (math.distancesq(transforms[i].Position.xz, Center) <= RadiusSq)
                    {
                        Found.Add(new Nearby { Agent = entities[i], Transform = transforms[i] });
                    }
                }
            }
        }

        /// <summary>Un peatón a un paso de la línea de tiro (ver <see cref="RayCorridor"/>), con lo que hace falta para saber si le da.</summary>
        private struct BodyNearRay
        {
            public Entity Agent;
            public LocalTransform Transform;
            public AgentActivity Activity;
            public float Radius;
        }

        /// <summary>Los que están a un paso de la línea de tiro, en el orden de la multitud: si les da o no lo mira quien pregunta.</summary>
        [Unity.Burst.BurstCompile]
        private struct BodiesNearRayInOrderJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle Entities;
            [ReadOnly] public ComponentTypeHandle<AgentActivity> Activities;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> Transforms;
            [ReadOnly] public ComponentTypeHandle<AgentLocomotion> Bodies;
            public float2 Origin;
            public float2 Along;
            public NativeList<BodyNearRay> Found;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(Entities);
                NativeArray<AgentActivity> activities = chunk.GetNativeArray(ref Activities);
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref Transforms);
                NativeArray<AgentLocomotion> bodies = chunk.GetNativeArray(ref Bodies);
                float corridor = RayCorridor * RayCorridor * math.lengthsq(Along);
                var alive = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (alive.NextEntityIndex(out int i))
                {
                    float2 offset = transforms[i].Position.xz - Origin;
                    float aside = offset.x * Along.y - offset.y * Along.x;
                    if (aside * aside <= corridor)
                    {
                        Found.Add(new BodyNearRay
                        {
                            Agent = entities[i], Transform = transforms[i], Activity = activities[i], Radius = bodies[i].Radius,
                        });
                    }
                }
            }
        }

        /// <summary>
        /// Pruebas: muertos que cayeron con la animación horneada a menos de <see cref="CrowdRagdollSystem.RagdollDistance"/>
        /// de <paramref name="camera"/>. Por la ley del juego (de cerca, siempre ragdoll) debería ser cero.
        /// </summary>
        public static int CountNearBakedDeaths(Vector3 camera, World world = null)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return 0;
            }

            EntityManager entityManager = world.EntityManager;
            using EntityQuery query = entityManager.CreateEntityQuery(ComponentType.ReadOnly<CrowdAgent>(), ComponentType.ReadOnly<AgentDeath>(),
                ComponentType.ReadOnly<LocalTransform>(), ComponentType.Exclude<AgentRagdolled>());
            using NativeArray<AgentDeath> deaths = query.ToComponentDataArray<AgentDeath>(Allocator.Temp);
            using NativeArray<LocalTransform> transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            float limitSq = CrowdRagdollSystem.RagdollDistance * CrowdRagdollSystem.RagdollDistance;
            int count = 0;
            for (int i = 0; i < deaths.Length; i++)
            {
                // Rígido y no cedido (Elapsed 1000 = tuvo ragdoll y lo cedió ya en el suelo): cayó con la animación.
                if (deaths[i].Rigid && deaths[i].Elapsed < 999f && math.distancesq(transforms[i].Position, (float3)camera) < limitSq)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// El personaje especial (<see cref="AgentSpecial"/>) si sigue vivo: su entidad, sus pies y hacia dónde anda.
        /// </summary>
        public static bool TryGetSpecial(out Entity agent, out float3 position, out float2 velocity, World world = null)
        {
            agent = Entity.Null;
            position = default;
            velocity = default;
            if (!TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            using EntityQuery query = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentVelocity, AgentSpecial>()
                .WithDisabled<AgentDeath>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            if (entities.Length == 0)
            {
                return false;
            }

            agent = entities[0];
            position = entityManager.GetComponentData<LocalTransform>(agent).Position;
            velocity = entityManager.GetComponentData<AgentVelocity>(agent).Value;
            return true;
        }

        /// <summary>Lo grande que es un peatón (1 = la estatura del modelo; 1 también si no existe).</summary>
        public static float GetAgentScale(Entity agent, World world = null)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            return world != null && world.IsCreated && world.EntityManager.Exists(agent) && world.EntityManager.HasComponent<LocalTransform>(agent)
                ? world.EntityManager.GetComponentData<LocalTransform>(agent).Scale
                : 1f;
        }

        /// <summary>Hacia dónde mira un peatón que existe.</summary>
        public static float3 GetAgentForward(Entity agent, World world = null) =>
            math.rotate((world ?? World.DefaultGameObjectInjectionWorld).EntityManager.GetComponentData<LocalTransform>(agent).Rotation, math.forward());

        /// <summary>Posición (pies) de un peatón si existe y sigue vivo.</summary>
        public static bool TryGetLivingAgentPosition(Entity agent, out float3 position, World world = null)
        {
            position = default;
            world ??= World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            EntityManager entityManager = world.EntityManager;
            if (!entityManager.Exists(agent) || !entityManager.HasComponent<AgentDeath>(agent)
                || entityManager.IsComponentEnabled<AgentDeath>(agent))
            {
                return false;
            }

            position = entityManager.GetComponentData<LocalTransform>(agent).Position;
            return true;
        }

        /// <summary>La altura de la calle en ese punto, sin contar los cuerpos que haya encima (los vivos suben al pisarlos).</summary>
        public static bool TryGetStreetHeight(Vector3 point, out float height, World world = null)
        {
            height = point.y;
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity))
            {
                return false;
            }

            BlobAssetReference<GranVia.Core.WalkableHeightField> street = entityManager.GetComponentData<CrowdEnvironment>(stateEntity).HeightField;
            if (!street.IsCreated)
            {
                return false;
            }

            height = street.Value.SampleHeight(new float2(point.x, point.z));
            return true;
        }

        /// <summary>
        /// El peatón vivo más cercano a <paramref name="origin"/> (plano XZ) que está a menos de
        /// <paramref name="maxDistance"/> y dentro de un cono de <paramref name="maxAngleDegrees"/> grados
        /// alrededor de <paramref name="forward"/>. Ayuda a apuntar cuando el rayo no acierta por poco.
        /// Con <paramref name="centered"/> no es el más cercano sin más, sino el primero al que alcanzaría un tajo con tope
        /// (ver <see cref="CrowdKillCommand.Score"/>). Con <paramref name="sideWeight"/>, cada metro que se aparte de la línea de
        /// la mirada cuenta como esos metros más lejos: antes el de enfrente que el que pasa al lado.
        /// Recorre a todos los vivos en el hilo principal: pensado para un clic, no para cada frame.
        /// </summary>
        public static bool TryFindAgentInCone(
            float3 origin, float3 forward, float maxDistance, float maxAngleDegrees,
            out Entity agent, out float3 position, World world = null, bool centered = false, float sideWeight = 0f)
        {
            agent = Entity.Null;
            position = default;
            if (!TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            float2 direction = math.normalizesafe(forward.xz);
            if (math.lengthsq(direction) < 1e-6f)
            {
                return false;
            }

            float minCos = math.cos(math.radians(maxAngleDegrees));
            using var close = new NativeQueue<Nearby>(Allocator.TempJob);
            CollectNearby(entityManager, _livingQuery, origin.xz, maxDistance, close);

            float maxDistanceSq = maxDistance * maxDistance;
            float bestScore = float.MaxValue;
            while (close.TryDequeue(out Nearby candidate))
            {
                float3 feet = candidate.Transform.Position;
                float2 offset = feet.xz - origin.xz;
                float distanceSq = math.lengthsq(offset);
                if (distanceSq >= maxDistanceSq || distanceSq < 1e-6f)
                {
                    continue;
                }

                float cos = math.dot(offset * math.rsqrt(distanceSq), direction);
                float score = centered ? CrowdKillCommand.Score(math.sqrt(distanceSq), cos)
                    : sideWeight > 0f ? math.sqrt(distanceSq) * (1f + sideWeight * math.sqrt(math.max(0f, 1f - cos * cos)))
                    : distanceSq;
                if (cos < minCos || score >= bestScore)
                {
                    continue;
                }

                bestScore = score;
                agent = candidate.Agent;
                position = feet;
            }

            return agent != Entity.Null;
        }

        /// <summary>¿Hay algún peatón vivo y sin marcar a menos de <paramref name="radius"/> (en XZ) de <paramref name="center"/>?</summary>
        public static bool AnyAgentInRadius(float3 center, float radius, World world = null)
        {
            if (radius <= 0f || !TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            using var close = new NativeQueue<Nearby>(Allocator.TempJob);
            CollectNearby(entityManager, _unmarkedQuery, center.xz, radius, close);
            return !close.IsEmpty();
        }

        /// <summary>
        /// Un peatón vivo y sin marcar al azar a menos de <paramref name="radius"/> (en XZ) de
        /// <paramref name="center"/>. Los marcados se saltan: ya van a caer. Recorre a todos los vivos en
        /// el hilo principal, así que es para llamadas sueltas (el aura, unas pocas veces por segundo). Para saber solo si
        /// hay alguien, <see cref="AnyAgentInRadius"/>.
        /// </summary>
        public static bool TryFindRandomAgentInRadius(
            float3 center, float radius, uint seed,
            out Entity agent, out float3 position, World world = null)
        {
            agent = Entity.Null;
            position = default;
            if (radius <= 0f || !TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            using var close = new NativeQueue<Nearby>(Allocator.TempJob);
            CollectNearby(entityManager, _unmarkedQuery, center.xz, radius, close);
            if (close.IsEmpty())
            {
                return false;
            }

            using NativeArray<Nearby> candidates = close.ToArray(Allocator.Temp);
            Nearby pick = candidates[Unity.Mathematics.Random.CreateFromIndex(seed).NextInt(candidates.Length)];
            agent = pick.Agent;
            position = pick.Transform.Position;
            return true;
        }

        /// <summary>Los vivos sin marcar a los que se puede matar, para quien los mira en un trabajo suyo (ver <see cref="CrowdPreyFinder"/>).</summary>
        internal static bool TryGetUnmarked(out EntityManager entityManager, out EntityQuery query, World world = null)
        {
            bool ready = TryGetState(world, out entityManager, out _);
            query = ready ? _unmarkedQuery : default;
            return ready;
        }

        /// <summary>Sigue vivo y sin marcar: vale como presa.</summary>
        public static bool IsUnmarked(Entity agent, World world = null)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            return TryGetLivingAgentPosition(agent, out _, world) && !world.EntityManager.IsComponentEnabled<AgentMark>(agent);
        }

        /// <summary>
        /// Los peatones vivos a menos de <paramref name="radius"/> (en XZ) de <paramref name="center"/>: en xyz sus pies
        /// y en w su rapidez (m/s). Recorre a todos los vivos en el hilo principal, sin copiarlos: unas pocas veces por segundo.
        /// </summary>
        public static int CollectLivingInRadius(float3 center, float radius, System.Collections.Generic.List<Vector4> found, World world = null)
        {
            found.Clear();
            if (radius <= 0f || !TryGetState(world, out EntityManager entityManager, out _))
            {
                return 0;
            }

            using var close = new NativeList<Nearby>(64, Allocator.TempJob);
            CollectNearbyInOrder(entityManager, _walkerQuery, center.xz, radius, close);
            float radiusSq = radius * radius;
            for (int i = 0; i < close.Length; i++)
            {
                float3 feet = close[i].Transform.Position;
                if (math.distancesq(feet.xz, center.xz) <= radiusSq)
                {
                    float2 velocity = entityManager.GetComponentData<AgentVelocity>(close[i].Agent).Value;
                    found.Add(new Vector4(feet.x, feet.y, feet.z, math.length(velocity)));
                }
            }

            return found.Count;
        }

        /// <summary>Un peatón vivo cerca de un punto.</summary>
        public struct NearAgent
        {
            public Entity Agent;
            public float3 Position;
            public float DistanceSq;
        }

        /// <summary>
        /// Los peatones vivos cuyos pies están a menos de <paramref name="radius"/> de <paramref name="center"/> (también en
        /// altura), del más cercano al más lejano. Recorre a todos los vivos en el hilo principal, sin copiarlos: vale para cada golpe.
        /// </summary>
        public static int CollectNearestAgents(float3 center, float radius, System.Collections.Generic.List<NearAgent> found, World world = null)
        {
            found.Clear();
            if (radius <= 0f || !TryGetState(world, out EntityManager entityManager, out _))
            {
                return 0;
            }

            using var close = new NativeList<Nearby>(64, Allocator.TempJob);
            CollectNearbyInOrder(entityManager, _livingQuery, center.xz, radius, close);
            float radiusSq = radius * radius;
            for (int i = 0; i < close.Length; i++)
            {
                float3 feet = close[i].Transform.Position;
                float distanceSq = math.distancesq(feet, center);
                if (distanceSq <= radiusSq)
                {
                    found.Add(new NearAgent { Agent = close[i].Agent, Position = feet, DistanceSq = distanceSq });
                }
            }

            found.Sort((a, b) => a.DistanceSq.CompareTo(b.DistanceSq));
            return found.Count;
        }

        /// <summary>
        /// Para capturas: el peatón vivo que anda (a más de 0,6 m/s) a menos de <paramref name="radius"/> de
        /// <paramref name="center"/> con <paramref name="clearance"/> metros libres delante (nadie a menos de 0,5 m de
        /// ese tramo), saltándose los <paramref name="skip"/> primeros por cercanía. Devuelve sus pies y hacia dónde anda.
        /// </summary>
        public static bool TryFindOncomingAgent(float3 center, float radius, float clearance, int skip,
            out Entity agent, out float3 feet, out float3 heading, World world = null)
        {
            agent = Entity.Null;
            feet = default;
            heading = default;
            if (!TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            using EntityQuery query = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentVelocity>()
                .WithDisabled<AgentDeath>()
                .WithNone<AgentUntouchable>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<LocalTransform> transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using NativeArray<AgentVelocity> velocities = query.ToComponentDataArray<AgentVelocity>(Allocator.Temp);

            var candidates = new System.Collections.Generic.List<(float distance, int index)>();
            for (int i = 0; i < transforms.Length; i++)
            {
                float distance = math.distance(transforms[i].Position.xz, center.xz);
                if (distance > radius || math.length(velocities[i].Value) < 0.6f)
                {
                    continue;
                }

                float2 forward = math.normalize(velocities[i].Value);
                float2 start = transforms[i].Position.xz;
                bool clear = true;
                for (int j = 0; j < transforms.Length && clear; j++)
                {
                    if (j == i)
                    {
                        continue;
                    }

                    float2 offset = transforms[j].Position.xz - start;
                    float along = math.dot(offset, forward);
                    if (along > 0.2f && along < clearance && math.abs(offset.x * forward.y - offset.y * forward.x) < 0.5f)
                    {
                        clear = false;
                    }
                }

                if (clear)
                {
                    candidates.Add((distance, i));
                }
            }

            if (candidates.Count == 0)
            {
                return false;
            }

            candidates.Sort((a, b) => a.distance.CompareTo(b.distance));
            int pick = candidates[math.min(skip, candidates.Count - 1)].index;
            agent = entities[pick];
            feet = transforms[pick].Position;
            float2 walk = math.normalize(velocities[pick].Value);
            heading = new float3(walk.x, 0f, walk.y);
            return true;
        }

        /// <summary>Holgura (m) al buscar a quién puede tocar un disco: su propio radio y lo que se echa atrás quien está sentado.</summary>
        private const float SweepSlack = 1f;

        /// <summary>
        /// Los peatones vivos que toca un disco horizontal de radio <paramref name="radius"/> al ir de
        /// <paramref name="from"/> a <paramref name="to"/> (una hoja que gira: la guadaña búmeran). El disco cubre
        /// <paramref name="halfHeight"/> por encima y por debajo de su centro (lo que sube y baja al ir inclinado).
        /// En <c>point</c>, sus pies en XZ a la altura por donde le pasa la hoja; en <c>along</c>, de 0 a 1, en qué
        /// punto del tramo le alcanza (la lista va ordenada por eso). Una pasada por todos los vivos: vale para cada frame.
        /// </summary>
        public static int CollectAgentsInSweep(float3 from, float3 to, float radius, float halfHeight,
            System.Collections.Generic.List<(Entity agent, float3 point, float along)> found, World world = null)
        {
            found.Clear();
            if (radius <= 0f || !TryGetState(world, out EntityManager entityManager, out _))
            {
                return 0;
            }

            float2 start = from.xz;
            float2 segment = to.xz - start;
            float segmentSq = math.lengthsq(segment);
            using var close = new NativeQueue<Nearby>(Allocator.TempJob);
            CollectNearby(entityManager, _sweepQuery, start + 0.5f * segment, 0.5f * math.sqrt(segmentSq) + radius + SweepSlack, close);
            while (close.TryDequeue(out Nearby candidate))
            {
                float3 feet = PickBody(candidate.Transform, entityManager.GetComponentData<AgentActivity>(candidate.Agent), out float height);
                float reach = radius + entityManager.GetComponentData<AgentLocomotion>(candidate.Agent).Radius;

                // El punto del tramo más cercano a su eje, en planta.
                float t = segmentSq > 1e-8f ? math.saturate(math.dot(feet.xz - start, segment) / segmentSq) : 0f;
                if (math.distancesq(start + segment * t, feet.xz) > reach * reach)
                {
                    continue;
                }

                float bladeY = math.lerp(from.y, to.y, t);
                float bottom = feet.y + 0.05f;
                float top = feet.y + height - 0.05f;
                if (bladeY + halfHeight < bottom || bladeY - halfHeight > top)
                {
                    continue; // Le pasa por encima de la cabeza o por debajo de los pies.
                }

                found.Add((candidate.Agent, new float3(feet.x, math.clamp(bladeY, bottom, top), feet.z), t));
            }

            found.Sort((a, b) => a.along.CompareTo(b.along));
            return found.Count;
        }

        /// <summary>Distancia a lo largo del rayo hasta un cilindro vertical (base en <paramref name="feet"/>), si lo toca.</summary>
        private static bool RayHitsVerticalCylinder(float3 origin, float3 direction, float3 feet, float radius, float height, out float distance)
        {
            distance = float.MaxValue;
            float2 offset = origin.xz - feet.xz;
            float2 planar = direction.xz;
            float a = math.lengthsq(planar);
            float c = math.lengthsq(offset) - radius * radius;

            float enter;
            float exit;
            if (a < 1e-8f)
            {
                // Rayo vertical: solo toca si pasa por dentro del círculo.
                if (c > 0f)
                {
                    return false;
                }

                enter = 0f;
                exit = float.MaxValue;
            }
            else
            {
                float b = math.dot(offset, planar);
                float discriminant = b * b - a * c;
                if (discriminant < 0f)
                {
                    return false;
                }

                float root = math.sqrt(discriminant);
                enter = (-b - root) / a;
                exit = (-b + root) / a;
            }

            // Recorta el tramo dentro del cilindro infinito con la franja de alturas del cuerpo.
            float bottom = feet.y;
            float top = feet.y + height;
            if (math.abs(direction.y) < 1e-6f)
            {
                if (origin.y < bottom || origin.y > top)
                {
                    return false;
                }
            }
            else
            {
                float t0 = (bottom - origin.y) / direction.y;
                float t1 = (top - origin.y) / direction.y;
                enter = math.max(enter, math.min(t0, t1));
                exit = math.min(exit, math.max(t0, t1));
            }

            if (exit < math.max(enter, 0f))
            {
                return false;
            }

            distance = math.max(enter, 0f);
            return true;
        }

        /// <summary>Recuento actual de población. Devuelve false si la multitud aún no existe.</summary>
        public static bool TryGetPopulation(out CrowdPopulation population, World world = null)
        {
            population = default;
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity))
            {
                return false;
            }

            population = entityManager.GetComponentData<CrowdPopulation>(stateEntity);
            return true;
        }

        /// <summary>
        /// Cuántos vivos hay en cada tramo de la calle (a lo largo y a lo ancho) y cuántos se están desvaneciendo.
        /// Recorre a toda la gente: solo para pruebas.
        /// </summary>
        public static bool TryCountLivingByZone(int[] along, int[] across, out int fading, out float maxPerSquareMeter, World world = null)
        {
            fading = 0;
            maxPerSquareMeter = 0f;
            if (!TryGetWalkableBounds(out Rect bounds, world) || !TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            const float PatchSize = 4f;
            int patchesX = Mathf.CeilToInt(bounds.width / PatchSize);
            int patchesZ = Mathf.CeilToInt(bounds.height / PatchSize);
            var patches = new int[patchesX * patchesZ];
            using EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentFade>()
                .WithDisabled<AgentDeath>()
                .Build(entityManager);
            using NativeArray<LocalTransform> transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using NativeArray<AgentFade> fades = query.ToComponentDataArray<AgentFade>(Allocator.Temp);
            for (int i = 0; i < transforms.Length; i++)
            {
                float u = Mathf.Clamp01((transforms[i].Position.x - bounds.xMin) / bounds.width);
                float v = Mathf.Clamp01((transforms[i].Position.z - bounds.yMin) / bounds.height);
                along[Mathf.Min((int)(u * along.Length), along.Length - 1)]++;
                across[Mathf.Min((int)(v * across.Length), across.Length - 1)]++;
                patches[Mathf.Min((int)(v * patchesZ), patchesZ - 1) * patchesX + Mathf.Min((int)(u * patchesX), patchesX - 1)]++;
                fading += fades[i].Value < 1f ? 1 : 0;
            }

            maxPerSquareMeter = Mathf.Max(patches) / (PatchSize * PatchSize);
            return true;
        }

        /// <summary>
        /// Para pruebas: vivos a menos de <paramref name="margin"/> metros de una pieza alargada (jardineras, bancos,
        /// marquesinas...; los círculos no, que un corrillo está dentro del suyo), por lo que estén haciendo, y el que más
        /// se mete en una jardinera (<paramref name="worst"/>).
        /// </summary>
        public static string DescribeInsideObstacles(float margin, out Vector3 worst, World world = null)
        {
            worst = default;
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity))
            {
                return "no hay multitud";
            }

            entityManager.CompleteAllTrackedJobs();
            ref GranVia.Core.WalkableHeightField surface = ref entityManager.GetComponentData<CrowdEnvironment>(stateEntity).HeightField.Value;
            using EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentActivity>()
                .WithDisabled<AgentDeath>()
                .Build(entityManager);
            using NativeArray<LocalTransform> transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using NativeArray<AgentActivity> activities = query.ToComponentDataArray<AgentActivity>(Allocator.Temp);
            var counts = new System.Collections.Generic.SortedDictionary<string, int>();
            float deepest = float.PositiveInfinity;
            for (int i = 0; i < transforms.Length; i++)
            {
                float2 position = transforms[i].Position.xz;
                if (!surface.TryGetObstacle(position, out GranVia.Core.WalkableObstacle obstacle) || math.all(obstacle.Half <= 0f))
                {
                    continue;
                }

                float gap = obstacle.Gap(position, out _);
                if (gap >= margin)
                {
                    continue;
                }

                float2 size = 2f * (obstacle.Half + obstacle.Radius);
                string key = $"{size.x:0.0}x{size.y:0.0} {activities[i].Stage}";
                counts.TryGetValue(key, out int count);
                counts[key] = count + 1;
                if (size.x < 1.7f && gap < deepest)
                {
                    deepest = gap;
                    worst = transforms[i].Position;
                }
            }

            var text = new System.Text.StringBuilder($"a menos de {margin:0.00} m, de {transforms.Length}:");
            foreach (var pair in counts)
            {
                text.Append($" [{pair.Key}: {pair.Value}]");
            }

            return text.Append($" | jardinera, el peor: {deepest:0.00} m en {worst}").ToString();
        }

        /// <summary>
        /// Cómo se mueve la gente: velocidad media respecto a la que querrían llevar, parte de atascados (sin contar a
        /// quien se ha parado porque quiere), parte de parados y cuánto se mezclan los dos sentidos en cada trozo de
        /// 12×12 m (0 = todos hacia el mismo lado, 1 = mitad y mitad). <paramref name="jams"/>: los trozos con más atascados.
        /// </summary>
        public static bool TryMeasureFlow(out float speed, out float stuck, out float standing, out float mixing, out string jams, World world = null)
        {
            speed = stuck = standing = mixing = 0f;
            jams = string.Empty;
            if (!TryGetWalkableBounds(out Rect bounds, world) || !TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            const float PatchSize = 12f;
            int patchesX = Mathf.CeilToInt(bounds.width / PatchSize);
            int patchesZ = Mathf.CeilToInt(bounds.height / PatchSize);
            var forward = new int[patchesX * patchesZ];
            var backward = new int[patchesX * patchesZ];
            var blocked = new int[patchesX * patchesZ];
            using EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentVelocity, AgentLocomotion, AgentNavigation, AgentActivity>()
                .WithDisabled<AgentDeath>()
                .Build(entityManager);
            using NativeArray<LocalTransform> transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using NativeArray<AgentVelocity> velocities = query.ToComponentDataArray<AgentVelocity>(Allocator.Temp);
            using NativeArray<AgentLocomotion> locomotions = query.ToComponentDataArray<AgentLocomotion>(Allocator.Temp);
            using NativeArray<AgentNavigation> navigations = query.ToComponentDataArray<AgentNavigation>(Allocator.Temp);
            using NativeArray<AgentActivity> activities = query.ToComponentDataArray<AgentActivity>(Allocator.Temp);
            int walking = 0;
            for (int i = 0; i < transforms.Length; i++)
            {
                if (navigations[i].Pause > 0f || activities[i].IsPlaced)
                {
                    standing++;
                    continue;
                }

                walking++;
                float ratio = math.length(velocities[i].Value) / locomotions[i].PreferredSpeed;
                speed += ratio;
                int patchX = Mathf.Clamp((int)((transforms[i].Position.x - bounds.xMin) / PatchSize), 0, patchesX - 1);
                int patchZ = Mathf.Clamp((int)((transforms[i].Position.z - bounds.yMin) / PatchSize), 0, patchesZ - 1);
                (velocities[i].Value.x > 0f ? forward : backward)[patchZ * patchesX + patchX]++;
                if (ratio < 0.25f)
                {
                    stuck++;
                    blocked[patchZ * patchesX + patchX]++;
                }
            }

            if (walking == 0)
            {
                return false;
            }

            for (int i = 0; i < forward.Length; i++)
            {
                mixing += 2f * math.min(forward[i], backward[i]);
            }

            for (int worst = 0; worst < 6; worst++)
            {
                int patch = System.Array.IndexOf(blocked, Mathf.Max(blocked));
                float x = bounds.xMin + (patch % patchesX + 0.5f) * PatchSize;
                float z = bounds.yMin + (patch / patchesX + 0.5f) * PatchSize;
                jams += $" ({x:0}, {z:0}): {blocked[patch]} de {forward[patch] + backward[patch]}";
                blocked[patch] = 0;
            }

            speed /= walking;
            stuck /= walking;
            mixing /= walking;
            standing /= transforms.Length;
            return true;
        }

        /// <summary>
        /// Cuánta gente usa los sitios de la ciudad: por tipo (<see cref="GranVia.Core.StreetPlaceKind"/>), los que hay,
        /// los que están en uso y los que van de camino. Recorre a toda la gente: solo para pruebas.
        /// </summary>
        public static bool TryCountPlaces(int[] places, int[] used, int[] going, World world = null)
        {
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity)
                || !entityManager.HasComponent<CrowdPlaces>(stateEntity))
            {
                return false;
            }

            ref CrowdPlaceSet set = ref entityManager.GetComponentData<CrowdPlaces>(stateEntity).Value.Value;
            for (int i = 0; i < set.Places.Length; i++)
            {
                places[(int)set.Places[i].Kind]++;
            }

            using EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentActivity>()
                .WithDisabled<AgentDeath>()
                .Build(entityManager);
            using NativeArray<AgentActivity> activities = query.ToComponentDataArray<AgentActivity>(Allocator.Temp);
            foreach (AgentActivity activity in activities)
            {
                if (activity.Stage != ActivityStage.None)
                {
                    (activity.Stage == ActivityStage.Using ? used : going)[(int)set.Places[activity.Place].Kind]++;
                }
            }

            return true;
        }

        /// <summary>Área transitable de la calle (plano XZ). Devuelve false si la multitud aún no existe.</summary>
        public static bool TryGetWalkableBounds(out Rect bounds, World world = null)
        {
            bounds = default;
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity)
                || !entityManager.HasComponent<CrowdEnvironment>(stateEntity))
            {
                return false;
            }

            CrowdEnvironment environment = entityManager.GetComponentData<CrowdEnvironment>(stateEntity);
            float2 size = environment.BoundsMax - environment.BoundsMin;
            bounds = new Rect(environment.BoundsMin.x, environment.BoundsMin.y, size.x, size.y);
            return size.x > 0f && size.y > 0f;
        }

        /// <summary>
        /// Registra al jugador como obstáculo que la multitud esquiva (plano XZ). Llamar cada frame;
        /// con <paramref name="active"/> = false los peatones lo ignoran (p. ej. en cámara libre).
        /// </summary>
        public static bool SetPlayerObstacle(float3 position, float3 velocity, float radius, bool active, World world = null)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity))
            {
                return false;
            }

            var obstacle = new CrowdPlayerObstacle
            {
                Position = position.xz,
                Velocity = velocity.xz,
                Radius = radius,
                Active = active,
            };

            // Se aplica al empezar la simulación del frame siguiente, que es cuando la multitud lo lee. Escribirlo ya
            // (se llama desde LateUpdate) haría esperar al hilo principal a los jobs de la multitud que lo leen.
            CrowdViewpointSystem viewpoint = world.GetExistingSystemManaged<CrowdViewpointSystem>();
            if (viewpoint != null)
            {
                viewpoint.QueuePlayerObstacle(obstacle);
                return true;
            }

            if (entityManager.HasComponent<CrowdPlayerObstacle>(stateEntity))
            {
                entityManager.SetComponentData(stateEntity, obstacle);
            }
            else
            {
                entityManager.AddComponentData(stateEntity, obstacle); // Solo la primera vez.
            }

            return true;
        }

        /// <summary>
        /// Fija los valores del contagio que dan las mejoras (probabilidad 0..1, radio en m y factor
        /// sobre el tiempo hasta caer). Devuelve false si la multitud aún no existe.
        /// </summary>
        public static bool SetContagionUpgrades(float chance, float radius, float delayScale, World world = null)
        {
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity))
            {
                return false;
            }

            var upgrades = new CrowdContagionUpgrades
            {
                Chance = math.saturate(chance),
                Radius = math.max(radius, 0f),
                DelayScale = math.max(delayScale, 0.05f),
            };

            if (entityManager.HasComponent<CrowdContagionUpgrades>(stateEntity))
            {
                entityManager.SetComponentData(stateEntity, upgrades);
            }
            else
            {
                entityManager.AddComponentData(stateEntity, upgrades);
            }

            return true;
        }

        /// <summary>
        /// Mata exactamente a <paramref name="count"/> vivos al azar sin consecuencias: no contagian,
        /// no asustan, no salpican ni sueltan alma (sí dejan su mancha y su cuerpo). Sirve para
        /// restaurar una partida guardada. Devuelve cuántos ha matado.
        /// </summary>
        public static int KillSilently(int count, uint seed, World world = null)
        {
            if (count <= 0 || !TryGetState(world, out EntityManager entityManager, out _))
            {
                return 0;
            }

            using EntityQuery query = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent>()
                .WithDisabled<AgentDeath>()
                .WithNone<AgentUntouchable>());
            using NativeArray<Entity> alive = query.ToEntityArray(Allocator.Temp);
            count = math.min(count, alive.Length);

            // Fisher-Yates parcial: los primeros "count" quedan al azar.
            var random = Unity.Mathematics.Random.CreateFromIndex(seed);
            var shuffled = new NativeArray<Entity>(alive, Allocator.Temp);
            for (int i = 0; i < count; i++)
            {
                int j = random.NextInt(i, shuffled.Length);
                (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);

                Entity agent = shuffled[i];
                AgentDeath death = entityManager.GetComponentData<AgentDeath>(agent);
                death.ContagionSpread = true;
                death.FearSpread = true;
                death.BloodStage = 1; // Sin salpicadura ni alma; la mancha sí.
                entityManager.SetComponentData(agent, death);
                entityManager.SetComponentEnabled<AgentDeath>(agent, true);
                if (entityManager.HasComponent<AgentMark>(agent))
                {
                    entityManager.SetComponentEnabled<AgentMark>(agent, false);
                }
            }

            shuffled.Dispose();
            return count;
        }

        /// <summary>
        /// Se lo traga algo (el agujero negro): muere y suelta su alma, pero no queda cuerpo, ni sangre, ni muñeco. Cuesta muy poco:
        /// vale para decenas por fotograma, cuando con muñecos serían un montón de cuerpos chocando entre sí.
        /// </summary>
        public static bool Swallow(Entity agent, World world = null)
        {
            const float GraveDepth = 3f; // Más hondo que lo que remueven las explosiones.
            world ??= World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            EntityManager entityManager = world.EntityManager;
            if (!entityManager.Exists(agent) || !entityManager.HasComponent<AgentDeath>(agent)
                || entityManager.IsComponentEnabled<AgentDeath>(agent) || entityManager.HasComponent<AgentUntouchable>(agent))
            {
                return false;
            }

            AgentDeath death = entityManager.GetComponentData<AgentDeath>(agent);
            LocalTransform transform = entityManager.GetComponentData<LocalTransform>(agent);
            death.Bloodless = true;
            death.FearSpread = true;
            death.ContagionSpread = true;
            death.StartHeight = transform.Position.y;
            death.StartRotation = transform.Rotation;
            death.Rigid = true; // Ni muñeco ni caída...
            death.Elapsed = 1000f; // ...ya está en el suelo: AgentDeathSystem lo aparta enseguida.
            transform.Position.y -= GraveDepth;
            transform.Scale = 0.001f; // No se ve.
            entityManager.SetComponentData(agent, transform);
            entityManager.SetComponentData(agent, death);
            entityManager.SetComponentEnabled<AgentDeath>(agent, true);
            if (entityManager.HasComponent<AgentMark>(agent))
            {
                entityManager.SetComponentEnabled<AgentMark>(agent, false);
            }

            return true;
        }

        private static bool Enqueue(World world, CrowdKillCommand command)
        {
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity)
                || !entityManager.HasBuffer<CrowdKillCommand>(stateEntity))
            {
                return false;
            }

            entityManager.GetBuffer<CrowdKillCommand>(stateEntity).Add(command);
            return true;
        }

        private static bool TryGetState(World world, out EntityManager entityManager, out Entity stateEntity)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            entityManager = default;
            stateEntity = Entity.Null;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            entityManager = world.EntityManager;
            KeepQueries(world);
            return _stateQuery.TryGetSingletonEntity<CrowdPopulation>(out stateEntity);
        }

        /// <summary>
        /// Las consultas se guardan por mundo: las piden el HUD, la lista, el ambiente, cada bala y cada golpe, y antes se creaba y se
        /// tiraba una cada vez. Valen mientras viva su mundo; con otro mundo se hacen otras.
        /// </summary>
        private static void KeepQueries(World world)
        {
            if (_queriesWorld == world)
            {
                return;
            }

            EntityManager entityManager = world.EntityManager;
            _stateQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<CrowdPopulation>());
            _settingsQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<CrowdSimulationSettings>());
            _livingQuery = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithDisabled<AgentDeath>()
                .WithNone<AgentUntouchable>());
            _walkerQuery = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentVelocity>()
                .WithDisabled<AgentDeath>()
                .WithNone<AgentUntouchable>());
            _unmarkedQuery = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithDisabled<AgentDeath, AgentMark>()
                .WithNone<AgentUntouchable>());
            _bodyQuery = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentLocomotion, AgentActivity>()
                .WithDisabled<AgentDeath>()
                .WithNone<AgentUntouchable>());
            _sweepQuery = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentLocomotion, AgentActivity>()
                .WithDisabled<AgentDeath>());
            _queriesWorld = world;
        }

        private static World _queriesWorld;
        private static EntityQuery _stateQuery;
        private static EntityQuery _settingsQuery;

        /// <summary>Los vivos a los que se puede matar.</summary>
        private static EntityQuery _livingQuery;

        /// <summary>Los mismos, con lo deprisa que van.</summary>
        private static EntityQuery _walkerQuery;

        /// <summary>Los vivos a los que se puede matar, sin los marcados (ya van a caer).</summary>
        private static EntityQuery _unmarkedQuery;

        /// <summary>Los mismos que <see cref="_livingQuery"/>, con lo que ocupa su cuerpo.</summary>
        private static EntityQuery _bodyQuery;

        /// <summary>Todos los vivos, también los intocables, con lo que ocupa su cuerpo.</summary>
        private static EntityQuery _sweepQuery;
    }
}
