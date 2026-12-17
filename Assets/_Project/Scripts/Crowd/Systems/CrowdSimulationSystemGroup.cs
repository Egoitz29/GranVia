using Unity.Entities;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Agrupa todos los sistemas de la multitud y fija su lugar en el frame: dentro de la
    /// simulación y antes de que Unity calcule las matrices de transformación para el render.
    /// Orden interno: Spawn → Navegación → Locomoción (rejilla + evitación + integración).
    /// Sistemas futuros (semáforos, coches...) se insertan aquí con UpdateBefore/UpdateAfter.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial class CrowdSimulationSystemGroup : ComponentSystemGroup
    {
    }
}
