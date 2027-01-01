using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Agujeros negros: frenan y arrastran un poco a los vivos (a los que ya han atrapado los lleva <see cref="CrowdHole"/>) hacia un punto, girando un poco y sin despegarlos del suelo. Quien lo quiera
    /// abierto lo pide cada fotograma (<see cref="Request"/>); sin peticiones no hace nada. Va después de andar, así que gana al paso
    /// de cada uno.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(CrowdLocomotionSystem))]
    [UpdateBefore(typeof(AgentDeathSystem))]
    public partial class CrowdVortexSystem : SystemBase
    {
        private struct Vortex
        {
            public float3 Center;
            public float Radius;
            public float Speed;
        }

        /// <summary>Cuánto pierde el paso quien está dentro (por segundo): si no, los que huyen se escapaban por el borde.</summary>
        private const float Stumble = 6f;

        /// <summary>Lo que tira en el borde, respecto al centro.</summary>
        private const float RimPull = 0.7f;

        private static readonly List<Vortex> Requests = new List<Vortex>();

        /// <param name="center">En el suelo.</param>
        /// <param name="speed">A cuánto (m/s) los arrastra.</param>
        public static void Request(float3 center, float radius, float speed) =>
            Requests.Add(new Vortex { Center = center, Radius = radius, Speed = speed });

        protected override void OnUpdate()
        {
            if (Requests.Count == 0)
            {
                return;
            }

            var vortices = new NativeArray<Vortex>(Requests.Count, Allocator.TempJob);
            for (int i = 0; i < vortices.Length; i++)
            {
                vortices[i] = Requests[i];
            }

            Requests.Clear();
            Dependency = new DragJob { Vortices = vortices, DeltaTime = math.min(SystemAPI.Time.DeltaTime, 0.05f) }.ScheduleParallel(Dependency);
            vortices.Dispose(Dependency);
        }

        protected override void OnDestroy() => Requests.Clear();

        [BurstCompile]
        [WithAll(typeof(CrowdAgent))]
        [WithDisabled(typeof(AgentDeath))]
        [WithNone(typeof(AgentUntouchable))]
        private partial struct DragJob : IJobEntity
        {
            [ReadOnly] public NativeArray<Vortex> Vortices;
            public float DeltaTime;

            private void Execute(Entity entity, ref LocalTransform transform, ref AgentVelocity velocity, in AgentActivity activity)
            {
                if (activity.IsPlaced)
                {
                    return; // Sentado: lo coloca su sitio.
                }

                for (int v = 0; v < Vortices.Length; v++)
                {
                    Vortex vortex = Vortices[v];
                    float2 offset = transform.Position.xz - vortex.Center.xz;
                    float distance = math.length(offset);
                    if (distance >= vortex.Radius)
                    {
                        continue;
                    }

                    // Cada uno acaba en su sitio, repartidos por el centro: todos en el mismo punto se atravesaban.
                    float own = math.frac(entity.Index * 0.6180339f);
                    float core = vortex.Radius * math.lerp(0.12f, 0.55f, math.sqrt(own));
                    float2 outward = math.normalizesafe(offset, new float2(1f, 0f));
                    float pull = vortex.Speed * math.lerp(1f, RimPull, distance / vortex.Radius) * DeltaTime;
                    float kept = distance > core ? math.max(core, distance - pull) : distance;
                    float turn = vortex.Speed * 0.2f * DeltaTime / math.max(1f, kept);
                    math.sincos(turn, out float sin, out float cos);
                    outward = new float2(outward.x * cos - outward.y * sin, outward.x * sin + outward.y * cos);
                    transform.Position.xz = vortex.Center.xz + outward * kept;
                    velocity.Value *= math.exp(-Stumble * DeltaTime);
                }
            }
        }
    }
}
