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
    /// La gente que usa la ciudad: quien pasa cerca de un banco, una terraza, un corrillo o un escaparate libre se lo
    /// queda, está un rato y sigue su paseo. Con un susto se levanta y huye.
    /// Cada sitio es de una sola persona: los que lo quieren lo piden en paralelo y un único job se lo da al primero,
    /// así que dos no pueden sentarse en el mismo asiento. Ese reparto lo programa <see cref="AgentPlaceAssignmentSystem"/>
    /// al final de la simulación, fuera del camino de la dirección de los peatones.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentNavigationSystem))]
    [UpdateBefore(typeof(CrowdLocomotionSystem))]
    [BurstCompile]
    public partial struct AgentActivitySystem : ISystem
    {
        /// <summary>Segundos que se llenan los sitios de golpe, con la multitud recién creada.</summary>
        private const float FillTime = 1.5f;

        private BlobAssetReference<CrowdPlaceSet> _known;
        private NativeArray<PlaceState> _places;
        private NativeArray<byte> _company;
        private NativeQueue<PlaceClaim> _claims;
        private NativeReference<float> _fillLeft;
        private uint _frame;
        private UsePlacesStep _step;
        private bool _ready;
        private AssignPlacesJob _pendingAssignment;
        private bool _hasPendingAssignment;

        public void OnCreate(ref SystemState state)
        {
            _claims = new NativeQueue<PlaceClaim>(Allocator.Persistent);
            _fillLeft = new NativeReference<float>(Allocator.Persistent);
            _places = new NativeArray<PlaceState>(1, Allocator.Persistent);
            _company = new NativeArray<byte>(1, Allocator.Persistent);

            // CrowdLocomotionSystem mete este paso en su job aunque aquí no haya nada que hacer: los arrays tienen que existir.
            _step = new UsePlacesStep { States = _places, Company = _company, Claims = _claims.AsParallelWriter(), FillLeft = _fillLeft };

            // Los jobs que usan esos arrays los programan otros sistemas, y todos escriben AgentActivity: al declararlo, la
            // dependencia de este los incluye.
            state.GetComponentTypeHandle<AgentActivity>();
            state.RequireForUpdate<CrowdSimulationSettings>();
            state.RequireForUpdate<CrowdEnvironment>();
            state.RequireForUpdate<CrowdPlaces>();
            state.RequireForUpdate<CrowdGestures>();
            state.RequireForUpdate<CrowdAgent>();
        }

        public void OnDestroy(ref SystemState state)
        {
            // Los jobs que usan estos arrays los programan otros sistemas: puede quedar alguno.
            state.EntityManager.CompleteAllTrackedJobs();
            _ready = false;
            _hasPendingAssignment = false;
            _claims.Dispose();
            _fillLeft.Dispose();
            DisposeArrays();
        }

        private void DisposeArrays()
        {
            if (_places.IsCreated)
            {
                _places.Dispose();
                _company.Dispose();
            }
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdSimulationSettings settings = SystemAPI.GetSingleton<CrowdSimulationSettings>();
            CrowdEnvironment environment = SystemAPI.GetSingleton<CrowdEnvironment>();
            BlobAssetReference<CrowdPlaceSet> set = SystemAPI.GetSingleton<CrowdPlaces>().Value;
            float deltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime);
            if (!set.IsCreated || set.Value.Places.Length == 0 || deltaTime <= 0f || !environment.HeightField.IsCreated)
            {
                return;
            }

            if (set != _known)
            {
                state.Dependency.Complete(); // Incluye el reparto del frame anterior: escribe AgentActivity.
                _hasPendingAssignment = false;
                DisposeArrays();
                _known = set;
                _places = new NativeArray<PlaceState>(set.Value.Places.Length, Allocator.Persistent);
                _company = new NativeArray<byte>(math.max(set.Value.Groups, 1), Allocator.Persistent);
                _claims.Clear();
            }

            _frame++;
            CrowdGestures gestures = SystemAPI.GetSingleton<CrowdGestures>();
            bool open = settings.RecycleMode == CrowdRecycleMode.ClosedStreet && settings.PlaceUse > 0f;

            _step = new UsePlacesStep
            {
                Set = set,
                States = _places,
                Company = _company,
                Claims = _claims.AsParallelWriter(),
                FillLeft = _fillLeft,
                HeightField = environment.HeightField,
                Settings = settings,
                Durations = gestures.Durations,
                HasActions = gestures.HasActions,
                Lanes = new CrowdLanes(environment.BoundsMin, environment.BoundsMax, settings.LaneWidth, environment.HeightField.Value.LargestObstacle),
                Open = open,
                Frame = _frame,
                DeltaTime = deltaTime,
            };
            _ready = true;

            // El reparto (un solo hilo) lo programa AgentPlaceAssignmentSystem al final del grupo, para que nadie lo espere.
            _pendingAssignment = new AssignPlacesJob
            {
                Set = set,
                States = _places,
                Company = _company,
                Claims = _claims,
                FillLeft = _fillLeft,
                PlaceUse = math.clamp(settings.PlaceUse, 0.02f, 0.98f),
                FillTime = FillTime,
                DeltaTime = deltaTime,
                Seed = math.hash(new uint2(settings.RandomSeed, _frame)) | 1u,
            };
            _hasPendingAssignment = true;
        }

        /// <summary>Lo que hay que hacer con cada uno este frame, para <see cref="CrowdLocomotionSystem"/>.</summary>
        internal bool Take(out UsePlacesStep step)
        {
            step = _step;
            bool ready = _ready;
            _ready = false;
            return ready;
        }

        /// <summary>El reparto de los sitios pedidos este frame, para <see cref="AgentPlaceAssignmentSystem"/>.</summary>
        internal bool TakePendingAssignment(out AssignPlacesJob job)
        {
            job = _pendingAssignment;
            bool pending = _hasPendingAssignment;
            _hasPendingAssignment = false;
            _pendingAssignment = default;
            return pending;
        }

        public enum PlaceStatus : byte
        {
            /// <summary>Aún sin repartir (multitud nueva).</summary>
            Fresh = 0,
            Free = 1,
            Taken = 2,

            /// <summary>Vacío un rato antes de que lo quiera otro.</summary>
            Waiting = 3,

            /// <summary>Hay un muerto en él: nadie se sienta encima.</summary>
            Closed = 4,
        }

        public struct PlaceState
        {
            public Entity Occupant;
            public float Wait;
            public PlaceStatus Status;
        }

        public struct PlaceClaim
        {
            public Entity Agent;
            public int Place;
        }
    }

    /// <summary>
    /// Reparte los sitios que la gente ha pedido en el frame (<see cref="AssignPlacesJob"/>), al final de la simulación
    /// de la multitud. Su job es de un solo hilo y solo lo necesita el frame siguiente: aquí corre a la vez que el
    /// dibujado en vez de retrasar la dirección de los peatones. Quien consigue sitio empieza a ir hacia él un frame
    /// después que antes, cosa que no se nota.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup), OrderLast = true)]
    [BurstCompile]
    public partial struct AgentPlaceAssignmentSystem : ISystem
    {
        private SystemHandle _activity;

        public void OnCreate(ref SystemState state)
        {
            _activity = state.World.GetOrCreateSystem<AgentActivitySystem>();
            state.RequireForUpdate<CrowdAgent>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            ref AgentActivitySystem activity = ref state.WorldUnmanaged.GetUnsafeSystemRef<AgentActivitySystem>(_activity);
            if (!activity.TakePendingAssignment(out AssignPlacesJob job))
            {
                return;
            }

            job.Activities = SystemAPI.GetComponentLookup<AgentActivity>();
            job.Deaths = SystemAPI.GetComponentLookup<AgentDeath>(true);
            state.Dependency = job.Schedule(state.Dependency);
        }
    }

    /// <summary>Cada vivo: si no hace nada, mira si le apetece un sitio; si ya tiene uno, sigue con lo suyo.</summary>
    public struct UsePlacesStep
    {
        /// <summary>A qué distancia (m) ve un sitio libre.</summary>
        private const float SightDistance = 6.5f;

        /// <summary>Cada cuántos frames mira cada uno, y con qué ganas lo coge.</summary>
        private const uint LookEvery = 16;
        private const float Eagerness = 0.5f;

        /// <summary>Miedo a partir del cual se levanta. Por encima del que da tener cerca a la Muerte, que solo incomoda.</summary>
        private const float ScaredEnough = 0.36f;

        /// <summary>A esta distancia (m) de la entrada deja de andar como uno más.</summary>
        private const float ArrivalDistance = 0.75f;

        /// <summary>Segundos que insiste en llegar antes de dejarlo.</summary>
        private const float GivesUpAfter = 14f;

        /// <summary>Segundos que tarda en apetecerle otro sitio (mínimo y máximo).</summary>
        private const float MinContentment = 20f;
        private const float MaxContentment = 70f;

        private const float GlideSpeed = 1.05f;
        private const float TurnRate = 6f;
        private const float StanceSpeed = 1.1f;

        [ReadOnly] public BlobAssetReference<CrowdPlaceSet> Set;
        [ReadOnly] public NativeArray<AgentActivitySystem.PlaceState> States;
        [ReadOnly] public NativeArray<byte> Company;
        [ReadOnly] public NativeReference<float> FillLeft;
        public NativeQueue<AgentActivitySystem.PlaceClaim>.ParallelWriter Claims;
        [ReadOnly] public BlobAssetReference<WalkableHeightField> HeightField;
        public CrowdSimulationSettings Settings;
        public FixedList512Bytes<float> Durations;
        public bool HasActions;
        public CrowdLanes Lanes;
        public bool Open;
        public uint Frame;
        public float DeltaTime;

        public void Execute(
            Entity entity,
            ref AgentActivity activity,
            ref AgentNavigation navigation,
            ref AgentVelocity velocity,
            ref LocalTransform transform,
            ref AgentAnimationPhase phase,
            ref AgentRandom random,
            in AgentLocomotion locomotion,
            in AgentFear fear,
            in AgentAction action)
        {
            if (activity.Stage == ActivityStage.None)
            {
                activity.Time = math.max(0f, activity.Time - DeltaTime);
                // Quien va con algo en la mano, o está a otra cosa, sigue su camino.
                if (Open && action.Habit == CrowdAction.None && !action.IsStanding && !action.IsStopping)
                {
                    LookForPlace(entity, activity, navigation, velocity.Value, transform.Position.xz, fear.Value, ref random.Value);
                }

                return;
            }

            StreetPlace place = Set.Value.Places[activity.Place];
            bool scared = fear.Value > ScaredEnough;
            float2 position = transform.Position.xz;
            switch (activity.Stage)
            {
                case ActivityStage.Going:
                    activity.Time += DeltaTime;
                    navigation.Target = place.Access;
                    navigation.Pause = 0f;
                    if (scared || activity.Time > GivesUpAfter)
                    {
                        Release(position, ref activity, ref navigation, ref random.Value);
                    }
                    else if (math.distancesq(position, place.Access) < ArrivalDistance * ArrivalDistance)
                    {
                        Enter(ActivityStage.Entering, ref activity);
                    }

                    return;

                case ActivityStage.Appearing:
                    Place(place, 1f, ref transform);
                    transform.Rotation = Facing(place.Facing);
                    velocity.Value = float2.zero;
                    StartUsing(place, action.IsActor, ref activity, ref random.Value);
                    // Cada uno por donde iba: si no, todos harían lo mismo a la vez.
                    activity.Time = random.Value.NextFloat(0f, 0.95f);
                    activity.Left *= random.Value.NextFloat(0.1f, 1f);
                    phase.Value = AgentAnimationPhase.Gesture(activity.Gesture, activity.Time);
                    return;

                case ActivityStage.Entering:
                    if (scared)
                    {
                        Enter(ActivityStage.Leaving, ref activity);
                    }
                    else if (Glide(place.Stand, math.min(GlideSpeed, locomotion.PreferredSpeed), ref transform, ref velocity))
                    {
                        Enter(ActivityStage.Settling, ref activity);
                    }

                    return;

                case ActivityStage.Settling:
                    Settle(place, scared, action.IsActor, ref activity, ref velocity, ref transform, ref phase, ref random.Value);
                    return;

                case ActivityStage.Sitting:
                    velocity.Value = float2.zero;
                    activity.Time = math.min(1f, activity.Time + DeltaTime / Durations[(int)CrowdGesture.SitDown]);
                    Place(place, activity.Time, ref transform);
                    Turn(place.Facing, ref transform);
                    phase.Value = SitPhase(activity.Time);
                    if (scared)
                    {
                        activity.Stage = ActivityStage.Rising;
                    }
                    else if (activity.Time >= 1f)
                    {
                        StartUsing(place, action.IsActor, ref activity, ref random.Value);
                    }

                    return;

                case ActivityStage.Using:
                    velocity.Value = float2.zero;
                    activity.Left -= DeltaTime;
                    activity.Time += DeltaTime / Durations[(int)activity.Gesture];
                    bool finished = activity.Time >= 1f; // Los gestos acaban como empiezan: ahí se cambia sin saltos.
                    if (scared || (finished && (activity.Left <= 0f || !Open)))
                    {
                        activity.Stage = place.IsSeat ? ActivityStage.Rising : ActivityStage.Leaving;
                        activity.Time = place.IsSeat ? 1f : 0f;
                        phase.Value = place.IsSeat ? SitPhase(1f) : AgentAnimationPhase.Stance;
                        return;
                    }

                    if (finished)
                    {
                        activity.Time = 0f;
                        activity.Gesture = PickGesture(activity.Place, action.IsActor, ref random.Value);
                    }

                    phase.Value = AgentAnimationPhase.Gesture(activity.Gesture, activity.Time);
                    return;

                case ActivityStage.Rising:
                    velocity.Value = float2.zero;
                    float haste = scared ? 2.6f : 1f;
                    activity.Time = math.max(0f, activity.Time - DeltaTime * haste / Durations[(int)CrowdGesture.SitDown]);
                    Place(place, activity.Time, ref transform);
                    phase.Value = SitPhase(activity.Time);
                    if (activity.Time <= 0f)
                    {
                        phase.Value = AgentAnimationPhase.Stance;
                        Enter(ActivityStage.Leaving, ref activity);
                    }

                    return;

                case ActivityStage.Leaving:
                    float speed = locomotion.PreferredSpeed * (scared ? Settings.FearSpeedBoost : 1f);
                    if (Glide(place.Access, speed, ref transform, ref velocity))
                    {
                        Release(transform.Position.xz, ref activity, ref navigation, ref random.Value);
                    }

                    return;
            }
        }

        private void LookForPlace(
            Entity entity, in AgentActivity activity, in AgentNavigation navigation, float2 velocity, float2 position, float fear, ref Random random)
        {
            bool filling = FillLeft.Value > 0f;
            if (navigation.RouteIndex == AgentNavigation.Unassigned || fear > 0f
                || (!filling && (((uint)entity.Index + Frame) % LookEvery != 0 || navigation.Pause > 0f || activity.Time > 0f)))
            {
                return;
            }

            ref CrowdPlaceSet set = ref Set.Value;
            int2 min = set.CellOf(position - SightDistance);
            int2 max = set.CellOf(position + SightDistance);
            int chosen = AgentActivity.NoPlace;
            int seen = 0;
            for (int z = min.y; z <= max.y; z++)
            {
                for (int x = min.x; x <= max.x; x++)
                {
                    int cell = z * set.Cells.x + x;
                    for (int s = set.CellStart[cell]; s < set.CellStart[cell + 1]; s++)
                    {
                        int candidate = set.Sorted[s];
                        if (States[candidate].Status != AgentActivitySystem.PlaceStatus.Free)
                        {
                            continue;
                        }

                        // De paso: nadie da media vuelta para sentarse.
                        float2 offset = set.Places[candidate].Access - position;
                        if (math.lengthsq(offset) > SightDistance * SightDistance || (!filling && math.dot(offset, velocity) < 0f))
                        {
                            continue;
                        }

                        seen++;
                        if (random.NextInt(seen) == 0)
                        {
                            chosen = candidate;
                        }
                    }
                }
            }

            if (chosen != AgentActivity.NoPlace && random.NextFloat() < Eagerness)
            {
                Claims.Enqueue(new AgentActivitySystem.PlaceClaim { Agent = entity, Place = chosen });
            }
        }

        private static void Enter(ActivityStage stage, ref AgentActivity activity)
        {
            activity.Stage = stage;
            activity.Time = 0f;
        }

        /// <summary>Junta los pies y se gira: de esa pose salen todos los gestos.</summary>
        private void Settle(
            in StreetPlace place, bool scared, bool isActor, ref AgentActivity activity, ref AgentVelocity velocity,
            ref LocalTransform transform, ref AgentAnimationPhase phase, ref Random random)
        {
            velocity.Value = float2.zero;
            activity.Time += DeltaTime;
            Turn(place.Facing, ref transform);
            float current = AgentAnimationPhase.WalkPhase(phase.Value);
            float left = math.frac(AgentAnimationPhase.Stance - current + 1f);
            float step = StanceSpeed * DeltaTime;
            bool still = left <= step || left > 0.9999f;
            phase.Value = still ? AgentAnimationPhase.Stance : math.frac(current + step);
            if (scared)
            {
                Enter(ActivityStage.Leaving, ref activity);
                return;
            }

            bool turned = math.dot(math.forward(transform.Rotation).xz, place.Facing) > 0.995f;
            if (!still || (!turned && activity.Time < 2f))
            {
                return;
            }

            if (place.IsSeat)
            {
                Enter(ActivityStage.Sitting, ref activity);
            }
            else
            {
                StartUsing(place, isActor, ref activity, ref random);
            }
        }

        private void StartUsing(in StreetPlace place, bool isActor, ref AgentActivity activity, ref Random random)
        {
            Enter(ActivityStage.Using, ref activity);
            activity.Gesture = PickGesture(activity.Place, isActor, ref random);
            float2 stay = StayFor(place.Kind);
            activity.Left = random.NextFloat(stay.x, stay.y) * (isActor && IsPerformer(activity.Place) ? 2f : 1f);
        }

        private bool IsPerformer(int place) => HasActions && Set.Value.Performer[Set.Value.Places[place].Group] == place;

        /// <summary>El espectáculo de un corrillo: siempre el mismo.</summary>
        private static CrowdAction ShowOf(int group)
        {
            switch (math.hash(new int2(group, 191)) % 9)
            {
                case 0: case 1: case 2: return CrowdAction.Guitar;
                case 3: case 4: return CrowdAction.Juggle;
                case 5: case 6: return CrowdAction.Statue;
                case 7: return CrowdAction.Dance;
                default: return CrowdAction.Preach;
            }
        }

        /// <summary>Segundos que se queda la gente en cada tipo de sitio (mínimo y máximo).</summary>
        public static float2 StayFor(StreetPlaceKind kind)
        {
            switch (kind)
            {
                case StreetPlaceKind.Terrace:
                    return new float2(60f, 150f);
                case StreetPlaceKind.Bench:
                    return new float2(35f, 100f);
                case StreetPlaceKind.Chat:
                    return new float2(25f, 80f);
                default:
                    return new float2(10f, 35f);
            }
        }

        /// <summary>Con compañía se charla; solo, se mira alrededor. En la terraza, además, se bebe.</summary>
        private CrowdGesture PickGesture(int index, bool isActor, ref Random random)
        {
            StreetPlace place = Set.Value.Places[index];
            bool accompanied = Company[place.Group] > 1;
            float luck = random.NextFloat();
            if (HasActions && isActor && PickAction(index, place, accompanied, ref random, out CrowdAction action))
            {
                return (CrowdGesture)(int)action;
            }

            switch (place.Kind)
            {
                case StreetPlaceKind.Terrace:
                    return luck < 0.4f ? CrowdGesture.SitDrink
                        : accompanied && luck < 0.85f ? CrowdGesture.SitTalk
                        : CrowdGesture.SitLook;
                case StreetPlaceKind.Bench:
                    return accompanied && luck < 0.5f ? CrowdGesture.SitTalk : CrowdGesture.SitLook;
                case StreetPlaceKind.Chat:
                    return accompanied && luck < 0.8f ? CrowdGesture.StandTalk : CrowdGesture.StandLook;
                default:
                    return accompanied && luck < 0.3f ? CrowdGesture.StandTalk : CrowdGesture.StandLook;
            }
        }

        /// <summary>Lo que se hace en un sitio además de los gestos de siempre: actuar, leer el periódico, hacer fotos... Solo los pocos que hacen acciones.</summary>
        private bool PickAction(int index, in StreetPlace place, bool accompanied, ref Random random, out CrowdAction action)
        {
            float luck = random.NextFloat();
            action = CrowdAction.None;
            int performer = Set.Value.Performer[place.Group];
            if (performer == index)
            {
                action = ShowOf(place.Group);
            }
            else if (place.Kind == StreetPlaceKind.Bench)
            {
                action = accompanied ? CrowdAction.None
                    : luck < 0.4f ? CrowdAction.Newspaper
                    : luck < 0.65f ? CrowdAction.Doze
                    : CrowdAction.None;
            }
            else if (place.Kind == StreetPlaceKind.Look)
            {
                action = luck < 0.12f ? CrowdAction.Photo
                    : luck < 0.22f ? CrowdAction.Selfie
                    : luck < 0.32f ? CrowdAction.CrossArms
                    : luck < 0.38f ? CrowdAction.CheckWatch
                    : luck < 0.46f ? CrowdAction.Map
                    : luck < 0.5f ? CrowdAction.Stretch
                    : accompanied && luck < 0.58f ? CrowdAction.Point
                    : CrowdAction.None;
            }
            else if (place.Kind == StreetPlaceKind.Chat)
            {
                action = luck < 0.1f ? CrowdAction.CrossArms : luck < 0.15f ? CrowdAction.Point : CrowdAction.None;
            }

            return action != CrowdAction.None;
        }

        /// <summary>El clip de sentarse no se repite: su último fotograma (de 32) es estar sentado.</summary>
        private static float SitPhase(float progress) =>
            AgentAnimationPhase.Gesture(CrowdGesture.SitDown, progress * (31f / 32f));

        /// <summary>Entre de pie (0) y sentado (1): cada uno apoya a la altura del asiento, sea alto o bajo.</summary>
        private void Place(in StreetPlace place, float progress, ref LocalTransform transform)
        {
            var standing = new float3(place.Stand.x, HeightField.Value.SampleHeight(place.Stand), place.Stand.y);
            if (!place.IsSeat)
            {
                transform.Position = standing;
                return;
            }

            float2 feet = place.Position.xz + place.Facing * (AgentActivity.SeatBack * transform.Scale);
            var seated = new float3(feet.x, place.Position.y - AgentActivity.SeatHeight * transform.Scale, feet.y);
            transform.Position = math.lerp(standing, seated, math.smoothstep(0f, 1f, progress));
        }

        /// <summary>Anda en línea recta hasta un punto, entre los muebles. Devuelve true al llegar.</summary>
        private bool Glide(float2 target, float speed, ref LocalTransform transform, ref AgentVelocity velocity)
        {
            speed = math.max(speed, 0.3f);
            float2 offset = target - transform.Position.xz;
            float distance = math.length(offset);
            float2 direction = math.normalizesafe(offset);
            bool arrived = distance <= speed * DeltaTime;
            float2 position = arrived ? target : transform.Position.xz + direction * speed * DeltaTime;
            velocity.Value = direction * speed;
            velocity.Travel = velocity.Value;
            transform.Position = new float3(position.x, HeightField.Value.SampleHeight(position), position.y);
            if (distance > 0.05f)
            {
                Turn(direction, ref transform);
            }

            return arrived;
        }

        private void Turn(float2 direction, ref LocalTransform transform) =>
            transform.Rotation = math.slerp(transform.Rotation, Facing(direction), 1f - math.exp(-TurnRate * DeltaTime));

        /// <summary>Sigue su paseo desde donde está: al no tener destino, AgentNavigationSystem le da uno.</summary>
        private void Release(float2 position, ref AgentActivity activity, ref AgentNavigation navigation, ref Random random)
        {
            activity.Place = AgentActivity.NoPlace;
            activity.Stage = ActivityStage.None;
            activity.Time = random.NextFloat(MinContentment, MaxContentment);
            navigation.Lane = Lanes.FromWorld(position);
            navigation.Target = position;
        }

        private static quaternion Facing(float2 direction) =>
            quaternion.LookRotationSafe(new float3(direction.x, 0f, direction.y), math.up());
    }

    /// <summary>Lleva la cuenta de los sitios: reparte los pedidos y libera los que se quedan vacíos.</summary>
    [BurstCompile]
    public struct AssignPlacesJob : IJob
    {
        [ReadOnly] public BlobAssetReference<CrowdPlaceSet> Set;
        public NativeArray<AgentActivitySystem.PlaceState> States;
        public NativeArray<byte> Company;
        public NativeQueue<AgentActivitySystem.PlaceClaim> Claims;
        public NativeReference<float> FillLeft;
        public ComponentLookup<AgentActivity> Activities;
        [ReadOnly] public ComponentLookup<AgentDeath> Deaths;
        public float PlaceUse;
        public float FillTime;
        public float DeltaTime;
        public uint Seed;

        public void Execute()
        {
            ref BlobArray<StreetPlace> places = ref Set.Value.Places;
            var random = new Random(Seed);
            for (int g = 0; g < Company.Length; g++)
            {
                Company[g] = 0;
            }

            bool renewed = false;
            for (int i = 0; i < States.Length; i++)
            {
                AgentActivitySystem.PlaceState place = States[i];
                bool occupied = place.Status == AgentActivitySystem.PlaceStatus.Taken
                    || place.Status == AgentActivitySystem.PlaceStatus.Closed;
                if (occupied && !Activities.HasComponent(place.Occupant))
                {
                    place.Status = AgentActivitySystem.PlaceStatus.Fresh; // Multitud nueva.
                }

                switch (place.Status)
                {
                    case AgentActivitySystem.PlaceStatus.Fresh:
                        renewed = true;
                        place.Occupant = Entity.Null;
                        place.Status = random.NextFloat() < PlaceUse
                            ? AgentActivitySystem.PlaceStatus.Free
                            : AgentActivitySystem.PlaceStatus.Waiting;
                        place.Wait = VacantFor(places[i].Kind, ref random);
                        break;

                    case AgentActivitySystem.PlaceStatus.Waiting:
                        place.Wait -= DeltaTime;
                        if (place.Wait <= 0f)
                        {
                            place.Status = AgentActivitySystem.PlaceStatus.Free;
                        }

                        break;

                    case AgentActivitySystem.PlaceStatus.Taken:
                        AgentActivity activity = Activities[place.Occupant];
                        bool dead = Deaths.HasComponent(place.Occupant) && Deaths.IsComponentEnabled(place.Occupant);
                        if (dead && activity.Place == i && activity.Stage > ActivityStage.Entering)
                        {
                            place.Status = AgentActivitySystem.PlaceStatus.Closed;
                        }
                        else if (dead || activity.Place != i)
                        {
                            place.Occupant = Entity.Null;
                            place.Status = AgentActivitySystem.PlaceStatus.Waiting;
                            place.Wait = VacantFor(places[i].Kind, ref random);
                        }
                        else if (activity.Stage == ActivityStage.Using)
                        {
                            Company[places[i].Group]++;
                        }

                        break;
                }

                States[i] = place;
            }

            FillLeft.Value = renewed ? FillTime : math.max(0f, FillLeft.Value - DeltaTime);
            while (Claims.TryDequeue(out AgentActivitySystem.PlaceClaim claim))
            {
                AgentActivitySystem.PlaceState place = States[claim.Place];
                if (place.Status != AgentActivitySystem.PlaceStatus.Free || !Activities.HasComponent(claim.Agent)
                    || Activities[claim.Agent].Stage != ActivityStage.None)
                {
                    continue;
                }

                place.Status = AgentActivitySystem.PlaceStatus.Taken;
                place.Occupant = claim.Agent;
                States[claim.Place] = place;
                Activities[claim.Agent] = new AgentActivity
                {
                    Place = claim.Place,
                    Stage = FillLeft.Value > 0f ? ActivityStage.Appearing : ActivityStage.Going,
                };
            }
        }

        /// <summary>Segundos que un sitio se queda vacío, para que esté ocupado la parte del tiempo que se pide.</summary>
        private float VacantFor(StreetPlaceKind kind, ref Random random)
        {
            const float Approach = 9f; // Lo que pasa, de media, desde que queda libre hasta que el siguiente se instala.
            float2 stay = UsePlacesStep.StayFor(kind);
            float vacant = 0.5f * (stay.x + stay.y) * (1f - PlaceUse) / PlaceUse * random.NextFloat(0.3f, 1.7f);
            return math.max(0f, vacant - Approach);
        }
    }
}
