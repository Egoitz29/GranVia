using UnityEngine;

namespace GranVia.Core
{
    /// <summary>
    /// Lo que los ajustes gráficos del jugador recortan en cada sistema (los pone GraphicsOptions). Cada uno lo lee cuando le
    /// toca. Con los valores de aquí, todo se ve como está pensado.
    /// </summary>
    public static class GraphicsLimits
    {
        /// <summary>Farolas que alumbran de verdad a la vez, si nadie dice otra cosa.</summary>
        public const int AllStreetLights = 40;

        /// <summary>Por cuánto se multiplican las distancias a las que la gente se dibuja con más detalle.</summary>
        public static float CrowdDetail { get; set; } = 1f;

        /// <summary>Hasta dónde se dibuja a la gente, en partes de lo normal.</summary>
        public static float CrowdDistance { get; set; } = 1f;

        /// <summary>Cuántas farolas alumbran de verdad a la vez; en las demás solo brilla el cristal.</summary>
        public static int StreetLights { get; set; } = AllStreetLights;

        /// <summary>El resplandor alrededor de lo que brilla.</summary>
        public static bool Glow { get; set; } = true;

        /// <summary>Lo finas que se calculan las nubes, en partes de lo normal.</summary>
        public static float Clouds { get; set; } = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            CrowdDetail = 1f;
            CrowdDistance = 1f;
            StreetLights = AllStreetLights;
            Glow = true;
            Clouds = 1f;
        }
    }
}
