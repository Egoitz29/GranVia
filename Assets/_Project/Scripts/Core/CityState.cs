using UnityEngine;

namespace GranVia.Core
{
    /// <summary>
    /// Cómo está la ciudad ahora mismo, compartido con los shaders de la calle (variables globales):
    /// cuánto ha anochecido, cuánta gente queda, si el suelo está mojado, qué hora marca el reloj de la
    /// torre y de qué color es el cielo que reflejan los cristales.
    /// </summary>
    public static class CityState
    {
        private static readonly int NightId = Shader.PropertyToID("_CityNight");
        private static readonly int AliveId = Shader.PropertyToID("_CityAlive");
        private static readonly int WetId = Shader.PropertyToID("_CityWet");
        private static readonly int ClockId = Shader.PropertyToID("_CityClock");
        private static readonly int SkyTopId = Shader.PropertyToID("_CitySkyTop");
        private static readonly int SkyHorizonId = Shader.PropertyToID("_CitySkyHorizon");

        /// <summary>0 = de día, 1 = las luces de la calle encendidas.</summary>
        public static float Night { get; private set; }

        /// <summary>Fracción de vecinos vivos (1 = todos).</summary>
        public static float Alive { get; private set; } = 1f;

        /// <summary>0 = suelo seco, 1 = mojado.</summary>
        public static float Wet { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            SetPeople(1f);
            SetLight(0f, 0f, new Color(0.16f, 0.34f, 0.68f), new Color(0.88f, 0.86f, 0.78f));
        }

        /// <summary>
        /// Parte de las farolas que siguen encendidas: se van fundiendo con la ciudad, pero un tercio
        /// aguanta hasta el final para que de noche se vea por dónde se anda. La misma cuenta está en Glow.shader.
        /// </summary>
        public static float LampsAlive => Mathf.Max(Alive * 1.6f, 0.34f * Mathf.Clamp01(Alive * 30f));

        public static void SetPeople(float alive)
        {
            Alive = Mathf.Clamp01(alive);
            Shader.SetGlobalFloat(AliveId, Alive);
            Shader.SetGlobalFloat(ClockId, 1f - Alive);
        }

        public static void SetLight(float night, float wet, Color skyTop, Color skyHorizon)
        {
            Night = Mathf.Clamp01(night);
            Wet = Mathf.Clamp01(wet);
            Shader.SetGlobalFloat(NightId, Night);
            Shader.SetGlobalFloat(WetId, Wet);
            Shader.SetGlobalColor(SkyTopId, skyTop);
            Shader.SetGlobalColor(SkyHorizonId, skyHorizon);
        }
    }
}
