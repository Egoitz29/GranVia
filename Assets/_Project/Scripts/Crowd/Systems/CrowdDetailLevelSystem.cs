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
    ///
    /// Va después de las muertes: las dos leen o escriben la posición, así que una espera a la otra, y en este orden
    /// el paso de los que caen (cortísimo) va primero y las matrices de dibujado no esperan a este.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(CrowdLocomotionSystem))]
    [UpdateAfter(typeof(AgentDeathSystem))]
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
        private float _freeCameraRenderDistance;

        /// <summary>
        /// La cámara libre está activa: se usa <see cref="CrowdRenderConfig.FreeCameraRenderDistance"/> en vez de
        /// <see cref="CrowdRenderConfig.MaxRenderDistance"/>. Lo pone el jugador al cambiar de modo; sin jugador la
        /// cámara es libre.
        /// </summary>
        public static bool FreeCamera = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => FreeCamera = true;
        private int3 _levelIndices; // Nivel del RenderMeshArray para cerca, media y lejos (el de media si falta).
        private int _silhouettes = 1;
        private int _firstCameo = int.MaxValue;
        private EntityQuery _query;

        protected override void OnCreate()
        {
            _query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentSilhouette>()
                .WithAllRW<MaterialMeshInfo>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .Build(this);
        }

        /// <param name="silhouettes">Siluetas distintas por nivel (ver <see cref="CrowdLookBook"/>).</param>
        /// <param name="firstCameo">Desde esta silueta son cameos: su malla y su material no cambian con la distancia.</param>
        public void Configure(CrowdRenderConfig config, int silhouettes = 1, int firstCameo = int.MaxValue)
        {
            _firstCameo = firstCameo;
            _active = false;
            _silhouettes = math.max(silhouettes, 1);
            if (config == null)
            {
                return;
            }

            CrowdAgentPrototypeFactory.GetLevelIndices(config, out int nearIndex, out int lowIndex);
            _maxRenderDistance = config.MaxRenderDistance;
            _freeCameraRenderDistance = config.FreeCameraRenderDistance;
            _hysteresis = config.NearDetailHysteresis;
            _boundaries = new float3(
                nearIndex >= 0 ? config.NearDetailDistance : -1f,
                lowIndex >= 0 ? config.LowDetailDistance : float.PositiveInfinity,
                float.PositiveInfinity);

            int mid = CrowdAgentPrototypeFactory.MidIndex;
            _levelIndices = new int3(nearIndex >= 0 ? nearIndex : mid, mid, lowIndex >= 0 ? lowIndex : mid);
            _active = nearIndex >= 0 || lowIndex >= 0 || _maxRenderDistance > 0f || _freeCameraRenderDistance > 0f;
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
            float maxRenderDistance = FreeCamera ? _freeCameraRenderDistance : _maxRenderDistance;
            if (maxRenderDistance > 0f)
            {
                // Desde arriba se espera ver toda la calle: la ocultación se aleja con la altura.
                float ground = 0f;
                if (SystemAPI.TryGetSingleton(out CrowdEnvironment environment) && environment.HeightField.IsCreated)
                {
                    ground = environment.HeightField.Value.SampleHeight(cameraPosition.xz);
                }

                boundaries.z = maxRenderDistance + 3f * math.max(0f, cameraPosition.y - ground - 10f);
            }

            Dependency = new SelectDetailJob
            {
                MeshInfoHandle = GetComponentTypeHandle<MaterialMeshInfo>(),
                TransformHandle = GetComponentTypeHandle<LocalTransform>(true),
                CameraPosition = cameraPosition,
                Boundaries = boundaries,
                Hysteresis = _hysteresis,
                SilhouetteHandle = GetComponentTypeHandle<AgentSilhouette>(true),
                LevelIndices = _levelIndices,
                Silhouettes = _silhouettes,
                FirstCameo = _firstCameo,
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
            [ReadOnly] public ComponentTypeHandle<AgentSilhouette> SilhouetteHandle;
            public int3 LevelIndices;
            public int Silhouettes;
            public int FirstCameo;

            public unsafe void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                // Se lee sin pedir escritura: pedirla marca el chunk como cambiado aunque nadie cambie de nivel, y
                // Entities Graphics revisa entonces mallas y materiales de los 50 000 cada frame. El array de escritura
                // solo se pide cuando alguien del chunk cambia de malla de verdad.
                MaterialMeshInfo* stored = chunk.GetComponentDataPtrRO(ref MeshInfoHandle);
                NativeArray<MaterialMeshInfo> meshInfos = default;
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref TransformHandle);
                NativeArray<AgentSilhouette> silhouettes = chunk.GetNativeArray(ref SilhouetteHandle);

                // Cada nivel tiene su material, así que el material dice en qué nivel está.
                int near = MaterialMeshInfo.ArrayIndexToStaticIndex(LevelIndices.x);
                int mid = MaterialMeshInfo.ArrayIndexToStaticIndex(LevelIndices.y);
                int low = MaterialMeshInfo.ArrayIndexToStaticIndex(LevelIndices.z);

                for (int i = 0; i < chunk.Count; i++)
                {
                    bool visible = chunk.IsComponentEnabled(ref MeshInfoHandle, i);
                    MaterialMeshInfo meshInfo = stored[i];
                    bool cameo = silhouettes[i].Index >= FirstCameo;
                    int current = !visible ? HiddenLevel
                        : cameo ? LowLevel // Solo importa si se ve o no.
                        : meshInfo.Material == near && near != mid ? NearLevel
                        : meshInfo.Material == low && low != mid ? LowLevel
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

                    if (cameo)
                    {
                        continue;
                    }

                    int level = LevelIndices[wanted];
                    MaterialMeshInfo target = MaterialMeshInfo.FromRenderMeshArrayIndices(
                        level, CrowdAgentPrototypeFactory.MeshIndex(level, silhouettes[i].Index, Silhouettes));
                    if (meshInfo.Mesh != target.Mesh || meshInfo.Material != target.Material)
                    {
                        if (!meshInfos.IsCreated)
                        {
                            meshInfos = chunk.GetNativeArray(ref MeshInfoHandle);
                        }

                        meshInfo.Material = target.Material;
                        meshInfo.Mesh = target.Mesh;
                        meshInfos[i] = meshInfo;
                    }
                }
            }
        }
    }
}
