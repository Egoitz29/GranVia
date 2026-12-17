using Unity.Entities;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Al empezar la simulación de la multitud, antes de que se programe ningún job:
    ///  - publica la posición de la cámara principal en el singleton <see cref="CrowdViewpoint"/>, para que los
    ///    sistemas con Burst (que no pueden tocar <see cref="Camera"/>) sepan quién está cerca de la vista;
    ///  - pasa a la entidad de estado el obstáculo del jugador que el juego dejó en <see cref="QueuePlayerObstacle"/>.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup), OrderFirst = true)]
    public partial class CrowdViewpointSystem : SystemBase
    {
        private CrowdPlayerObstacle _pendingPlayer;
        private bool _hasPendingPlayer;

        /// <summary>
        /// Guarda el obstáculo del jugador para el frame siguiente (ver <see cref="CrowdCommands.SetPlayerObstacle"/>).
        /// El juego lo da en LateUpdate, cuando los jobs de la multitud que lo leen (dirección, miedo) aún están en
        /// marcha: escribirlo entonces en la entidad obligaría al hilo principal a esperarlos. Lo leerían igualmente
        /// en el frame siguiente.
        /// </summary>
        internal void QueuePlayerObstacle(in CrowdPlayerObstacle obstacle)
        {
            _pendingPlayer = obstacle;
            _hasPendingPlayer = true;
        }

        protected override void OnCreate()
        {
            EntityManager.CreateSingleton<CrowdViewpoint>("CrowdViewpoint");
        }

        protected override void OnUpdate()
        {
            Camera camera = Camera.main;
            SystemAPI.SetSingleton(new CrowdViewpoint
            {
                Position = camera != null ? (Vector3)camera.transform.position : Vector3.zero,
                Valid = camera != null,
            });

            if (_hasPendingPlayer && SystemAPI.TryGetSingletonEntity<CrowdPopulation>(out Entity stateEntity))
            {
                _hasPendingPlayer = false;
                if (EntityManager.HasComponent<CrowdPlayerObstacle>(stateEntity))
                {
                    EntityManager.SetComponentData(stateEntity, _pendingPlayer);
                }
                else
                {
                    EntityManager.AddComponentData(stateEntity, _pendingPlayer); // Solo la primera vez.
                }
            }
        }
    }
}
