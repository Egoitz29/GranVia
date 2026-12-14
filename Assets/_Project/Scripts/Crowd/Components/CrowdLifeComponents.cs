using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

namespace GranVia.Crowd
{
    /// <summary>
    /// Muerte de un peatón. Es un componente activable: desactivado = vivo, activado = muriendo.
    /// Así las consultas pueden filtrar vivos o muertos sin coste y sin cambios estructurales.
    /// Un peatón que muere se detiene, cae al suelo y se apaga. Según la configuración se queda
    /// tumbado o se desvanece y se destruye. En ningún caso vuelve a aparecer en una ruta.
    /// </summary>
    public struct AgentDeath : IComponentData, IEnableableComponent
    {
        /// <summary>Segundos desde que murió.</summary>
        public float Elapsed;

        /// <summary>Visibilidad que tenía al morir (puede estar a medio desvanecer por haber llegado a su destino).</summary>
        public float StartFade;

        /// <summary>Orientación de pie en el momento de morir.</summary>
        public quaternion StartRotation;

        /// <summary>Eje horizontal sobre el que cae, pivotando sobre los pies.</summary>
        public float3 FallAxis;

        /// <summary>Altura de los pies al morir.</summary>
        public float StartHeight;

        /// <summary>Animación de muerte elegida al azar (si el modelo tiene varias).</summary>
        public int DeathClip;

        /// <summary>Fase del ciclo de andar (0..1) en el momento de morir. El ragdoll arranca desde esa pose.</summary>
        public float WalkPhase;

        /// <summary>
        /// Dónde ha quedado el cuerpo (plano XZ): centro y semieje de pies a cabeza. Lo escribe
        /// <see cref="CrowdRagdollSystem"/> cuando el ragdoll se para. Mientras no, se estima a partir
        /// del sitio donde murió y la dirección de caída.
        /// </summary>
        public bool HasBodyPlacement;
        public float2 BodyCenter;
        public float2 BodyHalfAxis;
    }

    /// <summary>
    /// El muerto lo representa un ragdoll físico (GameObject con huesos) en vez de la malla VAT,
    /// que queda oculta. <see cref="AgentDeathSystem"/> no lo toca mientras tenga este componente.
    /// Lo pone y lo quita <see cref="CrowdRagdollSystem"/>.
    /// </summary>
    public struct AgentRagdolled : IComponentData
    {
        /// <summary>Índice del ragdoll en el pool.</summary>
        public int Slot;
    }

    /// <summary>
    /// Singleton: todas las muertes son con ragdoll. <see cref="AgentDeathSystem"/> solo prepara a
    /// los muertos (dirección de caída, pose) y no reproduce la animación de muerte VAT ni los tumba.
    /// Lo crea <see cref="CrowdRagdollSystem"/> cuando hay prefab de ragdoll.
    /// </summary>
    public struct CrowdRagdollMode : IComponentData
    {
    }

    /// <summary>
    /// Color del peatón, subido a la GPU como <c>_BaseColor</c> (en espacio lineal).
    /// Permite oscurecer a los muertos y, más adelante, teñir a los marcados por el contagio.
    /// </summary>
    [MaterialProperty("_BaseColor")]
    public struct AgentTint : IComponentData
    {
        public float4 Value;
    }

    /// <summary>Recuento de población (singleton). Lo mantienen los sistemas de spawn y de muerte.</summary>
    public struct CrowdPopulation : IComponentData
    {
        /// <summary>Peatones creados en la última generación de población.</summary>
        public int Spawned;

        /// <summary>Peatones vivos (sin contar a los que están muriendo).</summary>
        public int Alive;

        /// <summary>Muertos desde la última generación de población.</summary>
        public int Dead => Spawned - Alive;
    }

    /// <summary>Tipo de orden de muerte.</summary>
    public enum CrowdKillMode : byte
    {
        /// <summary>Mata aproximadamente <see cref="CrowdKillCommand.Count"/> vivos al azar en toda la calle.</summary>
        Random = 0,

        /// <summary>Mata a todos los vivos dentro de un círculo.</summary>
        Area = 1,
    }

    /// <summary>
    /// Orden de matar peatones, encolada desde el juego (jugador, depuración...) en un buffer del
    /// singleton de estado. El sistema de muerte la consume en el siguiente frame.
    /// </summary>
    [InternalBufferCapacity(4)]
    public struct CrowdKillCommand : IBufferElementData
    {
        public CrowdKillMode Mode;
        public int Count;
        public float2 Center;
        public float Radius;
    }
}
