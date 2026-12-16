using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Avanza la fase de la animación de cada agente según la distancia que recorre de verdad:
    /// quien va lento da pasos lentos y quien está parado no mueve los pies (sin patinar).
    /// Con varios andares horneados, cada agente usa el que mejor encaja con su velocidad de crucero (lento,
    /// normal, brioso) y, si está muy asustado, el de huida. Todos empiezan con el mismo pie, así que al cambiar
    /// de andar se conserva la fase.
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
                FearEnabled = settings.FearEnabled,
                Clips = SystemAPI.GetComponentLookup<AgentAnimationClip>(false),
            }.ScheduleParallel(state.Dependency);
        }
    }

    [BurstCompile]
    [WithAll(typeof(CrowdAgent), typeof(AgentAnimationClip))]
    [WithDisabled(typeof(AgentDeath))] // La fase de los muertos la lleva AgentDeathSystem (animación de muerte).
    public partial struct AdvanceAnimationPhaseJob : IJobEntity
    {
        /// <summary>Pánico (como en CrowdLocomotionSystem) a partir del cual se huye corriendo, y por debajo del cual se deja.</summary>
        private const float FleeEnterPanic = 0.5f;
        private const float FleeExitPanic = 0.3f;

        public float DeltaTime;
        public uint Seed;
        public bool FearEnabled;

        // El andar se escribe solo cuando cambia: es una propiedad del material por instancia (_AnimClip) y, escrita
        // cada frame, Entities Graphics la subiría a la GPU para los 20.000 aunque casi nunca cambie.
        [Unity.Collections.NativeDisableParallelForRestriction] public ComponentLookup<AgentAnimationClip> Clips;

        private void Execute(
            Entity entity,
            ref AgentAnimationPhase phase,
            in AgentAnimationGait gait,
            in AgentVelocity velocity,
            in AgentLocomotion locomotion,
            in AgentFear fear,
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
            int current = (int)Clips.GetRefRO(entity).ValueRO.Value;
            int walk = SelectWalk(current, gait, locomotion.PreferredSpeed / strideScale, fear.Value);
            if (walk != current)
            {
                Clips.GetRefRW(entity).ValueRW.Value = walk;
            }

            float cyclesPerMeter = gait.WalkClipCount > 1 ? gait.WalkCyclesPerMeter[walk] : gait.CyclesPerMeter;
            float cyclesPerSecond = math.length(velocity.Value) * cyclesPerMeter / strideScale;
            phase.Value = math.frac(phase.Value + cyclesPerSecond * DeltaTime);
        }

        private int SelectWalk(int current, in AgentAnimationGait gait, float preferredSpeed, float fearValue)
        {
            int count = math.min(gait.WalkClipCount, 4);
            if (count <= 1)
            {
                return 0;
            }

            if (FearEnabled && gait.FleeClip >= 0 && gait.FleeClip < count)
            {
                float panic = math.saturate(fearValue * 1.4f);
                if (panic > (current == gait.FleeClip ? FleeExitPanic : FleeEnterPanic))
                {
                    return gait.FleeClip;
                }
            }

            // El andar cuya velocidad natural se parece más a la de crucero del agente: así se reproduce casi a su
            // ritmo de diseño (el lento no corre a saltitos ni el brioso va a cámara lenta).
            int best = 0;
            float bestError = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (i == gait.FleeClip)
                {
                    continue;
                }

                float error = math.abs(gait.WalkNaturalSpeeds[i] - preferredSpeed);
                if (error < bestError)
                {
                    bestError = error;
                    best = i;
                }
            }

            return best;
        }
    }
}
