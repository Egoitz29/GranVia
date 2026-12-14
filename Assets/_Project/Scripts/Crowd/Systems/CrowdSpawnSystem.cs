using Unity.Collections;
using Unity.Entities;

namespace GranVia.Crowd
{
    /// <summary>
    /// Atiende las peticiones de (re)generar población. Es un cambio estructural puntual
    /// (no ocurre cada frame): destruye los agentes existentes e instancia el prototipo en bloque.
    /// La inicialización de cada agente (posición, ruta, rasgos) la hace en paralelo
    /// <see cref="AgentNavigationSystem"/> al detectar agentes sin ruta asignada.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup), OrderFirst = true)]
    public partial struct CrowdSpawnSystem : ISystem
    {
        private EntityQuery _agentQuery;

        public void OnCreate(ref SystemState state)
        {
            _agentQuery = new EntityQueryBuilder(Allocator.Temp).WithAll<CrowdAgent>().Build(ref state);
            state.RequireForUpdate<CrowdSpawnRequest>();
        }

        public void OnUpdate(ref SystemState state)
        {
            Entity requestEntity = SystemAPI.GetSingletonEntity<CrowdSpawnRequest>();
            CrowdSpawnRequest request = state.EntityManager.GetComponentData<CrowdSpawnRequest>(requestEntity);
            state.EntityManager.DestroyEntity(requestEntity);

            // Los prototipos llevan la etiqueta Prefab, así que la consulta no los incluye.
            state.EntityManager.DestroyEntity(_agentQuery);

            bool canSpawn = request.Count > 0 && state.EntityManager.Exists(request.Prototype);
            int spawned = canSpawn ? request.Count : 0;
            if (SystemAPI.TryGetSingletonRW(out RefRW<CrowdPopulation> population))
            {
                population.ValueRW = new CrowdPopulation { Spawned = spawned, Alive = spawned };
            }

            if (!canSpawn)
            {
                return;
            }

            NativeArray<Entity> agents = state.EntityManager.Instantiate(request.Prototype, request.Count, Allocator.Temp);
            agents.Dispose();
        }
    }
}
