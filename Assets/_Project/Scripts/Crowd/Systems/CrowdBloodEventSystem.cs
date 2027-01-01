using GranVia.Core;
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
    /// de la simulación. Los eventos llegan con un frame de retraso (doble búfer): así leerlos no obliga a
    /// esperar a los jobs de la multitud. Si nadie los lee, se descartan al frame siguiente.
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

        /// <summary>Tamaño de cada uno de los dos charcos de un partido por la guadaña (~0,7: entre los dos, el área de uno).</summary>
        private const float SplitStainScale = 0.7f;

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

        /// <summary>Los que recoge el job de este frame.</summary>
        private NativeList<CrowdBloodEvent> _events;

        /// <summary>Los del frame anterior, ya terminados: los que devuelve <see cref="GetEvents"/>.</summary>
        private NativeList<CrowdBloodEvent> _ready;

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
                _landings.Time[clip] = profile.DeathDuration(clip) / AdvanceDyingAgentsJob.DeathAnimationSpeed * landed / math.max(frames - 1, 1);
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
                .WithNone<AgentLimp>() // Los que lleva un agujero negro aún no han muerto.
                .Build(this);
            _events = new NativeList<CrowdBloodEvent>(256, Allocator.Persistent);
            _ready = new NativeList<CrowdBloodEvent>(256, Allocator.Persistent);
        }

        protected override void OnDestroy()
        {
            Dependency.Complete();
            _events.Dispose();
            _ready.Dispose();
        }

        protected override void OnUpdate()
        {
            // Sin esperar en ningún momento: antes se completaba aquí todo lo anterior (dirección de 50 000 peatones
            // incluida) y el hilo principal se quedaba parado ~3,5 ms. Los jobs del frame anterior ya están
            // completados (SystemBase lo hace antes de cada OnUpdate): su lista pasa a ser la que lee el juego y la
            // otra se vacía, en un job encadenado, para recoger las de este frame.
            (_events, _ready) = (_ready, _events);
            Dependency = new ClearEventsJob { Events = _events }.Schedule(Dependency);

            // IsEmpty miraría los bits de AgentDeath y obligaría a esperar a quien los escribe; esto solo mira chunks.
            if (_deadQuery.IsEmptyIgnoreFilter)
            {
                return;
            }

            Dependency = new CollectBloodJob
            {
                Street = SystemAPI.TryGetSingleton(out CrowdEnvironment environment) ? environment.HeightField : default,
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

        /// <summary>
        /// Eventos de sangre que se recogieron en el frame anterior (cada uno sale una sola vez). No espera a nada.
        /// Valen hasta la siguiente actualización de la multitud.
        /// </summary>
        public NativeArray<CrowdBloodEvent> GetEvents()
        {
            return _ready.AsArray();
        }

        [BurstCompile]
        private struct ClearEventsJob : IJob
        {
            public NativeList<CrowdBloodEvent> Events;

            public void Execute()
            {
                Events.Clear();
            }
        }

        [BurstCompile]
        private struct CollectBloodJob : IJobChunk
        {
            public NativeList<CrowdBloodEvent> Events;
            public Landings Landings;
            [ReadOnly] public BlobAssetReference<WalkableHeightField> Street;
            [ReadOnly] public EntityTypeHandle EntityHandle;
            public ComponentTypeHandle<AgentDeath> DeathHandle;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
            [ReadOnly] public ComponentTypeHandle<AgentRagdolled> RagdolledHandle;
            public float DeltaTime;
            public float StainDelay;
            public float BodyCenterDistance;
            public bool CollectStains;

            /// <summary>
            /// Un punto del suelo. No vale la altura a la que tenía los pies al morir: quien anda sobre otros muertos va hasta 18 cm
            /// más alto, y su charco se quedaba en el aire, cruzando los cuerpos.
            /// </summary>
            private float3 OnStreet(float2 point, float feet) =>
                new float3(point.x, Street.IsCreated ? Street.Value.SampleHeight(point) : feet, point.y);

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
                            Magic = death.Infects || death.Bloodless, // Las armas ni infectan ni matan sin sangre.
                            OwnSplash = death.OwnSplash,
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

                        // Partido por la guadaña: un charco más pequeño bajo cada mitad (entre los dos, como uno entero).
                        bool split = death.HasLanded && death.LandedSplit;
                        float stainScale = split ? transform.Scale * SplitStainScale : transform.Scale;
                        Events.Add(new CrowdBloodEvent
                        {
                            Agent = entities[i],
                            Position = OnStreet(center, death.StartHeight),
                            Scale = stainScale,
                            IsStain = true,
                        });

                        if (split)
                        {
                            Events.Add(new CrowdBloodEvent
                            {
                                Agent = entities[i],
                                Position = OnStreet(death.LandedUpperCenter.xz, death.StartHeight),
                                Scale = stainScale,
                                IsStain = true,
                            });
                        }

                        death.BloodStage = 2;
                    }

                    deaths[i] = death;
                }
            }
        }
    }
}
