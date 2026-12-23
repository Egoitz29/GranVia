using Unity.Entities;
using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>
    /// Fase del ciclo de animación (0..1). <see cref="CrowdRenderer"/> la sube a la GPU por instancia
    /// como la propiedad de material <c>_AnimPhase</c> del shader VAT.
    /// Un valor negativo indica "sin inicializar" (se le asigna una fase aleatoria).
    /// A partir de 1 reproduce una animación de muerte, si el modelo las tiene:
    /// valor = 1 + 2 * clip + progreso (progreso 0 = empieza a caer, 1 = tumbado).
    /// Por debajo de -1,5 reproduce un gesto (ver <see cref="CrowdGesture"/>): valor = -(2 + gesto + progreso).
    /// </summary>
    public struct AgentAnimationPhase : IComponentData
    {
        public const float Uninitialized = -1f;

        /// <summary>Momento del paso con los pies casi juntos y en el suelo: ahí se para la gente y ahí empiezan los gestos.</summary>
        public const float Stance = 0.07f;

        /// <summary>Valor que reproduce un gesto; <paramref name="progress"/> va de 0 a 1 (sin llegar).</summary>
        public static float Gesture(CrowdGesture gesture, float progress) =>
            -(2f + (int)gesture + math.clamp(progress, 0f, 0.999f));

        /// <summary>Lo mismo con una acción (<see cref="CrowdAction"/>); en las de andar, <paramref name="progress"/> es la fase del paso.</summary>
        public static float Action(CrowdAction action, float progress) =>
            -(2f + (int)action + math.clamp(progress, 0f, 0.9999f));

        public static bool IsGesture(float value) => value < -1.5f;

        /// <summary>
        /// En qué momento del paso está: también en las acciones que se hacen andando. Los demás gestos salen de
        /// <see cref="Stance"/> y vuelven a él.
        /// </summary>
        public static float WalkPhase(float value)
        {
            if (!IsGesture(value))
            {
                return math.frac(math.max(value, 0f));
            }

            float gesture = -value - 2f;
            return gesture >= CrowdActionTable.First && gesture < CrowdActionTable.FirstStanding ? math.frac(gesture) : Stance;
        }

        public float Value;
    }

    /// <summary>
    /// Visibilidad del agente (0..1), subida a la GPU como <c>_Fade</c>: el shader la usa para
    /// desvanecerlo por tramado al llegar a su destino y hacerlo aparecer al reaparecer,
    /// en vez de que salte de golpe de un sitio a otro.
    /// </summary>
    public struct AgentFade : IComponentData
    {
        public float Value;
    }

    /// <summary>Sentido del fundido: -1 desapareciendo, +1 apareciendo, 0 estable. Solo CPU.</summary>
    public struct AgentFadeDirection : IComponentData
    {
        public float Value;
    }

    /// <summary>
    /// Fila de colores del peatón (piel, pelo, ropa) en la textura de <see cref="CrowdLookPalette"/>, subida a la GPU como
    /// <c>_Look</c>. Se fija al nacer y no cambia, así que se sube una sola vez.
    /// </summary>
    public struct AgentLook : IComponentData
    {
        public float Value;
    }

    /// <summary>Qué combinación de piezas lleva: su malla entre las de <see cref="CrowdLookBook"/>. Solo CPU.</summary>
    public struct AgentSilhouette : IComponentData
    {
        public int Index;
    }

    /// <summary>Cómo se le está dibujando: lo decide <see cref="CrowdDetailLevelSystem"/>. Solo CPU.</summary>
    public struct AgentDetail : IComponentData
    {
        public const byte Near = 0;
        public const byte Mid = 1;
        public const byte Low = 2;

        /// <summary>Demasiado lejos: no se dibuja.</summary>
        public const byte Hidden = 3;

        /// <summary>Cerca y haciendo algo (<see cref="AgentAction"/>): su cuerpo con huesos y lo que lleve en la mano.</summary>
        public const byte Acting = 4;

        public byte Value;
    }

    /// <summary>
    /// Cómo se reparten siluetas y colores al crear la población. Las siluetas y las filas de color van con las de vestir
    /// primero, para que un traje no salga con los colores de una camiseta.
    /// </summary>
    public struct CrowdLookSet : IComponentData
    {
        public int Silhouettes;
        public int FormalSilhouettes;
        public int Outfits;
        public int FormalOutfits;
        public uint Seed;

        /// <summary>
        /// La silueta del primer personaje especial, o -1 si no hay. Los <see cref="SpecialCount"/> especiales son las
        /// últimas siluetas y sale uno de cada; el primero lleva <see cref="AgentSpecial"/>.
        /// </summary>
        public int Special;

        /// <summary>Cuántos personajes especiales hay.</summary>
        public int SpecialCount;

        /// <summary>La fila de colores del primero (van detrás de las <see cref="Outfits"/>, uno por fila).</summary>
        public int SpecialOutfit;

        /// <summary>Bit k: el especial k nace intocable (<see cref="AgentUntouchable"/>).</summary>
        public int UntouchableSpecials;

        /// <summary>La primera silueta de los cameos.</summary>
        public int FirstCameo;

        /// <summary>¿Hace cosas la gente (<see cref="AgentAction"/>)? Y la acción de cada cameo, por orden.</summary>
        public bool HasActions;
        public Unity.Collections.FixedList512Bytes<CrowdAction> CameoActions;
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
