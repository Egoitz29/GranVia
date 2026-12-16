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
    /// Clip de andar que usa el agente (índice en los andares horneados: ritmos distintos y la huida), subido a
    /// la GPU como <c>_AnimClip</c>. Lo elige <see cref="AgentAnimationSystem"/> según su velocidad y su miedo.
    /// Solo puede llevar este float (ver <see cref="AgentFade"/>).
    /// </summary>
    [MaterialProperty("_AnimClip")]
    public struct AgentAnimationClip : IComponentData
    {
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
        /// <summary>Ciclos de animación por metro recorrido (inversa de la distancia de un ciclo) del andar principal.</summary>
        public float CyclesPerMeter;

        /// <summary>Ciclos por metro de cada clip de andar (hasta 4; el 0 es el principal).</summary>
        public float4 WalkCyclesPerMeter;

        /// <summary>Velocidad (m/s, escala 1) a la que cada clip de andar no patina: se elige el más cercano.</summary>
        public float4 WalkNaturalSpeeds;

        /// <summary>Clips de andar horneados (1 = solo el principal).</summary>
        public int WalkClipCount;

        /// <summary>Clip de huida (lo usan los asustados), o -1 si no hay.</summary>
        public int FleeClip;

        /// <summary>Duración (s) de cada animación de muerte (hasta 4).</summary>
        public float4 DeathDurations;

        /// <summary>Animaciones de muerte disponibles; 0 si el modelo no tiene (cae rígido).</summary>
        public int DeathClipCount;
    }
}
