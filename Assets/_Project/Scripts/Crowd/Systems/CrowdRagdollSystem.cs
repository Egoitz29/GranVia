using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Muertes con física: todos los peatones que mueren caen como ragdoll. La multitud se dibuja
    /// con VAT (sin huesos, para que quepan decenas de miles); al morir, se oculta su malla VAT y en
    /// su lugar cae un ragdoll (<see cref="CrowdRagdoll"/>) con la misma pose de andar, la misma
    /// velocidad y un empujón hacia donde cae. No se usa la animación de muerte VAT
    /// (ver <see cref="CrowdRagdollMode"/>).
    ///
    /// Ciclo de un ragdoll:
    ///  1. Cae con física hasta que se para (o pasa <see cref="CrowdRenderConfig.RagdollMaxSimulationTime"/>).
    ///  2. Se congela en el suelo: sin coste de física, pero sigue viéndose.
    ///  3. Si los cuerpos se conservan, se queda ahí. Cuando se llega a
    ///     <see cref="CrowdRenderConfig.MaxRagdolls"/>, el cuerpo en el suelo más lejano a la cámara
    ///     desaparece para dejar su ragdoll a la muerte nueva.
    ///     Si no se conservan, se hunde en el suelo y se destruye el peatón.
    /// Un muerto que aún no tiene ragdoll (todos ocupados y cayendo) espera quieto a que quede uno libre.
    ///
    /// Es un sistema gestionado (GameObjects). Se activa cuando <see cref="CrowdSimulationBootstrap"/>
    /// llama a <see cref="Configure"/>.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentDeathSystem))]
    public partial class CrowdRagdollSystem : SystemBase
    {
        /// <summary>Ragdolls creados de antemano al empezar; el resto se crean al necesitarlos.</summary>
        private const int PrewarmCount = 32;

        /// <summary>Ragdolls que se activan como mucho por frame, para no dar tirones con muertes masivas.</summary>
        private const int MaxActivationsPerFrame = 24;

        /// <summary>Segundos seguidos por debajo de la velocidad de reposo para dar el cuerpo por parado.</summary>
        private const float RestConfirmTime = 0.5f;

        /// <summary>Profundidad (m) a la que se hunde un cuerpo que no se conserva antes de desaparecer.</summary>
        private const float SinkDepth = 0.6f;

        private enum SlotState : byte
        {
            Free,
            Falling,
            Resting,
        }

        private sealed class Slot
        {
            public CrowdRagdoll Ragdoll;
            public SlotState State;
            public Entity Agent;
            public float Age;
            public float RestTime;
            public float4 StartTint;
        }

        private struct Candidate
        {
            public Entity Agent;
            public float DistanceSq;
        }

        private readonly List<Slot> _slots = new List<Slot>();
        private readonly List<Candidate> _candidates = new List<Candidate>();
        private CrowdRenderConfig _config;
        private Transform _poolRoot;
        private Entity _modeEntity;
        private EntityQuery _waitingQuery;
        private EntityQuery _settingsQuery;

        /// <summary>Ragdolls en uso (cayendo o en el suelo).</summary>
        public int ActiveCount
        {
            get
            {
                int count = 0;
                foreach (Slot slot in _slots)
                {
                    count += slot.State != SlotState.Free ? 1 : 0;
                }

                return count;
            }
        }

        /// <summary>Activa las muertes con ragdoll. Sin llamar a esto el sistema no hace nada.</summary>
        public void Configure(CrowdRenderConfig config)
        {
            Shutdown();
            if (config == null || !config.UsesRagdolls)
            {
                return;
            }

            _config = config;
            _poolRoot = new GameObject("CrowdRagdollPool").transform;
            for (int i = 0; i < math.min(PrewarmCount, config.MaxRagdolls); i++)
            {
                CreateSlot();
            }

            _modeEntity = EntityManager.CreateEntity(typeof(CrowdRagdollMode));
            EntityManager.SetName(_modeEntity, "CrowdRagdollMode");
        }

        /// <summary>Destruye el pool y vuelve a las muertes sin ragdoll.</summary>
        public void Shutdown()
        {
            if (_poolRoot != null)
            {
                Object.Destroy(_poolRoot.gameObject);
            }

            if (_modeEntity != Entity.Null && EntityManager.Exists(_modeEntity))
            {
                EntityManager.DestroyEntity(_modeEntity);
            }

            _modeEntity = Entity.Null;
            _poolRoot = null;
            _slots.Clear();
            _config = null;
        }

        protected override void OnCreate()
        {
            // AgentDeath en WithAll: solo los muertos (componente activado).
            _waitingQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentDeath, LocalTransform, AgentVelocity>()
                .WithNone<AgentRagdolled>()
                .Build(this);

            _settingsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdSimulationSettings>()
                .Build(this);

            RequireForUpdate(_settingsQuery);
        }

        protected override void OnDestroy()
        {
            Shutdown();
        }

        protected override void OnUpdate()
        {
            if (_config == null)
            {
                return;
            }

            CrowdSimulationSettings settings = _settingsQuery.GetSingleton<CrowdSimulationSettings>();
            float deltaTime = SystemAPI.Time.DeltaTime;
            Camera camera = Camera.main;
            Vector3 cameraPosition = camera != null ? camera.transform.position : Vector3.zero;

            UpdateSlots(settings, deltaTime);
            RagdollNewDeaths(settings, cameraPosition);
        }

        // ------------------------------------------------------------ Ragdolls en uso

        private void UpdateSlots(in CrowdSimulationSettings settings, float deltaTime)
        {
            float fadeDuration = math.max(settings.DeathFadeDuration, 0.01f);
            foreach (Slot slot in _slots)
            {
                if (slot.State == SlotState.Free)
                {
                    continue;
                }

                // El peatón pudo destruirse por otro motivo (p. ej. al regenerar la población).
                if (!EntityManager.Exists(slot.Agent))
                {
                    Release(slot);
                    continue;
                }

                slot.Age += deltaTime;
                float darken = math.saturate(slot.Age / fadeDuration);
                float4 tint = math.lerp(slot.StartTint, settings.DeathTint, darken);
                slot.Ragdoll.SetTint(new Color(tint.x, tint.y, tint.z, tint.w));

                if (slot.State == SlotState.Falling)
                {
                    slot.RestTime = slot.Ragdoll.MaxSpeed() < _config.RagdollRestSpeed ? slot.RestTime + deltaTime : 0f;
                    if (slot.RestTime >= RestConfirmTime || slot.Age >= _config.RagdollMaxSimulationTime)
                    {
                        slot.Ragdoll.Freeze();
                        slot.State = SlotState.Resting;
                        slot.RestTime = 0f;
                        StoreBodyPlacement(slot);
                    }

                    continue;
                }

                if (!settings.KeepBodies)
                {
                    // Se hunde en el suelo y desaparece con su peatón.
                    slot.RestTime += deltaTime;
                    slot.Ragdoll.transform.position += Vector3.down * (SinkDepth * deltaTime / fadeDuration);
                    if (slot.RestTime >= fadeDuration)
                    {
                        RemoveBody(slot);
                    }
                }
            }
        }

        /// <summary>
        /// Guarda en el peatón dónde ha quedado su cuerpo: el segmento entre las dos piezas del ragdoll
        /// más alejadas entre sí (cabeza y pie, normalmente), alargado un poco porque las piezas están
        /// en el centro de cada hueso. Los vivos usan ese segmento para pasar por encima.
        /// </summary>
        private void StoreBodyPlacement(Slot slot)
        {
            Rigidbody[] bodies = slot.Ragdoll.Bodies;
            if (bodies == null || bodies.Length < 2 || !EntityManager.HasComponent<AgentDeath>(slot.Agent))
            {
                return;
            }

            float2 a = float2.zero;
            float2 b = float2.zero;
            float bestSq = -1f;
            for (int i = 0; i < bodies.Length; i++)
            {
                for (int j = i + 1; j < bodies.Length; j++)
                {
                    Vector3 pi = bodies[i].position;
                    Vector3 pj = bodies[j].position;
                    float2 xi = new float2(pi.x, pi.z);
                    float2 xj = new float2(pj.x, pj.z);
                    float sq = math.distancesq(xi, xj);
                    if (sq > bestSq)
                    {
                        bestSq = sq;
                        a = xi;
                        b = xj;
                    }
                }
            }

            const float EndExtension = 1.15f;
            AgentDeath death = EntityManager.GetComponentData<AgentDeath>(slot.Agent);
            death.HasBodyPlacement = true;
            death.BodyCenter = 0.5f * (a + b);
            death.BodyHalfAxis = 0.5f * EndExtension * (b - a);
            EntityManager.SetComponentData(slot.Agent, death);
        }

        private void Release(Slot slot)
        {
            slot.Ragdoll.Deactivate();
            slot.State = SlotState.Free;
            slot.Agent = Entity.Null;
        }

        /// <summary>Quita el cuerpo del todo: destruye el peatón y libera su ragdoll.</summary>
        private void RemoveBody(Slot slot)
        {
            if (EntityManager.Exists(slot.Agent))
            {
                EntityManager.DestroyEntity(slot.Agent);
            }

            Release(slot);
        }

        private Slot CreateSlot()
        {
            CrowdRagdoll ragdoll = Object.Instantiate(_config.RagdollPrefab, _poolRoot);
            ragdoll.name = $"Ragdoll {_slots.Count:000}";
            ragdoll.gameObject.SetActive(false);
            var slot = new Slot { Ragdoll = ragdoll, State = SlotState.Free, Agent = Entity.Null };
            _slots.Add(slot);
            return slot;
        }

        // ------------------------------------------------------------ Muertes nuevas

        private void RagdollNewDeaths(in CrowdSimulationSettings settings, Vector3 cameraPosition)
        {
            if (_waitingQuery.IsEmpty)
            {
                return;
            }

            float3 camera = cameraPosition;
            _candidates.Clear();
            using (NativeArray<Entity> entities = _waitingQuery.ToEntityArray(Allocator.Temp))
            using (NativeArray<AgentDeath> deaths = _waitingQuery.ToComponentDataArray<AgentDeath>(Allocator.Temp))
            using (NativeArray<LocalTransform> transforms = _waitingQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    // Elapsed > 0: AgentDeathSystem ya lo ha preparado (pose y dirección de caída).
                    if (deaths[i].Elapsed > 0f)
                    {
                        _candidates.Add(new Candidate
                        {
                            Agent = entities[i],
                            DistanceSq = math.distancesq(transforms[i].Position, camera),
                        });
                    }
                }
            }

            // Los más cercanos a la cámara primero: son los que más se notan.
            _candidates.Sort((a, b) => a.DistanceSq.CompareTo(b.DistanceSq));
            int activations = math.min(_candidates.Count, MaxActivationsPerFrame);
            for (int i = 0; i < activations; i++)
            {
                Slot slot = AcquireSlot(settings, cameraPosition);
                if (slot == null)
                {
                    break; // Todos cayendo: los demás esperan al siguiente frame.
                }

                StartRagdoll(slot, _candidates[i].Agent);
            }
        }

        /// <summary>Un ragdoll libre, uno nuevo si aún cabe, o el del cuerpo en el suelo más lejano.</summary>
        private Slot AcquireSlot(in CrowdSimulationSettings settings, Vector3 cameraPosition)
        {
            Slot farthest = null;
            float farthestDistanceSq = -1f;
            foreach (Slot slot in _slots)
            {
                if (slot.State == SlotState.Free)
                {
                    return slot;
                }

                if (slot.State == SlotState.Resting)
                {
                    float distanceSq = (slot.Ragdoll.Hips.position - cameraPosition).sqrMagnitude;
                    if (distanceSq > farthestDistanceSq)
                    {
                        farthest = slot;
                        farthestDistanceSq = distanceSq;
                    }
                }
            }

            if (_slots.Count < _config.MaxRagdolls)
            {
                return CreateSlot();
            }

            if (farthest != null)
            {
                RemoveBody(farthest);
            }

            return farthest;
        }

        private void StartRagdoll(Slot slot, Entity agent)
        {
            AgentDeath death = EntityManager.GetComponentData<AgentDeath>(agent);
            LocalTransform transform = EntityManager.GetComponentData<LocalTransform>(agent);
            float2 walkVelocity = EntityManager.GetComponentData<AgentVelocity>(agent).Value;
            float4 tint = EntityManager.HasComponent<AgentTint>(agent)
                ? EntityManager.GetComponentData<AgentTint>(agent).Value
                : new float4(1f);

            // Hacia donde cae: el eje de caída es arriba × dirección, así que dirección = eje × arriba.
            float3 fallDirection = math.normalizesafe(math.cross(death.FallAxis, new float3(0f, 1f, 0f)));
            float3 push = fallDirection * _config.RagdollPush;

            var feet = new Vector3(transform.Position.x, death.StartHeight, transform.Position.z);
            slot.Ragdoll.Activate(
                feet,
                death.StartRotation,
                transform.Scale,
                death.WalkPhase,
                new Vector3(walkVelocity.x, 0f, walkVelocity.y),
                push,
                new Color(tint.x, tint.y, tint.z, tint.w));

            slot.State = SlotState.Falling;
            slot.Agent = agent;
            slot.Age = 0f;
            slot.RestTime = 0f;
            slot.StartTint = tint;

            // La malla VAT deja de dibujarse; el peatón sigue existiendo (recuento, obstáculo, órdenes).
            EntityManager.AddComponentData(agent, new AgentRagdolled { Slot = _slots.IndexOf(slot) });
            EntityManager.AddComponent<DisableRendering>(agent);
        }
    }
}
