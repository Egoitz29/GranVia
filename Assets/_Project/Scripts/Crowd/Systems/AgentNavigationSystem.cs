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

        /// <summary>A esta distancia del punto ya ha llegado: no hace falta pisarlo, así nadie se atasca por alcanzarlo.</summary>
        private const float ArrivalDistance = 2.5f;

        /// <summary>Metros de avenida que recorre en cada paseo (mínimo y máximo).</summary>
        private static readonly float2 StrollLength = new float2(60f, 220f);

        /// <summary>Metros que se desvía como mucho a lo ancho en cada paseo.</summary>
        private const float StrollDrift = 15f;

        /// <summary>Probabilidad de cruzar la calle en vez de seguir por la avenida.</summary>
        private const float CrossingChance = 0.15f;

        /// <summary>Probabilidad de dar media vuelta sin haber llegado a la punta.</summary>
        private const float TurnBackChance = 0.1f;

        /// <summary>En los últimos metros de cada punta se dan la vuelta, cada uno a una altura distinta.</summary>
        private const float TurnaroundDepth = 15f;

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
                if (math.distancesq(transform.Position.xz, navigation.Target) <= ArrivalDistance * ArrivalDistance)
                {
                    navigation.Target = PickStrollTarget(transform.Position.xz, velocity.Value.x, ref random.Value);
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
                navigation.Target = PickStrollTarget(transform.Position.xz, velocity.Value.x, ref random.Value);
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
                navigation.Target = PickStrollTarget(position, random.Value.NextBool() ? 1f : -1f, ref random.Value);
            }

            PlaceAgent(position, locomotion, ref velocity, ref transform, navigation.Target);
        }

        /// <summary>
        /// Siguiente punto del paseo. Casi siempre sigue avenida adelante, así se mantienen las dos corrientes, y al
        /// llegar a una punta da la vuelta. Como cada uno va y viene por su cuenta, la gente queda repartida por toda
        /// la calle en vez de juntarse en unos pocos sitios.
        /// </summary>
        private float2 PickStrollTarget(float2 position, float directionX, ref Random random)
        {
            ref WalkableHeightField surface = ref HeightField.Value;
            const int Attempts = 4;
            float2 target = position;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                target = NextStrollPoint(position, directionX, ref random);
                bool blocked = surface.TryGetObstacle(target, out float3 obstacle)
                    && math.distance(target, obstacle.xy) < obstacle.z + ObstacleMargin;
                if (!blocked)
                {
                    break;
                }
            }

            return target;
        }

        private float2 NextStrollPoint(float2 position, float directionX, ref Random random)
        {
            float minZ = BoundsMin.y + FacadeMargin;
            float maxZ = BoundsMax.y - FacadeMargin;
            if (random.NextFloat() < CrossingChance)
            {
                float crossingX = position.x + random.NextFloat(-StrollDrift, StrollDrift);
                return new float2(
                    math.clamp(crossingX, BoundsMin.x + FacadeMargin, BoundsMax.x - FacadeMargin),
                    random.NextFloat(minZ, maxZ));
            }

            float direction = directionX < 0f ? -1f : 1f;
            if (random.NextFloat() < TurnBackChance)
            {
                direction = -direction;
            }

            // La punta a la que se acerca. Si ya está en ella, da la vuelta.
            float turnaround = random.NextFloat(FacadeMargin, TurnaroundDepth);
            float west = BoundsMin.x + turnaround;
            float east = BoundsMax.x - turnaround;
            if (direction > 0f ? position.x >= BoundsMax.x - TurnaroundDepth - ArrivalDistance : position.x <= BoundsMin.x + TurnaroundDepth + ArrivalDistance)
            {
                direction = -direction;
            }

            float x = math.clamp(position.x + direction * random.NextFloat(StrollLength.x, StrollLength.y), west, east);

            // A lo ancho, el desvío rebota en las fachadas: si se recortara, se irían pegando a ellas.
            float z = position.y + random.NextFloat(-StrollDrift, StrollDrift);
            z = z < minZ ? 2f * minZ - z : z > maxZ ? 2f * maxZ - z : z;
            return new float2(x, math.clamp(z, minZ, maxZ));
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
