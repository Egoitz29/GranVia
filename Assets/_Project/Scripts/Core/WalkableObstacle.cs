using Unity.Mathematics;

namespace GranVia.Core
{
    /// <summary>
    /// Lo que ocupa una pieza fija en el suelo: un rectángulo girado con las esquinas redondeadas (un círculo, si no
    /// tiene lados). Un taxi o una marquesina hechos con varios círculos dejaban huecos entre medias, y quien acababa en
    /// uno iba de círculo en círculo sin salir nunca.
    /// </summary>
    public struct WalkableObstacle
    {
        /// <summary>Distancia al centro del círculo equivalente cuando el punto cae dentro de la pieza.</summary>
        private const float InnerStep = 0.1f;

        /// <summary>Centro (plano XZ).</summary>
        public float2 Center;

        /// <summary>Hacia dónde va su lado X (unitario, plano XZ).</summary>
        public float2 Axis;

        /// <summary>Medio lado, sin contar <see cref="Radius"/>. Cero = es un círculo.</summary>
        public float2 Half;

        /// <summary>Redondeo que rodea al rectángulo.</summary>
        public float Radius;

        /// <summary>Radio que cuenta para abrir las hileras de la gente (como la fuente). 0 = se rodea al llegar.</summary>
        public float Island;

        public static WalkableObstacle Circle(float2 center, float radius) => new WalkableObstacle
        {
            Center = center,
            Axis = new float2(1f, 0f),
            Radius = radius,
            Island = radius,
        };

        /// <summary>Rectángulo de medidas <paramref name="size"/> por fuera, con las esquinas redondeadas.</summary>
        public static WalkableObstacle Box(float2 center, float2 axis, float2 size, float rounding) => new WalkableObstacle
        {
            Center = center,
            Axis = axis,
            Half = math.max(0f, 0.5f * size - rounding),
            Radius = rounding,
        };

        /// <summary>Medias medidas del rectángulo sin girar que la encierra.</summary>
        public float2 Extents => new float2(
            math.abs(Axis.x) * Half.x + math.abs(Axis.y) * Half.y,
            math.abs(Axis.y) * Half.x + math.abs(Axis.x) * Half.y) + Radius;

        /// <summary>Metros hasta su borde (negativo = dentro) y por dónde se sale antes.</summary>
        public float Gap(float2 point, out float2 outward)
        {
            float2 across = new float2(-Axis.y, Axis.x);
            float2 offset = point - Center;
            var local = new float2(math.dot(offset, Axis), math.dot(offset, across));
            float2 side = math.select(new float2(-1f), new float2(1f), local >= 0f);
            float2 beyond = math.abs(local) - Half;
            float distance;
            float2 normal;
            if (math.any(beyond > 0f))
            {
                float2 out2 = math.max(beyond, 0f);
                distance = math.length(out2);
                normal = side * out2 / distance;
            }
            else
            {
                bool alongAxis = beyond.x > beyond.y;
                distance = alongAxis ? beyond.x : beyond.y;
                normal = alongAxis ? new float2(side.x, 0f) : new float2(0f, side.y);
            }

            outward = Axis * normal.x + across * normal.y;
            return distance - Radius;
        }

        /// <summary>El círculo que, visto desde <paramref name="point"/>, estorba lo mismo: x, z, radio.</summary>
        public float3 CircleFrom(float2 point)
        {
            float gap = Gap(point, out float2 outward);
            float toCenter = math.max(gap + Radius, InnerStep);
            return new float3(point - outward * toCenter, toCenter - gap);
        }
    }
}
