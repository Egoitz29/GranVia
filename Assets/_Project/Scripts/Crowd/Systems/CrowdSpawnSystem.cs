using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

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
            if (SystemAPI.TryGetSingleton(out CrowdLookSet looks))
            {
                Dress(ref state, agents, looks);
            }

            agents.Dispose();
        }

        /// <summary>
        /// Reparte siluetas y colores. Las siluetas van por tramos seguidos: quienes comparten malla quedan juntos en
        /// memoria y se dibujan de una vez. No se nota en la calle, porque el sitio de cada uno se sortea aparte.
        /// </summary>
        private static void Dress(ref SystemState state, NativeArray<Entity> agents, in CrowdLookSet looks)
        {
            var random = new Random(math.hash(new uint2(looks.Seed, 0x165667B1u)) | 1u);
            for (int i = 0; i < agents.Length; i++)
            {
                int silhouette = (int)((long)i * looks.Silhouettes / agents.Length);
                int outfit = silhouette < looks.FormalSilhouettes
                    ? random.NextInt(0, looks.FormalOutfits)
                    : random.NextInt(math.min(looks.FormalOutfits, looks.Outfits - 1), looks.Outfits);
                state.EntityManager.SetComponentData(agents[i], new AgentSilhouette { Index = silhouette });
                state.EntityManager.SetComponentData(agents[i], new AgentLook { Value = outfit });
                state.EntityManager.SetComponentData(agents[i], MaterialMeshInfo.FromRenderMeshArrayIndices(
                    CrowdAgentPrototypeFactory.MidIndex,
                    CrowdAgentPrototypeFactory.MeshIndex(CrowdAgentPrototypeFactory.MidIndex, silhouette, looks.Silhouettes)));
            }
        }
    }
}
