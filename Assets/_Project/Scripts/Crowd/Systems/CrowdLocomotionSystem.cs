using GranVia.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Decide CÓMO se mueve cada agente (<see cref="SteerAgentsStep"/>): fuerzas de objetivo, evitación y separación,
    /// integración, adaptación al relieve y orientación. Y, con lo que han preparado los sistemas de antes, los pone en
    /// marcha a todos en una sola pasada (<see cref="WalkCrowdJob"/>).
    /// Lo que le hacen sus vecinos, que es lo caro, ya viene calculado del final del frame anterior: ver
    /// <see cref="CrowdNeighborSystem"/>. Cada uno escribe solo lo suyo, así que no hay condiciones de carrera.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentNavigationSystem))]
    [BurstCompile]
    public partial struct CrowdLocomotionSystem : ISystem
    {
        private SystemHandle _navigation;
        private SystemHandle _activity;
        private SystemHandle _action;
        private SystemHandle _neighbors;
        private EntityQuery _agentQuery;

        /// <summary>
        /// Las órdenes de muerte. Es una consulta aparte del sistema a propósito: si contara como suya, quien las aplica
        /// (<see cref="AgentDeathSystem"/>, en el hilo principal) esperaría a que acabara de andar toda la multitud.
        /// </summary>
        private EntityQuery _killQuery;
        private bool _animated;

        public void OnCreate(ref SystemState state)
        {
            _navigation = state.World.GetOrCreateSystem<AgentNavigationSystem>();
            _activity = state.World.GetOrCreateSystem<AgentActivitySystem>();
            _action = state.World.GetOrCreateSystem<AgentActionSystem>();
            _neighbors = state.World.GetOrCreateSystem<CrowdNeighborSystem>();

            _agentQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentSlot, AgentFear>()
                .WithAllRW<AgentNavigation, AgentActivity>()
                .WithAllRW<AgentLocomotion, AgentRandom>()
                .WithAllRW<AgentVelocity, LocalTransform>()
                .WithPresent<AgentDeath>() // Vivos y muertos: a los muertos se les para.
                .WithNone<AgentSettled>() // Menos los ya asentados, que hace rato que están parados.
                .Build(ref state);
            _killQuery = new EntityQueryBuilder(Allocator.Temp).WithAll<CrowdKillCommand>().Build(state.EntityManager);

            state.RequireForUpdate<CrowdSimulationSettings>();
            state.RequireForUpdate<CrowdEnvironment>();
            state.RequireForUpdate(_agentQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdSimulationSettings settings = SystemAPI.GetSingleton<CrowdSimulationSettings>();
            CrowdEnvironment environment = SystemAPI.GetSingleton<CrowdEnvironment>();
            SystemAPI.TryGetSingleton(out CrowdPlayerObstacle player); // Sin jugador: Active = false.
            float deltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime);

            // Quien muere en este frame por una orden no da un paso más: entonces los pasos van detrás de las muertes, en
            // AgentAnimationSystem.
            _animated = !_killQuery.TryGetSingletonBuffer(out DynamicBuffer<CrowdKillCommand> orders, true) || orders.Length == 0;

            WorldUnmanaged world = state.WorldUnmanaged;
            state.Dependency = new WalkCrowdJob
            {
                Navigates = world.GetUnsafeSystemRef<AgentNavigationSystem>(_navigation).Take(out AgentNavigationStep navigation),
                Navigation = navigation,
                UsesPlaces = world.GetUnsafeSystemRef<AgentActivitySystem>(_activity).Take(out UsePlacesStep places),
                Places = places,
                Acts = world.GetUnsafeSystemRef<AgentActionSystem>(_action).Take(out AgentActionSystem.ActStep action),
                Action = action,
                Steers = deltaTime > 0f && environment.HeightField.IsCreated,
                Steering = new SteerAgentsStep
                {
                    Influences = world.GetUnsafeSystemRef<CrowdNeighborSystem>(_neighbors).Take(out JobHandle influencesReady),
                    HeightField = environment.HeightField,
                    BoundsMin = environment.BoundsMin,
                    BoundsMax = environment.BoundsMax,
                    Settings = settings,
                    Player = player,
                    DeltaTime = deltaTime,
                    ElapsedTime = (float)SystemAPI.Time.ElapsedTime,
                },
                Animates = _animated,
                Animation = new AnimationPhaseStep(settings, SystemAPI.Time.DeltaTime),
                EntityHandle = SystemAPI.GetEntityTypeHandle(),
                DeathHandle = SystemAPI.GetComponentTypeHandle<AgentDeath>(true),
                SlotHandle = SystemAPI.GetComponentTypeHandle<AgentSlot>(true),
                FearHandle = SystemAPI.GetComponentTypeHandle<AgentFear>(true),
                GaitHandle = SystemAPI.GetComponentTypeHandle<AgentAnimationGait>(true),
                NavigationHandle = SystemAPI.GetComponentTypeHandle<AgentNavigation>(),
                ActivityHandle = SystemAPI.GetComponentTypeHandle<AgentActivity>(),
                ActionHandle = SystemAPI.GetComponentTypeHandle<AgentAction>(),
                LocomotionHandle = SystemAPI.GetComponentTypeHandle<AgentLocomotion>(),
                RandomHandle = SystemAPI.GetComponentTypeHandle<AgentRandom>(),
                VelocityHandle = SystemAPI.GetComponentTypeHandle<AgentVelocity>(),
                TransformHandle = SystemAPI.GetComponentTypeHandle<LocalTransform>(),
                FadeHandle = SystemAPI.GetComponentTypeHandle<AgentFade>(),
                FadeDirectionHandle = SystemAPI.GetComponentTypeHandle<AgentFadeDirection>(),
                PhaseHandle = SystemAPI.GetComponentTypeHandle<AgentAnimationPhase>(),
            }.ScheduleParallel(_agentQuery, JobHandle.CombineDependencies(state.Dependency, influencesReady));
        }

        /// <summary>Si este frame ya se ha avanzado el paso de cada uno (ver <see cref="AgentAnimationSystem"/>).</summary>
        internal bool TakeAnimated()
        {
            bool animated = _animated;
            _animated = false;
            return animated;
        }
    }

    /// <summary>Calcula la nueva velocidad y posición de cada vivo.</summary>
    public struct SteerAgentsStep
    {
        /// <summary>Por debajo de esta velocidad (m/s) no se reorienta el cuerpo, evita giros erráticos al estar parado.</summary>
        private const float MinSpeedToTurn = 0.15f;

        /// <summary>A partir de esta velocidad (m/s) el cuerpo gira a ritmo completo; por debajo gira más despacio.</summary>
        private const float FullTurnSpeed = 0.8f;

        private const float MinDistance = 1e-4f;

        /// <summary>Aceleración lateral (m/s²) al ir de cara a un obstáculo fijo.</summary>
        private const float ObstacleSidestep = 7f;

        /// <summary>
        /// Lo que abulta de verdad una persona frente a una pieza fija, respecto a su radio: faldas, abrigos y brazos salen
        /// unos 35 cm. Entre personas se aprietan más, pero una falda metida en una jardinera parece que la pisa.
        /// </summary>
        private const float ObstacleBody = 1.4f;

        /// <summary>Lo mismo para el esquive, un poco antes: que se aparte andando y no lo tenga que sacar el tope.</summary>
        private const float ObstacleSoftBody = 1.6f;

        /// <summary>Cuánto se aparta un parado de quien le invade el espacio (los demás lo rodean a él).</summary>
        private const float StandingYield = 0.3f;

        /// <summary>Velocidad máxima (m/s) de un parado al que empujan.</summary>
        private const float StandingMaxSpeed = 0.3f;

        /// <summary>Segundos en los que se promedia lo que avanza de verdad cada uno.</summary>
        private const float TravelSmoothing = 0.15f;

        /// <summary>Lo que a cada uno le hacen sus vecinos, por <see cref="AgentSlot"/>.</summary>
        [ReadOnly] public NativeArray<NeighborInfluence> Influences;
        public BlobAssetReference<WalkableHeightField> HeightField;
        public float2 BoundsMin;
        public float2 BoundsMax;
        public CrowdSimulationSettings Settings;
        public CrowdPlayerObstacle Player;
        public float DeltaTime;
        public float ElapsedTime;

        public void Execute(
            ref LocalTransform transform,
            ref AgentVelocity velocity,
            in AgentSlot slot,
            in AgentLocomotion locomotion,
            in AgentNavigation navigation,
            in AgentFear fear,
            in AgentActivity activity)
        {
            if (activity.IsPlaced)
            {
                return; // Sentado o entre muebles: lo coloca AgentActivitySystem y los demás lo rodean.
            }

            ref WalkableHeightField surface = ref HeightField.Value;

            float2 position = transform.Position.xz;
            float2 currentVelocity = velocity.Value;
            float radius = locomotion.Radius;

            // Recién creado, recién levantado de un banco...: este frame va sin vecinos.
            NeighborInfluence around = slot.Value < Influences.Length ? Influences[slot.Value] : default;
            if (around.StepScale == NeighborInfluence.Unknown || !math.all(around.Position == position))
            {
                around = new NeighborInfluence { StepScale = 1f };
            }

            if (around.StepScale == 0f)
            {
                Coast(ref transform, ref surface, position, currentVelocity, radius);
                return;
            }

            // El tope es por si este frame ha tardado mucho más que el anterior, que es cuando se decidió el paso.
            float stepScale = math.min(around.StepScale, math.max(1f, CrowdNeighborSystem.MaxSlicedStep / DeltaTime));
            float stepTime = DeltaTime * stepScale;

            // 1. Objetivo: dirección deseada y velocidad adaptada a la pendiente.
            AgentIntent intent = AgentIntent.Of(position, locomotion, navigation, fear, Settings, ElapsedTime);
            float2 desiredDirection = intent.Direction;
            float2 heading = math.normalizesafe(currentVelocity, intent.ToTarget);
            float uphillSlope = math.max(0f, math.dot(surface.SampleGradient(position), desiredDirection));
            float desiredSpeed = intent.Standing
                ? 0f
                : locomotion.PreferredSpeed * math.saturate(1f - Settings.SlopeSpeedPenalty * uphillSlope) * intent.SpeedFactor;
            float2 acceleration = CrowdSteering.GoalForce(desiredDirection * desiredSpeed, currentVelocity, Settings.RelaxationTime);

            // 2. Vecinos.
            acceleration += around.Acceleration;
            float2 contactCorrection = around.Correction;
            float corpseLift = around.Lift;
            if (intent.Standing)
            {
                float2 braking = CrowdSteering.GoalForce(float2.zero, currentVelocity, Settings.RelaxationTime);
                acceleration = braking + StandingYield * (acceleration - braking);
            }

            // El jugador: se le esquiva con antelación y, si hay contacto, el peatón se aparta él
            // solo (corrección completa, no la mitad), porque el jugador no cede.
            if (Player.Active)
            {
                AccumulatePlayer(slot.Value, position, currentVelocity, heading, radius, ref acceleration, ref contactCorrection);
            }

            // Mobiliario, árboles y monumentos: no se mueven, así que cede siempre el peatón.
            bool nearObstacle = surface.TryGetObstacle(position, out float3 obstacle);
            if (nearObstacle)
            {
                AccumulateObstacle(slot.Value, position, currentVelocity, desiredDirection, ObstacleSoftBody * radius, obstacle, ref acceleration, ref contactCorrection);
            }

            // 3. Bordes del área transitable.
            acceleration += CrowdSteering.BoundaryForce(position, radius, BoundsMin, BoundsMax, Settings);

            // 4. Integración (Euler semi-implícito) con límites de aceleración y velocidad.
            acceleration = CrowdSteering.ClampLength(acceleration, Settings.MaxAcceleration);
            float2 newVelocity = currentVelocity + acceleration * stepTime;
            float trampleSpeedFactor = 1f - Settings.CorpseSlowdown * around.Overlap;
            newVelocity = CrowdSteering.ClampLength(newVelocity, locomotion.PreferredSpeed * Settings.MaxSpeedFactor * trampleSpeedFactor * intent.SpeedFactor);

            if (intent.Standing)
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
            float2 inset = new float2(radius);
            newPosition = math.clamp(newPosition, BoundsMin + inset, BoundsMax - inset);

            if (nearObstacle)
            {
                newPosition = KeepOut(ref surface, newPosition, radius);
            }

            // 5. Escribir resultado: posición sobre el relieve y orientación suavizada.
            velocity.Value = newVelocity;
            velocity.Travel = math.lerp(velocity.Travel, (newPosition - position) / DeltaTime, 1f - math.exp(-DeltaTime / TravelSmoothing));
            if (intent.Dancing)
            {
                // Baile: brincan y giran sobre sí mismos, cada uno a su ritmo y hacia su lado.
                float beat = ElapsedTime * 7.5f + locomotion.WanderPhase * 3f;
                corpseLift += 0.11f * math.abs(math.sin(beat));
                float spin = ((slot.Value & 1) == 0 ? 1f : -1f) * (2.5f + math.frac(locomotion.WanderPhase) * 2f);
                transform.Rotation = math.mul(transform.Rotation, quaternion.RotateY(spin * stepTime));
            }

            transform.Position = new float3(newPosition.x, surface.SampleHeight(newPosition) + corpseLift, newPosition.y);

            if (!intent.Dancing && math.lengthsq(newVelocity) > MinSpeedToTurn * MinSpeedToTurn)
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
            newPosition = KeepOut(ref surface, newPosition, radius);
            transform.Position = new float3(newPosition.x, surface.SampleHeight(newPosition) + lift, newPosition.y);
        }

        /// <summary>Pase lo que pase (empujones, apariciones), nadie acaba dentro de un árbol o de un coche.</summary>
        private static float2 KeepOut(ref WalkableHeightField surface, float2 position, float radius)
        {
            // Dos veces: al salir de uno se puede acabar dentro del de al lado.
            for (int i = 0; i < 2; i++)
            {
                if (!surface.TryGetObstacle(position, out WalkableObstacle obstacle))
                {
                    break;
                }

                float inside = ObstacleBody * radius - obstacle.Gap(position, out float2 outward);
                if (inside <= 0f)
                {
                    break;
                }

                position += outward * inside;
            }

            return position;
        }

        private void AccumulatePlayer(
            int slot, float2 position, float2 currentVelocity, float2 heading, float selfRadius,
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
                : CrowdSteering.DeterministicDirection(slot, -1);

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
            int slot, float2 position, float2 currentVelocity, float2 desiredDirection, float selfRadius, float3 obstacle,
            ref float2 acceleration, ref float2 contactCorrection)
        {
            float2 offset = obstacle.xy - position;
            float distance = math.length(offset);
            float2 toward = distance > MinDistance ? offset / distance : -CrowdSteering.DeterministicDirection(slot, -1);
            float combinedRadius = selfRadius + obstacle.z;
            acceleration += CrowdSteering.AnticipatoryForce(offset, currentVelocity, combinedRadius, Settings, out _);
            contactCorrection -= 2f * CrowdSteering.ContactCorrection(toward, distance, combinedRadius);

            float facing = math.dot(desiredDirection, toward);
            if (facing > 0f)
            {
                var side = new float2(-toward.y, toward.x);
                float lean = math.dot(desiredDirection, side);
                float sign = math.abs(lean) < 0.05f ? ((slot & 1) == 0 ? 1f : -1f) : math.sign(lean);
                float closeness = math.saturate(1f - (distance - combinedRadius) / WalkableHeightField.ObstacleReach);
                acceleration += side * (sign * facing * closeness * closeness * ObstacleSidestep);
            }
        }
    }
}
