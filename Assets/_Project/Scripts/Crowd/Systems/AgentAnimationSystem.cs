using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Avanza la fase de la animación de cada agente según la distancia que recorre de verdad:
    /// quien va lento da pasos lentos y quien está parado no mueve los pies (sin patinar).
    /// Solo afecta a agentes con modelo animado (componente <see cref="AgentAnimationPhase"/>).
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(CrowdLocomotionSystem))]
    [BurstCompile]
    public partial struct AgentAnimationSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<CrowdSimulationSettings>();
            state.RequireForUpdate<AgentAnimationPhase>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdSimulationSettings settings = SystemAPI.GetSingleton<CrowdSimulationSettings>();
            float deltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime);

            state.Dependency = new AdvanceAnimationPhaseJob
            {
                DeltaTime = deltaTime,
                Seed = settings.RandomSeed,
            }.ScheduleParallel(state.Dependency);
        }
    }

    [BurstCompile]
    [WithAll(typeof(CrowdAgent))]
    [WithDisabled(typeof(AgentDeath))] // La fase de los muertos la lleva AgentDeathSystem (animación de muerte).
    public partial struct AdvanceAnimationPhaseJob : IJobEntity
    {
        public float DeltaTime;
        public uint Seed;

        private void Execute(
            Entity entity,
            ref AgentAnimationPhase phase,
            in AgentAnimationGait gait,
            in AgentVelocity velocity,
            in LocalTransform transform)
        {
            if (phase.Value < 0f)
            {
                // Fase inicial distinta por agente para que no caminen todos al compás.
                uint hash = math.hash(new uint2((uint)entity.Index, Seed));
                phase.Value = (hash & 0xFFFFFF) / (float)0x1000000;
            }

            // Un agente más grande da zancadas proporcionalmente más largas.
            float strideScale = math.max(transform.Scale, 0.01f);
            float cyclesPerSecond = math.length(velocity.Value) * gait.CyclesPerMeter / strideScale;
            phase.Value = math.frac(phase.Value + cyclesPerSecond * DeltaTime);
        }
    }
}
