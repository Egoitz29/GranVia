using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>
    /// Modelo de comportamiento peatonal como funciones puras (sin estado), compatibles con Burst
    /// y fáciles de testear o sustituir. Todas devuelven aceleraciones en el plano XZ (m/s²).
    ///
    /// Combina tres ideas clásicas de simulación de multitudes:
    ///  - Fuerza hacia el objetivo con tiempo de relajación (Helbing, "social force").
    ///  - Evitación anticipativa por tiempo-a-colisión (Karamouzas, Skinner y Guy, 2014,
    ///    "Universal Power Law Governing Pedestrian Interactions").
    ///  - Separación suave + corrección posicional de contactos para que nunca se atraviesen.
    /// </summary>
    public static class CrowdSteering
    {
        /// <summary>Exponente de la ley de potencia de tiempo-a-colisión (valor del artículo original).</summary>
        private const float PowerLawExponent = 2f;

        /// <summary>Tiempo mínimo considerado para evitar singularidades cuando la colisión es inminente.</summary>
        private const float MinCollisionTime = 0.05f;

        private const float Epsilon = 1e-5f;

        /// <summary>Acelera la velocidad actual hacia la deseada en <paramref name="relaxationTime"/> segundos.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 GoalForce(float2 desiredVelocity, float2 currentVelocity, float relaxationTime)
        {
            return (desiredVelocity - currentVelocity) / relaxationTime;
        }

        /// <summary>
        /// Fuerza anticipativa: estima cuándo chocarían dos agentes si mantuvieran su velocidad
        /// y se repelen con una intensidad que crece al acercarse ese instante.
        /// </summary>
        /// <param name="offset">Posición del vecino menos la propia.</param>
        /// <param name="relativeVelocity">Velocidad propia menos la del vecino.</param>
        /// <param name="combinedRadius">Suma de radios.</param>
        /// <param name="timeToCollision">Tiempo estimado hasta el contacto, o infinito si no hay colisión prevista.</param>
        public static float2 AnticipatoryForce(
            float2 offset, float2 relativeVelocity, float combinedRadius, in CrowdSimulationSettings settings,
            out float timeToCollision)
        {
            timeToCollision = float.PositiveInfinity;

            float c = math.lengthsq(offset) - combinedRadius * combinedRadius;
            if (c <= 0f)
            {
                return float2.zero; // Ya en contacto: lo resuelven la separación y la corrección.
            }

            float a = math.lengthsq(relativeVelocity);
            if (a < Epsilon)
            {
                return float2.zero; // Se mueven igual: nunca chocarán.
            }

            float b = math.dot(offset, relativeVelocity);
            float discriminant = b * b - a * c;
            if (discriminant <= 0f)
            {
                return float2.zero; // Sus trayectorias no se cruzan.
            }

            float sqrtDiscriminant = math.sqrt(discriminant);
            float t = (b - sqrtDiscriminant) / a;
            if (t <= 0f || t > settings.AvoidanceMaxTime)
            {
                return float2.zero;
            }

            timeToCollision = t;
            t = math.max(t, MinCollisionTime);

            float t0 = settings.AvoidanceTimeHorizon;
            float magnitude = settings.AvoidanceStrength * math.exp(-t / t0)
                              / (a * t * t) // t^PowerLawExponent: con exponente 2 sale más barato multiplicar que pow.
                              * (PowerLawExponent / t + 1f / t0);
            float2 direction = relativeVelocity - (b * relativeVelocity - a * offset) / sqrtDiscriminant;
            float2 force = -magnitude * direction;

            return ClampLength(force, settings.MaxAvoidanceForce);
        }

        /// <summary>
        /// Convención social de apartarse hacia un lado (la derecha) cuando alguien viene de frente.
        /// Rompe la simetría de los encuentros frontales y hace emerger carriles de flujo.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 SidePassingForce(
            float2 ownHeading, float2 otherVelocity, float timeToCollision, in CrowdSimulationSettings settings)
        {
            if (settings.SidePassingBias <= 0f || math.isinf(timeToCollision))
            {
                return float2.zero;
            }

            float2 otherHeading = math.normalizesafe(otherVelocity);
            bool isHeadOn = math.dot(ownHeading, otherHeading) < -settings.HeadOnCosine;
            if (!isHeadOn)
            {
                return float2.zero;
            }

            return RightOf(ownHeading) * (settings.SidePassingBias * math.exp(-timeToCollision / settings.AvoidanceTimeHorizon));
        }

        /// <summary>Repulsión elástica cuando un vecino invade el espacio personal.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 SeparationForce(
            float2 awayFromNeighbor, float distance, float combinedRadius, in CrowdSimulationSettings settings)
        {
            float comfortDistance = combinedRadius + settings.PersonalSpace;
            if (distance >= comfortDistance)
            {
                return float2.zero;
            }

            float penetration = (comfortDistance - distance) / math.max(settings.PersonalSpace, Epsilon);
            return awayFromNeighbor * (settings.SeparationStrength * math.min(penetration, 2f));
        }

        /// <summary>
        /// Desplazamiento (no fuerza) para deshacer el solapamiento físico. Cada agente corrige
        /// la mitad, de forma simétrica, como en un paso de Position Based Dynamics.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 ContactCorrection(float2 awayFromNeighbor, float distance, float combinedRadius)
        {
            float overlap = combinedRadius - distance;
            return overlap > 0f ? awayFromNeighbor * (0.5f * overlap) : float2.zero;
        }

        /// <summary>Empuje suave desde los bordes del área rectangular transitable.</summary>
        public static float2 BoundaryForce(
            float2 position, float radius, float2 boundsMin, float2 boundsMax, in CrowdSimulationSettings settings)
        {
            float range = settings.WallInfluenceDistance;
            float2 distanceToMin = position - boundsMin - radius;
            float2 distanceToMax = boundsMax - position - radius;

            float2 push = math.saturate(1f - distanceToMin / range) - math.saturate(1f - distanceToMax / range);
            return push * settings.WallStrength;
        }

        /// <summary>Dirección de separación estable para dos agentes en la misma posición exacta.</summary>
        public static float2 DeterministicDirection(int slot, int otherSlot)
        {
            float angle = (slot < otherSlot ? 0f : math.PI) + (slot ^ otherSlot) * 0.618034f;
            math.sincos(angle, out float sin, out float cos);
            return new float2(cos, sin);
        }

        /// <summary>Vector perpendicular a la derecha de una dirección en el plano XZ (Unity: +Z adelante, +X derecha).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 RightOf(float2 direction) => new float2(direction.y, -direction.x);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 Rotate(float2 direction, float angle)
        {
            math.sincos(angle, out float sin, out float cos);
            return new float2(direction.x * cos - direction.y * sin, direction.x * sin + direction.y * cos);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float2 ClampLength(float2 vector, float maxLength)
        {
            float lengthSquared = math.lengthsq(vector);
            return lengthSquared > maxLength * maxLength
                ? vector * (maxLength * math.rsqrt(lengthSquared))
                : vector;
        }
    }
}
