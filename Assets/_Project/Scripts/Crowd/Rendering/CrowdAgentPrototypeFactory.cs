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
            // Índice 0: malla de media distancia. Después, si existen, la detallada (cerca de la cámara)
            // y la mínima (lejos); CrowdDetailLevelSystem elige entre ellas (ver GetLevelIndices).
            var materials = new System.Collections.Generic.List<Material> { material };
            var meshes = new System.Collections.Generic.List<Mesh> { mesh };
            GetLevelIndices(renderConfig, out int nearIndex, out int lowIndex);
            if (nearIndex >= 0)
            {
                materials.Add(renderConfig.AnimationProfile.NearMaterial);
                meshes.Add(renderConfig.AnimationProfile.NearMesh);
            }

            if (lowIndex >= 0)
            {
                materials.Add(renderConfig.AnimationProfile.LowMaterial);
                meshes.Add(renderConfig.AnimationProfile.LowMesh);
            }

            var renderMeshArray = new RenderMeshArray(materials.ToArray(), meshes.ToArray());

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
            entityManager.AddComponentData(prototype, new AgentMark());
            entityManager.SetComponentEnabled<AgentMark>(prototype, false); // Y sin marcar.
            entityManager.AddComponentData(prototype, new AgentFear());

            if (renderConfig.UsesAnimatedModel)
            {
                CrowdAnimationProfile profile = renderConfig.AnimationProfile;
                int walkClipCount = math.min(profile.WalkClipCount, 4);
                float4 walkCyclesPerMeter = float4.zero;
                float4 walkNaturalSpeeds = float4.zero;
                for (int i = 0; i < walkClipCount; i++)
                {
                    walkCyclesPerMeter[i] = 1f / Mathf.Max(profile.WalkCycleDistance(i), 0.05f);
                    walkNaturalSpeeds[i] = profile.WalkNaturalSpeed(i);
                }

                entityManager.AddComponentData(prototype, new AgentAnimationPhase { Value = AgentAnimationPhase.Uninitialized });
                entityManager.AddComponentData(prototype, new AgentAnimationClip { Value = 0f });
                entityManager.AddComponentData(prototype, new AgentAnimationGait
                {
                    CyclesPerMeter = 1f / profile.CycleDistance,
                    WalkCyclesPerMeter = walkCyclesPerMeter,
                    WalkNaturalSpeeds = walkNaturalSpeeds,
                    WalkClipCount = walkClipCount,
                    FleeClip = profile.FleeClip,
                    DeathDurations = DeathDurations(profile),
                    DeathClipCount = math.min(profile.DeathClipCount, 4),
                });
            }

            entityManager.AddComponent<Prefab>(prototype);
            return prototype;
        }

        /// <summary>Índice de la malla de media distancia en el <see cref="RenderMeshArray"/> del prototipo.</summary>
        public const int MidIndex = 0;

        /// <summary>Índices de las mallas cercana y mínima en el <see cref="RenderMeshArray"/>, o -1 si no hay.</summary>
        public static void GetLevelIndices(CrowdRenderConfig renderConfig, out int nearIndex, out int lowIndex)
        {
            int next = MidIndex + 1;
            nearIndex = renderConfig.UsesNearDetail ? next++ : -1;
            lowIndex = renderConfig.UsesLowDetail ? next : -1;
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
