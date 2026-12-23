using System.Threading;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>Lo que a un agente le hacen los que tiene alrededor en un frame (ver <see cref="CrowdNeighborSystem"/>).</summary>
    public struct NeighborInfluence
    {
        /// <summary>Valor de <see cref="StepScale"/> de quien no tiene nada calculado.</summary>
        public const float Unknown = -1f;

        /// <summary>Dónde estaba al calcularlo. Si ya no está ahí (lo han recolocado), no vale.</summary>
        public float2 Position;

        /// <summary>Fuerzas de evitación y separación (m/s²).</summary>
        public float2 Acceleration;

        /// <summary>Desplazamiento (m) para deshacer los choques.</summary>
        public float2 Correction;

        /// <summary>Altura extra (m) por ir pisando un cuerpo.</summary>
        public float Lift;

        /// <summary>0 = no pisa ningún cuerpo, 1 = justo encima del eje de uno.</summary>
        public float Overlap;

        /// <summary>
        /// Cuántos frames abarca su decisión: 1 = decide en todos; 2 o 4 = lejos de la cámara, uno de cada tantos;
        /// 0 = este no le toca y sigue como iba; <see cref="Unknown"/> = nada calculado.
        /// </summary>
        public float StepScale;
    }

    /// <summary>
    /// Calcula por adelantado lo que los vecinos le hacen a cada agente: evitación, separación y choques.
    ///
    /// Es lo que más cuesta de la multitud, con diferencia, y depende solo de dónde está cada uno al empezar el frame,
    /// que es donde acabó en el anterior. Antes se calculaba al empezar, y el hilo principal tenía que esperarlo para
    /// poder dibujar. Ahora se calcula al acabar cada frame, mientras se dibuja, y el siguiente se lo encuentra hecho
    /// (<see cref="CrowdLocomotionSystem"/> le suma lo que sí es de ese frame: el paso de tiempo, el jugador, el
    /// destino...). La gente se mueve igual y ni un frame más tarde.
    ///
    /// Tres pasos encadenados, con Burst y sin reservar memoria en régimen estable:
    ///  1. <see cref="GatherAgentSnapshotsJob"/>: copia lo que hace falta de cada agente a un array compacto. Es el único que
    ///     lee entidades: en cuanto acaba, nada de lo demás estorba a los otros sistemas.
    ///  2. <see cref="CrowdSpatialGrid.ScheduleBuild"/>: ordena los agentes por celda (rejilla espacial).
    ///  3. <see cref="MeasureNeighborsJob"/>: lo de los vecinos, recorriendo a la gente en ese orden (los vecinos de uno son casi
    ///     los mismos que los del siguiente y ya están en la caché) y sin ocupar todos los hilos, que a la vez se dibuja.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup), OrderLast = true)]
    [UpdateBefore(typeof(AgentPlaceAssignmentSystem))]
    [BurstCompile]
    public partial struct CrowdNeighborSystem : ISystem
    {
        /// <summary>Paso máximo (s) de un peatón lejano que decide uno de cada cuatro frames: con menos FPS, uno de cada dos.</summary>
        public const float MaxSlicedStep = 0.07f;

        private EntityQuery _everyone;
        private EntityQuery _upright;
        private CrowdSpatialGrid _grid;
        private NativeArray<NeighborInfluence> _influences;
        private JobHandle _pending;
        private uint _frame;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _everyone = AgentQuery().Build(ref state);

            // Los muertos ya asentados son miles y casi nunca pintan nada (ver OnUpdate).
            _upright = AgentQuery().WithNone<AgentSettled>().Build(ref state);

            _influences = NewInfluences(1);
            state.RequireForUpdate<CrowdSimulationSettings>();
            state.RequireForUpdate<CrowdEnvironment>();
            state.RequireForUpdate(_everyone);
        }

        private static EntityQueryBuilder AgentQuery() => new EntityQueryBuilder(Allocator.Temp)
            .WithAll<CrowdAgent, AgentSlot, LocalTransform, AgentVelocity>()
            .WithAll<AgentLocomotion, AgentNavigation, AgentFear, AgentActivity>()
            .WithPresent<AgentDeath>(); // Vivos y muertos: a los muertos se les pasa por encima.

        public void OnDestroy(ref SystemState state)
        {
            _pending.Complete();
            state.EntityManager.CompleteAllTrackedJobs(); // CrowdLocomotionSystem lee _influences en un job suyo.
            _grid.Dispose();
            _influences.Dispose();
        }

        /// <summary>Lo calculado para este frame, por <see cref="AgentSlot"/>, y el job que lo acaba.</summary>
        internal NativeArray<NeighborInfluence> Take(out JobHandle ready)
        {
            ready = _pending;
            return _influences;
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdSimulationSettings settings = SystemAPI.GetSingleton<CrowdSimulationSettings>();
            CrowdEnvironment environment = SystemAPI.GetSingleton<CrowdEnvironment>();
            SystemAPI.TryGetSingleton(out CrowdViewpoint viewpoint); // Sin cámara: Valid = false, todos a ritmo completo.
            float deltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime);
            if (deltaTime <= 0f)
            {
                _pending.Complete(); // Usa memoria prestada que no dura más de dos frames, y en pausa nadie lo espera.
                return; // Nadie se ha movido: lo que hay sigue valiendo.
            }

            // Con los tres ajustes a 0 los muertos no estorban nada y ni se miran.
            bool corpsesMatter = settings.CorpseAvoidance > 0f || settings.CorpseStepHeight > 0f || settings.CorpseSlowdown > 0f;
            EntityQuery query = corpsesMatter ? _everyone : _upright;
            int agentCount = query.CalculateEntityCountWithoutFiltering();
            int slots = _everyone.CalculateEntityCountWithoutFiltering();
            if (agentCount == 0)
            {
                return;
            }

            // Solo reserva memoria si crece la población o cambia el área (no cada frame).
            bool newGrid = _grid.RequiresReconfiguration(environment.BoundsMin, environment.BoundsMax, settings.NeighborRadius, agentCount);
            if (newGrid || slots > _influences.Length)
            {
                _pending.Complete();
                state.Dependency.Complete(); // El job de CrowdLocomotionSystem, que lee _influences.
                _grid.EnsureConfigured(environment.BoundsMin, environment.BoundsMax, settings.NeighborRadius, agentCount);
                if (slots > _influences.Length)
                {
                    _influences.Dispose();
                    _influences = NewInfluences(slots);
                }
            }

            JobHandle gathered = new GatherAgentSnapshotsJob
            {
                Snapshots = _grid.Snapshots,
                AgentCells = _grid.AgentCells,
                Layout = _grid.Layout,
                Settings = settings,
                ElapsedTime = (float)SystemAPI.Time.ElapsedTime,
            }.ScheduleParallel(query, JobHandle.CombineDependencies(state.Dependency, _pending));
            state.Dependency = gathered;

            JobHandle sorted = _grid.ScheduleBuild(agentCount, gathered);
            int lanes = math.max(1, JobsUtility.JobWorkerCount / 2);
            _pending = new MeasureNeighborsJob
            {
                Sorted = _grid.SortedSnapshots,
                CellStart = _grid.CellStart,
                Influences = _influences,
                NextBlock = CollectionHelper.CreateNativeArray<int>(1, state.WorldUpdateAllocator),
                Layout = _grid.Layout,
                Settings = settings,
                CorpsesMatter = corpsesMatter,
                AgentCount = agentCount,
                Viewpoint = viewpoint.Position.xz,
                FullRateDistanceSquared = viewpoint.Valid && settings.FullRateDistance > 0f
                    ? settings.FullRateDistance * settings.FullRateDistance
                    : 0f,
                SlowestRate = deltaTime * 4f <= MaxSlicedStep ? 4u : 2u,
                Frame = _frame++,
            }.Schedule(lanes, 1, sorted);
        }

        private static NativeArray<NeighborInfluence> NewInfluences(int count)
        {
            var influences = new NativeArray<NeighborInfluence>(count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < count; i++)
            {
                influences[i] = new NeighborInfluence { StepScale = NeighborInfluence.Unknown };
            }

            return influences;
        }
    }

    /// <summary>Lo que quiere un agente: hacia dónde ir, a qué paso y si se está quieto.</summary>
    public struct AgentIntent
    {
        // Quien no consigue avanzar se pone de lado y se cuela entre los demás, en vez de quedarse plantado.

        /// <summary>Por debajo de esta parte de su velocidad empieza a colarse.</summary>
        private const float SqueezeBelow = 0.6f;

        /// <summary>Hacia su destino, en línea recta.</summary>
        public float2 ToTarget;

        /// <summary>Lo mismo con un ligero balanceo y, si tiene miedo, torcido hacia la huida.</summary>
        public float2 Direction;

        /// <summary>Cuánto aprieta el paso por el miedo (1 = nada).</summary>
        public float SpeedFactor;

        public bool Dancing;
        public bool Standing;

        public static AgentIntent Of(
            float2 position, in AgentLocomotion locomotion, in AgentNavigation navigation, in AgentFear fear,
            in CrowdSimulationSettings settings, float elapsedTime)
        {
            var intent = new AgentIntent { ToTarget = math.normalizesafe(navigation.Target - position) };
            float wander = settings.WanderAngle * math.sin(elapsedTime * settings.WanderFrequency + locomotion.WanderPhase);
            intent.Direction = CrowdSteering.Rotate(intent.ToTarget, wander);
            intent.Dancing = fear.Dance > 0f;
            intent.Standing = intent.Dancing || (navigation.Pause > 0f && !(settings.FearEnabled && fear.Value > 0f));

            // Miedo: la dirección se tuerce hacia la huida y aprietan el paso (con mucho, corren).
            float panic = settings.FearEnabled && !intent.Dancing ? math.saturate(fear.Value * 1.4f) : 0f;
            intent.SpeedFactor = 1f + (settings.FearSpeedBoost - 1f) * panic;
            if (panic > 0f)
            {
                intent.Direction = math.normalizesafe(math.lerp(intent.Direction, fear.Away, panic), intent.Direction);
            }

            return intent;
        }

        /// <summary>De 0 a 1, cuánto se cuela entre los demás porque no consigue avanzar hacia donde quiere.</summary>
        public float Squeeze(in AgentVelocity velocity, in AgentLocomotion locomotion) =>
            Standing ? 0f : 1f - math.saturate(math.dot(velocity.Travel, Direction) / (SqueezeBelow * locomotion.PreferredSpeed));
    }

    /// <summary>Copia el estado de cada agente al array compacto y calcula su celda.</summary>
    [BurstCompile]
    public partial struct GatherAgentSnapshotsJob : IJobEntity
    {
        [NativeDisableParallelForRestriction] public NativeArray<AgentSnapshot> Snapshots;
        [NativeDisableParallelForRestriction] public NativeArray<int> AgentCells;
        public SpatialGridLayout Layout;
        public CrowdSimulationSettings Settings;
        public float ElapsedTime;

        /// <summary>Estimación del cuerpo mientras no se sabe dónde ha quedado: cae de los pies hacia delante.</summary>
        private const float EstimatedBodyCenter = 0.85f;
        private const float EstimatedBodyHalfLength = 0.75f;

        // La muerte se lee del propio chunk (no con un ComponentLookup por entidad): es lo mismo y cuesta mucho menos.
        private void Execute(
            [EntityIndexInQuery] int index,
            in AgentSlot slot,
            in LocalTransform transform,
            in AgentVelocity velocity,
            in AgentLocomotion locomotion,
            in AgentNavigation navigation,
            in AgentFear fear,
            in AgentActivity activity,
            in AgentDeath death,
            EnabledRefRO<AgentDeath> isDead)
        {
            float2 position = transform.Position.xz;
            var snapshot = new AgentSnapshot
            {
                Position = position,
                Velocity = velocity.Value,
                Radius = locomotion.Radius,
                Slot = slot.Value,
            };

            if (isDead.ValueRO)
            {
                // Un muerto cuenta como su cuerpo tumbado: centro y eje de pies a cabeza.
                snapshot.Presence = AgentPresence.Corpse;
                snapshot.Velocity = float2.zero;
                if (death.HasBodyPlacement)
                {
                    snapshot.Position = death.BodyCenter;
                    snapshot.Axis = death.BodyHalfAxis;
                }
                else
                {
                    float2 fallDirection = math.normalizesafe(math.cross(death.FallAxis, new float3(0f, 1f, 0f)).xz);
                    snapshot.Position = position + fallDirection * (EstimatedBodyCenter * transform.Scale);
                    snapshot.Axis = fallDirection * (EstimatedBodyHalfLength * transform.Scale);
                }
            }
            else if (activity.IsPlaced)
            {
                snapshot.Presence = AgentPresence.Placed;
            }
            else
            {
                AgentIntent intent = AgentIntent.Of(position, locomotion, navigation, fear, Settings, ElapsedTime);
                snapshot.Axis = intent.ToTarget;
                snapshot.Squeeze = intent.Squeeze(velocity, locomotion);
            }

            Snapshots[index] = snapshot;
            AgentCells[index] = Layout.CellIndex(snapshot.Position);
        }
    }

    /// <summary>
    /// Suma lo que le hacen a cada agente sus vecinos. Los hilos van cogiendo trozos de la lista ordenada por celdas; el
    /// número de tareas (y no el de trozos) dice cuántos hilos ocupa como mucho.
    /// </summary>
    [BurstCompile]
    public unsafe struct MeasureNeighborsJob : IJobParallelFor
    {
        private const int AgentsPerBlock = 256;
        private const float MinDistance = 1e-4f;

        /// <summary>Lo que ocupa, respecto a su cuerpo, quien se cuela del todo.</summary>
        private const float SqueezedBody = 0.55f;

        /// <summary>Lo que le importa el espacio de los demás a quien se cuela del todo.</summary>
        private const float SqueezedManners = 0.3f;

        /// <summary>Tope de vecinos a la vista. No se llega ni con la gente apretujada: serían 25 por metro cuadrado.</summary>
        private const int MaxInSight = 512;

        [ReadOnly] public NativeArray<AgentSnapshot> Sorted;
        [ReadOnly] public NativeArray<int> CellStart;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<NeighborInfluence> Influences;

        /// <summary>Un solo entero, a cero: el siguiente trozo de la lista por hacer.</summary>
        [NativeDisableParallelForRestriction] public NativeArray<int> NextBlock;
        public SpatialGridLayout Layout;
        public CrowdSimulationSettings Settings;
        public bool CorpsesMatter;
        public int AgentCount;

        /// <summary>Posición de la cámara: lejos de ella se ahorran la mitad o tres cuartas partes de los pasos de vecinos.</summary>
        public float2 Viewpoint;

        /// <summary>Cuadrado de <see cref="CrowdSimulationSettings.FullRateDistance"/>; 0 = todos cada frame.</summary>
        public float FullRateDistanceSquared;

        /// <summary>Cada cuántos frames decide el más lejano: 4 o, con pocos FPS, 2.</summary>
        public uint SlowestRate;

        /// <summary>Contador de frames: decide a qué parte de los peatones lejanos le toca este frame.</summary>
        public uint Frame;

        public void Execute(int task)
        {
            int* near = stackalloc int[MaxInSight];
            int* next = (int*)NextBlock.GetUnsafePtr();
            var sorted = (AgentSnapshot*)Sorted.GetUnsafeReadOnlyPtr();
            while (true)
            {
                int start = (Interlocked.Increment(ref *next) - 1) * AgentsPerBlock;
                if (start >= AgentCount)
                {
                    return;
                }

                int end = math.min(start + AgentsPerBlock, AgentCount);
                for (int i = start; i < end; i++)
                {
                    if (sorted[i].Presence != AgentPresence.Corpse)
                    {
                        Influences[sorted[i].Slot] = Measure(i, sorted, near);
                    }
                }
            }
        }

        private NeighborInfluence Measure(int index, AgentSnapshot* sorted, int* near)
        {
            ref readonly AgentSnapshot self = ref sorted[index];
            float2 position = self.Position;
            var result = new NeighborInfluence { Position = position, StepScale = 1f };
            if (self.Presence == AgentPresence.Placed)
            {
                result.StepScale = NeighborInfluence.Unknown;
                return result;
            }

            // Lejos de la cámara nadie nota si un peatón decide cada dos frames: en el frame que no le toca sigue
            // andando a su velocidad y en el que le toca aplica el doble de paso a fuerzas, correcciones y giro.
            // Más lejos aún (el doble de esa distancia), uno de cada cuatro, si el paso resultante no es demasiado largo.
            if (FullRateDistanceSquared > 0f)
            {
                float viewDistanceSquared = math.distancesq(position, Viewpoint);
                if (viewDistanceSquared > FullRateDistanceSquared)
                {
                    uint rate = viewDistanceSquared > 4f * FullRateDistanceSquared ? SlowestRate : 2u;
                    bool decides = (((uint)self.Slot + Frame) & (rate - 1u)) == 0u;
                    result.StepScale = decides ? rate : 0f;
                    if (!decides)
                    {
                        return result;
                    }
                }
            }

            // Los que tiene a la vista, en las celdas que solapan el radio de percepción. Las de una misma fila van seguidas.
            float2 velocity = self.Velocity;
            float2 heading = math.normalizesafe(velocity, self.Axis);
            float body = math.lerp(1f, SqueezedBody, self.Squeeze);
            float manners = math.lerp(1f, SqueezedManners, self.Squeeze);
            float radiusSquared = Settings.NeighborRadius * Settings.NeighborRadius;
            int2 minCell = Layout.CellCoordinates(position - Settings.NeighborRadius);
            int2 maxCell = Layout.CellCoordinates(position + Settings.NeighborRadius);
            int count = 0;
            for (int cellY = minCell.y; cellY <= maxCell.y; cellY++)
            {
                int end = CellStart[Layout.CellIndex(new int2(maxCell.x, cellY)) + 1];
                for (int i = CellStart[Layout.CellIndex(new int2(minCell.x, cellY))]; i < end; i++)
                {
                    // Sin saltos: la mayoría de las veces el procesador no acertaría cuál de los dos caminos toca.
                    bool corpse = sorted[i].Presence == AgentPresence.Corpse;
                    bool inSight = corpse ? CorpsesMatter : math.distancesq(sorted[i].Position, position) <= radiusSquared;
                    near[count] = i;
                    count += math.select(0, 1, inSight & (i != index) & (count < MaxInSight - 1));
                }
            }

            int interactions = 0;
            for (int n = 0; n < count; n++)
            {
                ref readonly AgentSnapshot other = ref sorted[near[n]];
                if (other.Presence == AgentPresence.Corpse)
                {
                    // Un cuerpo en el suelo no bloquea: se pisa. Solo hay unas ligeras ganas de
                    // rodearlo; si no hay hueco, se pasa por encima subiendo un poco y más despacio.
                    AccumulateCorpse(position, self.Radius, other, ref result);
                    continue;
                }

                float2 offset = other.Position - position;
                float distanceSquared = math.lengthsq(offset);
                float combinedRadius = (self.Radius + other.Radius) * body;
                float comfortDistance = combinedRadius + Settings.PersonalSpace;
                bool budgetExhausted = interactions >= Settings.MaxNeighbors;

                // Con el cupo agotado solo se procesan los vecinos que invaden el espacio personal.
                // Así nunca se ignora a quien está pegado: si el cupo decidiera qué vecino cercano
                // cuenta y cuál no, cambiaría de un frame a otro y el agente iría a tirones.
                if (budgetExhausted && distanceSquared >= comfortDistance * comfortDistance)
                {
                    continue;
                }

                float distance = math.sqrt(distanceSquared);
                float2 awayFromNeighbor = distance > MinDistance
                    ? -offset / distance
                    : CrowdSteering.DeterministicDirection(self.Slot, other.Slot);

                if (!budgetExhausted)
                {
                    result.Acceleration += manners * CrowdSteering.AnticipatoryForce(
                        offset, velocity - other.Velocity, combinedRadius, Settings, out float timeToCollision);
                    result.Acceleration += CrowdSteering.SidePassingForce(heading, other.Velocity, timeToCollision, Settings);
                    interactions++;
                }

                result.Acceleration += manners * CrowdSteering.SeparationForce(awayFromNeighbor, distance, combinedRadius, Settings);
                result.Correction += CrowdSteering.ContactCorrection(awayFromNeighbor, distance, combinedRadius);
            }

            return result;
        }

        /// <summary>
        /// Efecto de un cuerpo tumbado cercano: un empuje suave para rodearlo (si hay sitio) y, si
        /// se está encima, cuánto subir y cuánto frenar. Todo varía de forma continua con la
        /// distancia al eje del cuerpo, así que no da saltos al empezar o dejar de pisarlo.
        /// </summary>
        private void AccumulateCorpse(float2 position, float selfRadius, in AgentSnapshot corpse, ref NeighborInfluence result)
        {
            // Punto más cercano del eje del cuerpo (segmento de los pies a la cabeza).
            float2 axisStart = corpse.Position - corpse.Axis;
            float2 axis = 2f * corpse.Axis;
            float axisLengthSquared = math.lengthsq(axis);
            float along = axisLengthSquared > MinDistance ? math.saturate(math.dot(position - axisStart, axis) / axisLengthSquared) : 0.5f;
            float2 fromBody = position - (axisStart + along * axis);
            float distance = math.length(fromBody);

            // Ganas de rodearlo: suaves y solo cerca, sin corrección de contacto (nunca bloquea).
            float influence = Settings.CorpseThickness + selfRadius + Settings.PersonalSpace;
            if (distance < influence && distance > MinDistance)
            {
                result.Acceleration += fromBody / distance * (Settings.CorpseAvoidance * (1f - distance / influence));
            }

            // Encima del cuerpo: sube hasta CorpseStepHeight sobre el eje, con transición suave.
            float footprint = Settings.CorpseThickness + 0.5f * selfRadius;
            if (distance < footprint)
            {
                float t = math.smoothstep(0f, 1f, 1f - distance / footprint);
                result.Lift = math.max(result.Lift, Settings.CorpseStepHeight * t);
                result.Overlap = math.max(result.Overlap, t);
            }
        }
    }
}
