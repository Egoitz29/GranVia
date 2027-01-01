using Unity.Entities;
using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>
    /// Muerte de un peatón. Es un componente activable: desactivado = vivo, activado = muriendo.
    /// Así las consultas pueden filtrar vivos o muertos sin coste y sin cambios estructurales.
    /// Un peatón que muere se detiene, cae al suelo y se apaga. Según la configuración se queda
    /// tumbado o se desvanece y se destruye. En ningún caso vuelve a aparecer en una ruta.
    /// </summary>
    public struct AgentDeath : IComponentData, IEnableableComponent
    {
        /// <summary>Segundos desde que murió.</summary>
        public float Elapsed;

        /// <summary>Visibilidad que tenía al morir (puede estar a medio desvanecer por haber llegado a su destino).</summary>
        public float StartFade;

        /// <summary>Orientación de pie en el momento de morir.</summary>
        public quaternion StartRotation;

        /// <summary>Eje horizontal sobre el que cae, pivotando sobre los pies.</summary>
        public float3 FallAxis;

        /// <summary>
        /// Cae rígido, sin ragdoll: estaba lejos de la cámara o no quedaban ragdolls libres a tiempo
        /// (ver <see cref="CrowdRagdollSystem"/>). También los cuerpos que han cedido el suyo.
        /// </summary>
        public bool Rigid;

        /// <summary>Altura de los pies al morir.</summary>
        public float StartHeight;

        /// <summary>Animación de muerte elegida al azar (si el modelo tiene varias).</summary>
        public int DeathClip;

        /// <summary>Fase del ciclo de andar (0..1), o del gesto que hacía, en el momento de morir. El ragdoll arranca desde esa pose.</summary>
        public float WalkPhase;

        /// <summary>
        /// Dónde ha quedado el cuerpo (plano XZ): centro y semieje de pies a cabeza. Lo escribe
        /// <see cref="CrowdRagdollSystem"/> cuando el ragdoll se para. Mientras no, se estima a partir
        /// del sitio donde murió y la dirección de caída.
        /// </summary>
        public bool HasBodyPlacement;
        public float2 BodyCenter;
        public float2 BodyHalfAxis;

        /// <summary>
        /// El cuerpo con ragdoll ya ha caído y casi no se mueve: aquí está su centro (para el charco de sangre).
        /// Lo escribe <see cref="CrowdRagdollSystem"/> una sola vez, algo antes de que se pare del todo.
        /// </summary>
        public bool HasLanded;
        public float3 LandedCenter;

        /// <summary>
        /// Lo partió la guadaña: <see cref="LandedCenter"/> es la mitad de abajo y esta, la de arriba. Cada una deja su
        /// propio charco, más pequeño.
        /// </summary>
        public bool LandedSplit;
        public float3 LandedUpperCenter;

        /// <summary>
        /// 0 = lo mató el jugador (o la depuración), 1 = cayó por la marca de otro muerto.
        /// </summary>
        public byte ContagionGeneration;

        /// <summary>
        /// Al morir marca a los de al lado: solo lo que mata la magia. Quien cae por la marca nunca infecta, así que el
        /// contagio da un solo salto y no hay cadenas sin fin.
        /// </summary>
        public bool Infects;

        /// <summary>Ya ha intentado marcar a los que tenía cerca (cada muerto contagia una sola vez).</summary>
        public bool ContagionSpread;

        /// <summary>Segundos desde la muerte, para la sangre (ver <see cref="CrowdBloodEventSystem"/>).</summary>
        public float BloodTimer;

        /// <summary>0 = nada aún, 1 = ya salpicó, 2 = ya dejó su mancha.</summary>
        public byte BloodStage;

        /// <summary>Muere sin sangre (lo tocó el dedo o el aura de la Muerte, lo segó el charco de la Sombra o cayó por la marca del contagio): ni salpicadura ni mancha.</summary>
        public bool Bloodless;

        /// <summary>La salpicadura al morir la pone el arma, en la herida (el cuchillo): no la del centro del cuerpo.</summary>
        public bool OwnSplash;

        /// <summary>Se lo lleva un agujero negro (ver <see cref="CrowdHole"/>): cae como ragdoll también lejos de la cámara.</summary>
        public bool Swallowed;

        /// <summary>Ya ha asustado a los que lo han visto caer (ver <see cref="AgentFearSystem"/>).</summary>
        public bool FearSpread;

        /// <summary>Lo mató un golpe con fuerza (bala, tajo, explosión): el cuerpo sale hacia donde lo empujan.</summary>
        public bool HasImpact;

        /// <summary>Velocidad (m/s) que el golpe da a la parte del cuerpo donde acierta.</summary>
        public float3 ImpactVelocity;

        /// <summary>Punto del mundo donde le dio.</summary>
        public float3 ImpactPoint;

        /// <summary>
        /// Lo cortó la guadaña: normal (unitaria, en el mundo) del plano del tajo, que pasa por <see cref="ImpactPoint"/>.
        /// Cero = no es un corte. La tinta se abre desde esa línea en vez de desde un punto (ver <see cref="AgentCut"/>).
        /// </summary>
        public float3 CutNormal;

        /// <summary>
        /// Lo partió la guadaña. Tiene que caer como ragdoll partido, nunca con la animación de muerte horneada
        /// (ver <see cref="CrowdRagdollSystem"/>).
        /// </summary>
        public readonly bool IsCut => HasImpact && math.lengthsq(CutNormal) > 0.5f;

        /// <summary>
        /// Lo reventó una granada de cerca: el muñeco se suelta por todas sus articulaciones y sale en trozos. Como el
        /// cortado, siempre cae como ragdoll (ver <see cref="CrowdKillCommand.GibRadius"/>).
        /// </summary>
        public bool Gibbed;

        /// <summary>
        /// Lo cortó el disco de tinta en <see cref="ImpactPoint"/>: pierde el miembro que pasaba por ahí (o se parte en dos
        /// si era el tronco). Como el cortado, siempre cae como ragdoll.
        /// </summary>
        public bool Severed;

        /// <summary>
        /// Lo partió la motosierra de arriba abajo: cae en dos muñecos, la mitad izquierda y la derecha (ver
        /// <see cref="GranVia.Crowd.CrowdRagdoll.Halve"/>). Va con <see cref="CutNormal"/> (la raya de la tinta), así que
        /// también es <see cref="IsCut"/>.
        /// </summary>
        public bool Halved;

        /// <summary>Tiene que caer como ragdoll roto (partido, en trozos o sin un miembro), nunca con la animación horneada.</summary>
        public readonly bool IsBroken => IsCut || Gibbed || Severed;

        /// <summary>
        /// Lo mató una bala: muerte de una en una, apuntada, que siempre tiene que caer como ragdoll, a cualquier distancia:
        /// tiene prioridad y espera hasta medio segundo a tenerlo antes de caer con la animación horneada
        /// (ver <see cref="CrowdRagdollSystem"/>).
        /// </summary>
        public bool Shot;

        /// <summary>
        /// Lo mató la onda de una bala maldita, no la bala: también es <see cref="Shot"/>. De cerca siempre tiene ragdoll; lejos, solo si no hay
        /// ya demasiados cuerpos con física a la vez (si no, cae en el acto con la animación horneada)
        /// (ver <see cref="CrowdRagdollSystem.RagdollDistance"/>).
        /// </summary>
        public bool Blasted;
    }

    /// <summary>
    /// Susto (disparos, explosiones): los vivos a menos de <see cref="Radius"/> de <see cref="Center"/> huyen.
    /// Se encola en el singleton de estado y lo consume <see cref="AgentFearSystem"/>.
    /// </summary>
    [InternalBufferCapacity(4)]
    public struct CrowdScare : IBufferElementData
    {
        public float2 Center;
        public float Radius;

        /// <summary>Qué hace: huir (lo normal), ir hacia el centro o ponerse a bailar (ver <see cref="CrowdScareKind"/>).</summary>
        public CrowdScareKind Kind;

        /// <summary>Solo para <see cref="CrowdScareKind.Dance"/>: segundos que bailan.</summary>
        public float Duration;
    }

    /// <summary>Tipos de <see cref="CrowdScare"/>.</summary>
    public enum CrowdScareKind : byte
    {
        /// <summary>Huyen del centro.</summary>
        Flee = 0,

        /// <summary>Corren hacia el centro, girando a su alrededor (el imán de almas del laboratorio).</summary>
        Pull = 1,

        /// <summary>Se paran y bailan, sin miedo a nada, durante <see cref="CrowdScare.Duration"/> segundos.</summary>
        Dance = 2,
    }

    /// <summary>
    /// Miedo de un peatón (T13). 0 = tranquilo, 1 = huye corriendo. Baja solo con el tiempo. Con el miedo apagado
    /// (FearEnabled) solo lo sube el imán, así que quien lo lee no tiene que mirar ese ajuste.
    /// Lo sube <see cref="AgentFearSystem"/> y lo usa <see cref="CrowdLocomotionSystem"/>.
    /// </summary>
    public struct AgentFear : IComponentData
    {
        public float Value;

        /// <summary>Hacia dónde huye (unitario, plano XZ).</summary>
        public float2 Away;

        /// <summary>Segundos que le quedan bailando (ver <see cref="CrowdScareKind.Dance"/>). Mientras, ni anda ni se asusta.</summary>
        public float Dance;
    }

    /// <summary>Algo de sangre que dibujar: salpicadura al morir o mancha bajo el cuerpo.</summary>
    public struct CrowdBloodEvent
    {
        /// <summary>El peatón muerto, para seguir a su cuerpo (p. ej. su ragdoll si lo empujan).</summary>
        public Entity Agent;

        public float3 Position;
        public float Scale;

        /// <summary>true = mancha en el suelo; false = salpicadura (a la altura del pecho).</summary>
        public bool IsStain;

        /// <summary>Eslabón de contagio de la muerte (0 = la causó el jugador directamente).</summary>
        public byte Generation;

        /// <summary>
        /// Muerte sin sangre (<see cref="AgentDeath.Bloodless"/>): el aviso sale igual (para las almas y
        /// los contadores), pero no hay que dibujar salpicadura.
        /// </summary>
        public bool Bloodless;

        /// <summary>Lo ha matado la mano o la magia (contagio incluido), no un arma: para el sonido.</summary>
        public bool Magic;

        /// <summary>La salpicadura ya la pone el arma en la herida (<see cref="AgentDeath.OwnSplash"/>).</summary>
        public bool OwnSplash;
    }

    /// <summary>
    /// Intocable: nada de la Muerte le afecta (toque, cortes, disparos, explosiones, contagio). Ni siquiera cuenta como
    /// habitante: no entra en la población, así que la partida se acaba sin él. En el juego solo lo llevan el político de
    /// <see cref="CrowdLookRecipes.Politician"/> y el líder de <see cref="CrowdLookRecipes.Leader"/>, desde que nacen: el magnate de
    /// <see cref="CrowdLookRecipes.Special"/> conserva su aspecto, pero es un peatón más.
    /// </summary>
    public struct AgentUntouchable : IComponentData
    {
    }

    /// <summary>
    /// Solo una marca para encontrarlo: la lleva el personaje especial de <see cref="CrowdLookRecipes.Special"/>
    /// (la pone <see cref="CrowdSpawnSystem"/>). No le protege de nada; la usa la tecla I de depuración.
    /// </summary>
    public struct AgentSpecial : IComponentData
    {
    }

    /// <summary>
    /// Marca de la muerte (contagio, T7). Activable: desactivada = sano. Solo se usa si el contagio tarda
    /// (<see cref="CrowdContagionSettings.Delay"/>): el marcado se vuelve gris, sigue andando y, cuando se le acaba
    /// <see cref="TimeLeft"/>, cae muerto, sin contagiar a nadie más.
    /// </summary>
    public struct AgentMark : IComponentData, IEnableableComponent
    {
        /// <summary>Segundos que le quedan antes de caer.</summary>
        public float TimeLeft;
    }

    /// <summary>
    /// Parámetros del contagio (singleton). Salen de <see cref="CrowdSimulationConfig"/>; las mejoras
    /// del contagio (T8) los cambiarán en partida.
    /// </summary>
    public struct CrowdContagionSettings : IComponentData
    {
        /// <summary>Probabilidad (0..1) de que un muerto marque a cada vivo que tiene a menos de <see cref="Radius"/>.</summary>
        public float Chance;

        /// <summary>Distancia (m) a la que un muerto puede marcar.</summary>
        public float Radius;

        /// <summary>Segundos (mínimo, máximo) que tarda en caer un infectado. Cero: en el mismo instante.</summary>
        public float2 Delay;

        /// <summary>Factor sobre <see cref="Delay"/> (lo bajan las mejoras para que caigan antes).</summary>
        public float DelayScale;

        /// <summary>Color (lineal) de los marcados.</summary>
        public float4 MarkedTint;
    }

    /// <summary>
    /// Valores del contagio que vienen de las mejoras (T8), en el mismo singleton. Si está, manda sobre
    /// los de <see cref="CrowdContagionSettings"/> (salvo el rango de tiempo y el color, que se escalan
    /// o se quedan). Va aparte para que editar la configuración en el Inspector no borre lo comprado.
    /// </summary>
    public struct CrowdContagionUpgrades : IComponentData
    {
        public float Chance;
        public float Radius;
        public float DelayScale;
    }

    /// <summary>
    /// Muerto con la malla VAT ya en el suelo, quieto y gris del todo: nada suyo va a cambiar. Lo pone
    /// <see cref="AgentDeathSystem"/> una vez y, al cambiar de arquetipo, estos cuerpos pasan a chunks propios que ningún
    /// sistema vuelve a escribir: con miles de muertos se notaba en los FPS. Siguen siendo bultos que se pisan (ver
    /// <see cref="CrowdNeighborSystem"/>).
    /// </summary>
    public struct AgentSettled : IComponentData
    {
    }

    /// <summary>
    /// Inerte pero vivo: lo lleva un agujero negro (ver <see cref="CrowdHole"/>). Tiene ya <see cref="AgentDeath"/> activado, para que se pare
    /// y sea un ragdoll, pero cuenta como vivo y su muerte (almas, sangre, tinta, miedo) no ocurre hasta que esto se desactiva: al
    /// reventar el agujero (<see cref="CrowdRagdollSystem"/>) o si se queda sin ragdoll (<see cref="AgentDeathSystem"/>). Activable:
    /// desactivada = lo normal.
    /// </summary>
    public struct AgentLimp : IComponentData, IEnableableComponent
    {
    }

    /// <summary>
    /// El muerto lo representa un ragdoll físico (GameObject con huesos) en vez de la malla VAT,
    /// que queda oculta. <see cref="AgentDeathSystem"/> no lo toca mientras tenga este componente.
    /// Lo pone y lo quita <see cref="CrowdRagdollSystem"/>.
    /// </summary>
    public struct AgentRagdolled : IComponentData
    {
        /// <summary>Índice del ragdoll en el pool.</summary>
        public int Slot;
    }

    /// <summary>
    /// Singleton: todas las muertes son con ragdoll. <see cref="AgentDeathSystem"/> solo prepara a
    /// los muertos (dirección de caída, pose) y no reproduce la animación de muerte VAT ni los tumba.
    /// Lo crea <see cref="CrowdRagdollSystem"/> cuando hay prefab de ragdoll.
    /// </summary>
    public struct CrowdRagdollMode : IComponentData
    {
    }

    /// <summary>
    /// Color del peatón, subido a la GPU como <c>_BaseColor</c> (en espacio lineal).
    /// Permite oscurecer a los muertos y, más adelante, teñir a los marcados por el contagio.
    /// </summary>
    public struct AgentTint : IComponentData
    {
        public float4 Value;
    }

    /// <summary>
    /// Tinta de la Muerte: en toda muerte, desde donde tocó el dedo o pegó el golpe, se abre una mancha de tinta con filo violeta (como el
    /// charco de la Sombra) que cubre el cuerpo y, por detrás, se seca al gris de los muertos. Se sube a la
    /// GPU como <c>_Grey</c>: xyz = punto en el mundo, w = radio (m); 0 = sin toque. Mientras crece, el resto
    /// del cuerpo conserva su color.
    /// </summary>
    public struct AgentGrey : IComponentData
    {
        /// <summary>Metros por segundo que crece la mancha al final; al principio va <see cref="Burst"/> veces más rápido.</summary>
        public const float Speed = 0.3f; // Antes 1,2: cuatro veces más lenta.

        /// <summary>Arranque: la mancha sale disparada del dedo y frena al cubrir el cuerpo.</summary>
        public const float Burst = 2.6f;

        /// <summary>Radio (m) con el que ya cubre a cualquiera, tumbado o de pie. El shader lo repite.</summary>
        public const float MaxRadius = 1.9f;

        /// <summary>
        /// Segundos que tarda, con todo ya cubierto, en pasar del gris claro de la tinta al más oscuro de los muertos
        /// (<see cref="CrowdSimulationSettings.DeadTint"/>). Antes era un salto de golpe. La mancha sigue creciendo ese
        /// rato más allá de <see cref="MaxRadius"/>, hasta <see cref="SettleRadius"/>: el cuerpo ya lleva el gris del
        /// todo y el shader va soltando la tinta. El shader repite estos números.
        /// </summary>
        public const float SettleDuration = 0.8f;

        /// <summary>Radio con el que acaba el fundido (ver <see cref="SettleDuration"/>); a partir de ahí, gris definitivo.</summary>
        public const float SettleRadius = MaxRadius + Speed * SettleDuration;

        /// <summary>Cuánto del fundido final lleva este radio (0 al cubrirle entero, 1 al acabar), suavizado.</summary>
        public static float Settle(float radius)
        {
            float t = Unity.Mathematics.math.saturate((radius - MaxRadius) / (SettleRadius - MaxRadius));
            return t * t * (3f - 2f * t);
        }

        /// <summary>El radio <paramref name="deltaTime"/> segundos después: rápido al principio, frenando.</summary>
        public static float Grow(float radius, float deltaTime)
        {
            float left = 1f - Unity.Mathematics.math.saturate(radius / MaxRadius);
            return radius + Speed * (1f + (Burst - 1f) * left * left) * deltaTime;
        }

        public float4 Value;
    }

    /// <summary>
    /// Tajo de la guadaña: con él la tinta de <see cref="AgentGrey"/> no sale de un punto sino de una línea recta que
    /// cruza el cuerpo (el plano del barrido, que pasa por el punto de <see cref="AgentGrey"/>). Primero se ve el corte,
    /// un filo violeta limpio; luego la tinta se abre hacia los dos lados. Se sube a la GPU como <c>_Cut</c>:
    /// xyz = normal del plano en el mundo, w = 1 si es un corte; 0 = tinta normal, desde un punto.
    /// Con w = <see cref="TouchMode"/> (el dedo de la Muerte) no hay mancha: todo el cuerpo pasa a la vez al gris y
    /// acaba con un pulso violeta; el radio de <see cref="AgentGrey"/> solo marca el tiempo.
    /// </summary>
    public struct AgentCut : IComponentData
    {
        /// <summary>Valor de w para el toque del dedo. El shader lo repite.</summary>
        public const float TouchMode = 2f;

        public static readonly float4 Touch = new float4(0f, 0f, 0f, TouchMode);

        /// <summary>
        /// Si el dedo hace el gris de golpe con pulso violeta (true) o la mancha que crece desde el dedo, como las demás
        /// muertes (false). De momento se queda la mancha.
        /// </summary>
        public static bool TouchFade = false;

        public float4 Value;
    }

    /// <summary>Recuento de población (singleton). Lo mantienen los sistemas de spawn y de muerte.</summary>
    public struct CrowdPopulation : IComponentData
    {
        /// <summary>Peatones creados en la última generación de población.</summary>
        public int Spawned;

        /// <summary>Peatones vivos (sin contar a los que están muriendo).</summary>
        public int Alive;

        /// <summary>Muertos desde la última generación de población.</summary>
        public int Dead => Spawned - Alive;
    }

    /// <summary>Tipo de orden de muerte.</summary>
    public enum CrowdKillMode : byte
    {
        /// <summary>Mata aproximadamente <see cref="CrowdKillCommand.Count"/> vivos al azar en toda la calle.</summary>
        Random = 0,

        /// <summary>Mata a todos los vivos dentro de un círculo.</summary>
        Area = 1,

        /// <summary>Mata a los vivos de un sector circular: el barrido de la guadaña.</summary>
        Arc = 2,
    }

    /// <summary>
    /// Orden de matar peatones, encolada desde el juego (jugador, depuración...) en un buffer del
    /// singleton de estado. El sistema de muerte la consume en el siguiente frame.
    /// </summary>
    [InternalBufferCapacity(4)]
    public struct CrowdKillCommand : IBufferElementData
    {
        public CrowdKillMode Mode;

        /// <summary>
        /// Al azar: cuántos mueren, en media. En área y en sector: tope de muertos, los más cercanos y centrados
        /// (ver <see cref="Score"/>); 0 = sin tope, todos los que estén dentro.
        /// </summary>
        public int Count;
        public float2 Center;
        public float Radius;

        /// <summary>Hacia dónde mira el sector (unitario) y coseno de su semiángulo. Solo <see cref="CrowdKillMode.Arc"/>.</summary>
        public float2 Direction;
        public float MinCos;

        /// <summary>
        /// Fuerza del golpe (m/s). 0 = caen sin más. En área empuja hacia fuera desde el centro (menos cuanto
        /// más lejos); en sector, empuja en <see cref="Sweep"/>.
        /// </summary>
        public float Impulse;

        /// <summary>Parte de la fuerza que va hacia arriba.</summary>
        public float Lift;

        /// <summary>Dirección (unitaria, plano XZ) en la que el tajo arrastra los cuerpos.</summary>
        public float2 Sweep;

        /// <summary>Altura (m) del golpe en el mundo, para saber en qué parte del cuerpo da.</summary>
        public float Height;

        /// <summary>Solo área: los que están a menos de estos metros del centro salen en trozos (ver <see cref="AgentDeath.Gibbed"/>).</summary>
        public float GibRadius;

        /// <summary>
        /// Solo tajo: normal del plano del barrido (unitaria; cero = sin corte). A cada uno se le inclina un poco
        /// distinto para que no queden todos cortados por la misma raya (ver <see cref="AgentDeath.CutNormal"/>).
        /// </summary>
        public float3 CutNormal;

        /// <summary>
        /// Solo tajo: el plano por el que pasa la hoja (un punto suyo y su normal; normal cero = no se sabe). A cada uno
        /// se le corta donde ese plano cruza su cuerpo (ver <see cref="AgentDeath.ImpactPoint"/>): apuntando al cuello
        /// salta la cabeza, al pecho se parte por la cintura y a las rodillas pierde las piernas. Sin plano, a
        /// <see cref="Height"/> con algo de variación.
        /// </summary>
        public float3 BladePoint;
        public float3 BladeNormal;

        /// <summary>Los que mata esta orden mueren sin sangre (ver <see cref="AgentDeath.Bloodless"/>).</summary>
        public bool Bloodless;

        /// <summary>Los que mata esta orden marcan a los de al lado (ver <see cref="AgentDeath.Infects"/>).</summary>
        public bool Infects;

        /// <summary>
        /// Los que mata esta orden cuentan como muertos de bala (<see cref="AgentDeath.Shot"/>): la onda de una bala
        /// maldita (también <see cref="AgentDeath.Blasted"/>). Tienen prioridad para el ragdoll mientras no haya demasiados.
        /// </summary>
        public bool Shot;

        /// <summary>A los que mata esta orden se los lleva un agujero negro (ver <see cref="AgentDeath.Swallowed"/>).</summary>
        public bool Swallowed;

        /// <summary>A menos de estos metros de la Muerte, un tajo alcanza aunque quede algo de lado.</summary>
        private const float ArcTouching = 0.7f;

        /// <summary>
        /// Si alcanza a quien está en <paramref name="position"/> (área o sector) y, en <paramref name="score"/>, cómo de
        /// a mano le queda: menos es antes. Con tope (<see cref="Count"/>) mueren los de menor valor.
        /// </summary>
        public bool Reaches(float2 position, out float score)
        {
            float2 offset = position - Center;
            float distance = math.length(offset);
            score = distance;
            if (distance > Radius)
            {
                return false;
            }

            if (Mode != CrowdKillMode.Arc || distance < ArcTouching)
            {
                return true;
            }

            float cos = math.dot(offset / distance, Direction);
            score = Score(distance, cos);
            return cos >= MinCos;
        }

        /// <summary>La distancia, alargada para el que queda de lado: a 60° del centro del tajo cuenta como la mitad más lejos.</summary>
        public static float Score(float distance, float cos)
        {
            return distance < ArcTouching ? distance : distance * (2f - cos);
        }
    }
}
