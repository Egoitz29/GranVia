using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>
    /// Las hileras por las que se anda en la calle cerrada: franjas de unos metros que serpentean a lo largo de la
    /// avenida, cada una en un sentido y mezcladas unas con otras. Es lo que hace sola la gente de verdad cuando hay
    /// mucha: cada cual sigue al que va hacia su lado. Desde cualquier sitio se ve gente ir y venir, y como nadie se
    /// queda de frente a una multitud, no se forman tapones.
    ///
    /// Una hilera se identifica por su carril: -1 = una fachada, 1 = la otra. Código puro, compatible con Burst.
    /// </summary>
    public readonly struct CrowdLanes
    {
        /// <summary>Distancia mínima a la fachada: deja sitio a los que miran los escaparates.</summary>
        public const float FacadeMargin = 2.2f;

        /// <summary>Radio (m) desde el que un obstáculo abre las hileras. Los más pequeños se rodean al llegar.</summary>
        private const float IslandRadius = 5f;

        /// <summary>Metros libres entre el borde de la isla y la primera hilera.</summary>
        private const float IslandMargin = 0.3f;

        /// <summary>A lo largo de la avenida, hasta dónde están abiertas del todo y dónde empiezan a abrirse (m desde su centro).</summary>
        private static readonly float2 IslandReach = new float2(4f, 30f);

        private readonly float3 _island;
        private readonly float _axis;
        private readonly float _halfWidth;
        private readonly float _halfCount;

        public CrowdLanes(float2 boundsMin, float2 boundsMax, float laneWidth, float3 largestObstacle)
        {
            _island = largestObstacle.z >= IslandRadius ? largestObstacle : float3.zero;
            _axis = 0.5f * (boundsMin.y + boundsMax.y);
            _halfWidth = math.max(1f, 0.5f * (boundsMax.y - boundsMin.y) - FacadeMargin);

            // Todas igual de anchas y en número par a cada lado del eje, para que cada hilera de ida tenga la suya de
            // vuelta: si en una punta entrara más gente de la que puede salir, se formaría un tapón que no para de crecer.
            _halfCount = 2f * math.max(1f, math.round(0.5f * _halfWidth / math.max(1f, laneWidth)));
        }

        /// <summary>Metros a lo ancho → parte del carril.</summary>
        public float ToLane(float meters) => meters / _halfWidth;

        /// <summary>Sentido en el que se anda por ese carril: 1 hacia +x, -1 hacia -x.</summary>
        public float Direction(float lane) => IsForward(Row(lane)) ? 1f : -1f;

        /// <summary>
        /// Por dónde vuelve, al llegar a una punta, quien va por ese carril: las hileras van por parejas (una de ida y
        /// otra de vuelta) y se vuelve por el sitio simétrico. <paramref name="outside"/>: 0 = va pegado a la de vuelta
        /// y gira el primero, 1 = va por fuera y gira el último. Así las vueltas quedan una dentro de otra y nadie se
        /// cruza.
        /// </summary>
        public float ReturnLane(float lane, out float outside)
        {
            int row = Row(lane);
            float edge = (IsForward(row) ? row + 1 : row) / _halfCount;
            outside = math.saturate(math.abs(lane - edge) * _halfCount);
            return math.clamp(2f * edge - lane, -1f, 1f);
        }

        private static bool IsForward(int row) => (row & 1) == 0;

        /// <summary>Número de hilera. Las de los bordes exactos cuentan como la última de cada lado.</summary>
        private int Row(float lane) => (int)math.clamp(math.floor(lane * _halfCount), -_halfCount, _halfCount - 1f);

        /// <summary>
        /// Dónde pasa ese carril (z) a esa altura de la avenida. <paramref name="from"/>: la z de quien lo sigue; junto a
        /// la fuente nadie cambia de lado, que sería atravesarla.
        /// </summary>
        public float ToWorld(float x, float lane, float from)
        {
            float2 bend = Bend(x);
            float z = _axis + _halfWidth * (lane + (bend.x + bend.y * lane) * (1f - lane * lane));
            float opening = Opening(x);
            if (opening <= 0f)
            {
                return z;
            }

            // Las hileras se abren como el agua ante una isla y todas se estrechan por igual hasta la fachada. Si solo
            // se apartaran las que chocan con ella, esa gente se apretaría contra el borde.
            float side = from < _island.y ? -1f : 1f;
            float room = RoomBeside(side);
            return _island.y + side * (opening + math.min(math.abs(z - _island.y), room) * (1f - opening / room));
        }

        /// <summary>Metros que se apartan las hileras del centro de la isla a esa altura de la avenida.</summary>
        private float Opening(float x)
        {
            return _island.z <= 0f ? 0f
                : (_island.z + IslandMargin) * (1f - math.smoothstep(IslandReach.x, IslandReach.y, math.abs(x - _island.x)));
        }

        /// <summary>Metros entre el centro de la isla y la última hilera de ese lado.</summary>
        private float RoomBeside(float side) => side > 0f ? _axis + _halfWidth - _island.y : _island.y - _axis + _halfWidth;

        /// <summary>En qué carril está esa posición (la inversa de <see cref="ToWorld"/>, por Newton).</summary>
        public float FromWorld(float2 position)
        {
            float opening = Opening(position.x);
            if (opening > 0f)
            {
                float side = position.y < _island.y ? -1f : 1f;
                float beyond = math.max(0f, math.abs(position.y - _island.y) - opening);
                position.y = _island.y + side * beyond / (1f - opening / RoomBeside(side));
            }

            float2 bend = Bend(position.x);
            float goal = math.clamp((position.y - _axis) / _halfWidth, -1f, 1f);
            float lane = goal;
            for (int i = 0; i < 4; i++)
            {
                float value = lane + (bend.x + bend.y * lane) * (1f - lane * lane);
                float slope = 1f - 2f * bend.x * lane + bend.y * (1f - 3f * lane * lane);
                lane = math.clamp(lane - (value - goal) / slope, -1f, 1f);
            }

            return lane;
        }

        /// <summary>
        /// Curvas de las hileras: unos metros a cada lado, cada vez menos hacia las fachadas. Suaves a propósito: con
        /// más curva, junto a las fachadas las hileras se estrecharían y la gente se apretaría.
        /// </summary>
        private static float2 Bend(float x) => new float2(
            0.07f * math.sin(0.037f * x) + 0.03f * math.sin(0.083f * x + 1.3f),
            0.1f * math.sin(0.052f * x + 2.1f));
    }
}
