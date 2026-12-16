using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Nivel de detalle de los peatones según su distancia a la cámara:
    ///  - cerca: malla detallada del perfil VAT (si la tiene),
    ///  - media distancia: malla reducida,
    ///  - lejos: malla mínima (si la tiene), que es la que usa la mayor parte de la multitud,
    ///  - más allá de <see cref="CrowdRenderConfig.MaxRenderDistance"/>: no se dibuja (se desactiva
    ///    <see cref="MaterialMeshInfo"/>, sin cambios estructurales).
    /// Todas las mallas comparten animación, fase y propiedades por instancia, así que el cambio
    /// no se nota más allá del detalle.
    ///
    /// Cada límite tiene histéresis (<see cref="CrowdRenderConfig.NearDetailHysteresis"/>) para que un
    /// peatón en el borde no alterne cada frame. Con la cámara en alto (vista aérea) la distancia de
    /// ocultación crece con la altura, para seguir viendo la multitud entera desde arriba.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(CrowdLocomotionSystem))]
    public partial class CrowdDetailLevelSystem : SystemBase
    {
        private const int NearLevel = 0;
        private const int MidLevel = 1;
        private const int LowLevel = 2;
        private const int HiddenLevel = 3;

        private bool _active;
        private float3 _boundaries; // Distancias cerca|media, media|lejos, lejos|oculto (infinito = no existe).
        private float _hysteresis;
        private float _maxRenderDistance;
        private MaterialMeshInfo _near;
        private MaterialMeshInfo _mid;
        private MaterialMeshInfo _low;
        private EntityQuery _query;

        protected override void OnCreate()
        {
            _query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform>()
                .WithAllRW<MaterialMeshInfo>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .Build(this);
        }

        public void Configure(CrowdRenderConfig config)
        {
            _active = false;
            if (config == null)
            {
                return;
            }

            CrowdAgentPrototypeFactory.GetLevelIndices(config, out int nearIndex, out int lowIndex);
            _maxRenderDistance = config.MaxRenderDistance;
            _hysteresis = config.NearDetailHysteresis;
            _boundaries = new float3(
                nearIndex >= 0 ? config.NearDetailDistance : -1f,
                lowIndex >= 0 ? config.LowDetailDistance : float.PositiveInfinity,
                float.PositiveInfinity);

            int mid = CrowdAgentPrototypeFactory.MidIndex;
            _mid = MaterialMeshInfo.FromRenderMeshArrayIndices(mid, mid);
            _near = nearIndex >= 0 ? MaterialMeshInfo.FromRenderMeshArrayIndices(nearIndex, nearIndex) : _mid;
            _low = lowIndex >= 0 ? MaterialMeshInfo.FromRenderMeshArrayIndices(lowIndex, lowIndex) : _mid;
            _active = nearIndex >= 0 || lowIndex >= 0 || _maxRenderDistance > 0f;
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

            float3 cameraPosition = camera.transform.position;
            float3 boundaries = _boundaries;
            if (_maxRenderDistance > 0f)
            {
                // Desde arriba se espera ver toda la calle: la ocultación se aleja con la altura.
                float ground = 0f;
                if (SystemAPI.TryGetSingleton(out CrowdEnvironment environment) && environment.HeightField.IsCreated)
                {
                    ground = environment.HeightField.Value.SampleHeight(cameraPosition.xz);
                }

                boundaries.z = _maxRenderDistance + 3f * math.max(0f, cameraPosition.y - ground - 10f);
            }

            Dependency = new SelectDetailJob
            {
                MeshInfoHandle = GetComponentTypeHandle<MaterialMeshInfo>(),
                TransformHandle = GetComponentTypeHandle<LocalTransform>(true),
                CameraPosition = cameraPosition,
                Boundaries = boundaries,
                Hysteresis = _hysteresis,
                Near = _near,
                Mid = _mid,
                Low = _low,
            }.ScheduleParallel(_query, Dependency);
        }

        [BurstCompile]
        private struct SelectDetailJob : IJobChunk
        {
            public ComponentTypeHandle<MaterialMeshInfo> MeshInfoHandle;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
            public float3 CameraPosition;
            public float3 Boundaries;
            public float Hysteresis;
            public MaterialMeshInfo Near;
            public MaterialMeshInfo Mid;
            public MaterialMeshInfo Low;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<MaterialMeshInfo> meshInfos = chunk.GetNativeArray(ref MeshInfoHandle);
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref TransformHandle);

                for (int i = 0; i < chunk.Count; i++)
                {
                    bool visible = chunk.IsComponentEnabled(ref MeshInfoHandle, i);
                    MaterialMeshInfo meshInfo = meshInfos[i];
                    int current = !visible ? HiddenLevel
                        : meshInfo.Mesh == Near.Mesh && Near.Mesh != Mid.Mesh ? NearLevel
                        : meshInfo.Mesh == Low.Mesh && Low.Mesh != Mid.Mesh ? LowLevel
                        : MidLevel;

                    // Para alejarse de nivel hay que pasar el límite más el margen; para acercarse basta el límite.
                    float distance = math.distance(transforms[i].Position, CameraPosition);
                    int wanted = NearLevel;
                    for (int b = 0; b < 3; b++)
                    {
                        float boundary = Boundaries[b] + (current <= b ? Hysteresis : 0f);
                        if (distance > boundary)
                        {
                            wanted = b + 1;
                        }
                    }

                    if (wanted == current)
                    {
                        continue;
                    }

                    if (wanted == HiddenLevel)
                    {
                        chunk.SetComponentEnabled(ref MeshInfoHandle, i, false);
                        continue;
                    }

                    if (!visible)
                    {
                        chunk.SetComponentEnabled(ref MeshInfoHandle, i, true);
                    }

                    MaterialMeshInfo target = wanted == NearLevel ? Near : wanted == LowLevel ? Low : Mid;
                    if (meshInfo.Mesh != target.Mesh || meshInfo.Material != target.Material)
                    {
                        meshInfo.Material = target.Material;
                        meshInfo.Mesh = target.Mesh;
                        meshInfos[i] = meshInfo;
                    }
                }
            }
        }
    }
}
