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

        [Header("Recarga (tiempos: fracción de la recarga, 0..1)")]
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

        [Tooltip("Golpe hacia arriba al encajar (grados).")]
        public float magazineInKick = 3f;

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
