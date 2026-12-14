using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

namespace GranVia.Crowd
{
    /// <summary>
    /// Fase del ciclo de animación (0..1). Entities Graphics la sube a la GPU por instancia
    /// como la propiedad de material <c>_AnimPhase</c> del shader VAT.
    /// Un valor negativo indica "sin inicializar" (se le asigna una fase aleatoria).
    /// A partir de 1 reproduce una animación de muerte, si el modelo las tiene:
    /// valor = 1 + 2 * clip + progreso (progreso 0 = empieza a caer, 1 = tumbado).
    /// </summary>
    [MaterialProperty("_AnimPhase")]
    public struct AgentAnimationPhase : IComponentData
    {
        public const float Uninitialized = -1f;

        public float Value;
    }

    /// <summary>
    /// Visibilidad del agente (0..1), subida a la GPU como <c>_Fade</c>: el shader la usa para
    /// desvanecerlo por tramado al llegar a su destino y hacerlo aparecer al reaparecer,
    /// en vez de que salte de golpe de un sitio a otro.
    /// Solo puede llevar este float: Entities Graphics sube el componente entero a la GPU y el
    /// shader lee 4 bytes por instancia. Con más campos, cada agente leería el valor de otro.
    /// </summary>
    [MaterialProperty("_Fade")]
    public struct AgentFade : IComponentData
    {
        public float Value;
    }

    /// <summary>Sentido del fundido: -1 desapareciendo, +1 apareciendo, 0 estable. Solo CPU.</summary>
    public struct AgentFadeDirection : IComponentData
    {
        public float Value;
    }

    /// <summary>Datos de la zancada del modelo animado.</summary>
    public struct AgentAnimationGait : IComponentData
    {
        /// <summary>Ciclos de animación por metro recorrido (inversa de la distancia de un ciclo).</summary>
        public float CyclesPerMeter;

        /// <summary>Duración (s) de cada animación de muerte (hasta 4).</summary>
        public float4 DeathDurations;

        /// <summary>Animaciones de muerte disponibles; 0 si el modelo no tiene (cae rígido).</summary>
        public int DeathClipCount;
    }
}
