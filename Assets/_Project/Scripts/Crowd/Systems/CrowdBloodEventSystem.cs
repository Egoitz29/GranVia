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
    /// Sangre (T12, en prueba). Recoge cada frame, con Burst, dónde hay que dibujar sangre: una
    /// salpicadura en el instante de la muerte y, cuando el cuerpo ya está en el suelo, una mancha
    /// bajo él. El dibujo lo hace el juego (<c>BloodStains</c>), que lee <see cref="GetEvents"/> después
    /// de la simulación. Si nadie los lee, los eventos se descartan al frame siguiente.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentDeathSystem))]
    public partial class CrowdBloodEventSystem : SystemBase
    {
        /// <summary>Segundos tras la muerte hasta dejar la mancha (lo que tarda en caer).</summary>
        private const float StainDelay = 1.1f;

        /// <summary>Distancia aproximada de los pies al centro del cuerpo tumbado, a escala 1.</summary>
        private const float BodyCenterDistance = 0.85f;

        private EntityQuery _deadQuery;
        private NativeList<CrowdBloodEvent> _events;

        /// <summary>
        /// Si está desactivado no se dejan manchas (la sangre está quitada). Los avisos de cada muerte
        /// (<see cref="CrowdBloodEvent.IsStain"/> = false) salen siempre: también los usan las almas.
        /// </summary>
        public bool CollectStains { get; set; } = true;

        protected override void OnCreate()
        {
            _deadQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithAllRW<AgentDeath>()
                .Build(this);
            _events = new NativeList<CrowdBloodEvent>(256, Allocator.Persistent);
        }

        protected override void OnDestroy()
        {
            Dependency.Complete();
            _events.Dispose();
        }

        protected override void OnUpdate()
        {
            Dependency.Complete();
            _events.Clear();
            if (_deadQuery.IsEmpty)
            {
                return;
            }

            Dependency = new CollectBloodJob
            {
                Events = _events,
                DeathHandle = GetComponentTypeHandle<AgentDeath>(),
                TransformHandle = GetComponentTypeHandle<LocalTransform>(true),
                DeltaTime = SystemAPI.Time.DeltaTime,
                StainDelay = StainDelay,
                CollectStains = CollectStains,
                BodyCenterDistance = BodyCenterDistance,
            }.Schedule(_deadQuery, Dependency);
        }

        /// <summary>Eventos de sangre de este frame. Espera a que el job termine.</summary>
        public NativeArray<CrowdBloodEvent> GetEvents()
        {
            Dependency.Complete();
            return _events.AsArray();
        }

        [BurstCompile]
        private struct CollectBloodJob : IJobChunk
        {
            public NativeList<CrowdBloodEvent> Events;
            public ComponentTypeHandle<AgentDeath> DeathHandle;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
            public float DeltaTime;
            public float StainDelay;
            public float BodyCenterDistance;
            public bool CollectStains;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<AgentDeath> deaths = chunk.GetNativeArray(ref DeathHandle);
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref TransformHandle);
                var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (enumerator.NextEntityIndex(out int i))
                {
                    AgentDeath death = deaths[i];
                    if (death.BloodStage >= 2 || (death.BloodStage == 1 && !CollectStains))
                    {
                        continue;
                    }

                    LocalTransform transform = transforms[i];
                    if (death.BloodStage == 0)
                    {
                        Events.Add(new CrowdBloodEvent
                        {
                            Position = new float3(transform.Position.x, death.StartHeight + 1.2f * transform.Scale, transform.Position.z),
                            Scale = transform.Scale,
                            IsStain = false,
                            Generation = death.ContagionGeneration,
                        });
                        death.BloodStage = 1;
                    }

                    death.BloodTimer += DeltaTime;
                    if (!CollectStains)
                    {
                        deaths[i] = death;
                        continue;
                    }

                    if (death.BloodTimer >= StainDelay || (death.HasBodyPlacement && death.BloodTimer >= 0.4f))
                    {
                        float2 center;
                        if (death.HasBodyPlacement)
                        {
                            center = death.BodyCenter;
                        }
                        else
                        {
                            // Hacia donde cae: el eje de caída es arriba × dirección.
                            float3 fall = math.normalizesafe(math.cross(death.FallAxis, new float3(0f, 1f, 0f)));
                            center = transform.Position.xz + fall.xz * (BodyCenterDistance * transform.Scale);
                        }

                        Events.Add(new CrowdBloodEvent
                        {
                            Position = new float3(center.x, death.StartHeight, center.y),
                            Scale = transform.Scale,
                            IsStain = true,
                        });
                        death.BloodStage = 2;
                    }

                    deaths[i] = death;
                }
            }
        }
    }
}
