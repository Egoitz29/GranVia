using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números de la animación de un arma de fuego (pistola, metralleta): cómo se lleva, la corredera
    /// y la recarga. Uno por arma en Resources/Arsenal/&lt;Arma&gt;/&lt;Arma&gt;Motion.asset; se pueden
    /// cambiar con el juego en marcha y se quedan guardados. Lo usa <see cref="GunRig"/>.
    /// Posiciones en metros respecto a la cámara de brazos (x derecha, y arriba, z delante); giros en grados.
    /// </summary>
    [CreateAssetMenu(fileName = "GunMotion", menuName = "Gran Vía/Arsenal/Movimiento de arma de fuego")]
    public sealed class GunMotion : ScriptableObject
    {
        [Header("En la mano")]
        [Tooltip("Dónde va la empuñadura.")]
        public Vector3 holdPosition = new Vector3(0.15f, -0.165f, 0.45f);

        [Tooltip("Giro del arma en reposo.")]
        public Vector3 holdRotation = new Vector3(-1f, -5f, 2f);

        [Header("Disparo")]
        [Tooltip("La pieza que va atrás al disparar: <Arma>_<esto> (Slide, Bolt...).")]
        public string slidePart = "Slide";

        [Tooltip("Cuánto va atrás.")]
        public float slideTravel = 0.034f;

        [Tooltip("Lo rápido que vuelve (recorridos por segundo).")]
        public float slideReturn = 15f;

        [Tooltip("Se queda atrás con el cargador vacío.")]
        public bool slideLocksWhenEmpty = true;

        [Header("Retroceso (por disparo; lo multiplica la fuerza del arma)")]
        [Tooltip("Cuánto va el arma hacia atrás (metros).")]
        public float recoilBack = 0.032f;

        [Tooltip("Cuánto se levanta la boca (grados).")]
        public float recoilUp = 5.5f;

        [Tooltip("Cuánto se tuerce hacia un lado al azar (grados).")]
        public float recoilRoll = 1.5f;

        [Tooltip("Cuánto se va de lado al azar (grados).")]
        public float recoilYaw = 0.8f;

        [Tooltip("Lo duro del muelle que lo devuelve: más, vuelve antes.")]
        public float recoilStiffness = 190f;

        [Tooltip("Freno del muelle: 1 vuelve sin pasarse; menos, se pasa un poco y rebota.")]
        [Range(0.2f, 1.2f)] public float recoilDamping = 0.6f;

        [Header("Gatillo, dedo y martillo (vacío si no tiene; giros en grados)")]
        public string triggerPart = "";

        [Tooltip("El dedo que aprieta el gatillo: <Arma>_<esto> (HandR_Index).")]
        public string fingerPart = "";

        public float triggerAngle = 22f;

        public float fingerAngle = 13f;

        [Tooltip("El dedo gira en su propio eje x (el de su nudillo, si se exportó así desde rig_flat_gun_hands.py) en vez de en el del arma.")]
        public bool fingerBends;

        [Tooltip("Lo que tarda en apretar, lo que lo aguanta y lo que tarda en soltar (segundos).")]
        public Vector3 triggerTimes = new Vector3(0.045f, 0.03f, 0.16f);

        public string hammerPart = "";

        [Tooltip("Cuánto cae hacia delante al disparar.")]
        public float hammerAngle = 28f;

        [Tooltip("Lo que tarda en caer y lo que tarda en volver a quedarse amartillado (segundos).")]
        public Vector2 hammerTimes = new Vector2(0.05f, 0.32f);

        [Header("Recarga por código: sin FBX animado ni toma <Arma>Reload (tiempos: fracción de la recarga, 0..1)")]
        [Tooltip("Cuánto se acerca el arma mientras se recarga.")]
        public Vector3 reloadOffset = new Vector3(-0.02f, 0.045f, -0.02f);

        [Tooltip("Cuánto se ladea el arma mientras se recarga.")]
        public Vector3 reloadTilt = new Vector3(-16f, 10f, 30f);

        [Tooltip("Cuándo termina de ladearse.")]
        [Range(0f, 1f)] public float tiltInEnd = 0.16f;

        [Tooltip("Cuándo empieza a volver a su sitio.")]
        [Range(0f, 1f)] public float tiltOutStart = 0.8f;

        [Tooltip("La pieza del cargador: <Arma>_<esto>.")]
        public string magazinePart = "Mag";

        [Tooltip("Hasta dónde cae el cargador al sacarlo.")]
        public Vector3 magazineDrop = new Vector3(0f, -0.3f, -0.07f);

        [Tooltip("Cuándo empieza a salir el cargador (y suena).")]
        [Range(0f, 1f)] public float magazineOutStart = 0.14f;

        [Min(0.01f)] public float magazineOutDuration = 0.16f;

        [Tooltip("Cuándo empieza a entrar el nuevo.")]
        [Range(0f, 1f)] public float magazineBackStart = 0.5f;

        [Min(0.01f)] public float magazineBackDuration = 0.16f;

        [Tooltip("Cuándo encaja el nuevo (suena y da un golpe).")]
        [Range(0f, 1f)] public float magazineInAt = 0.62f;

        [Tooltip("Golpe hacia arriba al encajar (grados); con la toma <Arma>Reload, en la palmada.")]
        public float magazineInKick = 3f;

        [Header("Recarga por código: sacudidas (muelles: velocidades en m/s y grados/s)")]
        [Tooltip("Lo duro del muelle de las sacudidas: más, se asientan antes.")]
        public float joltStiffness = 230f;

        [Tooltip("Freno del muelle de las sacudidas: menos, rebota más.")]
        [Range(0.1f, 1.2f)] public float joltDamping = 0.42f;

        [Tooltip("Justo antes de sacar el cargador la mano tira de él: el arma baja un poco (metros) y se tuerce (grados).")]
        public Vector3 magazineYankPosition = new Vector3(0f, -0.016f, 0.004f);

        public Vector3 magazineYankRotation = new Vector3(5f, 0f, -4f);

        [Tooltip("Cuánto antes de sacarlo empieza a tirar (fracción de la recarga).")]
        [Range(0f, 0.3f)] public float magazineYankLead = 0.08f;

        [Tooltip("Al soltarse el cargador el arma, más ligera, salta: velocidad de golpe.")]
        public Vector3 magazineOutJoltPosition = new Vector3(0.05f, 0.32f, 0.05f);

        public Vector3 magazineOutJoltRotation = new Vector3(-70f, 25f, 90f);

        [Tooltip("Antes de encajar el nuevo, el arma baja a buscarlo.")]
        public Vector3 magazineMeetPosition = new Vector3(0f, -0.018f, 0.006f);

        public Vector3 magazineMeetRotation = new Vector3(6f, -3f, 6f);

        [Tooltip("El golpe al encajarlo (además de Magazine In Kick).")]
        public Vector3 magazineInJoltPosition = new Vector3(-0.04f, 0.42f, -0.12f);

        public Vector3 magazineInJoltRotation = new Vector3(-110f, -30f, -120f);

        [Tooltip("La mano de apoyo da un manotazo hacia arriba al encajarlo.")]
        public Vector3 handMagazineInJolt = new Vector3(0f, 0.55f, 0.08f);

        [Tooltip("Al volver a su sitio al final de la recarga, un último vaivén.")]
        public Vector3 reloadEndJoltRotation = new Vector3(25f, 0f, -45f);

        [Header("Sacarla por código, tirando de la palanca de carga (sin FBX animado)")]
        [Tooltip("Al sacarla, la mano de apoyo tira de la palanca (la pieza de Slide Part) y la suelta, como la UMP del CS.")]
        public bool codeDraw;

        [Tooltip("Lo que tarda en llegar a la mano (segundos; desde ahí ya se puede disparar y eso corta el resto).")]
        [Min(0.05f)] public float codeDrawTime = 0.3f;

        [Tooltip("Lo que tarda en guardarla (segundos).")]
        [Min(0.05f)] public float codeHolsterTime = 0.16f;

        [Tooltip("De dónde sale (respecto a la postura en la mano): abajo a la derecha, con la boca hacia abajo y girada.")]
        public Vector3 drawFromPosition = new Vector3(0.08f, -0.3f, -0.1f);

        public Vector3 drawFromRotation = new Vector3(55f, -12f, -45f);

        [Tooltip("Cómo se lleva mientras se tira de la palanca: enseñando el costado izquierdo y la palanca.")]
        public Vector3 chargePosition = new Vector3(-0.04f, 0.03f, 0f);

        public Vector3 chargeRotation = new Vector3(-6f, -22f, 16f);

        [Tooltip("Dónde va la mano de apoyo para coger la palanca (respecto a donde sujeta el arma, en el espacio del arma).")]
        public Vector3 chargeHandGrab = new Vector3(-0.075f, 0.13f, 0f);

        [Tooltip("Camino de la mano para no atravesar el arma: primero baja (metros) soltando el cargador y sale hacia fuera; " +
                 "cuánto se adelanta el salir de lado al subir (0 en línea recta, 0..1).")]
        public float chargeHandDip = 0.03f;

        [Range(0f, 0.9f)] public float chargeHandLead = 0.45f;

        [Tooltip("Cuánto va atrás la palanca (y la mano con ella).")]
        public float chargeTravel = 0.055f;

        [Tooltip("Al tirar, el arma se va un poco con la mano.")]
        public Vector3 chargePullPosition = new Vector3(0f, 0f, -0.012f);

        public Vector3 chargePullRotation = new Vector3(-2f, -3f, 5f);

        [Tooltip("Desde que empieza a sacarla (segundos): la mano sale hacia la palanca, la coge, ha tirado del todo y la suelta.")]
        public Vector4 chargeTimes = new Vector4(0.1f, 0.36f, 0.5f, 0.58f);

        [Tooltip("Cuándo ha vuelto todo a su sitio (segundos desde que empieza a sacarla).")]
        public float chargeEnd = 0.98f;

        [Tooltip("Lo que tarda la palanca en volver de golpe al soltarla (segundos).")]
        [Min(0.01f)] public float chargeSnapTime = 0.045f;

        [Tooltip("El golpe al soltar la palanca: grados hacia arriba y sacudida.")]
        public float chargeKick = 4f;

        public Vector3 chargeJoltPosition = new Vector3(0f, 0.18f, 0.22f);

        public Vector3 chargeJoltRotation = new Vector3(-60f, 30f, -80f);

        [Header("Sacarla: la toma de Blender (si la hay, manda sobre lo de arriba)")]
        [Tooltip("La escribe Tools/Blender/saque_subfusil.py exportar desde SmgConManos.blend, junto con Code Draw Time, " +
                 "Charge Times (cuándo coge la palanca, ha tirado y la suelta) y Charge End. Vacía: se saca por código con lo de arriba.")]
        public float drawSampleRate = 60f;

        [Tooltip("El arma entera, por fotograma, desde su reposo (en su propio espacio).")]
        public Vector3[] drawGunPosition = new Vector3[0];

        public Quaternion[] drawGunRotation = new Quaternion[0];

        [Tooltip("La palanca (Slide Part), por fotograma, en el espacio del arma.")]
        public Vector3[] drawBoltPosition = new Vector3[0];

        [Tooltip("La mano de apoyo, por fotograma, en el espacio del arma (gira alrededor de su origen).")]
        public Vector3[] drawHandPosition = new Vector3[0];

        public Quaternion[] drawHandRotation = new Quaternion[0];

        /// <summary>Hay toma de Blender para sacarla, con todo lo que hace falta.</summary>
        public bool HasDrawTake
        {
            get
            {
                int n = drawGunPosition != null ? drawGunPosition.Length : 0;
                return n > 1 && drawGunRotation != null && drawGunRotation.Length == n && drawBoltPosition != null && drawBoltPosition.Length == n
                       && drawHandPosition != null && drawHandPosition.Length == n && drawHandRotation != null && drawHandRotation.Length == n;
            }
        }

        [Header("Mano de apoyo (vacío si no tiene)")]
        [Tooltip("La pieza de la otra mano: <Arma>_<esto> (HandL).")]
        public string supportHand = "";

        [Tooltip("Cuánto se aparta para recargar.")]
        public Vector3 supportHandReload = new Vector3(0f, -0.06f, -0.07f);

        [Tooltip("Cuánto acompaña al cargador al sacarlo.")]
        public Vector3 supportHandFollow = new Vector3(0f, -0.28f, 0f);

        [Header("Animación del FBX (<Arma>ToonAnim.fbx; sin él se anima por código con lo de arriba)")]
        [Tooltip("Fotogramas por segundo de la toma (los fotogramas de abajo los escribe Tools/Blender/exportar_animaciones_pistola.py).")]
        public float animFps = 60f;

        [Tooltip("La postura en la mano.")]
        public float animIdleFrame = 1f;

        [Tooltip("Sacarla: primer fotograma y el de cuando llega a la mano (desde ahí ya se puede disparar).")]
        public Vector2 animDrawFrames = new Vector2(31f, 91f);

        [Tooltip("Último fotograma de sacarla: tras llegar a la mano revisa la corredera (disparar o recargar lo corta).")]
        public float animDrawSettleEnd = 149f;

        [Tooltip("Guardarla: primer y último fotograma.")]
        public Vector2 animHolsterFrames = new Vector2(455f, 563f);

        [Tooltip("Disparo: primer fotograma, el del pico del retroceso y el último.")]
        public Vector3 animAttackFrames = new Vector3(169f, 199f, 287f);

        [Tooltip("Recarga: primer y último fotograma (se estira a lo que dura la recarga en el juego).")]
        public Vector2 animReloadFrames = new Vector2(307f, 425f);

        [Tooltip("Cuándo sale el cargador en la animación de recarga (suena).")]
        [Range(0f, 1f)] public float animMagazineOutAt = 0.186f;

        [Tooltip("Cuándo encaja el nuevo (suena y da un golpe).")]
        [Range(0f, 1f)] public float animMagazineInAt = 0.424f;

        [Tooltip("Al sacarla, los fotogramas en que suena la corredera: al tirar de ella (un poco antes del tope, que es donde cae el golpe) y al cerrarse.")]
        public Vector2 animDrawSlideFrames = new Vector2(103f, 130f);

        [Tooltip("Lo mismo al final de la recarga.")]
        public Vector2 animReloadSlideFrames = new Vector2(391f, 407f);

        [Tooltip("Lo que tarda en llegar a la mano al sacarla (segundos; en VHS dura 1 s).")]
        [Min(0.05f)] public float drawTime = 0.32f;

        [Tooltip("Lo que dura revisar la corredera después (segundos; en VHS dura 2 s).")]
        [Min(0.05f)] public float drawSettleTime = 0.6f;

        [Tooltip("Lo que tarda en guardarla (segundos; en VHS dura 1,8 s).")]
        [Min(0.05f)] public float holsterTime = 0.35f;

        [Tooltip("Lo que tarda el disparo en llegar al pico del retroceso (segundos).")]
        [Min(0.01f)] public float attackRiseTime = 0.05f;

        [Tooltip("Lo que dura el disparo entero, hasta volver a la postura (segundos; en VHS dura 2 s).")]
        [Min(0.05f)] public float attackTime = 0.32f;

        [Tooltip("Cuánto del retroceso de la animación se usa (en VHS la boca sube 37°).")]
        [Range(0f, 1f)] public float attackWeight = 0.45f;

        [Tooltip("Cuánto del retroceso por código se suma al de la animación.")]
        [Range(0f, 1f)] public float animKick = 0.4f;

        [Tooltip("Lo que tarda en pasar de una animación a otra (segundos).")]
        [Min(0f)] public float animBlendTime = 0.12f;
    }
}
