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

            state.Dependency = new UpdateAgentNavigationJob
            {
                Routes = routes.Value,
                HeightField = environment.HeightField,
                BoundsMin = environment.BoundsMin,
                BoundsMax = environment.BoundsMax,
                Settings = SystemAPI.GetSingleton<CrowdSimulationSettings>(),
                ElapsedTime = (float)SystemAPI.Time.ElapsedTime,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.ScheduleParallel(state.Dependency);
        }
    }

    [BurstCompile]
    [WithAll(typeof(CrowdAgent))]
    [WithDisabled(typeof(AgentDeath))] // Los muertos ya no van a ninguna parte.
    public partial struct UpdateAgentNavigationJob : IJobEntity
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

        /// <summary>Distancia a la que se prolonga el objetivo mientras se desvanece, para que siga andando.</summary>
        private const float ExitWalkDistance = 6f;

        // Calle cerrada: paseos de punto en punto.

        /// <summary>A esta distancia del punto, a lo largo de la avenida, ya ha llegado.</summary>
        private const float ArrivalDistance = 2.5f;

        /// <summary>
        /// Lo mismo a lo ancho, con mucha más manga: si la corriente lo ha desplazado, no tiene que volver contra
        /// los demás para pisar el punto exacto.
        /// </summary>
        private const float ArrivalWidth = 12f;

        /// <summary>Metros de avenida que recorre en cada paseo (mínimo y máximo).</summary>
        private static readonly float2 StrollLength = new float2(60f, 220f);

        /// <summary>Metros que se desvía como mucho a lo ancho en cada paseo.</summary>
        private const float StrollDrift = 15f;

        /// <summary>Probabilidad de cruzar a la otra mitad de la calle (y seguir en el otro sentido) en cada paseo.</summary>
        private const float CrossingChance = 0.12f;

        /// <summary>Probabilidad de ir un rato a contracorriente, para que no parezca un desfile.</summary>
        private const float AgainstFlowChance = 0.02f;

        /// <summary>
        /// Fondo (m) de la curva con la que se da la vuelta en cada punta. Quien va pegado a la fachada gira al final
        /// y quien va por el centro, antes: las vueltas quedan una dentro de otra y nadie se cruza con nadie.
        /// Tiene que ser al menos tan honda como ancha es media calle (50 m): si no, la curva es un embudo.
        /// </summary>
        private const float TurnaroundDepth = 75f;

        /// <summary>Franja libre a cada lado del eje, entre los dos sentidos.</summary>
        private const float AxisMargin = 1.5f;

        /// <summary>Por debajo de esta parte de su velocidad se considera que está atascado.</summary>
        private const float StuckSpeedFraction = 0.25f;

        /// <summary>Segundos que aguanta de media un atascado antes de irse por otro lado.</summary>
        private const float StuckPatience = 6f;

        /// <summary>Metros que se aparta un atascado (mínimo y máximo).</summary>
        private static readonly float2 DetourLength = new float2(8f, 25f);

        /// <summary>Distancia mínima del punto de destino a la fachada.</summary>
        private const float FacadeMargin = 1.5f;

        /// <summary>Hueco que se deja entre el punto de destino y el mobiliario.</summary>
        private const float ObstacleMargin = 1f;

        private void Execute(
            Entity entity,
            ref AgentNavigation navigation,
            ref AgentLocomotion locomotion,
            ref AgentRandom random,
            ref AgentVelocity velocity,
            ref LocalTransform transform,
            ref AgentFade fade,
            ref AgentFadeDirection fadeDirection)
        {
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
                if (HasArrived(transform.Position.xz, navigation.Target))
                {
                    // Sigue por el carril del punto al que iba, no por donde lo haya dejado la corriente: si no,
                    // a cada vuelta se irían juntando todos en el centro.
                    navigation.Target = PickStrollTarget(new float2(transform.Position.x, navigation.Target.y), false, ref random.Value);
                }
                else if (math.length(velocity.Value) < StuckSpeedFraction * locomotion.PreferredSpeed
                    && random.Value.NextFloat() < DeltaTime / StuckPatience)
                {
                    // Atascado: se va por otro lado. Como cada uno se cansa en un momento distinto, el tapón se deshace solo.
                    navigation.Target = PickStrollTarget(transform.Position.xz, true, ref random.Value);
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
                navigation.Target = PickStrollTarget(transform.Position.xz, false, ref random.Value);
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
            if (Settings.RecycleMode == CrowdRecycleMode.ClosedStreet)
            {
                navigation.Target = PickStrollTarget(position, false, ref random.Value);
            }

            PlaceAgent(position, locomotion, ref velocity, ref transform, navigation.Target);
        }

        /// <summary>Está a la altura del punto y en la misma mitad de la calle (si iba a cruzar, ya ha cruzado).</summary>
        private bool HasArrived(float2 position, float2 target)
        {
            float axis = 0.5f * (BoundsMin.y + BoundsMax.y);
            float2 distance = math.abs(target - position);
            return distance.x <= ArrivalDistance && distance.y <= ArrivalWidth && (position.y < axis) == (target.y < axis);
        }

        /// <summary>
        /// Siguiente punto del paseo. Cada mitad de la calle lleva un sentido (se circula por la derecha) y en las
        /// puntas se da la vuelta hacia la otra mitad. Si los dos sentidos fueran mezclados, con mucha gente se
        /// quedarían de frente y se formarían tapones. <paramref name="detour"/>: solo apartarse un poco.
        /// </summary>
        private float2 PickStrollTarget(float2 position, bool detour, ref Random random)
        {
            ref WalkableHeightField surface = ref HeightField.Value;
            const int Attempts = 4;
            float2 target = position;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                target = detour ? NextDetourPoint(position, ref random) : NextStrollPoint(position, ref random);
                bool blocked = surface.TryGetObstacle(target, out float3 obstacle)
                    && math.distance(target, obstacle.xy) < obstacle.z + ObstacleMargin;
                if (!blocked)
                {
                    break;
                }
            }

            return target;
        }

        private float2 NextStrollPoint(float2 position, ref Random random)
        {
            float axis = 0.5f * (BoundsMin.y + BoundsMax.y);
            float halfWidth = 0.5f * (BoundsMax.y - BoundsMin.y) - FacadeMargin;

            // Se circula por la derecha: la mitad de z baja va hacia +x y la de z alta hacia -x.
            float side = position.y < axis ? -1f : 1f;
            float direction = -side;
            float fromAxis = math.abs(position.y - axis);

            if ((TurnX(fromAxis, halfWidth, direction) - position.x) * direction <= ArrivalDistance)
            {
                // En la punta: pasa a la otra mitad, a la misma distancia del eje.
                return new float2(position.x, axis - side * math.clamp(fromAxis, AxisMargin + ArrivalDistance, halfWidth));
            }

            bool nearEnd = math.min(position.x - BoundsMin.x, BoundsMax.x - position.x) < 2f * TurnaroundDepth;
            if (!nearEnd && random.NextFloat() < CrossingChance)
            {
                float crossingX = position.x + random.NextFloat(-StrollDrift, StrollDrift);
                return new float2(
                    math.clamp(crossingX, BoundsMin.x + FacadeMargin, BoundsMax.x - FacadeMargin),
                    axis - side * random.NextFloat(AxisMargin + ArrivalDistance, halfWidth));
            }

            // A lo ancho, el desvío rebota en la fachada y en el eje: si se recortara, se irían pegando a ellos.
            float drifted = fromAxis + random.NextFloat(-StrollDrift, StrollDrift);
            drifted = drifted < AxisMargin ? 2f * AxisMargin - drifted : drifted > halfWidth ? 2f * halfWidth - drifted : drifted;
            float z = axis + side * math.clamp(drifted, AxisMargin, halfWidth);

            float length = random.NextFloat(StrollLength.x, StrollLength.y);
            if (!nearEnd && random.NextFloat() < AgainstFlowChance)
            {
                float back = position.x - direction * StrollLength.x;
                return new float2(math.clamp(back, BoundsMin.x + TurnaroundDepth, BoundsMax.x - TurnaroundDepth), z);
            }

            // Como mucho hasta donde le toca dar la vuelta por el sitio al que va a lo ancho.
            float turnX = TurnX(math.abs(z - axis), halfWidth, direction);
            float ahead = position.x + direction * length;
            return new float2(direction > 0f ? math.min(ahead, turnX) : math.max(ahead, turnX), z);
        }

        /// <summary>Punto de la avenida donde da la vuelta quien va a esta distancia del eje.</summary>
        private float TurnX(float fromAxis, float halfWidth, float direction)
        {
            float depth = math.lerp(TurnaroundDepth, FacadeMargin, math.saturate(fromAxis / halfWidth));
            return direction > 0f ? BoundsMax.x - depth : BoundsMin.x + depth;
        }

        /// <summary>
        /// Salida para un atascado: pasarse a la otra mitad, que va en sentido contrario y por tanto se aleja del
        /// tapón, o buscar hueco por delante. Nunca hacia atrás: se encontraría de cara con los que vienen. Cerca
        /// de las puntas tampoco cruza, porque allí se lo impediría a los que están dando la vuelta.
        /// </summary>
        private float2 NextDetourPoint(float2 position, ref Random random)
        {
            float axis = 0.5f * (BoundsMin.y + BoundsMax.y);
            float side = position.y < axis ? -1f : 1f;
            float length = random.NextFloat(DetourLength.x, DetourLength.y);
            float toEnd = math.min(position.x - BoundsMin.x, BoundsMax.x - position.x);
            float2 target;
            if (toEnd < 2f * TurnaroundDepth)
            {
                return NextStrollPoint(position, ref random);
            }

            if (random.NextBool())
            {
                target = new float2(position.x, axis - side * length);
            }
            else
            {
                math.sincos(random.NextFloat(-0.4f * math.PI, 0.4f * math.PI), out float sin, out float cos);
                target = position + length * new float2(-side * cos, sin);
            }

            return math.clamp(target, BoundsMin + FacadeMargin, BoundsMax - FacadeMargin);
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
