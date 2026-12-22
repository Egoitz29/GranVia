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
                // El magnate cuenta como un habitante más; los intocables (el político), no.
                int untouchable = Dress(ref state, agents, looks);
                if (untouchable > 0 && SystemAPI.TryGetSingletonRW(out RefRW<CrowdPopulation> counted))
                {
                    counted.ValueRW = new CrowdPopulation { Spawned = spawned - untouchable, Alive = spawned - untouchable };
                }
            }

            agents.Dispose();
        }

        /// <summary>
        /// Reparte siluetas y colores. Las siluetas van por tramos seguidos: quienes comparten malla quedan juntos en
        /// memoria y se dibujan de una vez. No se nota en la calle, porque el sitio de cada uno se sortea aparte.
        /// </summary>
        /// <returns>Cuántos han nacido intocables (no cuentan como habitantes).</returns>
        private static int Dress(ref SystemState state, NativeArray<Entity> agents, in CrowdLookSet looks)
        {
            var random = new Random(math.hash(new uint2(looks.Seed, 0x165667B1u)) | 1u);

            var actionRandom = new Random(math.hash(new uint2(looks.Seed, 0x27D4EB2Fu)) | 1u); // Aparte: la ropa de cada uno no cambia.

            // Los personajes especiales son los últimos agentes y las últimas siluetas, uno de cada; los demás se reparten
            // el resto. Si hay muy poca gente, no sale ninguno.
            int specials = looks.Special >= 0 && agents.Length > looks.SpecialCount ? looks.SpecialCount : 0;
            int regular = agents.Length - specials;
            int silhouettes = specials > 0 ? looks.Special : looks.Silhouettes;
            int untouchable = 0;
            for (int i = 0; i < agents.Length; i++)
            {
                int k = i - regular; // Qué especial es (o negativo si no lo es).
                bool isSpecial = k >= 0;
                int silhouette = isSpecial ? looks.Special + k : (int)((long)i * silhouettes / regular);
                int outfit = isSpecial ? looks.SpecialOutfit + k
                    : silhouette < looks.FormalSilhouettes
                    ? random.NextInt(0, looks.FormalOutfits)
                    : random.NextInt(math.min(looks.FormalOutfits, looks.Outfits - 1), looks.Outfits);
                if (k == 0)
                {
                    state.EntityManager.AddComponent<AgentSpecial>(agents[i]);
                }

                if (isSpecial && k < 32 && (looks.UntouchableSpecials & (1 << k)) != 0)
                {
                    state.EntityManager.AddComponent<AgentUntouchable>(agents[i]);
                    untouchable++;
                }

                state.EntityManager.SetComponentData(agents[i], new AgentSilhouette { Index = silhouette });
                state.EntityManager.SetComponentData(agents[i], new AgentLook { Value = outfit });
                if (looks.HasActions)
                {
                    int cameo = silhouette - looks.FirstCameo;
                    state.EntityManager.SetComponentData(agents[i], !isSpecial ? AgentActionSystem.Born(ref actionRandom)
                        : AgentActionSystem.BornCameo(cameo >= 0 && cameo < looks.CameoActions.Length ? looks.CameoActions[cameo] : CrowdAction.None, ref actionRandom));
                }

                state.EntityManager.SetComponentData(agents[i], MaterialMeshInfo.FromRenderMeshArrayIndices(
                    silhouette >= looks.FirstCameo ? looks.CameoMaterial : CrowdAgentPrototypeFactory.MidIndex,
                    CrowdAgentPrototypeFactory.MeshIndex(CrowdAgentPrototypeFactory.MidIndex, silhouette, looks.Silhouettes)));
            }

            return untouchable;
        }
    }
}
