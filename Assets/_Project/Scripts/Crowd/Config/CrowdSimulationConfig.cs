using System;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Parámetros de población, locomoción y evitación. Los cambios en Play Mode se aplican
    /// en caliente (cambiar <see cref="AgentCount"/> regenera la población).
    /// </summary>
    [CreateAssetMenu(fileName = "CrowdSimulationConfig", menuName = "Gran Vía/Crowd Simulation Config")]
    public sealed class CrowdSimulationConfig : ScriptableObject
    {
        [Header("Población")]
        [Tooltip("Número total de peatones simulados.")]
        [SerializeField, Min(0)] private int agentCount = 20000;

        [Tooltip("Semilla para que cada ejecución sea reproducible.")]
        [SerializeField] private uint randomSeed = 1234;

        [Header("Cuerpo")]
        [Tooltip("Radio del cuerpo en metros (mín, máx). Se reparte aleatoriamente entre agentes.")]
        [SerializeField] private Vector2 radiusRange = new Vector2(0.22f, 0.28f);

        [Header("Locomoción")]
        [Tooltip("Velocidad de crucero deseada en m/s (mín, máx).")]
        [SerializeField] private Vector2 preferredSpeedRange = new Vector2(1.0f, 1.6f);

        [Tooltip("Velocidad máxima como múltiplo de la velocidad deseada de cada agente.")]
        [SerializeField, Range(1f, 2.5f)] private float maxSpeedFactor = 1.35f;

        [Tooltip("Tiempo (s) que tarda un agente en recuperar su velocidad deseada. Menor = más reactivo.")]
        [SerializeField, Range(0.05f, 3f)] private float relaxationTime = 0.5f;

        [Tooltip("Aceleración máxima total (m/s²).")]
        [SerializeField, Min(0.1f)] private float maxAcceleration = 8f;

        [Tooltip("Reducción de velocidad por unidad de pendiente al subir (0 = sin efecto).")]
        [SerializeField, Range(0f, 5f)] private float slopeSpeedPenalty = 2f;

        [Tooltip("Rapidez con la que el cuerpo gira hacia la dirección de avance.")]
        [SerializeField, Min(0.1f)] private float turnSharpness = 10f;

        [Tooltip("Amplitud en grados del ligero balanceo de dirección.")]
        [SerializeField, Range(0f, 30f)] private float wanderAngleDegrees = 6f;

        [Tooltip("Frecuencia (rad/s) del balanceo de dirección.")]
        [SerializeField, Range(0f, 5f)] private float wanderFrequency = 0.6f;

        [Header("Percepción")]
        [Tooltip("Distancia a la que un agente tiene en cuenta a sus vecinos. Define también el tamaño de celda de la rejilla espacial.")]
        [SerializeField, Range(0.5f, 8f)] private float neighborRadius = 2.5f;

        [Tooltip("Máximo de vecinos procesados por agente y frame (acota el coste en densidades extremas).")]
        [SerializeField, Range(1, 128)] private int maxNeighbors = 24;

        [Header("Evitación anticipativa")]
        [Tooltip("Intensidad de la evitación basada en tiempo hasta colisión.")]
        [SerializeField, Min(0f)] private float avoidanceStrength = 1.5f;

        [Tooltip("Horizonte (s) a partir del cual las colisiones futuras apenas importan.")]
        [SerializeField, Range(0.1f, 10f)] private float avoidanceTimeHorizon = 2.5f;

        [Tooltip("Colisiones previstas más allá de este tiempo (s) se ignoran.")]
        [SerializeField, Range(0.5f, 15f)] private float avoidanceMaxTime = 5f;

        [Tooltip("Límite de la fuerza de evitación por vecino (m/s²).")]
        [SerializeField, Min(0.1f)] private float maxAvoidanceForce = 12f;

        [Tooltip("Preferencia por apartarse hacia la derecha cuando alguien viene de frente (genera carriles espontáneos).")]
        [SerializeField, Range(0f, 5f)] private float sidePassingBias = 1.2f;

        [Tooltip("Ángulo máximo (grados) entre direcciones opuestas para considerar un cruce 'de frente'.")]
        [SerializeField, Range(0f, 90f)] private float headOnAngleDegrees = 50f;

        [Header("Separación y contacto")]
        [Tooltip("Espacio personal extra (m) que cada agente intenta mantener alrededor de su cuerpo.")]
        [SerializeField, Range(0f, 1.5f)] private float personalSpace = 0.25f;

        [Tooltip("Fuerza con la que se respeta el espacio personal.")]
        [SerializeField, Min(0f)] private float separationStrength = 6f;

        [Tooltip("Fracción del solapamiento físico corregida cada paso (1 = corrección completa).")]
        [SerializeField, Range(0f, 1f)] private float contactResolution = 0.8f;

        [Tooltip("Desplazamiento máximo de corrección por paso (m), evita saltos bruscos.")]
        [SerializeField, Range(0.01f, 0.5f)] private float maxCorrectionPerStep = 0.03f;

        [Header("Límites del área")]
        [SerializeField, Range(0.1f, 5f)] private float wallInfluenceDistance = 1f;
        [SerializeField, Min(0f)] private float wallStrength = 10f;

        [Header("Navegación")]
        [Tooltip("Qué hace un agente al llegar a su destino. Closed Street: nadie entra ni sale, pasean por toda la calle sin usar las zonas de las rutas.")]
        [SerializeField] private CrowdRecycleMode recycleMode = CrowdRecycleMode.RespawnAtOrigin;
        [Tooltip("Segundos que tarda un agente en desvanecerse al llegar y en aparecer al reaparecer. 0 = instantáneo.")]
        [SerializeField, Range(0f, 3f)] private float recycleFadeDuration = 1.2f;

        [Tooltip("Calle cerrada: ancho medio (m) de las hileras de gente que va hacia el mismo lado. Estrechas = los dos sentidos más mezclados; anchas = más fluido. Por debajo de 5 se atasca.")]
        [SerializeField, Range(3f, 25f)] private float laneWidth = 8f;

        [Tooltip("Calle cerrada: parte de la gente que está parada un rato en mitad de la acera. Quedan como pasmados: para ver gente quieta, mejor los bancos, terrazas y corrillos (placeUse).")]
        [SerializeField, Range(0f, 0.3f)] private float standingShare = 0f;

        [Tooltip("Calle cerrada: parte de los bancos, terrazas, corrillos y escaparates que están ocupados. 0 = nadie los usa.")]
        [SerializeField, Range(0f, 0.95f)] private float placeUse = 0.75f;

        [Header("Muerte")]
        [Tooltip("Si está activo, los muertos caen y se quedan tumbados en el suelo. Si no, se desvanecen y desaparecen.")]
        [SerializeField] private bool keepBodies = true;

        [Tooltip("Segundos que tarda un cuerpo en caer al suelo.")]
        [SerializeField, Range(0.2f, 3f)] private float deathFallDuration = 0.7f;

        [Tooltip("Segundos que tarda un muerto en oscurecerse (y, sin cuerpos, en desvanecerse y desaparecer).")]
        [SerializeField, Range(0.1f, 10f)] private float deathFadeDuration = 1.5f;

        [Tooltip("Color (en gamma) al que se apaga un peatón al morir.")]
        [SerializeField] private Color deathTint = new Color(0.56f, 0.56f, 0.60f);

        [Header("Pasar por encima de los muertos (altura, velocidad y ganas a 0 = los atraviesan como si no estuvieran)")]
        [Tooltip("Medio grosor (m) del cuerpo tumbado: a esta distancia de su eje un vivo ya lo está pisando.")]
        [SerializeField, Range(0.05f, 0.6f)] private float corpseThickness = 0.3f;

        [Tooltip("Altura (m) a la que sube un vivo al pasar justo por encima de un cuerpo.")]
        [SerializeField, Range(0f, 0.5f)] private float corpseStepHeight = 0.18f;

        [Tooltip("Fracción de velocidad que pierde al pasar por encima (0 = ninguna, 1 = se para).")]
        [SerializeField, Range(0f, 0.9f)] private float corpseSlowdown = 0.35f;

        [Tooltip("Ganas de rodear el cuerpo si hay sitio (m/s²). Es suave: si no hay hueco, pasa por encima. 0 = lo pisa sin desviarse.")]
        [SerializeField, Range(0f, 6f)] private float corpseAvoidance = 1.5f;

        [Header("Contagio (marca de la muerte)")]
        [Tooltip("Probabilidad de que un muerto marque a cada vivo que tiene cerca. Con poca probabilidad las cadenas se apagan solas; las mejoras la subirán.")]
        [SerializeField, Range(0f, 1f)] private float contagionChance = 0.15f;

        [Tooltip("Distancia (m) a la que un muerto puede marcar.")]
        [SerializeField, Range(0f, 10f)] private float contagionRadius = 1.6f;

        [Tooltip("Segundos (mínimo y máximo) que tarda un marcado en caer.")]
        [SerializeField] private Vector2 contagionDelay = new Vector2(3f, 6f);

        [Tooltip("Hasta qué generación contagian: 1 = solo los que matas tú; 2 = también los que caen por la marca (cadena de un eslabón)...")]
        [SerializeField, Range(0, 20)] private int contagionMaxGeneration = 2;

        [Tooltip("Color (en gamma) de los marcados.")]
        [SerializeField] private Color markedTint = new Color(0.55f, 0.56f, 0.6f);

        [Header("Miedo (huir de los que caen)")]
        [Tooltip("Si está activo, la gente huye al ver caer a alguien cerca y se aparta de la Muerte.")]
        [SerializeField] private bool fearEnabled = true;

        [Tooltip("Distancia (m) a la que ver caer a alguien asusta.")]
        [SerializeField, Range(0f, 20f)] private float fearWitnessRadius = 6f;

        [Tooltip("Distancia (m) a la que la Muerte incomoda: la gente se aparta un poco, sin echar a correr.")]
        [SerializeField, Range(0f, 10f)] private float fearPlayerRadius = 3f;

        [Tooltip("Miedo máximo (0..1) que da tener cerca a la Muerte. Bajo, para que se pueda seguir tocando a la gente.")]
        [SerializeField, Range(0f, 1f)] private float fearPlayerMax = 0.3f;

        [Tooltip("Miedo que se pierde por segundo (1 = de pánico a calma en 1 s).")]
        [SerializeField, Range(0.02f, 2f)] private float fearDecay = 0.22f;

        [Tooltip("Velocidad con miedo máximo, como múltiplo de la suya (corren).")]
        [SerializeField, Range(1f, 3f)] private float fearSpeedBoost = 1.9f;

        [Header("Tiempo")]
        [Tooltip("Paso de tiempo máximo (s). Evita inestabilidad cuando un frame tarda mucho.")]
        [SerializeField, Range(0.005f, 0.1f)] private float maxDeltaTime = 1f / 30f;

        [Tooltip("Rendimiento: a partir de esta distancia (m) a la cámara cada peatón mira a sus vecinos un frame sí y otro no (entre medias sigue andando a su velocidad). 0 = todos cada frame.")]
        [SerializeField, Range(0f, 200f)] private float fullRateDistance = 35f;

        [NonSerialized] private int _version;

        public int AgentCount => agentCount;

        /// <summary>Se incrementa con cada edición en el Inspector; permite detectar cambios en caliente.</summary>
        public int Version => _version;

        public CrowdSimulationSettings ToSettings()
        {
            float2 radius = new float2(radiusRange.x, radiusRange.y);
            return new CrowdSimulationSettings
            {
                RandomSeed = randomSeed == 0 ? 1u : randomSeed,
                RadiusRange = radius,
                PreferredSpeedRange = new float2(preferredSpeedRange.x, preferredSpeedRange.y),
                ReferenceRadius = math.max(0.01f, 0.5f * (radius.x + radius.y)),

                RelaxationTime = relaxationTime,
                MaxAcceleration = maxAcceleration,
                MaxSpeedFactor = maxSpeedFactor,
                SlopeSpeedPenalty = slopeSpeedPenalty,
                TurnSharpness = turnSharpness,
                WanderAngle = math.radians(wanderAngleDegrees),
                WanderFrequency = wanderFrequency,

                NeighborRadius = neighborRadius,
                MaxNeighbors = maxNeighbors,

                AvoidanceStrength = avoidanceStrength,
                AvoidanceTimeHorizon = avoidanceTimeHorizon,
                AvoidanceMaxTime = avoidanceMaxTime,
                MaxAvoidanceForce = maxAvoidanceForce,
                SidePassingBias = sidePassingBias,
                HeadOnCosine = math.cos(math.radians(headOnAngleDegrees)),

                PersonalSpace = personalSpace,
                SeparationStrength = separationStrength,
                ContactResolution = contactResolution,
                MaxCorrectionPerStep = maxCorrectionPerStep,

                WallInfluenceDistance = wallInfluenceDistance,
                WallStrength = wallStrength,

                RecycleMode = recycleMode,
                RecycleFadeDuration = recycleFadeDuration,
                LaneWidth = laneWidth,
                StandingShare = standingShare,
                PlaceUse = placeUse,
                DeathFadeDuration = deathFadeDuration,
                DeathFallDuration = deathFallDuration,
                KeepBodies = keepBodies,
                DeathTint = new float4(deathTint.linear.r, deathTint.linear.g, deathTint.linear.b, 1f),
                // El que se veía de cerca: la copia quieta de un cuerpo (un material) pasaba el color a lineal otra vez.
                // Ahora es el de todos los muertos, de cerca y de lejos.
                DeadTint = new float4(deathTint.linear.linear.r, deathTint.linear.linear.g, deathTint.linear.linear.b, 1f),
                CorpseThickness = corpseThickness,
                CorpseStepHeight = corpseStepHeight,
                CorpseSlowdown = corpseSlowdown,
                CorpseAvoidance = corpseAvoidance,
                FearEnabled = fearEnabled,
                FearWitnessRadius = fearWitnessRadius,
                FearPlayerRadius = fearPlayerRadius,
                FearPlayerMax = fearPlayerMax,
                FearDecay = fearDecay,
                FearSpeedBoost = fearSpeedBoost,
                MaxDeltaTime = maxDeltaTime,
                FullRateDistance = fullRateDistance,
            };
        }

        public CrowdContagionSettings ToContagionSettings()
        {
            float minDelay = Mathf.Max(0f, contagionDelay.x);
            return new CrowdContagionSettings
            {
                Chance = contagionChance,
                Radius = contagionRadius,
                Delay = new float2(minDelay, Mathf.Max(minDelay, contagionDelay.y)),
                DelayScale = 1f,
                MaxGeneration = contagionMaxGeneration,
                MarkedTint = new float4(markedTint.linear.r, markedTint.linear.g, markedTint.linear.b, 1f),
            };
        }

        private void OnValidate()
        {
            radiusRange.x = Mathf.Max(0.05f, radiusRange.x);
            radiusRange.y = Mathf.Max(radiusRange.x, radiusRange.y);
            preferredSpeedRange.x = Mathf.Max(0.05f, preferredSpeedRange.x);
            preferredSpeedRange.y = Mathf.Max(preferredSpeedRange.x, preferredSpeedRange.y);
            _version++;
        }
    }
}
