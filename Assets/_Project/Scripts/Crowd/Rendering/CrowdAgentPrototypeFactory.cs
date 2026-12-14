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
            var renderMeshArray = new RenderMeshArray(new[] { material }, new[] { mesh });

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

            if (renderConfig.UsesAnimatedModel)
            {
                entityManager.AddComponentData(prototype, new AgentAnimationPhase { Value = AgentAnimationPhase.Uninitialized });
                entityManager.AddComponentData(prototype, new AgentAnimationGait
                {
                    CyclesPerMeter = 1f / renderConfig.AnimationProfile.CycleDistance,
                });
            }

            entityManager.AddComponent<Prefab>(prototype);
            return prototype;
        }
    }
}
