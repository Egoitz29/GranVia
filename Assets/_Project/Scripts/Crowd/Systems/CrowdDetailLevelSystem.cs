using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Nivel de detalle de los peatones: los que están cerca de la cámara se dibujan con la malla
    /// detallada del perfil VAT y el resto con la reducida. Las dos comparten animación, fase y
    /// propiedades por instancia, así que el cambio no se nota más allá del detalle.
    ///
    /// Usa histéresis (<see cref="CrowdRenderConfig.NearDetailHysteresis"/>) para que un peatón en el
    /// límite no alterne de malla cada frame. Se activa cuando <see cref="CrowdSimulationBootstrap"/>
    /// llama a <see cref="Configure"/> con un perfil que tiene nivel cercano.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(CrowdLocomotionSystem))]
    public partial class CrowdDetailLevelSystem : SystemBase
    {
        /// <summary>Posición en el <see cref="RenderMeshArray"/> del prototipo (ver CrowdAgentPrototypeFactory).</summary>
        private const int FarIndex = 0;
        private const int NearIndex = 1;

        private bool _active;
        private float _enterDistanceSq;
        private float _exitDistanceSq;

        public void Configure(CrowdRenderConfig config)
        {
            _active = config != null && config.UsesNearDetail;
            if (!_active)
            {
                return;
            }

            float enter = config.NearDetailDistance;
            float exit = enter + config.NearDetailHysteresis;
            _enterDistanceSq = enter * enter;
            _exitDistanceSq = exit * exit;
        }

        protected override void OnUpdate()
        {
            if (!_active)
            {
                return;
            }

            Camera camera = Camera.main;
            if (camera == null)
            {
                return;
            }

            Dependency = new SelectDetailJob
            {
                CameraPosition = camera.transform.position,
                EnterDistanceSq = _enterDistanceSq,
                ExitDistanceSq = _exitDistanceSq,
                Far = MaterialMeshInfo.FromRenderMeshArrayIndices(FarIndex, FarIndex),
                Near = MaterialMeshInfo.FromRenderMeshArrayIndices(NearIndex, NearIndex),
            }.ScheduleParallel(Dependency);
        }

        [BurstCompile]
        [WithAll(typeof(CrowdAgent))]
        private partial struct SelectDetailJob : IJobEntity
        {
            public float3 CameraPosition;
            public float EnterDistanceSq;
            public float ExitDistanceSq;
            public MaterialMeshInfo Far;
            public MaterialMeshInfo Near;

            private void Execute(ref MaterialMeshInfo meshInfo, in LocalTransform transform)
            {
                bool isNear = meshInfo.Mesh == Near.Mesh;
                float distanceSq = math.distancesq(transform.Position, CameraPosition);
                bool wantNear = isNear ? distanceSq < ExitDistanceSq : distanceSq < EnterDistanceSq;
                if (wantNear == isNear)
                {
                    return;
                }

                MaterialMeshInfo target = wantNear ? Near : Far;
                meshInfo.Material = target.Material;
                meshInfo.Mesh = target.Mesh;
            }
        }
    }
}
