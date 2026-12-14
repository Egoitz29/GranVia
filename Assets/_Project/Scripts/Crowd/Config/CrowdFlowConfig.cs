using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Definición de una corriente de peatones: de una zona de origen a una zona de destino.
    /// Las zonas son rectángulos normalizados (0..1) sobre el área transitable:
    /// x = a lo largo de la calle, y = a lo ancho.
    /// </summary>
    [Serializable]
    public struct CrowdRouteDefinition
    {
        public string name;

        [Tooltip("Zona normalizada donde aparecen los agentes de esta ruta.")]
        public Rect normalizedOrigin;

        [Tooltip("Zona normalizada a la que se dirigen. Al entrar en ella, el agente se recicla.")]
        public Rect normalizedDestination;

        [Tooltip("Peso relativo al elegir ruta (proporción de agentes que la siguen).")]
        [Min(0f)] public float weight;

        [Header("Pulso (oleadas / semáforos)")]
        public bool pulsed;

        [Tooltip("Duración en segundos de un ciclo completo.")]
        [Min(0.1f)] public float pulsePeriod;

        [Tooltip("Fracción del ciclo en la que la ruta está activa.")]
        [Range(0f, 1f)] public float pulseDuty;

        [Tooltip("Desfase normalizado del ciclo (para alternar rutas).")]
        [Range(0f, 1f)] public float pulsePhase;

        [Tooltip("Multiplicador del peso durante la fase inactiva (0 = ruta cerrada).")]
        [Range(0f, 1f)] public float pulseOffWeightFactor;
    }

    /// <summary>
    /// Flujos de la multitud. Separado del resto de la configuración porque depende del
    /// trazado concreto de la escena (calles, cruces, accesos...).
    /// </summary>
    [CreateAssetMenu(fileName = "CrowdFlowConfig", menuName = "Gran Vía/Crowd Flow Config")]
    public sealed class CrowdFlowConfig : ScriptableObject
    {
        [SerializeField] private List<CrowdRouteDefinition> routes = CreateDefaultRoutes();

        [NonSerialized] private int _version;

        public IReadOnlyList<CrowdRouteDefinition> Routes => routes;

        /// <summary>Se incrementa con cada edición en el Inspector; permite detectar cambios en caliente.</summary>
        public int Version => _version;

        private void OnValidate()
        {
            _version++;
        }

        [ContextMenu("Restaurar rutas por defecto")]
        private void ResetToDefaultRoutes()
        {
            routes = CreateDefaultRoutes();
            _version++;
        }

        /// <summary>
        /// Rutas por defecto: dos grandes corrientes en sentidos opuestos a lo largo de la avenida,
        /// dos calles laterales que cruzan en oleadas alternas (como semáforos) y una diagonal.
        /// Las calles laterales coinciden con los huecos entre edificios del entorno por defecto (x = 0.3 y 0.7).
        /// </summary>
        public static List<CrowdRouteDefinition> CreateDefaultRoutes()
        {
            const float EndStripLength = 0.025f;
            const float EdgeStripDepth = 0.03f;
            const float SideStreetHalfWidth = 0.02f;
            const float CrossingPeriod = 40f;

            Rect westEnd = new Rect(0f, 0f, EndStripLength, 1f);
            Rect eastEnd = new Rect(1f - EndStripLength, 0f, EndStripLength, 1f);

            Rect SideNorth(float x) => new Rect(x - SideStreetHalfWidth, 1f - EdgeStripDepth, 2f * SideStreetHalfWidth, EdgeStripDepth);
            Rect SideSouth(float x) => new Rect(x - SideStreetHalfWidth, 0f, 2f * SideStreetHalfWidth, EdgeStripDepth);

            CrowdRouteDefinition Main(string name, Rect origin, Rect destination) => new CrowdRouteDefinition
            {
                name = name,
                normalizedOrigin = origin,
                normalizedDestination = destination,
                weight = 1f,
                pulsePeriod = CrossingPeriod,
                pulseDuty = 0.5f,
            };

            CrowdRouteDefinition Crossing(string name, Rect origin, Rect destination, float phase) => new CrowdRouteDefinition
            {
                name = name,
                normalizedOrigin = origin,
                normalizedDestination = destination,
                weight = 0.35f,
                pulsed = true,
                pulsePeriod = CrossingPeriod,
                pulseDuty = 0.5f,
                pulsePhase = phase,
                pulseOffWeightFactor = 0f,
            };

            return new List<CrowdRouteDefinition>
            {
                Main("Avenida: oeste → este", westEnd, eastEnd),
                Main("Avenida: este → oeste", eastEnd, westEnd),
                Crossing("Calle lateral A: norte → sur", SideNorth(0.3f), SideSouth(0.3f), 0f),
                Crossing("Calle lateral A: sur → norte", SideSouth(0.3f), SideNorth(0.3f), 0f),
                Crossing("Calle lateral B: norte → sur", SideNorth(0.7f), SideSouth(0.7f), 0.5f),
                Crossing("Calle lateral B: sur → norte", SideSouth(0.7f), SideNorth(0.7f), 0.5f),
                new CrowdRouteDefinition
                {
                    name = "Diagonal: oeste → calle lateral B",
                    normalizedOrigin = new Rect(0f, 0f, EndStripLength, 0.5f),
                    normalizedDestination = SideNorth(0.7f),
                    weight = 0.15f,
                    pulsePeriod = CrossingPeriod,
                    pulseDuty = 0.5f,
                },
            };
        }
    }
}
