using GranVia.Core;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Decide A DÓNDE va cada agente (no CÓMO llega): asigna ruta y destino a los agentes
    /// nuevos y recicla a los que llegan, para que la multitud nunca se vacíe.
    /// Aquí se enchufarán en el futuro destinos reales (tiendas, metro, pasos de cebra...).
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup))]
    [UpdateAfter(typeof(CrowdSpawnSystem))]
    [BurstCompile]
    public partial struct AgentNavigationSystem : ISystem
    {
        private AgentNavigationStep _step;
        private bool _ready;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<CrowdSimulationSettings>();
            state.RequireForUpdate<CrowdEnvironment>();
            state.RequireForUpdate<CrowdRoutes>();
            state.RequireForUpdate<CrowdAgent>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            CrowdRoutes routes = SystemAPI.GetSingleton<CrowdRoutes>();
            if (!routes.Value.IsCreated || routes.Value.Value.Routes.Length == 0)
            {
                return;
            }

            CrowdEnvironment environment = SystemAPI.GetSingleton<CrowdEnvironment>();
            CrowdSimulationSettings settings = SystemAPI.GetSingleton<CrowdSimulationSettings>();

            _step = new AgentNavigationStep
            {
                Routes = routes.Value,
                HeightField = environment.HeightField,
                BoundsMin = environment.BoundsMin,
                BoundsMax = environment.BoundsMax,
                Settings = settings,
                ElapsedTime = (float)SystemAPI.Time.ElapsedTime,
                DeltaTime = SystemAPI.Time.DeltaTime,
                Lanes = new CrowdLanes(environment.BoundsMin, environment.BoundsMax, settings.LaneWidth, environment.HeightField.Value.LargestObstacle),
                PauseChance = AgentNavigationStep.PauseChanceFor(settings.StandingShare),
            };
            _ready = true;
        }

        /// <summary>Lo que hay que hacer con cada uno este frame, para <see cref="CrowdLocomotionSystem"/>.</summary>
        internal bool Take(out AgentNavigationStep step)
        {
            step = _step;
            bool ready = _ready;
            _ready = false;
            return ready;
        }
    }

    /// <summary>A dónde va cada vivo. Los muertos ya no van a ninguna parte.</summary>
    public struct AgentNavigationStep
    {
        /// <summary>Fracción de la velocidad deseada con la que arranca un agente recién colocado.</summary>
        private const float InitialSpeedFraction = 0.5f;

        public BlobAssetReference<CrowdRouteSet> Routes;
        public BlobAssetReference<WalkableHeightField> HeightField;
        public float2 BoundsMin;
        public float2 BoundsMax;
        public CrowdSimulationSettings Settings;
        public float ElapsedTime;
        public float DeltaTime;
        public CrowdLanes Lanes;

        /// <summary>Probabilidad de pararse al final de un tramo para que haya la parte de gente parada que se pide.</summary>
        public float PauseChance;

        /// <summary>Distancia a la que se prolonga el objetivo mientras se desvanece, para que siga andando.</summary>
        private const float ExitWalkDistance = 6f;

        // Calle cerrada: paseos por las hileras de CrowdLanes, de punto en punto.

        /// <summary>A esta distancia del punto, a lo largo de la avenida, ya ha llegado.</summary>
        private const float ArrivalDistance = 2.5f;

        /// <summary>Lo mismo a lo ancho, con más manga: no hace falta pisar el punto exacto.</summary>
        private const float ArrivalWidth = 4f;

        /// <summary>Metros de avenida entre un punto y el siguiente. Cortos, para que sigan las curvas de su hilera.</summary>
        private static readonly float2 StepLength = new float2(10f, 18f);

        /// <summary>Metros que se desvía como mucho a lo ancho en cada tramo, sin salirse de los que van hacia su lado.</summary>
        private const float StepDrift = 1.5f;

        /// <summary>Probabilidad de cruzar a otra hilera en cada tramo, y a qué distancia (mínima y máxima, en metros).</summary>
        private const float CrossingChance = 0.045f;
        private static readonly float2 CrossingWidth = new float2(5f, 18f);

        /// <summary>Probabilidad de dar media vuelta en cada tramo.</summary>
        private const float TurnBackChance = 0.01f;

        /// <summary>A qué distancia (m) del final de la calle da la vuelta el que va por fuera de su hilera y el que va por dentro.</summary>
        private static readonly float2 TurnaroundDepth = new float2(2f, 15f);

        /// <summary>Metros antes de cada punta en los que ya nadie cruza ni se gira sin estar atascado: estorbaría a los que dan la vuelta.</summary>
        private const float EndZone = 60f;

        /// <summary>Metros antes de su punto de vuelta en los que un atascado se vuelve ya, sin esperar a llegar.</summary>
        private const float EndDetour = 30f;

        /// <summary>Segundos que se queda parada la gente (mínimo y máximo).</summary>
        private static readonly float2 PauseDuration = new float2(4f, 16f);

        /// <summary>Segundos que se tarda más o menos en andar un tramo: para que los parados salgan los que se piden.</summary>
        private const float StepDuration = 10f;

        /// <summary>Por debajo de esta parte de su velocidad se considera que está atascado.</summary>
        private const float StuckSpeedFraction = 0.25f;

        /// <summary>Segundos que aguanta de media un atascado antes de irse por otro lado.</summary>
        private const float StuckPatience = 4f;

        /// <summary>
        /// Parte de los atascados que se da la vuelta; los demás buscan hueco en otra hilera. Es lo que vacía los
        /// tapones: si nadie volviera sobre sus pasos, seguiría llegando gente por los dos lados. Tiene que ser igual
        /// en los dos sentidos: si no, la gente se va acumulando en un sitio.
        /// </summary>
        private const float StuckTurnBack = 0.6f;

        /// <summary>Metros que se aparta un atascado (mínimo y máximo).</summary>
        private static readonly float2 DetourWidth = new float2(3f, 12f);

        /// <summary>Hueco que se deja entre el punto de destino y el mobiliario.</summary>
        private const float ObstacleMargin = 1f;

        /// <summary>Franja (m) en la que se reparten, como poco, los que rodean una pieza.</summary>
        private const float MinSpread = 3f;

        public void Execute(
            Entity entity,
            ref AgentNavigation navigation,
            ref AgentLocomotion locomotion,
            ref AgentRandom random,
            ref AgentVelocity velocity,
            ref LocalTransform transform,
            ref AgentFade fade,
            ref AgentFadeDirection fadeDirection,
            in AgentActivity activity)
        {
            if (activity.Stage != ActivityStage.None)
            {
                return; // Va a un banco, a una terraza...: lo lleva AgentActivitySystem.
            }

            ref BlobArray<CrowdRoute> routes = ref Routes.Value.Routes;

            if (navigation.RouteIndex == AgentNavigation.Unassigned)
            {
                InitializeAgent(entity, ref navigation, ref locomotion, ref random, ref velocity, ref transform, ref routes);
                fade.Value = 1f;
                fadeDirection.Value = 0f;
                return;
            }

            float fadeStep = Settings.RecycleFadeDuration > 0f ? DeltaTime / Settings.RecycleFadeDuration : 1f;
            if (fadeDirection.Value < 0f)
            {
                // Desapareciendo tras llegar: sigue andando hasta volverse invisible y entonces se recicla.
                fade.Value = math.max(0f, fade.Value - fadeStep);
                if (fade.Value <= 0f)
                {
                    Recycle(ref navigation, ref locomotion, ref random, ref velocity, ref transform, ref routes);
                    fadeDirection.Value = 1f;
                }

                return;
            }

            if (fadeDirection.Value > 0f)
            {
                fade.Value = math.min(1f, fade.Value + fadeStep);
                if (fade.Value >= 1f)
                {
                    fadeDirection.Value = 0f;
                }
            }

            if (Settings.RecycleMode == CrowdRecycleMode.ClosedStreet)
            {
                if (navigation.Pause > 0f)
                {
                    navigation.Pause = math.max(0f, navigation.Pause - DeltaTime);
                }
                else if (HasArrived(transform.Position.xz, navigation))
                {
                    PickStrollTarget(transform.Position.xz, false, ref navigation, ref random.Value);
                    if (random.Value.NextFloat() < PauseChance)
                    {
                        navigation.Pause = random.Value.NextFloat(PauseDuration.x, PauseDuration.y);
                    }
                }
                else if (math.length(velocity.Value) < StuckSpeedFraction * locomotion.PreferredSpeed
                    && random.Value.NextFloat() < DeltaTime / StuckPatience)
                {
                    // Atascado: se va por otro lado. Como cada uno se cansa en un momento distinto, el tapón se deshace solo.
                    PickStrollTarget(transform.Position.xz, true, ref navigation, ref random.Value);
                }

                return;
            }

            bool routeStillExists = navigation.RouteIndex < routes.Length;
            if (routeStillExists)
            {
                ref CrowdRoute current = ref routes[navigation.RouteIndex];
                if (!CrowdRouteUtility.Contains(current.DestinationMin, current.DestinationMax, transform.Position.xz))
                {
                    return; // Aún de camino.
                }
            }

            // Ha llegado (o su ruta ya no existe tras editar la configuración).
            if (Settings.RecycleMode == CrowdRecycleMode.RespawnAtOrigin && Settings.RecycleFadeDuration > 0f && routeStillExists)
            {
                // En vez de saltar ya al origen, se desvanece mientras sigue de frente.
                float2 forward = math.normalizesafe(velocity.Value, math.normalizesafe(navigation.Target - transform.Position.xz));
                navigation.Target = transform.Position.xz + forward * ExitWalkDistance;
                fadeDirection.Value = -1f;
                return;
            }

            Recycle(ref navigation, ref locomotion, ref random, ref velocity, ref transform, ref routes);
            fade.Value = 1f;
            fadeDirection.Value = 0f;
        }

        private void Recycle(
            ref AgentNavigation navigation,
            ref AgentLocomotion locomotion,
            ref AgentRandom random,
            ref AgentVelocity velocity,
            ref LocalTransform transform,
            ref BlobArray<CrowdRoute> routes)
        {
            if (Settings.RecycleMode == CrowdRecycleMode.ClosedStreet)
            {
                // Solo pasa si se cierra la calle en pleno Play: el que se estaba yendo se queda donde está.
                navigation.Lane = Lanes.FromWorld(transform.Position.xz);
                PickStrollTarget(transform.Position.xz, false, ref navigation, ref random.Value);
                return;
            }

            int routeIndex = CrowdRouteUtility.PickRoute(ref routes, ElapsedTime, ref random.Value);
            ref CrowdRoute next = ref routes[routeIndex];
            navigation.RouteIndex = routeIndex;
            navigation.Target = random.Value.NextFloat2(next.DestinationMin, next.DestinationMax);

            if (Settings.RecycleMode == CrowdRecycleMode.RespawnAtOrigin)
            {
                float2 spawnPosition = random.Value.NextFloat2(next.OriginMin, next.OriginMax);
                PlaceAgent(spawnPosition, locomotion, ref velocity, ref transform, navigation.Target);
            }
        }

        private void InitializeAgent(
            Entity entity,
            ref AgentNavigation navigation,
            ref AgentLocomotion locomotion,
            ref AgentRandom random,
            ref AgentVelocity velocity,
            ref LocalTransform transform,
            ref BlobArray<CrowdRoute> routes)
        {
            // Semilla única por entidad: reproducible y sin estado compartido entre hilos.
            random.Value = Random.CreateFromIndex(Settings.RandomSeed + (uint)entity.Index);

            locomotion.Radius = random.Value.NextFloat(Settings.RadiusRange.x, Settings.RadiusRange.y);
            locomotion.PreferredSpeed = random.Value.NextFloat(Settings.PreferredSpeedRange.x, Settings.PreferredSpeedRange.y);
            locomotion.WanderPhase = random.Value.NextFloat(0f, 2f * math.PI);
            transform.Scale = locomotion.Radius / Settings.ReferenceRadius;

            int routeIndex = CrowdRouteUtility.PickRoute(ref routes, ElapsedTime, ref random.Value);
            ref CrowdRoute route = ref routes[routeIndex];
            navigation.RouteIndex = routeIndex;
            navigation.Target = random.Value.NextFloat2(route.DestinationMin, route.DestinationMax);

            // Población inicial repartida por toda el área para que la escena arranque llena.
            float2 inset = new float2(locomotion.Radius);
            float2 position = random.Value.NextFloat2(BoundsMin + inset, BoundsMax - inset);
            for (int i = 0; i < 4 && HeightField.Value.TryGetObstacle(position, out WalkableObstacle obstacle)
                 && obstacle.Gap(position, out _) < locomotion.Radius; i++)
            {
                position = random.Value.NextFloat2(BoundsMin + inset, BoundsMax - inset); // Dentro de una pieza no.
            }

            if (Settings.RecycleMode == CrowdRecycleMode.ClosedStreet)
            {
                navigation.Lane = Lanes.FromWorld(position);
                PickStrollTarget(position, false, ref navigation, ref random.Value);
            }

            PlaceAgent(position, locomotion, ref velocity, ref transform, navigation.Target);
        }

        public static float PauseChanceFor(float standingShare)
        {
            float share = math.clamp(standingShare, 0f, 0.5f);
            return math.saturate(share / (1f - share) * StepDuration / (0.5f * (PauseDuration.x + PauseDuration.y)));
        }

        /// <summary>Está a la altura del punto, o ya lo ha pasado (entonces no vuelve a por él: iría a contracorriente).</summary>
        private bool HasArrived(float2 position, in AgentNavigation navigation)
        {
            float ahead = (navigation.Target.x - position.x) * Lanes.Direction(navigation.Lane);
            return ahead <= -ArrivalDistance
                || (ahead <= ArrivalDistance && math.abs(navigation.Target.y - position.y) <= ArrivalWidth);
        }

        /// <summary>
        /// Siguiente tramo del paseo: casi siempre, seguir por su hilera; a veces cruzar a otra o dar media vuelta, y en
        /// las puntas, volver. <paramref name="detour"/>: está atascado y solo quiere irse a una hilera cercana.
        /// </summary>
        private void PickStrollTarget(float2 position, bool detour, ref AgentNavigation navigation, ref Random random)
        {
            NextStrollPoint(position, detour, ref navigation, ref random);

            // Si hay un árbol o la fuente a mitad de camino o en el punto, primero al lado.
            if (!TryGoAround(0.5f * (position + navigation.Target), position, ref navigation, ref random))
            {
                TryGoAround(navigation.Target, position, ref navigation, ref random);
            }
        }

        /// <summary>Si <paramref name="point"/> cae dentro de un obstáculo, pone el destino a su lado, por donde le pille más a mano.</summary>
        private bool TryGoAround(float2 point, float2 position, ref AgentNavigation navigation, ref Random random)
        {
            if (!HeightField.Value.TryGetObstacle(point, out WalkableObstacle obstacle) || obstacle.Gap(point, out _) >= ObstacleMargin)
            {
                return false;
            }

            float side = 0.5f * (position.y + point.y) < obstacle.Center.y ? -1f : 1f;

            // Cuanto más ancho, más se reparten: todos por la misma franja, junto a la escalinata se formaba un tapón.
            float spread = math.max(MinSpread, obstacle.Extents.y);
            float z = obstacle.Center.y + side * (obstacle.Extents.y + ObstacleMargin + random.NextFloat(0f, spread));
            navigation.Target = new float2(
                point.x,
                math.clamp(z, BoundsMin.y + CrowdLanes.FacadeMargin, BoundsMax.y - CrowdLanes.FacadeMargin));
            return true;
        }

        private void NextStrollPoint(float2 position, bool detour, ref AgentNavigation navigation, ref Random random)
        {
            float lane = navigation.Lane;
            float direction = Lanes.Direction(lane);
            float toEnd = direction > 0f ? BoundsMax.x - position.x : position.x - BoundsMin.x;
            bool nearEnd = math.min(position.x - BoundsMin.x, BoundsMax.x - position.x) < EndZone;
            if (nearEnd)
            {
                toEnd = math.min(toEnd, ToClosingFacade(position, direction));
            }

            float step = random.NextFloat(StepLength.x, StepLength.y);

            float returnLane = Lanes.ReturnLane(lane, out float outside);
            float toTurn = toEnd - math.lerp(TurnaroundDepth.y, TurnaroundDepth.x, outside);
            if (toTurn <= ArrivalDistance || (detour && toTurn < EndDetour))
            {
                lane = returnLane;
                step = ArrivalDistance + 1f;
            }
            else if ((detour || !nearEnd) && random.NextFloat() < (detour ? StuckTurnBack : TurnBackChance))
            {
                // Media vuelta: a la hilera de al lado, que va en el otro sentido. Se gira en corto, como al caer en
                // que uno se ha pasado.
                lane = NearestOpposite(lane, direction, ref random);
                step = ArrivalDistance + 1f;
            }
            else if (detour || (!nearEnd && random.NextFloat() < CrossingChance))
            {
                float2 range = detour ? DetourWidth : CrossingWidth;
                float crossed = lane;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    // Mejor una que vaya hacia su mismo lado: cruza en diagonal y sigue su camino.
                    float offset = Lanes.ToLane(random.NextFloat(range.x, range.y));
                    crossed = Reflect(lane + (random.NextBool() ? offset : -offset));
                    if (Lanes.Direction(crossed) == direction)
                    {
                        break;
                    }
                }

                float width = math.abs(Lanes.ToWorld(position.x, crossed, position.y) - position.y);
                step = math.max(ArrivalDistance + 1f, width * random.NextFloat(1f, 2.2f));
                lane = crossed;
            }
            else
            {
                float drift = Lanes.ToLane(StepDrift);
                float drifted = Reflect(lane + random.NextFloat(-drift, drift));
                lane = Lanes.Direction(drifted) == direction ? drifted : lane;
                step = math.min(step, toTurn);
            }

            float x = math.clamp(
                position.x + Lanes.Direction(lane) * step,
                BoundsMin.x + CrowdLanes.FacadeMargin, BoundsMax.x - CrowdLanes.FacadeMargin);
            navigation.Lane = lane;
            navigation.Target = new float2(x, Lanes.ToWorld(x, lane, position.y));
        }

        /// <summary>
        /// Metros hasta la casa que cierra la calle, si a esa altura se mete en ella más que las demás (la torre del
        /// fondo): ahí se da la vuelta antes. Infinito = no hay ninguna.
        /// </summary>
        private float ToClosingFacade(float2 position, float direction)
        {
            float end = direction > 0f ? BoundsMax.x : BoundsMin.x;
            if (!HeightField.Value.TryGetObstacle(new float2(end - direction, position.y), out WalkableObstacle closing)
                || direction * (closing.Center.x - end) + closing.Extents.x < 1f)
            {
                return float.PositiveInfinity; // Un banco o un árbol junto al final no cierran nada.
            }

            return direction * (closing.Center.x - position.x) - closing.Extents.x;
        }

        /// <summary>El carril más cercano que va en el otro sentido, metiéndose un poco en él.</summary>
        private float NearestOpposite(float lane, float direction, ref Random random)
        {
            const int MaxMeters = 60;
            float meter = Lanes.ToLane(1f);
            float side = random.NextBool() ? 1f : -1f;
            for (int i = 1; i <= MaxMeters; i++)
            {
                for (int turn = 0; turn < 2; turn++, side = -side)
                {
                    float candidate = lane + side * i * meter;
                    if (math.abs(candidate) >= 1f || Lanes.Direction(candidate) == direction)
                    {
                        continue;
                    }

                    float deeper = candidate + side * random.NextFloat(0f, 3f) * meter;
                    return math.abs(deeper) < 1f && Lanes.Direction(deeper) != direction ? deeper : candidate;
                }
            }

            return lane;
        }

        /// <summary>Rebota en las fachadas: si se recortara, la gente se iría pegando a ellas.</summary>
        private static float Reflect(float lane)
        {
            lane = lane > 1f ? 2f - lane : lane < -1f ? -2f - lane : lane;
            return math.clamp(lane, -1f, 1f);
        }

        private void PlaceAgent(
            float2 position, in AgentLocomotion locomotion, ref AgentVelocity velocity, ref LocalTransform transform, float2 target)
        {
            float2 heading = math.normalizesafe(target - position, new float2(1f, 0f));
            velocity.Value = heading * (locomotion.PreferredSpeed * InitialSpeedFraction);

            float height = HeightField.Value.SampleHeight(position);
            transform.Position = new float3(position.x, height, position.y);
            transform.Rotation = quaternion.LookRotationSafe(new float3(heading.x, 0f, heading.y), math.up());
        }
    }
}
