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
        public static Entity Create(EntityManager entityManager, Mesh mesh, Material material, CrowdRenderConfig renderConfig,
            CrowdLookBook looks = null)
        {
            Entity prototype = entityManager.CreateEntity();
            entityManager.SetName(prototype, "CrowdAgentPrototype");

            var renderDescription = new RenderMeshDescription(
                shadowCastingMode: renderConfig.ShadowCasting,
                receiveShadows: renderConfig.ReceiveShadows);
            // Un material por nivel: el 0 es el de media distancia y después, si existen, el detallado (cerca de la
            // cámara) y el mínimo (lejos); CrowdDetailLevelSystem elige entre ellos (ver GetLevelIndices). Las mallas van
            // en el mismo orden, con todas las siluetas de cada nivel seguidas (ver MeshIndex).
            var materials = new System.Collections.Generic.List<Material>();
            var meshes = new System.Collections.Generic.List<Mesh>();
            void AddLevel(Mesh levelMesh, Material levelMaterial)
            {
                materials.Add(looks != null ? looks.Colorize(levelMaterial) : levelMaterial);
                if (looks != null)
                {
                    meshes.AddRange(looks.BuildLevel(levelMesh));
                }
                else
                {
                    meshes.Add(levelMesh);
                }
            }

            AddLevel(mesh, material);
            GetLevelIndices(renderConfig, out int nearIndex, out int lowIndex);
            if (nearIndex >= 0)
            {
                AddLevel(renderConfig.AnimationProfile.NearMesh, renderConfig.AnimationProfile.NearMaterial);
            }

            if (lowIndex >= 0)
            {
                AddLevel(renderConfig.AnimationProfile.LowMesh, renderConfig.AnimationProfile.LowMaterial);
            }

            if (looks?.CameoMaterial != null)
            {
                materials.Add(looks.Colorize(looks.CameoMaterial)); // Ver CameoIndex: sus mallas ya van en cada nivel.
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
            entityManager.AddComponentData(prototype, new AgentActivity { Place = AgentActivity.NoPlace });
            entityManager.AddComponentData(prototype, new AgentRandom());
            entityManager.AddComponentData(prototype, new AgentFade { Value = 1f });
            entityManager.AddComponentData(prototype, new AgentFadeDirection { Value = 0f });
            entityManager.AddComponentData(prototype, new AgentTint { Value = LivingTint(material) });
            entityManager.AddComponentData(prototype, new AgentGrey());
            entityManager.AddComponentData(prototype, new AgentCut());
            entityManager.AddComponentData(prototype, new AgentDeath());
            entityManager.SetComponentEnabled<AgentDeath>(prototype, false); // Nace vivo.
            entityManager.AddComponentData(prototype, new AgentMark());
            entityManager.SetComponentEnabled<AgentMark>(prototype, false); // Y sin marcar.
            entityManager.AddComponentData(prototype, new AgentFear());
            entityManager.AddComponentData(prototype, new AgentSilhouette());
            if (looks != null)
            {
                entityManager.AddComponentData(prototype, new AgentLook());
            }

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

        /// <summary>Índice del nivel de media distancia en el <see cref="RenderMeshArray"/> del prototipo.</summary>
        public const int MidIndex = 0;

        /// <summary>Posición en el <see cref="RenderMeshArray"/> de la malla de una silueta en un nivel.</summary>
        public static int MeshIndex(int level, int silhouette, int silhouettes) => level * silhouettes + silhouette;

        /// <summary>Índices de los niveles cercano y mínimo (el de su material en el <see cref="RenderMeshArray"/>), o -1 si no hay.</summary>
        public static void GetLevelIndices(CrowdRenderConfig renderConfig, out int nearIndex, out int lowIndex)
        {
            int next = MidIndex + 1;
            nearIndex = renderConfig.UsesNearDetail ? next++ : -1;
            lowIndex = renderConfig.UsesLowDetail ? next : -1;
        }

        /// <summary>El material de los cameos: detrás de los de los niveles.</summary>
        public static int CameoIndex(CrowdRenderConfig renderConfig) =>
            MidIndex + 1 + (renderConfig.UsesNearDetail ? 1 : 0) + (renderConfig.UsesLowDetail ? 1 : 0);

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
