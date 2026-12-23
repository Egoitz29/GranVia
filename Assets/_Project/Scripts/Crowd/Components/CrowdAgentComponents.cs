using Unity.Entities;
using Unity.Mathematics;

namespace GranVia.Crowd
{
    // Componentes por agente. Datos pequeños y separados por responsabilidad para que
    // cada sistema lea/escriba solo lo que necesita (mejor uso de caché y de dependencias).
    // La posición y orientación viven en el LocalTransform estándar de Unity.

    /// <summary>Etiqueta que identifica a una entidad como peatón de la multitud.</summary>
    public struct CrowdAgent : IComponentData
    {
    }

    /// <summary>Velocidad actual en el plano XZ (m/s).</summary>
    public struct AgentVelocity : IComponentData
    {
        public float2 Value;

        /// <summary>
        /// Lo que avanza de verdad (m/s, suavizado): con los empujones y los choques, que <see cref="Value"/> no cuenta.
        /// Las piernas van con esto: si no, resbalan.
        /// </summary>
        public float2 Travel;
    }

    /// <summary>Rasgos físicos individuales, fijados al crear el agente.</summary>
    public struct AgentLocomotion : IComponentData
    {
        /// <summary>Velocidad de crucero deseada (m/s).</summary>
        public float PreferredSpeed;

        /// <summary>Radio del cuerpo en el plano (m).</summary>
        public float Radius;

        /// <summary>Fase aleatoria del pequeño balanceo de dirección, para que no caminen como robots.</summary>
        public float WanderPhase;
    }

    /// <summary>Estado de navegación: ruta de flujo asignada y punto objetivo.</summary>
    public struct AgentNavigation : IComponentData
    {
        /// <summary>Valor de <see cref="RouteIndex"/> para agentes recién creados sin ruta.</summary>
        public const int Unassigned = -1;

        /// <summary>Índice en <see cref="CrowdRouteSet.Routes"/>.</summary>
        public int RouteIndex;

        /// <summary>Punto objetivo en el plano XZ.</summary>
        public float2 Target;

        /// <summary>Calle cerrada: el carril por el que anda (ver <see cref="CrowdLanes"/>).</summary>
        public float Lane;

        /// <summary>Segundos que le quedan parado. 0 = andando.</summary>
        public float Pause;
    }

    /// <summary>
    /// Número fijo de cada agente, de 0 a la población, para guardar algo suyo en un array corriente. Su posición dentro de
    /// una consulta no sirve: cambia en cuanto muere alguien.
    /// </summary>
    public struct AgentSlot : IComponentData
    {
        public int Value;
    }

    /// <summary>Generador aleatorio propio de cada agente (determinista y sin estado compartido entre hilos).</summary>
    public struct AgentRandom : IComponentData
    {
        public Random Value;
    }
}
