using System.Threading;
using GranVia.Core;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Decide qué se dibuja de cada peatón y se lo pasa a <see cref="CrowdRenderer"/>, en una sola pasada.
    ///
    /// La malla va según la distancia a la cámara:
    ///  - cerca: malla detallada del perfil VAT (si la tiene),
    ///  - media distancia: malla reducida,
    ///  - lejos: malla mínima (si la tiene), que es la que usa la mayor parte de la multitud,
    ///  - más allá de <see cref="CrowdRenderConfig.MaxRenderDistance"/>: no se dibuja.
    /// Todas las mallas comparten animación, fase y propiedades por instancia, así que el cambio
    /// no se nota más allá del detalle.
    ///
    /// Cada límite tiene histéresis (<see cref="CrowdRenderConfig.NearDetailHysteresis"/>) para que un
    /// peatón en el borde no alterne cada frame. Con la cámara en alto (vista aérea) la distancia de
    /// ocultación crece con la altura, para seguir viendo la multitud entera desde arriba.
    ///
    /// Va con el dibujado, detrás de la simulación y de LateUpdate: así sale en este frame lo que los scripts hayan
    /// tocado (el gris de un toque, por ejemplo).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class CrowdDetailLevelSystem : SystemBase
    {
        private CrowdRenderer _renderer;
        private CrowdDrawCatalog _catalog;
        private float3 _cameraPosition;
        private float3 _boundaries; // Distancias cerca|media, media|lejos, lejos|oculto (infinito = no existe).
        private float _hysteresis;
        private float _maxRenderDistance;
        private float _freeCameraRenderDistance;
        private float _actionDistance;
        private uint _paintedVersion;
        private EntityQuery _everyone;
        private EntityQuery _drawn;

        /// <summary>
        /// La cámara libre está activa: se usa <see cref="CrowdRenderConfig.FreeCameraRenderDistance"/> en vez de
        /// <see cref="CrowdRenderConfig.MaxRenderDistance"/>. Lo pone el jugador al cambiar de modo; sin jugador la
        /// cámara es libre.
        /// </summary>
        public static bool FreeCamera = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => FreeCamera = true;

        protected override void OnCreate()
        {
            _everyone = new EntityQueryBuilder(Allocator.Temp).WithAll<CrowdAgent, AgentSlot>().Build(this);
            _drawn = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentSlot, LocalTransform, AgentSilhouette, AgentAction>()
                .WithAll<AgentFade, AgentLook, AgentTint, AgentGrey, AgentCut>()
                .WithAllRW<AgentDetail>()
                .WithNone<AgentRagdolled>() // Los dibuja su muñeco.
                .Build(this);
        }

        /// <summary>Empieza a dibujar a la gente con <paramref name="renderer"/>.</summary>
        public void Configure(CrowdRenderer renderer, CrowdRenderConfig config, in CrowdDrawCatalog catalog)
        {
            _renderer = renderer;
            _catalog = catalog;
            _maxRenderDistance = config.MaxRenderDistance;
            _freeCameraRenderDistance = config.FreeCameraRenderDistance;
            _hysteresis = config.NearDetailHysteresis;
            _actionDistance = catalog.HasActions ? config.ActionDistance : -1f;
            _boundaries = new float3(
                config.UsesNearDetail ? config.NearDetailDistance : -1f,
                config.UsesLowDetail ? config.LowDetailDistance : float.PositiveInfinity,
                float.PositiveInfinity);
        }

        /// <summary>Deja de dibujar: el <see cref="CrowdRenderer"/> va a desaparecer.</summary>
        public void Shutdown() => _renderer = null;

        protected override void OnUpdate()
        {
            if (_renderer == null)
            {
                return;
            }

            Camera camera = Camera.main;
            if (camera != null)
            {
                _cameraPosition = camera.transform.position;
            }

            float3 boundaries = _boundaries;
            boundaries.xy = math.select(boundaries.xy, boundaries.xy * GraphicsLimits.CrowdDetail, boundaries.xy > 0f);
            float maxRenderDistance = FreeCamera ? _freeCameraRenderDistance : _maxRenderDistance * GraphicsLimits.CrowdDistance;
            if (maxRenderDistance > 0f)
            {
                // Desde arriba se espera ver toda la calle: la ocultación se aleja con la altura.
                float ground = 0f;
                if (SystemAPI.TryGetSingleton(out CrowdEnvironment environment) && environment.HeightField.IsCreated)
                {
                    ground = environment.HeightField.Value.SampleHeight(_cameraPosition.xz);
                }

                boundaries.z = maxRenderDistance + 3f * math.max(0f, _cameraPosition.y - ground - 10f);
            }

            AllocatorManager.AllocatorHandle frameMemory = World.UpdateAllocator.ToAllocator;
            NativeArray<CrowdBounds> bounds = CollectionHelper.CreateNativeArray<CrowdBounds>(
                _drawn.CalculateChunkCountWithoutFiltering(), frameMemory, NativeArrayOptions.UninitializedMemory);
            NativeArray<int> firstIndices = _drawn.CalculateBaseEntityIndexArrayAsync(frameMemory, Dependency, out JobHandle indexed);
            CrowdDrawFrame frame = _renderer.Begin(
                _everyone.CalculateEntityCountWithoutFiltering(), _drawn.CalculateEntityCountWithoutFiltering());
            Dependency = new PrepareJob
            {
                Frame = frame,
                Bounds = bounds,
                FirstIndices = firstIndices,
                Catalog = _catalog,
                LocalCenter = _renderer.LocalBounds.center,
                LocalExtents = _renderer.LocalBounds.extents,
                CameraPosition = _cameraPosition,
                Boundaries = boundaries,
                Hysteresis = _hysteresis,
                ActionDistance = _actionDistance,
                PaintedVersion = _paintedVersion,
                DetailHandle = GetComponentTypeHandle<AgentDetail>(),
                SlotHandle = GetComponentTypeHandle<AgentSlot>(true),
                TransformHandle = GetComponentTypeHandle<LocalTransform>(true),
                SilhouetteHandle = GetComponentTypeHandle<AgentSilhouette>(true),
                ActionHandle = GetComponentTypeHandle<AgentAction>(true),
                PhaseHandle = GetComponentTypeHandle<AgentAnimationPhase>(true),
                FadeHandle = GetComponentTypeHandle<AgentFade>(true),
                LookHandle = GetComponentTypeHandle<AgentLook>(true),
                TintHandle = GetComponentTypeHandle<AgentTint>(true),
                GreyHandle = GetComponentTypeHandle<AgentGrey>(true),
                CutHandle = GetComponentTypeHandle<AgentCut>(true),
            }.ScheduleParallel(_drawn, indexed);
            _renderer.End(Dependency, bounds);

            // Lo que cambie un script antes de que se actualice otro sistema lleva todavía esta misma versión.
            _paintedVersion = GlobalSystemVersion - 1;
        }

        [BurstCompile]
        private unsafe struct PrepareJob : IJobChunk
        {
            public CrowdDrawFrame Frame;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<CrowdBounds> Bounds;
            [ReadOnly] public NativeArray<int> FirstIndices;
            public CrowdDrawCatalog Catalog;
            public float3 LocalCenter;
            public float3 LocalExtents;
            public float3 CameraPosition;
            public float3 Boundaries;
            public float Hysteresis;
            public float ActionDistance;
            public uint PaintedVersion;
            public ComponentTypeHandle<AgentDetail> DetailHandle;
            [ReadOnly] public ComponentTypeHandle<AgentSlot> SlotHandle;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> TransformHandle;
            [ReadOnly] public ComponentTypeHandle<AgentSilhouette> SilhouetteHandle;
            [ReadOnly] public ComponentTypeHandle<AgentAction> ActionHandle;
            [ReadOnly] public ComponentTypeHandle<AgentAnimationPhase> PhaseHandle;
            [ReadOnly] public ComponentTypeHandle<AgentFade> FadeHandle;
            [ReadOnly] public ComponentTypeHandle<AgentLook> LookHandle;
            [ReadOnly] public ComponentTypeHandle<AgentTint> TintHandle;
            [ReadOnly] public ComponentTypeHandle<AgentGrey> GreyHandle;
            [ReadOnly] public ComponentTypeHandle<AgentCut> CutHandle;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                AgentDetail* details = chunk.GetComponentDataPtrRW(ref DetailHandle);
                AgentSlot* slots = chunk.GetComponentDataPtrRO(ref SlotHandle);
                LocalTransform* transforms = chunk.GetComponentDataPtrRO(ref TransformHandle);
                AgentSilhouette* silhouettes = chunk.GetComponentDataPtrRO(ref SilhouetteHandle);
                AgentAction* actions = chunk.GetComponentDataPtrRO(ref ActionHandle);
                AgentAnimationPhase* phases = chunk.GetComponentDataPtrRO(ref PhaseHandle); // null si el modelo no se anima.
                AgentFade* fades = chunk.GetComponentDataPtrRO(ref FadeHandle);
                CrowdDrawable* drawable = Frame.Drawables + FirstIndices[unfilteredChunkIndex];
                CrowdBounds bounds = CrowdBounds.Empty;

                for (int i = 0; i < chunk.Count; i++, drawable++)
                {
                    LocalTransform transform = transforms[i];
                    var axes = new float3x3(transform.Rotation);
                    drawable->Center = transform.Position + transform.Scale * math.mul(axes, LocalCenter);
                    drawable->Extents = transform.Scale * math.mul(new float3x3(math.abs(axes.c0), math.abs(axes.c1), math.abs(axes.c2)), LocalExtents);
                    bounds.Include(drawable->Center, drawable->Extents);

                    byte detail = SelectDetail(details[i].Value, math.distance(transform.Position, CameraPosition), actions[i]);
                    details[i].Value = detail;
                    drawable->Prop = CrowdDrawable.Nothing;
                    if (detail == AgentDetail.Hidden)
                    {
                        drawable->Body = CrowdDrawable.Nothing;
                        continue;
                    }

                    if (detail == AgentDetail.Acting)
                    {
                        drawable->Body = Catalog.ActingBody(silhouettes[i].Index);
                        drawable->Prop = Catalog.Prop(actions[i]);
                    }
                    else
                    {
                        drawable->Body = Catalog.Body(detail, silhouettes[i].Index);
                    }

                    int slot = slots[i].Value;
                    drawable->Slot = slot;
                    Frame.Transforms[slot] = transform;
                    Frame.Phases[slot] = new float2(phases != null ? phases[i].Value : 0f, fades[i].Value);
                }

                Bounds[unfilteredChunkIndex] = bounds;
                Paint(chunk, slots);
            }

            private readonly byte SelectDetail(byte shown, float distance, in AgentAction action)
            {
                bool wasActing = shown == AgentDetail.Acting;
                if (wasActing)
                {
                    shown = distance > Boundaries.x + Hysteresis ? AgentDetail.Mid : AgentDetail.Near;
                }

                // Para alejarse de nivel hay que pasar el límite más el margen; para acercarse basta el límite.
                int wanted = AgentDetail.Near;
                for (int b = 0; b < 3; b++)
                {
                    if (distance > Boundaries[b] + (shown <= b ? Hysteresis : 0f))
                    {
                        wanted = b + 1;
                    }
                }

                // Quien hace algo cerca de la cámara va con huesos y con su objeto.
                bool acting = action.Current != CrowdAction.None && distance < ActionDistance + (wasActing ? Hysteresis : 0f);
                return acting && wanted != AgentDetail.Hidden ? AgentDetail.Acting : (byte)wanted;
            }

            /// <summary>El aspecto casi nunca cambia: solo se manda el de los chunks en los que alguien lo ha tocado.</summary>
            private void Paint(in ArchetypeChunk chunk, AgentSlot* slots)
            {
                if (!Frame.PaintAll
                    && !chunk.DidOrderChange(PaintedVersion)
                    && !chunk.DidChange(ref LookHandle, PaintedVersion)
                    && !chunk.DidChange(ref TintHandle, PaintedVersion)
                    && !chunk.DidChange(ref GreyHandle, PaintedVersion)
                    && !chunk.DidChange(ref CutHandle, PaintedVersion))
                {
                    return;
                }

                AgentLook* looks = chunk.GetComponentDataPtrRO(ref LookHandle);
                AgentTint* tints = chunk.GetComponentDataPtrRO(ref TintHandle);
                AgentGrey* greys = chunk.GetComponentDataPtrRO(ref GreyHandle);
                AgentCut* cuts = chunk.GetComponentDataPtrRO(ref CutHandle);
                CrowdPaint* paint = Frame.Paints + Interlocked.Add(ref *Frame.PaintCount, chunk.Count) - chunk.Count;
                for (int i = 0; i < chunk.Count; i++)
                {
                    *paint++ = new CrowdPaint
                    {
                        Slot = slots[i].Value,
                        Look = looks[i].Value,
                        Tint = tints[i].Value,
                        Grey = greys[i].Value,
                        Cut = cuts[i].Value,
                    };
                }
            }
        }
    }
}
