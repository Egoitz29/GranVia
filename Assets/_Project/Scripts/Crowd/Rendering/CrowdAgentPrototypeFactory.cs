using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Crea la entidad prototipo de un peatón: componentes de simulación + componentes de
    /// render de Entities Graphics (dibujado instanciado por GPU vía BatchRendererGroup).
    /// El prototipo lleva la etiqueta <see cref="Prefab"/>: no se simula ni se dibuja, solo se clona.
    /// </summary>
    public static class CrowdAgentPrototypeFactory
    {
        public static Entity Create(EntityManager entityManager, Mesh mesh, Material material, CrowdRenderConfig renderConfig)
        {
            Entity prototype = entityManager.CreateEntity();
            entityManager.SetName(prototype, "CrowdAgentPrototype");

            var renderDescription = new RenderMeshDescription(
                shadowCastingMode: renderConfig.ShadowCasting,
                receiveShadows: renderConfig.ReceiveShadows);
            // Índice 0: malla de la multitud (lejos). Índice 1, si existe: malla detallada para los
            // peatones cerca de la cámara (CrowdDetailLevelSystem cambia entre ambas).
            var renderMeshArray = renderConfig.UsesNearDetail
                ? new RenderMeshArray(
                    new[] { material, renderConfig.AnimationProfile.NearMaterial },
                    new[] { mesh, renderConfig.AnimationProfile.NearMesh })
                : new RenderMeshArray(new[] { material }, new[] { mesh });

            RenderMeshUtility.AddComponents(
                prototype,
                entityManager,
                renderDescription,
                renderMeshArray,
                MaterialMeshInfo.FromRenderMeshArrayIndices(0, 0));

            entityManager.AddComponentData(prototype, LocalTransform.Identity);
            entityManager.AddComponentData(prototype, new LocalToWorld { Value = float4x4.identity });

            entityManager.AddComponent<CrowdAgent>(prototype);
            entityManager.AddComponentData(prototype, new AgentVelocity());
            entityManager.AddComponentData(prototype, new AgentLocomotion());
            entityManager.AddComponentData(prototype, new AgentNavigation { RouteIndex = AgentNavigation.Unassigned });
            entityManager.AddComponentData(prototype, new AgentRandom());
            entityManager.AddComponentData(prototype, new AgentFade { Value = 1f });
            entityManager.AddComponentData(prototype, new AgentFadeDirection { Value = 0f });
            entityManager.AddComponentData(prototype, new AgentTint { Value = LivingTint(material) });
            entityManager.AddComponentData(prototype, new AgentDeath());
            entityManager.SetComponentEnabled<AgentDeath>(prototype, false); // Nace vivo.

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
