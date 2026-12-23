using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Pone en marcha a la multitud. A cada peatón le hace seguidos todos los pasos de andar, en su orden: a dónde va
    /// (<see cref="AgentNavigationStep"/>), los sitios que usa (<see cref="UsePlacesStep"/>), lo que hace por la calle
    /// (<see cref="AgentActionSystem.ActStep"/>), cómo se mueve (<see cref="SteerAgentsStep"/>) y por dónde va de su paso
    /// (<see cref="AnimationPhaseStep"/>). Cada paso lo prepara su sistema, y <see cref="CrowdLocomotionSystem"/> los junta.
    ///
    /// Antes eran cinco jobs, y cada uno volvía a recorrer a los 50.000 peatones. Con las cuentas tan cortas, casi todo el
    /// tiempo se iba en traer otra vez sus datos a la caché del núcleo al que le tocaban. El resultado es exactamente el
    /// mismo: ningún paso mira a los demás (eso ya viene hecho de <see cref="CrowdNeighborSystem"/>).
    /// </summary>
    [BurstCompile]
    internal unsafe struct WalkCrowdJob : IJobChunk
    {
        // Los que hay que dar este frame.
        public bool Navigates;
        public bool UsesPlaces;
        public bool Acts;
        public bool Steers;
        public bool Animates;

        public AgentNavigationStep Navigation;
        public UsePlacesStep Places;
        public AgentActionSystem.ActStep Action;
        public SteerAgentsStep Steering;
        public AnimationPhaseStep Animation;

        [ReadOnly] public EntityTypeHandle EntityHandle;
        [ReadOnly] public ComponentTypeHandle<AgentDeath> DeathHandle;
        [ReadOnly] public ComponentTypeHandle<AgentSlot> SlotHandle;
        [ReadOnly] public ComponentTypeHandle<AgentFear> FearHandle;
        [ReadOnly] public ComponentTypeHandle<AgentAnimationGait> GaitHandle;
        public ComponentTypeHandle<AgentNavigation> NavigationHandle;
        public ComponentTypeHandle<AgentActivity> ActivityHandle;
        public ComponentTypeHandle<AgentAction> ActionHandle;
        public ComponentTypeHandle<AgentLocomotion> LocomotionHandle;
        public ComponentTypeHandle<AgentRandom> RandomHandle;
        public ComponentTypeHandle<AgentVelocity> VelocityHandle;
        public ComponentTypeHandle<LocalTransform> TransformHandle;
        public ComponentTypeHandle<AgentFade> FadeHandle;
        public ComponentTypeHandle<AgentFadeDirection> FadeDirectionHandle;
        public ComponentTypeHandle<AgentAnimationPhase> PhaseHandle;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            AgentVelocity* velocities = chunk.GetComponentDataPtrRW(ref VelocityHandle);
            EnabledMask dead = chunk.GetEnabledMask(ref DeathHandle);
            int* living = stackalloc int[TypeManager.MaximumChunkCapacity];
            int count = 0;
            for (int i = 0; i < chunk.Count; i++)
            {
                if (!dead[i])
                {
                    living[count++] = i;
                }
                else if (Steers)
                {
                    // Un muerto se queda quieto donde cayó (los vivos le pasan por encima, ver MeasureNeighborsJob).
                    velocities[i].Value = float2.zero;
                }
            }

            if (count == 0)
            {
                return;
            }

            Entity* entities = chunk.GetEntityDataPtrRO(EntityHandle);
            AgentSlot* slots = chunk.GetComponentDataPtrRO(ref SlotHandle);
            AgentFear* fears = chunk.GetComponentDataPtrRO(ref FearHandle);
            AgentNavigation* navigations = chunk.GetComponentDataPtrRW(ref NavigationHandle);
            AgentActivity* activities = chunk.GetComponentDataPtrRW(ref ActivityHandle);
            AgentLocomotion* locomotions = chunk.GetComponentDataPtrRW(ref LocomotionHandle);
            AgentRandom* randoms = chunk.GetComponentDataPtrRW(ref RandomHandle);
            LocalTransform* transforms = chunk.GetComponentDataPtrRW(ref TransformHandle);

            // Los que puede no haber (el paso y las acciones, solo si el modelo se anima).
            AgentFade* fades = chunk.GetComponentDataPtrRW(ref FadeHandle);
            AgentFadeDirection* fadeDirections = chunk.GetComponentDataPtrRW(ref FadeDirectionHandle);
            AgentAction* actions = chunk.GetComponentDataPtrRW(ref ActionHandle);
            AgentAnimationPhase* phases = chunk.GetComponentDataPtrRW(ref PhaseHandle);
            AgentAnimationGait* gaits = chunk.GetComponentDataPtrRO(ref GaitHandle);
            bool navigates = Navigates && fades != null && fadeDirections != null;
            bool acts = actions != null && phases != null;
            bool animates = Animates && acts && gaits != null;

            for (int k = 0; k < count; k++)
            {
                int i = living[k];
                if (navigates)
                {
                    Navigation.Execute(entities[i], ref navigations[i], ref locomotions[i], ref randoms[i], ref velocities[i],
                        ref transforms[i], ref fades[i], ref fadeDirections[i], activities[i]);
                }

                if (UsesPlaces && acts)
                {
                    Places.Execute(entities[i], ref activities[i], ref navigations[i], ref velocities[i], ref transforms[i],
                        ref phases[i], ref randoms[i], locomotions[i], fears[i], actions[i]);
                }

                if (Acts && acts)
                {
                    Action.Execute(ref actions[i], ref navigations[i], ref locomotions[i], ref randoms[i], ref phases[i],
                        ref transforms[i], velocities[i], activities[i], fears[i]);
                }

                if (Steers)
                {
                    Steering.Execute(ref transforms[i], ref velocities[i], slots[i], locomotions[i], navigations[i], fears[i], activities[i]);
                }

                if (animates)
                {
                    Animation.Execute(entities[i], ref phases[i], ref actions[i], gaits[i], velocities[i], activities[i], transforms[i]);
                }
            }
        }
    }
}
