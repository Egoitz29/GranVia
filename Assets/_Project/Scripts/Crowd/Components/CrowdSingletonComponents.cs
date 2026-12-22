using GranVia.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>Qué hacer con un agente que alcanza el destino de su ruta.</summary>
    public enum CrowdRecycleMode : byte
    {
        /// <summary>Reaparece en el origen de una nueva ruta (normalmente en el borde de la zona).</summary>
        RespawnAtOrigin = 0,

        /// <summary>Se queda donde está y recibe el destino de una nueva ruta.</summary>
        ReassignDestination = 1,

        /// <summary>
        /// Calle cerrada: nadie entra, sale ni reaparece. Cada uno pasea de punto en punto por toda la calle
        /// (no usa las zonas de las rutas) y se da la vuelta al llegar a una punta.
        /// </summary>
        ClosedStreet = 2,
    }

    /// <summary>
    /// Parámetros globales de la simulación (singleton). Se copian desde
    /// <see cref="CrowdSimulationConfig"/> y pueden actualizarse en caliente desde el Inspector.
    /// </summary>
    public struct CrowdSimulationSettings : IComponentData
    {
        // Población y rasgos individuales
        public uint RandomSeed;
        public float2 RadiusRange;
        public float2 PreferredSpeedRange;
        public float ReferenceRadius;

        // Locomoción
        public float RelaxationTime;
        public float MaxAcceleration;
        public float MaxSpeedFactor;
        public float SlopeSpeedPenalty;
        public float TurnSharpness;
        public float WanderAngle;
        public float WanderFrequency;

        // Percepción
        public float NeighborRadius;
        public int MaxNeighbors;

        // Evitación anticipativa (ley de potencia de tiempo-a-colisión)
        public float AvoidanceStrength;
        public float AvoidanceTimeHorizon;
        public float AvoidanceMaxTime;
        public float MaxAvoidanceForce;
        public float SidePassingBias;
        public float HeadOnCosine;

        // Separación y contacto
        public float PersonalSpace;
        public float SeparationStrength;
        public float ContactResolution;
        public float MaxCorrectionPerStep;

        // Límites del área
        public float WallInfluenceDistance;
        public float WallStrength;

        // Navegación y tiempo
        public CrowdRecycleMode RecycleMode;
        public float RecycleFadeDuration;
        public float LaneWidth;
        public float StandingShare;
        public float PlaceUse;

        // Muerte
        public float DeathFadeDuration;
        public float DeathFallDuration;
        public bool KeepBodies;
        public float4 DeathTint;

        /// <summary>
        /// Gris de los muertos ya del todo (lineal). Es más oscuro que <see cref="DeathTint"/>, que es el de la tinta
        /// mientras se abre: al acabar la mancha se funde de uno a otro (ver <see cref="AgentGrey.SettleDuration"/>).
        /// </summary>
        public float4 DeadTint;

        // Pasar por encima de los muertos
        public float CorpseThickness;
        public float CorpseStepHeight;
        public float CorpseSlowdown;
        public float CorpseAvoidance;

        // Miedo (T13): huir de los que caen y apartarse de la Muerte.
        public bool FearEnabled;
        public float FearWitnessRadius;
        public float FearPlayerRadius;
        public float FearPlayerMax;
        public float FearDecay;
        public float FearSpeedBoost;

        public float MaxDeltaTime;

        /// <summary>
        /// Más allá de esta distancia (m) a la cámara el paso de vecinos se calcula en frames alternos
        /// (ver <see cref="CrowdLocomotionSystem"/>). 0 = todos cada frame.
        /// </summary>
        public float FullRateDistance;
    }

    /// <summary>
    /// Dónde está la cámara este frame (singleton). Lo escribe <see cref="CrowdViewpointSystem"/> al empezar la
    /// simulación de la multitud para que los sistemas con Burst puedan ahorrar trabajo lejos de la vista.
    /// </summary>
    public struct CrowdViewpoint : IComponentData
    {
        public float3 Position;
        public bool Valid;
    }

    /// <summary>Superficie y límites del área transitable (singleton).</summary>
    public struct CrowdEnvironment : IComponentData
    {
        public BlobAssetReference<WalkableHeightField> HeightField;
        public float2 BoundsMin;
        public float2 BoundsMax;
    }

    /// <summary>
    /// El jugador como obstáculo móvil (singleton, opcional): los peatones lo esquivan y se
    /// apartan de él, cediéndole todo el paso. Lo actualiza el jugador cada frame mediante
    /// <see cref="CrowdCommands.SetPlayerObstacle"/>.
    /// </summary>
    public struct CrowdPlayerObstacle : IComponentData
    {
        public float2 Position;
        public float2 Velocity;
        public float Radius;
        public bool Active;
    }

    /// <summary>Ruta de flujo ya convertida a coordenadas de mundo.</summary>
    public struct CrowdRoute
    {
        public float2 OriginMin;
        public float2 OriginMax;
        public float2 DestinationMin;
        public float2 DestinationMax;
        public float Weight;

        // Pulsos: hacen que la ruta se active y desactive periódicamente (oleadas, semáforos...).
        public float PulsePeriod;
        public float PulseDuty;
        public float PulsePhase;
        public float PulseOffWeightFactor;
    }

    /// <summary>Conjunto inmutable de rutas, compartido por todos los jobs.</summary>
    public struct CrowdRouteSet
    {
        public BlobArray<CrowdRoute> Routes;
    }

    /// <summary>Rutas activas (singleton).</summary>
    public struct CrowdRoutes : IComponentData
    {
        public BlobAssetReference<CrowdRouteSet> Value;
    }

    /// <summary>
    /// Petición de (re)generar la población: el sistema de spawn destruye los agentes
    /// existentes, instancia <see cref="Count"/> copias del prototipo y elimina la petición.
    /// </summary>
    public struct CrowdSpawnRequest : IComponentData
    {
        public Entity Prototype;
        public int Count;
    }
}
