using GranVia.Core;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Decide CÓMO se mueve cada agente. Tres pasos encadenados, todos con Burst, en paralelo y sin
    /// asignaciones de memoria en régimen estable:
    ///  1. <see cref="GatherAgentSnapshotsJob"/>: copia posición/velocidad/radio a un array compacto.
    ///  2. <see cref="CrowdSpatialGrid.ScheduleBuild"/>: ordena los agentes por celda (rejilla espacial).
    ///  3. <see cref="SteerAgentsJob"/>: fuerzas de objetivo, evitación y separación,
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
        private uint _frame;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            // Todos los jobs usan EXACTAMENTE esta consulta para que el índice de cada
            // agente dentro de ella (EntityIndexInQuery) sea coherente entre jobs.
            _agentQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentLocomotion, AgentNavigation, AgentFear, AgentActivity>()
                .WithAllRW<AgentVelocity, LocalTransform>()
                .WithPresent<AgentDeath>() // Vivos y muertos: a los muertos se les pasa por encima.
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
            SystemAPI.TryGetSingleton(out CrowdPlayerObstacle player); // Sin jugador: Active = false.
            SystemAPI.TryGetSingleton(out CrowdViewpoint viewpoint);   // Sin cámara: Valid = false, todos a ritmo completo.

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
                SettledHandle = SystemAPI.GetComponentTypeHandle<AgentSettled>(true),
                Layout = _grid.Layout,
                HeightField = environment.HeightField,
                BoundsMin = environment.BoundsMin,
                BoundsMax = environment.BoundsMax,
                Settings = settings,
                Player = player,
                DeltaTime = deltaTime,
                ElapsedTime = (float)SystemAPI.Time.ElapsedTime,
                Viewpoint = viewpoint.Position,
                FullRateDistanceSquared = viewpoint.Valid && settings.FullRateDistance > 0f
                    ? settings.FullRateDistance * settings.FullRateDistance
                    : 0f,
                Frame = _frame++,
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

        /// <summary>Estimación del cuerpo mientras no se sabe dónde ha quedado: cae de los pies hacia delante.</summary>
        private const float EstimatedBodyCenter = 0.85f;
        private const float EstimatedBodyHalfLength = 0.75f;

        // La muerte se lee del propio chunk (no con un ComponentLookup por entidad): es lo mismo y cuesta mucho menos.
        private void Execute(
            [EntityIndexInQuery] int agentIndex,
            in LocalTransform transform,
            in AgentVelocity velocity,
            in AgentLocomotion locomotion,
            in AgentDeath death,
            EnabledRefRO<AgentDeath> isDead)
        {
            float2 position = transform.Position.xz;
            var snapshot = new AgentSnapshot
            {
                Position = position,
                Velocity = velocity.Value,
                Radius = locomotion.Radius,
                AgentIndex = agentIndex,
            };

            if (isDead.ValueRO)
            {
                // Un muerto cuenta como su cuerpo tumbado: centro y eje de pies a cabeza.
                snapshot.IsCorpse = true;
                snapshot.Velocity = float2.zero;
                if (death.HasBodyPlacement)
                {
                    snapshot.Position = death.BodyCenter;
                    snapshot.CorpseHalfAxis = death.BodyHalfAxis;
                }
                else
                {
                    float2 fallDirection = math.normalizesafe(math.cross(death.FallAxis, new float3(0f, 1f, 0f)).xz);
                    snapshot.Position = position + fallDirection * (EstimatedBodyCenter * transform.Scale);
                    snapshot.CorpseHalfAxis = fallDirection * (EstimatedBodyHalfLength * transform.Scale);
                }
            }

            Snapshots[agentIndex] = snapshot;
            AgentCells[agentIndex] = Layout.CellIndex(snapshot.Position);
        }
    }

    /// <summary>Calcula la nueva velocidad y posición de cada agente a partir de sus vecinos.</summary>
    [BurstCompile]
    public partial struct SteerAgentsJob : IJobEntity, IJobEntityChunkBeginEnd
    {
        /// <summary>Por debajo de esta velocidad (m/s) no se reorienta el cuerpo, evita giros erráticos al estar parado.</summary>
        private const float MinSpeedToTurn = 0.15f;

        /// <summary>A partir de esta velocidad (m/s) el cuerpo gira a ritmo completo; por debajo gira más despacio.</summary>
        private const float FullTurnSpeed = 0.8f;

        private const float MinDistance = 1e-4f;

        /// <summary>Paso máximo (s) de un peatón lejano que decide uno de cada cuatro frames: con menos FPS, uno de cada dos.</summary>
        private const float MaxSlicedStep = 0.07f;

        /// <summary>Aceleración lateral (m/s²) al ir de cara a un obstáculo fijo.</summary>
        private const float ObstacleSidestep = 7f;

        /// <summary>Cuánto se aparta un parado de quien le invade el espacio (los demás lo rodean a él).</summary>
        private const float StandingYield = 0.3f;

        /// <summary>Velocidad máxima (m/s) de un parado al que empujan.</summary>
        private const float StandingMaxSpeed = 0.3f;

        /// <summary>Segundos en los que se promedia lo que avanza de verdad cada uno.</summary>
        private const float TravelSmoothing = 0.15f;

        // Quien no consigue avanzar se pone de lado y se cuela entre los demás, en vez de quedarse plantado.

        /// <summary>Por debajo de esta parte de su velocidad empieza a colarse.</summary>
        private const float SqueezeBelow = 0.6f;

        /// <summary>Lo que ocupa, respecto a su cuerpo, quien se cuela del todo.</summary>
        private const float SqueezedBody = 0.55f;

        /// <summary>Lo que le importa el espacio de los demás a quien se cuela del todo.</summary>
        private const float SqueezedManners = 0.3f;

        [ReadOnly] public NativeArray<AgentSnapshot> Snapshots;
        [ReadOnly] public NativeArray<AgentSnapshot> SortedSnapshots;
        [ReadOnly] public NativeArray<int> CellStart;

        /// <summary>Muertos ya asentados (ver <see cref="AgentSettled"/>): sus chunks se saltan enteros, sin pedir escritura.</summary>
        [ReadOnly] public ComponentTypeHandle<AgentSettled> SettledHandle;

        public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            => !chunk.Has(ref SettledHandle);

        public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
        {
        }
        public SpatialGridLayout Layout;
        public BlobAssetReference<WalkableHeightField> HeightField;
        public float2 BoundsMin;
        public float2 BoundsMax;
        public CrowdSimulationSettings Settings;
        public CrowdPlayerObstacle Player;
        public float DeltaTime;
        public float ElapsedTime;

        /// <summary>Posición de la cámara: lejos de ella se ahorra la mitad de los pasos de vecinos.</summary>
        public float3 Viewpoint;

        /// <summary>Cuadrado de <see cref="CrowdSimulationSettings.FullRateDistance"/>; 0 = todos cada frame.</summary>
        public float FullRateDistanceSquared;

        /// <summary>Contador de frames: decide a qué mitad de los peatones lejanos le toca este frame.</summary>
        public uint Frame;

        private void Execute(
            [EntityIndexInQuery] int agentIndex,
            ref LocalTransform transform,
            ref AgentVelocity velocity,
            in AgentLocomotion locomotion,
            in AgentNavigation navigation,
            in AgentFear fear,
            in AgentActivity activity,
            EnabledRefRO<AgentDeath> isDying)
        {
            if (isDying.ValueRO)
            {
                // Un muerto se queda quieto donde cayó (los vivos le pasan por encima, ver AccumulateCorpse).
                velocity.Value = float2.zero;
                return;
            }

            if (activity.IsPlaced)
            {
                return; // Sentado o entre muebles: lo coloca AgentActivitySystem y los demás lo rodean.
            }

            ref WalkableHeightField surface = ref HeightField.Value;

            AgentSnapshot self = Snapshots[agentIndex];
            float2 position = self.Position;
            float2 currentVelocity = self.Velocity;

            // Lejos de la cámara nadie nota si un peatón decide cada dos frames: en el frame que no le toca sigue
            // andando a su velocidad y en el que le toca aplica el doble de paso a fuerzas, correcciones y giro.
            // Es lo que más cuesta de la multitud (mirar a los vecinos), así que lejos se gasta la mitad.
            // Más lejos aún (el doble de esa distancia), uno de cada cuatro, si el paso resultante no es demasiado largo.
            float stepScale = 1f;
            if (FullRateDistanceSquared > 0f)
            {
                float viewDistanceSquared = math.distancesq(position, Viewpoint.xz);
                if (viewDistanceSquared > FullRateDistanceSquared)
                {
                    uint mask = viewDistanceSquared > 4f * FullRateDistanceSquared && DeltaTime * 4f <= MaxSlicedStep ? 3u : 1u;
                    if ((((uint)agentIndex + Frame) & mask) != 0u)
                    {
                        Coast(ref transform, ref surface, position, currentVelocity, self.Radius);
                        return;
                    }

                    stepScale = mask + 1u;
                }
            }

            float stepTime = DeltaTime * stepScale;
            float2 heading = math.normalizesafe(currentVelocity, math.normalizesafe(navigation.Target - position));

            // 1. Objetivo: dirección deseada con un ligero balanceo y velocidad adaptada a la pendiente.
            float wander = Settings.WanderAngle * math.sin(ElapsedTime * Settings.WanderFrequency + locomotion.WanderPhase);
            float2 desiredDirection = CrowdSteering.Rotate(math.normalizesafe(navigation.Target - position), wander);
            float uphillSlope = math.max(0f, math.dot(surface.SampleGradient(position), desiredDirection));
            float desiredSpeed = locomotion.PreferredSpeed * math.saturate(1f - Settings.SlopeSpeedPenalty * uphillSlope);

            bool dancing = fear.Dance > 0f;
            bool standing = dancing || (navigation.Pause > 0f && !(Settings.FearEnabled && fear.Value > 0f));
            if (standing)
            {
                desiredSpeed = 0f;
            }

            // Miedo: la dirección se tuerce hacia la huida y aprietan el paso (con mucho, corren).
            float panic = Settings.FearEnabled && !dancing ? math.saturate(fear.Value * 1.4f) : 0f;
            float speedFactor = 1f + (Settings.FearSpeedBoost - 1f) * panic;
            if (panic > 0f)
            {
                desiredDirection = math.normalizesafe(math.lerp(desiredDirection, fear.Away, panic), desiredDirection);
                desiredSpeed *= speedFactor;
            }

            float2 acceleration = CrowdSteering.GoalForce(desiredDirection * desiredSpeed, currentVelocity, Settings.RelaxationTime);
            float squeeze = standing ? 0f : 1f - math.saturate(math.dot(velocity.Travel, desiredDirection) / (SqueezeBelow * locomotion.PreferredSpeed));
            float body = math.lerp(1f, SqueezedBody, squeeze);
            float manners = math.lerp(1f, SqueezedManners, squeeze);

            // 2. Vecinos: solo las celdas que solapan el radio de percepción.
            float2 contactCorrection = float2.zero;
            float corpseLift = 0f;     // Altura extra por ir pisando un cuerpo.
            float corpseOverlap = 0f;  // 0 = no pisa ninguno, 1 = justo encima del eje de uno.
            float neighborRadiusSquared = Settings.NeighborRadius * Settings.NeighborRadius;
            int2 minCell = Layout.CellCoordinates(position - Settings.NeighborRadius);
            int2 maxCell = Layout.CellCoordinates(position + Settings.NeighborRadius);
            int interactions = 0;
            bool corpsesMatter = Settings.CorpseAvoidance > 0f || Settings.CorpseStepHeight > 0f || Settings.CorpseSlowdown > 0f;

            for (int cellY = minCell.y; cellY <= maxCell.y; cellY++)
            {
                for (int cellX = minCell.x; cellX <= maxCell.x; cellX++)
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

                        if (other.IsCorpse)
                        {
                            // Un cuerpo en el suelo no bloquea: se pisa. Solo hay unas ligeras ganas de
                            // rodearlo; si no hay hueco, se pasa por encima subiendo un poco y más despacio.
                            // Con los tres ajustes a 0 los muertos no estorban nada y ni se miran.
                            if (corpsesMatter)
                            {
                                AccumulateCorpse(position, self.Radius, other, ref acceleration, ref corpseLift, ref corpseOverlap);
                            }

                            continue;
                        }

                        float2 offset = other.Position - position;
                        float distanceSquared = math.lengthsq(offset);
                        if (distanceSquared > neighborRadiusSquared)
                        {
                            continue;
                        }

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
                            : DeterministicDirection(agentIndex, other.AgentIndex);

                        if (!budgetExhausted)
                        {
                            acceleration += manners * CrowdSteering.AnticipatoryForce(
                                offset, currentVelocity - other.Velocity, combinedRadius, Settings, out float timeToCollision);
                            acceleration += CrowdSteering.SidePassingForce(heading, other.Velocity, timeToCollision, Settings);
                            interactions++;
                        }

                        acceleration += manners * CrowdSteering.SeparationForce(awayFromNeighbor, distance, combinedRadius, Settings);
                        contactCorrection += CrowdSteering.ContactCorrection(awayFromNeighbor, distance, combinedRadius);
                    }
                }
            }

            if (standing)
            {
                float2 braking = CrowdSteering.GoalForce(float2.zero, currentVelocity, Settings.RelaxationTime);
                acceleration = braking + StandingYield * (acceleration - braking);
            }

            // El jugador: se le esquiva con antelación y, si hay contacto, el peatón se aparta él
            // solo (corrección completa, no la mitad), porque el jugador no cede.
            if (Player.Active)
            {
                AccumulatePlayer(agentIndex, position, currentVelocity, heading, self.Radius, ref acceleration, ref contactCorrection);
            }

            // Mobiliario, árboles y monumentos: no se mueven, así que cede siempre el peatón.
            bool nearObstacle = surface.TryGetObstacle(position, out float3 obstacle);
            if (nearObstacle)
            {
                AccumulateObstacle(agentIndex, position, currentVelocity, desiredDirection, self.Radius, obstacle, ref acceleration, ref contactCorrection);
            }

            // 3. Bordes del área transitable.
            acceleration += CrowdSteering.BoundaryForce(position, self.Radius, BoundsMin, BoundsMax, Settings);

            // 4. Integración (Euler semi-implícito) con límites de aceleración y velocidad.
            acceleration = CrowdSteering.ClampLength(acceleration, Settings.MaxAcceleration);
            float2 newVelocity = currentVelocity + acceleration * stepTime;
            float trampleSpeedFactor = 1f - Settings.CorpseSlowdown * corpseOverlap;
            newVelocity = CrowdSteering.ClampLength(newVelocity, locomotion.PreferredSpeed * Settings.MaxSpeedFactor * trampleSpeedFactor * speedFactor);

            if (standing)
            {
                // Se frena poco a poco, pero no lo arrastra la corriente.
                newVelocity = CrowdSteering.ClampLength(newVelocity, math.max(StandingMaxSpeed, math.length(currentVelocity)));
            }

            contactCorrection = CrowdSteering.ClampLength(
                contactCorrection * math.min(1f, Settings.ContactResolution * stepScale), Settings.MaxCorrectionPerStep * stepScale);

            // Quita a la velocidad la parte que empuja contra los vecinos con los que choca: si no,
            // la corrección lo separa y la velocidad lo vuelve a meter, y oscila de un frame a otro.
            float correctionLength = math.length(contactCorrection);
            if (correctionLength > MinDistance)
            {
                float2 correctionDirection = contactCorrection / correctionLength;
                float intoContact = math.dot(newVelocity, correctionDirection);
                if (intoContact < 0f)
                {
                    newVelocity -= correctionDirection * intoContact;
                }
            }

            float2 newPosition = position + newVelocity * DeltaTime + contactCorrection;
            float2 inset = new float2(self.Radius);
            newPosition = math.clamp(newPosition, BoundsMin + inset, BoundsMax - inset);

            if (nearObstacle)
            {
                // Pase lo que pase (empujones, apariciones), nadie acaba dentro de un árbol.
                float2 fromObstacle = newPosition - obstacle.xy;
                float clearance = obstacle.z + 0.7f * self.Radius;
                float distance = math.length(fromObstacle);
                if (distance < clearance)
                {
                    newPosition = obstacle.xy + (distance > MinDistance ? fromObstacle / distance : DeterministicDirection(agentIndex, -1)) * clearance;
                }
            }

            // 5. Escribir resultado: posición sobre el relieve y orientación suavizada.
            velocity.Value = newVelocity;
            velocity.Travel = math.lerp(velocity.Travel, (newPosition - position) / DeltaTime, 1f - math.exp(-DeltaTime / TravelSmoothing));
            if (dancing)
            {
                // Baile: brincan y giran sobre sí mismos, cada uno a su ritmo y hacia su lado.
                float beat = ElapsedTime * 7.5f + locomotion.WanderPhase * 3f;
                corpseLift += 0.11f * math.abs(math.sin(beat));
                float spin = ((agentIndex & 1) == 0 ? 1f : -1f) * (2.5f + math.frac(locomotion.WanderPhase) * 2f);
                transform.Rotation = math.mul(transform.Rotation, quaternion.RotateY(spin * stepTime));
            }

            transform.Position = new float3(newPosition.x, surface.SampleHeight(newPosition) + corpseLift, newPosition.y);

            if (!dancing && math.lengthsq(newVelocity) > MinSpeedToTurn * MinSpeedToTurn)
            {
                quaternion targetRotation = quaternion.LookRotationSafe(new float3(newVelocity.x, 0f, newVelocity.y), math.up());
                // En un atasco la velocidad es pequeña y cambia de dirección de un frame a otro:
                // girar a ritmo completo haría que los cuerpos se retorcieran sin parar.
                float speed = math.length(newVelocity);
                float turnRate = Settings.TurnSharpness * math.saturate((speed - MinSpeedToTurn) / (FullTurnSpeed - MinSpeedToTurn));
                float blend = 1f - math.exp(-turnRate * stepTime);
                transform.Rotation = math.slerp(transform.Rotation, targetRotation, blend);
            }
        }

        /// <summary>
        /// Frame sin decidir (peatón lejano): sigue a la misma velocidad y a la misma altura sobre el suelo (si iba
        /// pisando un cuerpo, no baja de golpe), sin girar.
        /// </summary>
        private void Coast(ref LocalTransform transform, ref WalkableHeightField surface, float2 position, float2 velocity, float radius)
        {
            float lift = transform.Position.y - surface.SampleHeight(position);
            float2 inset = new float2(radius);
            float2 newPosition = math.clamp(position + velocity * DeltaTime, BoundsMin + inset, BoundsMax - inset);
            transform.Position = new float3(newPosition.x, surface.SampleHeight(newPosition) + lift, newPosition.y);
        }

        private void AccumulatePlayer(
            int agentIndex, float2 position, float2 currentVelocity, float2 heading, float selfRadius,
            ref float2 acceleration, ref float2 contactCorrection)
        {
            float2 offset = Player.Position - position;
            if (math.lengthsq(offset) > Settings.NeighborRadius * Settings.NeighborRadius)
            {
                return;
            }

            float combinedRadius = selfRadius + Player.Radius;
            float distance = math.length(offset);
            float2 awayFromPlayer = distance > MinDistance
                ? -offset / distance
                : DeterministicDirection(agentIndex, -1);

            acceleration += CrowdSteering.AnticipatoryForce(
                offset, currentVelocity - Player.Velocity, combinedRadius, Settings, out float timeToCollision);
            acceleration += CrowdSteering.SidePassingForce(heading, Player.Velocity, timeToCollision, Settings);
            acceleration += CrowdSteering.SeparationForce(awayFromPlayer, distance, combinedRadius, Settings);
            contactCorrection += 2f * CrowdSteering.ContactCorrection(awayFromPlayer, distance, combinedRadius);
        }

        /// <summary>
        /// Rodear un obstáculo fijo: el mismo esquive que con una persona quieta y, si se va derecho
        /// hacia él, un empuje de lado (por donde pille más a mano) para no quedarse de cara.
        /// </summary>
        private void AccumulateObstacle(
            int agentIndex, float2 position, float2 currentVelocity, float2 desiredDirection, float selfRadius, float3 obstacle,
            ref float2 acceleration, ref float2 contactCorrection)
        {
            float2 offset = obstacle.xy - position;
            float distance = math.length(offset);
            float2 toward = distance > MinDistance ? offset / distance : -DeterministicDirection(agentIndex, -1);
            float combinedRadius = selfRadius + obstacle.z;
            acceleration += CrowdSteering.AnticipatoryForce(offset, currentVelocity, combinedRadius, Settings, out _);
            contactCorrection -= 2f * CrowdSteering.ContactCorrection(toward, distance, combinedRadius);

            float facing = math.dot(desiredDirection, toward);
            if (facing > 0f)
            {
                var side = new float2(-toward.y, toward.x);
                float lean = math.dot(desiredDirection, side);
                float sign = math.abs(lean) < 0.05f ? ((agentIndex & 1) == 0 ? 1f : -1f) : math.sign(lean);
                float closeness = math.saturate(1f - (distance - combinedRadius) / WalkableHeightField.ObstacleReach);
                acceleration += side * (sign * facing * closeness * closeness * ObstacleSidestep);
            }
        }

        /// <summary>
        /// Efecto de un cuerpo tumbado cercano: un empuje suave para rodearlo (si hay sitio) y, si
        /// se está encima, cuánto subir y cuánto frenar. Todo varía de forma continua con la
        /// distancia al eje del cuerpo, así que no da saltos al empezar o dejar de pisarlo.
        /// </summary>
        private void AccumulateCorpse(
            float2 position, float selfRadius, in AgentSnapshot corpse,
            ref float2 acceleration, ref float lift, ref float overlap)
        {
            // Punto más cercano del eje del cuerpo (segmento de los pies a la cabeza).
            float2 axisStart = corpse.Position - corpse.CorpseHalfAxis;
            float2 axis = 2f * corpse.CorpseHalfAxis;
            float axisLengthSquared = math.lengthsq(axis);
            float along = axisLengthSquared > MinDistance ? math.saturate(math.dot(position - axisStart, axis) / axisLengthSquared) : 0.5f;
            float2 fromBody = position - (axisStart + along * axis);
            float distance = math.length(fromBody);

            // Ganas de rodearlo: suaves y solo cerca, sin corrección de contacto (nunca bloquea).
            float influence = Settings.CorpseThickness + selfRadius + Settings.PersonalSpace;
            if (distance < influence && distance > MinDistance)
            {
                acceleration += fromBody / distance * (Settings.CorpseAvoidance * (1f - distance / influence));
            }

            // Encima del cuerpo: sube hasta CorpseStepHeight sobre el eje, con transición suave.
            float footprint = Settings.CorpseThickness + 0.5f * selfRadius;
            if (distance < footprint)
            {
                float t = math.smoothstep(0f, 1f, 1f - distance / footprint);
                lift = math.max(lift, Settings.CorpseStepHeight * t);
                overlap = math.max(overlap, t);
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
