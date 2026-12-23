using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Qué hace la gente por la calle además de andar (<see cref="AgentAction"/>): los que van con el móvil, un café o las
    /// bolsas; los que se paran un momento a hacerse un selfie o a atarse los cordones, y los que reaccionan al ver a la
    /// Muerte. Nadie huye: se quedan en el sitio, de cara a ella, y luego siguen su paseo.
    /// Pararse solo se paran cerca de la cámara, que es donde se ve: así no se atasca la calle entera.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentActivitySystem))]
    [UpdateBefore(typeof(CrowdLocomotionSystem))]
    [BurstCompile]
    public partial struct AgentActionSystem : ISystem
    {
        /// <summary>Segundos que tarda en pasarse el sobresalto de una muerte.</summary>
        private const float AlarmDuration = 5f;

        /// <summary>Cuánta gente va con algo en la mano (móvil, café, helado, bolsas): uno de cada diez.</summary>
        public const float CarrierShare = 0.1f;

        /// <summary>
        /// Cuánta gente, aparte, hace las demás acciones (selfies, reaccionar a la Muerte, correr...): uno de cada cien.
        /// Los cameos con acción propia no cuentan.
        /// </summary>
        public const float ActorShare = 0.01f;

        /// <summary>De esos, cuántos han salido a correr.</summary>
        private const float JoggerShare = 0.1f;

        /// <summary>
        /// El recuento de vivos. Es una consulta aparte del sistema a propósito: pedido con SystemAPI, su job contaba como
        /// lector de <see cref="CrowdPopulation"/>, y <see cref="AgentDeathSystem"/>, que lo escribe en el hilo principal, tenía
        /// que esperar en cada frame a que acabara de andar toda la multitud.
        /// </summary>
        private EntityQuery _populationQuery;
        private int _alive;
        private float _alarm;
        private ActStep _step;
        private bool _ready;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _populationQuery = new EntityQueryBuilder(Allocator.Temp).WithAll<CrowdPopulation>().Build(state.EntityManager);
            state.RequireForUpdate<CrowdSimulationSettings>();
            state.RequireForUpdate<CrowdGestures>();
            state.RequireForUpdate<AgentAction>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdGestures gestures = SystemAPI.GetSingleton<CrowdGestures>();
            if (!gestures.HasActions)
            {
                return;
            }

            CrowdSimulationSettings settings = SystemAPI.GetSingleton<CrowdSimulationSettings>();
            float deltaTime = math.min(SystemAPI.Time.DeltaTime, settings.MaxDeltaTime);
            _alarm = math.max(0f, _alarm - deltaTime / AlarmDuration);
            if (_populationQuery.TryGetSingleton(out CrowdPopulation population))
            {
                if (population.Alive < _alive)
                {
                    _alarm = 1f;
                }

                _alive = population.Alive;
            }

            SystemAPI.TryGetSingleton(out CrowdViewpoint viewpoint);
            SystemAPI.TryGetSingleton(out CrowdPlayerObstacle player);
            _step = new ActStep
            {
                Durations = gestures.Durations,
                Settings = settings,
                Viewpoint = viewpoint,
                Player = player,
                Alarm = _alarm,
                DeltaTime = deltaTime,
            };
            _ready = true;
        }

        /// <summary>Lo que hay que hacer con cada uno este frame, para <see cref="CrowdLocomotionSystem"/>.</summary>
        internal bool Take(out ActStep step)
        {
            step = _step;
            bool ready = _ready;
            _ready = false;
            return ready;
        }

        /// <summary>Lo que hace cada vivo por la calle además de andar.</summary>
        internal struct ActStep
        {
            /// <summary>Hasta dónde (m) de la cámara se para la gente a hacer algo.</summary>
            private const float StageDistance = 32f;

            /// <summary>Hasta dónde (m) se ve a la Muerte, y desde dónde ya solo se le deja pasar.</summary>
            private const float SeeDistance = 11f;
            private const float TooClose = 1.3f;

            // Probabilidad por segundo de pararse a algo, de que un cameo haga lo suyo y de reaccionar a la Muerte
            // (de normal y recién muerto alguien).
            private const float EverydayRate = 0.12f;
            private const float FavoriteRate = 0.12f;
            private const float ReactionRate = 0.02f;
            private const float AlarmedRate = 0.15f;

            /// <summary>Segundos entre una y otra (mínimo y máximo).</summary>
            private const float MinRest = 15f;
            private const float MaxRest = 50f;

            private const float TurnRate = 6f;

            /// <summary>A partir de esta velocidad (m/s) se ve correr al que ha salido a correr; por debajo de la otra, anda.</summary>
            private const float JogAbove = 1.75f;
            private const float JogBelow = 1.3f;
            private const float JogSpeed = 2.5f;

            private const float Scared = 0.36f;

            public FixedList512Bytes<float> Durations;
            public CrowdSimulationSettings Settings;
            public CrowdViewpoint Viewpoint;
            public CrowdPlayerObstacle Player;
            public float Alarm;
            public float DeltaTime;

            public void Execute(
                ref AgentAction action,
                ref AgentNavigation navigation,
                ref AgentLocomotion locomotion,
                ref AgentRandom random,
                ref AgentAnimationPhase phase,
                ref LocalTransform transform,
                in AgentVelocity velocity,
                in AgentActivity activity,
                in AgentFear fear)
            {
                bool busy = activity.Stage != ActivityStage.None;
                if (busy || fear.Dance > 0f || fear.Value > Scared)
                {
                    if (action.IsStopping || (action.IsStanding && !busy))
                    {
                        Finish(ref action, ref navigation, ref phase, ref random.Value);
                    }

                    if (busy)
                    {
                        // En un banco, un corrillo...: el gesto lo elige AgentActivitySystem.
                        bool acting = activity.Stage == ActivityStage.Using && (int)activity.Gesture >= CrowdActionTable.First;
                        action.Current = acting ? (CrowdAction)(int)activity.Gesture : CrowdAction.None;
                    }

                    return;
                }

                float2 position = transform.Position.xz;
                float2 toPlayer = Player.Position - position;
                if (action.IsStanding)
                {
                    navigation.Pause = 1f;
                    if (IsReaction(action.Current))
                    {
                        Turn(toPlayer, ref transform);
                    }

                    action.Time += DeltaTime / Durations[(int)action.Current];
                    if (action.Time < 1f)
                    {
                        phase.Value = AgentAnimationPhase.Action(action.Current, action.Time);
                    }
                    else if (action.Repeats > 0)
                    {
                        action.Repeats--;
                        action.Time = 0f;
                        phase.Value = AgentAnimationPhase.Action(action.Current, 0f);
                    }
                    else
                    {
                        Finish(ref action, ref navigation, ref phase, ref random.Value);
                    }

                    return;
                }

                if (action.IsStopping)
                {
                    navigation.Pause = 1f;
                    action.Time += DeltaTime;
                    if (IsReaction(action.Next))
                    {
                        Turn(toPlayer, ref transform);
                    }

                    bool feetTogether = !AgentAnimationPhase.IsGesture(phase.Value)
                        && math.abs(phase.Value - AgentAnimationPhase.Stance) < 0.002f;
                    if (feetTogether && (math.lengthsq(velocity.Travel) < 0.09f || action.Time > 1.5f))
                    {
                        action.Current = action.Next;
                        action.Next = CrowdAction.None;
                        action.Time = 0f;
                    }

                    return;
                }

                Walk(ref action, ref locomotion, velocity);
                action.Time = math.max(0f, action.Time - DeltaTime);
                if ((!action.IsActor && action.Favorite == CrowdAction.None) || action.Habit != CrowdAction.None || action.Time > 0f || navigation.Pause > 0f || !Viewpoint.Valid
                    || navigation.RouteIndex == AgentNavigation.Unassigned
                    || math.distancesq(position, Viewpoint.Position.xz) > StageDistance * StageDistance)
                {
                    return;
                }

                float luck = random.Value.NextFloat();
                float distance = math.length(toPlayer);
                bool sees = Player.Active && distance > TooClose && distance < SeeDistance
                    && math.dot(math.forward(transform.Rotation).xz, toPlayer / distance) > 0.45f;
                if (action.IsActor && sees && luck < DeltaTime * math.lerp(ReactionRate, AlarmedRate, Alarm))
                {
                    Begin(PickReaction(ref random.Value), ref action, ref random.Value);
                }
                else if (luck > 1f - DeltaTime * (action.Favorite != CrowdAction.None ? FavoriteRate : EverydayRate))
                {
                    Begin(action.Favorite != CrowdAction.None ? action.Favorite : PickEveryday(ref random.Value), ref action, ref random.Value);
                }
            }

            private static void Walk(ref AgentAction action, ref AgentLocomotion locomotion, in AgentVelocity velocity)
            {
                if (action.Habit == CrowdAction.Jog)
                {
                    locomotion.PreferredSpeed = locomotion.PreferredSpeed > 0f ? JogSpeed : 0f;
                    float speed = math.length(velocity.Travel);
                    action.Current = speed > JogAbove || (action.Current == CrowdAction.Jog && speed > JogBelow)
                        ? CrowdAction.Jog
                        : CrowdAction.None;
                }
                else if (action.Current == CrowdAction.None)
                {
                    action.Current = action.Habit;
                }
            }

            private static bool IsReaction(CrowdAction action) => action >= CrowdAction.HandsOnHead && action <= CrowdAction.CurlUp;

            private static void Begin(CrowdAction next, ref AgentAction action, ref Random random)
            {
                action.Next = next;
                action.Time = 0f;
                bool brief = next == CrowdAction.Wave || next == CrowdAction.CheckWatch || next == CrowdAction.TieLaces
                    || next == CrowdAction.Stretch || next == CrowdAction.Selfie;
                action.Repeats = (byte)(brief ? 0 : random.NextInt(0, 2));
            }

            private static void Finish(ref AgentAction action, ref AgentNavigation navigation, ref AgentAnimationPhase phase, ref Random random)
            {
                if (action.IsStanding)
                {
                    phase.Value = AgentAnimationPhase.Stance;
                    action.Current = CrowdAction.None;
                }

                action.Next = CrowdAction.None;
                action.Repeats = 0;
                action.Time = random.NextFloat(MinRest, MaxRest);
                navigation.Pause = 0f;
            }

            private static CrowdAction PickReaction(ref Random random)
            {
                float luck = random.NextFloat();
                return luck < 0.28f ? CrowdAction.HandsOnHead
                    : luck < 0.55f ? CrowdAction.Film
                    : luck < 0.75f ? CrowdAction.PointAtDeath
                    : luck < 0.89f ? CrowdAction.Beg
                    : CrowdAction.CurlUp;
            }

            private static CrowdAction PickEveryday(ref Random random)
            {
                switch (random.NextInt(0, 10))
                {
                    case 0: case 1: return CrowdAction.Selfie;
                    case 2: case 3: return CrowdAction.Photo;
                    case 4: return CrowdAction.Wave;
                    case 5: return CrowdAction.Point;
                    case 6: return CrowdAction.CheckWatch;
                    case 7: return CrowdAction.TieLaces;
                    case 8: return CrowdAction.Map;
                    default: return CrowdAction.Stretch;
                }
            }

            private void Turn(float2 direction, ref LocalTransform transform)
            {
                if (math.lengthsq(direction) > 0.01f)
                {
                    transform.Rotation = math.slerp(transform.Rotation,
                        quaternion.LookRotationSafe(new float3(direction.x, 0f, direction.y), math.up()), 1f - math.exp(-TurnRate * DeltaTime));
                }
            }
        }

        /// <summary>Lo que va haciendo un peatón al nacer: casi todos, nada (<see cref="CarrierShare"/> y <see cref="ActorShare"/>).</summary>
        public static AgentAction Born(ref Random random)
        {
            float share = random.NextFloat();
            bool carries = share < CarrierShare;
            bool isActor = !carries && share < CarrierShare + ActorShare;
            float luck = random.NextFloat();
            CrowdAction habit = isActor && luck < JoggerShare ? CrowdAction.Jog
                : !carries ? CrowdAction.None
                : luck < 0.32f ? CrowdAction.PhoneWalk
                : luck < 0.48f ? CrowdAction.CallWalk
                : luck < 0.68f ? CrowdAction.CoffeeHold
                : luck < 0.81f ? CrowdAction.IceCreamHold
                : CrowdAction.Shopping;
            return new AgentAction
            {
                Habit = habit,
                IsActor = isActor,
                Variant = (byte)random.NextInt(0, 240),
                Repeats = (byte)random.NextInt(0, 8),
                Time = random.NextFloat(0f, 25f),
            };
        }

        /// <summary>Lo de un cameo: solo lo suyo, y nada en la mano, que muchos ya llevan algo.</summary>
        public static AgentAction BornCameo(CrowdAction own, ref Random random)
        {
            AgentAction action = Born(ref random);
            action.IsActor = false;
            action.Habit = own == CrowdAction.Jog ? own : CrowdAction.None;
            action.Favorite = own == CrowdAction.Jog ? CrowdAction.None : own;
            return action;
        }

        /// <summary>Lo que hace cada cameo, por su nombre (<see cref="CrowdCameo"/>), o nada.</summary>
        public static CrowdAction CameoAction(string name)
        {
            switch (name)
            {
                case "Usáin Voltio":
                    return CrowdAction.Jog;
                case "Maikel Yakson":
                case "Elvus Presli":
                case "Chaquira":
                case "Rosalina":
                case "Bionsé":
                case "Bad Bonito":
                case "Chiquito de la Cazuela":
                    return CrowdAction.Dance;
                case "María Bombo":
                case "El Rubioso":
                case "Aitana Bombatí":
                    return CrowdAction.Selfie;
                case "Isabel Segundona":
                case "Marilín Monrollo":
                case "Leidi Gagá":
                case "Tailor Suif":
                    return CrowdAction.Wave;
                case "Cristino Rolando":
                case "Napoleón Bonapastel":
                case "Arnol Chuarcenegro":
                    return CrowdAction.CrossArms;
                case "Alfred Jíchco":
                case "Andi Guarjol":
                    return CrowdAction.Photo;
                default:
                    return CrowdAction.None;
            }
        }
    }
}
