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

        /// <summary>Lo mismo cuando se para a hacer algo.</summary>
        private const float StopSpeed = 1.1f;

        /// <summary>Por debajo de esta velocidad (m/s) ya no da pasos: junta los pies en vez de quedarse con uno en el aire.</summary>
        private const float StillSpeed = 0.12f;

        private void Execute(
            Entity entity,
            ref AgentAnimationPhase phase,
            ref AgentAction action,
            in AgentAnimationGait gait,
            in AgentVelocity velocity,
            in AgentActivity activity,
            in LocalTransform transform)
        {
            if (activity.IsAnimated || action.IsStanding)
            {
                return; // Sentado, charlando, haciéndose un selfie...: la llevan AgentActivitySystem y AgentActionSystem.
            }

            if (phase.Value < 0f && !AgentAnimationPhase.IsGesture(phase.Value))
            {
                // Fase inicial distinta por agente para que no caminen todos al compás.
                uint hash = math.hash(new uint2((uint)entity.Index, Seed));
                phase.Value = (hash & 0xFFFFFF) / (float)0x1000000;
            }

            float current = AgentAnimationPhase.WalkPhase(phase.Value);
            if (action.IsStopping)
            {
                // Se para a hacer algo: junta los pies en la pose de la que salen los gestos.
                float left = math.frac(FirstStance - current + 1f);
                phase.Value = left > 0.9999f ? FirstStance : math.frac(current + math.min(left, StopSpeed * DeltaTime));
                return;
            }

            float speed = math.length(velocity.Travel);
            if (speed < StillSpeed)
            {
                float toStance = math.min(math.frac(FirstStance - current + 1f), math.frac(SecondStance - current + 1f));
                Write(math.frac(current + math.min(toStance, SettleSpeed * DeltaTime)), current, entity, ref phase, ref action);
                return;
            }

            // Un agente más grande da zancadas proporcionalmente más largas.
            float strideScale = math.max(transform.Scale, 0.01f);
            float cyclesPerMeter = action.Current == CrowdAction.Jog ? 1f / CrowdActionTable.JogCycleDistance : gait.CyclesPerMeter;
            float cyclesPerSecond = speed * cyclesPerMeter / strideScale;
            Write(math.frac(current + cyclesPerSecond * DeltaTime), current, entity, ref phase, ref action);
        }

        /// <summary>Guarda el momento del paso; si hace algo mientras anda, en la animación de esa acción.</summary>
        private void Write(float next, float current, Entity entity, ref AgentAnimationPhase phase, ref AgentAction action)
        {
            if (action.Current == CrowdAction.None)
            {
                phase.Value = next;
                return;
            }

            if (next < current - 0.5f)
            {
                action.Step(math.hash(new uint3((uint)entity.Index, (uint)action.Current, math.asuint(next))));
            }

            phase.Value = AgentAnimationPhase.Action(action.Current, next);
        }
    }
}
