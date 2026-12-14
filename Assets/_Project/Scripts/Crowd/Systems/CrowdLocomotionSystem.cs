using GranVia.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Decide CÓMO se mueve cada agente. Tres jobs encadenados, todos con Burst y sin
    /// asignaciones de memoria en régimen estable:
    ///  1. <see cref="GatherAgentSnapshotsJob"/> (paralelo): copia posición/velocidad/radio a un array compacto.
    ///  2. <see cref="BuildSpatialGridJob"/>: ordena los agentes por celda (rejilla espacial).
    ///  3. <see cref="SteerAgentsJob"/> (paralelo): fuerzas de objetivo, evitación y separación,
    ///     integración, adaptación al relieve y orientación.
    /// Leer de una "foto" del frame (1) y escribir solo el propio agente en (3) evita condiciones
    /// de carrera sin necesidad de sincronización entre hilos.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentNavigationSystem))]
    [BurstCompile]
    public partial struct CrowdLocomotionSystem : ISystem
    {
        private EntityQuery _agentQuery;
        private CrowdSpatialGrid _grid;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            // Todos los jobs usan EXACTAMENTE esta consulta para que el índice de cada
            // agente dentro de ella (EntityIndexInQuery) sea coherente entre jobs.
            _agentQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentLocomotion, AgentNavigation>()
                .WithAllRW<AgentVelocity, LocalTransform>()
                .Build(ref state);

            state.RequireForUpdate<CrowdSimulationSettings>();
            state.RequireForUpdate<CrowdEnvironment>();
            state.RequireForUpdate(_agentQuery);
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            state.Dependency.Complete();
            _grid.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdSimulationSettings settings = SystemAPI.GetSingleton<CrowdSimulationSettings>();
            CrowdEnvironment environment = SystemAPI.GetSingleton<CrowdEnvironment>();

            float deltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime);
            if (deltaTime <= 0f || !environment.HeightField.IsCreated)
            {
                return;
            }

            int agentCount = _agentQuery.CalculateEntityCount();

            // Solo reserva memoria si cambian la población o el área (no cada frame).
            if (_grid.RequiresReconfiguration(environment.BoundsMin, environment.BoundsMax, settings.NeighborRadius, agentCount))
            {
                state.Dependency.Complete();
                _grid.EnsureConfigured(environment.BoundsMin, environment.BoundsMax, settings.NeighborRadius, agentCount);
            }

            var gatherHandle = new GatherAgentSnapshotsJob
            {
                Snapshots = _grid.Snapshots,
                AgentCells = _grid.AgentCells,
                Layout = _grid.Layout,
            }.ScheduleParallel(_agentQuery, state.Dependency);

            var buildHandle = _grid.ScheduleBuild(agentCount, gatherHandle);

            state.Dependency = new SteerAgentsJob
            {
                Snapshots = _grid.Snapshots,
                SortedSnapshots = _grid.SortedSnapshots,
                CellStart = _grid.CellStart,
                Layout = _grid.Layout,
                HeightField = environment.HeightField,
                BoundsMin = environment.BoundsMin,
                BoundsMax = environment.BoundsMax,
                Settings = settings,
                DeltaTime = deltaTime,
                ElapsedTime = (float)SystemAPI.Time.ElapsedTime,
            }.ScheduleParallel(_agentQuery, buildHandle);
        }
    }

    /// <summary>Copia el estado de cada agente al array compacto y calcula su celda.</summary>
    [BurstCompile]
    public partial struct GatherAgentSnapshotsJob : IJobEntity
    {
        [NativeDisableParallelForRestriction] public NativeArray<AgentSnapshot> Snapshots;
        [NativeDisableParallelForRestriction] public NativeArray<int> AgentCells;
        public SpatialGridLayout Layout;

        private void Execute(
            [EntityIndexInQuery] int agentIndex,
            in LocalTransform transform,
            in AgentVelocity velocity,
            in AgentLocomotion locomotion)
        {
            float2 position = transform.Position.xz;
            Snapshots[agentIndex] = new AgentSnapshot
            {
                Position = position,
                Velocity = velocity.Value,
                Radius = locomotion.Radius,
                AgentIndex = agentIndex,
            };
            AgentCells[agentIndex] = Layout.CellIndex(position);
        }
    }

    /// <summary>Calcula la nueva velocidad y posición de cada agente a partir de sus vecinos.</summary>
    [BurstCompile]
    public partial struct SteerAgentsJob : IJobEntity
    {
        /// <summary>Por debajo de esta velocidad (m/s) no se reorienta el cuerpo, evita giros erráticos al estar parado.</summary>
        private const float MinSpeedToTurn = 0.1f;

        private const float MinDistance = 1e-4f;

        [ReadOnly] public NativeArray<AgentSnapshot> Snapshots;
        [ReadOnly] public NativeArray<AgentSnapshot> SortedSnapshots;
        [ReadOnly] public NativeArray<int> CellStart;
        public SpatialGridLayout Layout;
        public BlobAssetReference<WalkableHeightField> HeightField;
        public float2 BoundsMin;
        public float2 BoundsMax;
        public CrowdSimulationSettings Settings;
        public float DeltaTime;
        public float ElapsedTime;

        private void Execute(
            [EntityIndexInQuery] int agentIndex,
            ref LocalTransform transform,
            ref AgentVelocity velocity,
            in AgentLocomotion locomotion,
            in AgentNavigation navigation)
        {
            ref WalkableHeightField surface = ref HeightField.Value;

            AgentSnapshot self = Snapshots[agentIndex];
            float2 position = self.Position;
            float2 currentVelocity = self.Velocity;
            float2 heading = math.normalizesafe(currentVelocity, math.normalizesafe(navigation.Target - position));

            // 1. Objetivo: dirección deseada con un ligero balanceo y velocidad adaptada a la pendiente.
            float wander = Settings.WanderAngle * math.sin(ElapsedTime * Settings.WanderFrequency + locomotion.WanderPhase);
            float2 desiredDirection = CrowdSteering.Rotate(math.normalizesafe(navigation.Target - position), wander);
            float uphillSlope = math.max(0f, math.dot(surface.SampleGradient(position), desiredDirection));
            float desiredSpeed = locomotion.PreferredSpeed * math.saturate(1f - Settings.SlopeSpeedPenalty * uphillSlope);
            float2 acceleration = CrowdSteering.GoalForce(desiredDirection * desiredSpeed, currentVelocity, Settings.RelaxationTime);

            // 2. Vecinos: solo las celdas que solapan el radio de percepción.
            float2 contactCorrection = float2.zero;
            float neighborRadiusSquared = Settings.NeighborRadius * Settings.NeighborRadius;
            int2 minCell = Layout.CellCoordinates(position - Settings.NeighborRadius);
            int2 maxCell = Layout.CellCoordinates(position + Settings.NeighborRadius);
            int interactions = 0;
            bool neighborBudgetExhausted = false;

            for (int cellY = minCell.y; cellY <= maxCell.y && !neighborBudgetExhausted; cellY++)
            {
                for (int cellX = minCell.x; cellX <= maxCell.x && !neighborBudgetExhausted; cellX++)
                {
                    int cell = Layout.CellIndex(new int2(cellX, cellY));
                    int end = CellStart[cell + 1];

                    for (int slot = CellStart[cell]; slot < end; slot++)
                    {
                        AgentSnapshot other = SortedSnapshots[slot];
                        if (other.AgentIndex == agentIndex)
                        {
                            continue;
                        }

                        float2 offset = other.Position - position;
                        float distanceSquared = math.lengthsq(offset);
                        if (distanceSquared > neighborRadiusSquared)
                        {
                            continue;
                        }

                        float combinedRadius = self.Radius + other.Radius;
                        float distance = math.sqrt(distanceSquared);
                        float2 awayFromNeighbor = distance > MinDistance
                            ? -offset / distance
                            : DeterministicDirection(agentIndex, other.AgentIndex);

                        acceleration += CrowdSteering.AnticipatoryForce(
                            offset, currentVelocity - other.Velocity, combinedRadius, Settings, out float timeToCollision);
                        acceleration += CrowdSteering.SidePassingForce(heading, other.Velocity, timeToCollision, Settings);
                        acceleration += CrowdSteering.SeparationForce(awayFromNeighbor, distance, combinedRadius, Settings);
                        contactCorrection += CrowdSteering.ContactCorrection(awayFromNeighbor, distance, combinedRadius);

                        if (++interactions >= Settings.MaxNeighbors)
                        {
                            neighborBudgetExhausted = true;
                            break;
                        }
                    }
                }
            }

            // 3. Bordes del área transitable.
            acceleration += CrowdSteering.BoundaryForce(position, self.Radius, BoundsMin, BoundsMax, Settings);

            // 4. Integración (Euler semi-implícito) con límites de aceleración y velocidad.
            acceleration = CrowdSteering.ClampLength(acceleration, Settings.MaxAcceleration);
            float2 newVelocity = currentVelocity + acceleration * DeltaTime;
            newVelocity = CrowdSteering.ClampLength(newVelocity, locomotion.PreferredSpeed * Settings.MaxSpeedFactor);

            contactCorrection = CrowdSteering.ClampLength(
                contactCorrection * Settings.ContactResolution, Settings.MaxCorrectionPerStep);
            float2 newPosition = position + newVelocity * DeltaTime + contactCorrection;
            float2 inset = new float2(self.Radius);
            newPosition = math.clamp(newPosition, BoundsMin + inset, BoundsMax - inset);

            // 5. Escribir resultado: posición sobre el relieve y orientación suavizada.
            velocity.Value = newVelocity;
            transform.Position = new float3(newPosition.x, surface.SampleHeight(newPosition), newPosition.y);

            if (math.lengthsq(newVelocity) > MinSpeedToTurn * MinSpeedToTurn)
            {
                quaternion targetRotation = quaternion.LookRotationSafe(new float3(newVelocity.x, 0f, newVelocity.y), math.up());
                float blend = 1f - math.exp(-Settings.TurnSharpness * DeltaTime);
                transform.Rotation = math.slerp(transform.Rotation, targetRotation, blend);
            }
        }

        /// <summary>Dirección de separación estable para dos agentes en la misma posición exacta.</summary>
        private static float2 DeterministicDirection(int agentIndex, int otherIndex)
        {
            float angle = (agentIndex < otherIndex ? 0f : math.PI) + (agentIndex ^ otherIndex) * 0.618034f;
            math.sincos(angle, out float sin, out float cos);
            return new float2(cos, sin);
        }
    }
}
