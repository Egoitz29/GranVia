using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Crea la entidad prototipo de un peatón, con sus componentes de simulación y de aspecto. De dibujarlo se encarga
    /// <see cref="CrowdRenderer"/>.
    /// El prototipo lleva la etiqueta <see cref="Prefab"/>: no se simula ni se dibuja, solo se clona.
    /// </summary>
    public static class CrowdAgentPrototypeFactory
    {
        public static Entity Create(EntityManager entityManager, Material material, CrowdRenderConfig renderConfig)
        {
            Entity prototype = entityManager.CreateEntity();
            entityManager.SetName(prototype, "CrowdAgentPrototype");

            entityManager.AddComponentData(prototype, LocalTransform.Identity);

            entityManager.AddComponent<CrowdAgent>(prototype);
            entityManager.AddComponentData(prototype, new AgentSlot());
            entityManager.AddComponentData(prototype, new AgentVelocity());
            entityManager.AddComponentData(prototype, new AgentLocomotion());
            entityManager.AddComponentData(prototype, new AgentNavigation { RouteIndex = AgentNavigation.Unassigned });
            entityManager.AddComponentData(prototype, new AgentActivity { Place = AgentActivity.NoPlace });
            entityManager.AddComponentData(prototype, new AgentAction());
            entityManager.AddComponentData(prototype, new AgentRandom());
            entityManager.AddComponentData(prototype, new AgentFade { Value = 1f });
            entityManager.AddComponentData(prototype, new AgentFadeDirection { Value = 0f });
            entityManager.AddComponentData(prototype, new AgentTint { Value = LivingTint(material) });
            entityManager.AddComponentData(prototype, new AgentGrey());
            entityManager.AddComponentData(prototype, new AgentCut());
            entityManager.AddComponentData(prototype, new AgentDeath());
            entityManager.SetComponentEnabled<AgentDeath>(prototype, false); // Nace vivo.
            entityManager.AddComponentData(prototype, new AgentLimp());
            entityManager.SetComponentEnabled<AgentLimp>(prototype, false);
            entityManager.AddComponentData(prototype, new AgentMark());
            entityManager.SetComponentEnabled<AgentMark>(prototype, false); // Y sin marcar.
            entityManager.AddComponentData(prototype, new AgentFear());
            entityManager.AddComponentData(prototype, new AgentSilhouette());
            entityManager.AddComponentData(prototype, new AgentLook());
            entityManager.AddComponentData(prototype, new AgentDetail { Value = AgentDetail.Mid });
            if (renderConfig.UsesAnimatedModel)
            {
                entityManager.AddComponentData(prototype, new AgentAnimationPhase { Value = AgentAnimationPhase.Uninitialized });
                entityManager.AddComponentData(prototype, new AgentAnimationGait
                {
                    CyclesPerMeter = 1f / renderConfig.AnimationProfile.CycleDistance,
                    DeathDurations = DeathDurations(renderConfig.AnimationProfile),
                    DeathClipCount = math.min(renderConfig.AnimationProfile.DeathClipCount, 4),
                });
            }

            entityManager.AddComponent<Prefab>(prototype);
            return prototype;
        }

        private static float4 DeathDurations(CrowdAnimationProfile profile)
        {
            float4 durations = float4.zero;
            for (int i = 0; i < math.min(profile.DeathClipCount, 4); i++)
            {
                durations[i] = profile.DeathDuration(i);
            }

            return durations;
        }

        /// <summary>Color base del material en espacio lineal, que es como lo espera el shader por instancia.</summary>
        private static float4 LivingTint(Material material)
        {
            const string BaseColorProperty = "_BaseColor";
            if (material == null || !material.HasColor(BaseColorProperty))
            {
                return new float4(1f);
            }

            Color linear = material.GetColor(BaseColorProperty).linear;
            return new float4(linear.r, linear.g, linear.b, linear.a);
        }
    }
}
