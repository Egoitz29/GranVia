using Unity.Burst;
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
    /// Sangre (T12, en prueba). Recoge cada frame, con Burst, dónde hay que dibujar sangre: una
    /// salpicadura en el instante de la muerte y, cuando el cuerpo ya está en el suelo, una mancha
    /// bajo él. El dibujo lo hace el juego (<c>BloodStains</c>), que lee <see cref="GetEvents"/> después
    /// de la simulación. Si nadie los lee, los eventos se descartan al frame siguiente.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentDeathSystem))]
    public partial class CrowdBloodEventSystem : SystemBase
    {
        /// <summary>
        /// Segundos tras la muerte hasta dejar la mancha (lo que tarda en caer) si cae rígido. Con ragdoll se espera
        /// a que el cuerpo llegue al suelo: un golpe puede lanzarlo a varios metros.
        /// </summary>
        private const float StainDelay = 1.1f;

        /// <summary>Distancia aproximada de los pies al centro del cuerpo tumbado, a escala 1.</summary>
        private const float BodyCenterDistance = 0.85f;

        /// <summary>Dónde (respecto a los pies, a escala 1) y cuándo toca el suelo el cuerpo en cada animación de muerte.</summary>
        private struct Landings
        {
            public int Count;
            public float4 X;
            public float4 Z;
            public float4 Time;
        }

        private Landings _landings;
        private EntityQuery _deadQuery;
        private NativeList<CrowdBloodEvent> _events;

        /// <summary>
        /// Si está desactivado no se dejan manchas (la sangre está quitada). Los avisos de cada muerte
        /// (<see cref="CrowdBloodEvent.IsStain"/> = false) salen siempre: también los usan las almas.
        /// </summary>
        public bool CollectStains { get; set; } = true;

        /// <summary>
        /// Lee de las animaciones horneadas dónde acaba tumbado el cuerpo, para que el charco de los que mueren sin
        /// ragdoll salga debajo. Sin llamarlo (o sin animaciones de muerte) se estima con la dirección de caída.
        /// </summary>
        public void Configure(CrowdAnimationProfile profile)
        {
            _landings = default;
            Material material = profile == null ? null : profile.HasLowLevel ? profile.LowMaterial : profile.Material;
            var texture = material != null ? material.GetTexture("_VatPositionTex") as Texture2D : null;
            if (texture == null || !texture.isReadable)
            {
                return;
            }

            // Dónde está cada vértice en la textura: los repetidos comparten sitio (UV0.x, ver CrowdVatBaker).
            Vector2[] vertices = (profile.HasLowLevel ? profile.LowMesh : profile.Mesh).uv;
            int rowsPerFrame = (int)material.GetFloat("_VatRowsPerFrame");
            Vector4 starts = material.GetVector("_VatDeathStartFrames");
            Vector4 counts = material.GetVector("_VatDeathFrameCounts");
            NativeArray<half4> texels = texture.GetPixelData<half4>(0);
            _landings.Count = math.min(profile.DeathClipCount, 4);
            for (int clip = 0; clip < _landings.Count; clip++)
            {
                int frames = math.max((int)counts[clip], 1);
                float3 end = MeanPosition(texels, ((int)starts[clip] + frames - 1) * rowsPerFrame * texture.width, vertices);

                // Está en el suelo desde el último fotograma en que su centro aún iba claramente más alto que al final.
                int landed = frames - 1;
                while (landed > 0
                       && MeanPosition(texels, ((int)starts[clip] + landed - 1) * rowsPerFrame * texture.width, vertices).y < end.y + 0.12f)
                {
                    landed--;
                }

                _landings.X[clip] = end.x;
                _landings.Z[clip] = end.z;
                _landings.Time[clip] = profile.DeathDuration(clip) * landed / math.max(frames - 1, 1);
            }
        }

        private static float3 MeanPosition(NativeArray<half4> texels, int first, Vector2[] vertices)
        {
            float3 sum = float3.zero;
            foreach (Vector2 vertex in vertices)
            {
                sum += ((float4)texels[first + (int)vertex.x]).xyz;
            }

            return sum / math.max(vertices.Length, 1);
        }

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
                Landings = _landings,
                EntityHandle = GetEntityTypeHandle(),
                DeathHandle = GetComponentTypeHandle<AgentDeath>(),
                TransformHandle = GetComponentTypeHandle<LocalTransform>(true),
                RagdolledHandle = GetComponentTypeHandle<AgentRagdolled>(true),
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
            public Landings Landings;
            [ReadOnly] public EntityTypeHandle EntityHandle;
            public ComponentTypeHandle<AgentDeath> DeathHandle;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
            [ReadOnly] public ComponentTypeHandle<AgentRagdolled> RagdolledHandle;
            public float DeltaTime;
            public float StainDelay;
            public float BodyCenterDistance;
            public bool CollectStains;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(EntityHandle);
                NativeArray<AgentDeath> deaths = chunk.GetNativeArray(ref DeathHandle);
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref TransformHandle);
                bool ragdolled = chunk.Has(ref RagdolledHandle);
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
                            Agent = entities[i],
                            Position = new float3(transform.Position.x, death.StartHeight + 1.2f * transform.Scale, transform.Position.z),
                            Scale = transform.Scale,
                            IsStain = false,
                            Generation = death.ContagionGeneration,
                            Bloodless = death.Bloodless,
                        });
                        death.BloodStage = 1;
                    }

                    // Sin sangre: ya ha avisado de la muerte; no deja mancha.
                    if (death.Bloodless)
                    {
                        death.BloodStage = 2;
                        deaths[i] = death;
                        continue;
                    }

                    death.BloodTimer += DeltaTime;
                    if (!CollectStains)
                    {
                        deaths[i] = death;
                        continue;
                    }

                    // Muertos por animación (sin ragdoll): cada una cae a su ritmo y en su sitio.
                    int clip = math.clamp(death.DeathClip, 0, 3);
                    bool animated = Landings.Count > 0;
                    float delay = animated ? Landings.Time[clip] : StainDelay;
                    if (death.HasLanded || (!ragdolled && death.BloodTimer >= delay))
                    {
                        float2 center;
                        if (death.HasLanded)
                        {
                            center = death.LandedCenter.xz;
                        }
                        else if (animated)
                        {
                            var offset = new float3(Landings.X[clip], 0f, Landings.Z[clip]);
                            center = transform.Position.xz + math.rotate(transform.Rotation, offset * transform.Scale).xz;
                        }
                        else
                        {
                            // Hacia donde cae: el eje de caída es arriba × dirección.
                            float3 fall = math.normalizesafe(math.cross(death.FallAxis, new float3(0f, 1f, 0f)));
                            center = transform.Position.xz + fall.xz * (BodyCenterDistance * transform.Scale);
                        }

                        Events.Add(new CrowdBloodEvent
                        {
                            Agent = entities[i],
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
