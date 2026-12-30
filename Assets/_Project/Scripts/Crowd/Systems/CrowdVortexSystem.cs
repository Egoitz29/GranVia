using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Agujeros negros: arrastran a los vivos hacia un punto, girando, y cerca del centro los levantan del suelo. Quien lo quiera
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
            public float Lift;
        }

        private static readonly List<Vortex> Requests = new List<Vortex>();

        /// <param name="center">En el suelo.</param>
        /// <param name="speed">A cuánto (m/s) los arrastra.</param>
        /// <param name="lift">Cuánto (m) los levanta en el centro.</param>
        public static void Request(float3 center, float radius, float speed, float lift) =>
            Requests.Add(new Vortex { Center = center, Radius = radius, Speed = speed, Lift = lift });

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

            private void Execute(Entity entity, ref LocalTransform transform, in AgentActivity activity)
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

                    // Cada uno acaba en su sitio de la bola, no todos en el mismo punto.
                    float own = math.frac(entity.Index * 0.6180339f);
                    float core = 0.35f + 1.3f * own;
                    float2 outward = math.normalizesafe(offset, new float2(1f, 0f));
                    float pull = vortex.Speed * math.lerp(1f, 0.45f, distance / vortex.Radius) * DeltaTime;
                    float kept = distance > core ? math.max(core, distance - pull) : distance;
                    float turn = vortex.Speed * 0.35f * DeltaTime / math.max(1f, kept);
                    math.sincos(turn, out float sin, out float cos);
                    outward = new float2(outward.x * cos - outward.y * sin, outward.x * sin + outward.y * cos);
                    transform.Position.xz = vortex.Center.xz + outward * kept;
                    float near = 1f - math.saturate(kept / 4f);
                    transform.Position.y += vortex.Lift * near * (0.35f + 1.1f * math.frac(own * 7.13f));
                }
            }
        }
    }
}
