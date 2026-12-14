using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Puerta de entrada del juego (MonoBehaviours, interfaz, jugador) a la multitud ECS:
    /// encola órdenes de muerte y consulta la población. Solo desde el hilo principal.
    /// </summary>
    public static class CrowdCommands
    {
        /// <summary>Mata aproximadamente <paramref name="count"/> peatones vivos al azar.</summary>
        public static bool KillRandom(int count, World world = null)
        {
            return count > 0 && Enqueue(world, new CrowdKillCommand { Mode = CrowdKillMode.Random, Count = count });
        }

        /// <summary>Mata a todos los peatones vivos a menos de <paramref name="radius"/> metros de <paramref name="center"/> (plano XZ).</summary>
        public static bool KillInRadius(float3 center, float radius, World world = null)
        {
            return radius > 0f && Enqueue(world, new CrowdKillCommand
            {
                Mode = CrowdKillMode.Area,
                Center = center.xz,
                Radius = radius,
            });
        }

        /// <summary>Altura aproximada de un peatón a escala 1 (m), para la selección con el ratón.</summary>
        private const float PickBodyHeight = 1.75f;

        /// <summary>Margen sobre el radio del cuerpo para que sea fácil acertar con el ratón.</summary>
        private const float PickRadiusFactor = 1.3f;

        /// <summary>
        /// Busca el peatón vivo más cercano que atraviesa el rayo (cada peatón se trata como un
        /// cilindro vertical de su radio y altura). Ignora a los que estén detrás de
        /// <paramref name="maxDistance"/> (p. ej. tapados por un edificio).
        /// Recorre todos los vivos en el hilo principal: pensado para un clic, no para cada frame.
        /// </summary>
        public static bool TryPickAgent(Ray ray, float maxDistance, out Entity agent, out float3 hitPoint, World world = null)
        {
            agent = Entity.Null;
            hitPoint = default;
            if (!TryGetState(world, out EntityManager entityManager, out _))
            {
                return false;
            }

            using EntityQuery aliveQuery = entityManager.CreateEntityQuery(new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentLocomotion>()
                .WithDisabled<AgentDeath>());
            using NativeArray<Entity> entities = aliveQuery.ToEntityArray(Allocator.Temp);
            using NativeArray<LocalTransform> transforms = aliveQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using NativeArray<AgentLocomotion> bodies = aliveQuery.ToComponentDataArray<AgentLocomotion>(Allocator.Temp);

            float3 origin = ray.origin;
            float3 direction = math.normalizesafe((float3)ray.direction);
            float bestDistance = maxDistance;
            for (int i = 0; i < entities.Length; i++)
            {
                LocalTransform transform = transforms[i];
                float radius = bodies[i].Radius * PickRadiusFactor;
                float height = PickBodyHeight * transform.Scale;
                if (RayHitsVerticalCylinder(origin, direction, transform.Position, radius, height, out float distance)
                    && distance < bestDistance)
                {
                    bestDistance = distance;
                    agent = entities[i];
                }
            }

            if (agent == Entity.Null)
            {
                return false;
            }

            hitPoint = origin + direction * bestDistance;
            return true;
        }

        /// <summary>Mata a un peatón concreto (si sigue vivo).</summary>
        public static bool Kill(Entity agent, World world = null)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            EntityManager entityManager = world.EntityManager;
            if (!entityManager.Exists(agent) || !entityManager.HasComponent<AgentDeath>(agent)
                || entityManager.IsComponentEnabled<AgentDeath>(agent))
            {
                return false;
            }

            entityManager.SetComponentEnabled<AgentDeath>(agent, true);
            return true;
        }

        /// <summary>Distancia a lo largo del rayo hasta un cilindro vertical (base en <paramref name="feet"/>), si lo toca.</summary>
        private static bool RayHitsVerticalCylinder(float3 origin, float3 direction, float3 feet, float radius, float height, out float distance)
        {
            distance = float.MaxValue;
            float2 offset = origin.xz - feet.xz;
            float2 planar = direction.xz;
            float a = math.lengthsq(planar);
            float c = math.lengthsq(offset) - radius * radius;

            float enter;
            float exit;
            if (a < 1e-8f)
            {
                // Rayo vertical: solo toca si pasa por dentro del círculo.
                if (c > 0f)
                {
                    return false;
                }

                enter = 0f;
                exit = float.MaxValue;
            }
            else
            {
                float b = math.dot(offset, planar);
                float discriminant = b * b - a * c;
                if (discriminant < 0f)
                {
                    return false;
                }

                float root = math.sqrt(discriminant);
                enter = (-b - root) / a;
                exit = (-b + root) / a;
            }

            // Recorta el tramo dentro del cilindro infinito con la franja de alturas del cuerpo.
            float bottom = feet.y;
            float top = feet.y + height;
            if (math.abs(direction.y) < 1e-6f)
            {
                if (origin.y < bottom || origin.y > top)
                {
                    return false;
                }
            }
            else
            {
                float t0 = (bottom - origin.y) / direction.y;
                float t1 = (top - origin.y) / direction.y;
                enter = math.max(enter, math.min(t0, t1));
                exit = math.min(exit, math.max(t0, t1));
            }

            if (exit < math.max(enter, 0f))
            {
                return false;
            }

            distance = math.max(enter, 0f);
            return true;
        }

        /// <summary>Recuento actual de población. Devuelve false si la multitud aún no existe.</summary>
        public static bool TryGetPopulation(out CrowdPopulation population, World world = null)
        {
            population = default;
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity))
            {
                return false;
            }

            population = entityManager.GetComponentData<CrowdPopulation>(stateEntity);
            return true;
        }

        /// <summary>Área transitable de la calle (plano XZ). Devuelve false si la multitud aún no existe.</summary>
        public static bool TryGetWalkableBounds(out Rect bounds, World world = null)
        {
            bounds = default;
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity)
                || !entityManager.HasComponent<CrowdEnvironment>(stateEntity))
            {
                return false;
            }

            CrowdEnvironment environment = entityManager.GetComponentData<CrowdEnvironment>(stateEntity);
            float2 size = environment.BoundsMax - environment.BoundsMin;
            bounds = new Rect(environment.BoundsMin.x, environment.BoundsMin.y, size.x, size.y);
            return size.x > 0f && size.y > 0f;
        }

        private static bool Enqueue(World world, CrowdKillCommand command)
        {
            if (!TryGetState(world, out EntityManager entityManager, out Entity stateEntity)
                || !entityManager.HasBuffer<CrowdKillCommand>(stateEntity))
            {
                return false;
            }

            entityManager.GetBuffer<CrowdKillCommand>(stateEntity).Add(command);
            return true;
        }

        private static bool TryGetState(World world, out EntityManager entityManager, out Entity stateEntity)
        {
            world ??= World.DefaultGameObjectInjectionWorld;
            entityManager = default;
            stateEntity = Entity.Null;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            entityManager = world.EntityManager;
            using EntityQuery query = entityManager.CreateEntityQuery(ComponentType.ReadOnly<CrowdPopulation>());
            return query.TryGetSingletonEntity<CrowdPopulation>(out stateEntity);
        }
    }
}
