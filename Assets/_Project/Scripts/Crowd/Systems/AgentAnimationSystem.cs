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
    ///
    /// Va justo después de las muertes y antes del contagio, la sangre y el miedo: su job solo mira si el agente está
    /// muerto, y detrás de esos sistemas (que también escriben <see cref="AgentDeath"/>) tenía que esperarlos a todos,
    /// y el dibujado de la multitud, a él. Lo que contagia el frame lo recoge el siguiente.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(CrowdLocomotionSystem))]
    [UpdateAfter(typeof(AgentDeathSystem))]
    [UpdateBefore(typeof(AgentContagionSystem))]
    [UpdateBefore(typeof(CrowdBloodEventSystem))]
    [UpdateBefore(typeof(AgentFearSystem))]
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

        /// <summary>Los dos momentos del paso con los pies casi juntos y en el suelo: en ellos se queda quien se para.</summary>
        private const float FirstStance = AgentAnimationPhase.Stance;
        private const float SecondStance = 0.57f;

        /// <summary>Ciclos por segundo del último paso antes de quedarse parado.</summary>
        private const float SettleSpeed = 0.7f;

        /// <summary>Por debajo de esta velocidad (m/s) ya no da pasos: junta los pies en vez de quedarse con uno en el aire.</summary>
        private const float StillSpeed = 0.12f;

        private void Execute(
            Entity entity,
            ref AgentAnimationPhase phase,
            in AgentAnimationGait gait,
            in AgentVelocity velocity,
            in AgentActivity activity,
            in LocalTransform transform)
        {
            if (activity.IsAnimated)
            {
                return; // Sentado, charlando...: la lleva AgentActivitySystem.
            }

            if (phase.Value < 0f)
            {
                // Fase inicial distinta por agente para que no caminen todos al compás.
                uint hash = math.hash(new uint2((uint)entity.Index, Seed));
                phase.Value = (hash & 0xFFFFFF) / (float)0x1000000;
            }

            float speed = math.length(velocity.Travel);
            if (speed < StillSpeed)
            {
                float toStance = math.min(math.frac(FirstStance - phase.Value + 1f), math.frac(SecondStance - phase.Value + 1f));
                phase.Value = math.frac(phase.Value + math.min(toStance, SettleSpeed * DeltaTime));
                return;
            }

            // Un agente más grande da zancadas proporcionalmente más largas.
            float strideScale = math.max(transform.Scale, 0.01f);
            float cyclesPerSecond = speed * gait.CyclesPerMeter / strideScale;
            phase.Value = math.frac(phase.Value + cyclesPerSecond * DeltaTime);
        }
    }
}
