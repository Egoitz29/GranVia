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
            PlaceAgent(position, locomotion, ref velocity, ref transform, navigation.Target);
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
