using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números de la guadaña: reposo, tajo, manos, estela y brasas de la hoja. Sacarla, lanzarla y recogerla son las tomas
    /// de Tools/Blender/tomas_scythe.py, que salen de este reposo: si se cambia, hay que volver a exportarlas.
    /// En Resources/Arsenal/Scythe/ScytheMotion.asset; se puede cambiar con el juego en marcha.
    /// Lo usa <see cref="ScytheRig"/>. Posiciones en metros y direcciones respecto a la cámara de brazos
    /// (x derecha, y arriba, z delante); giros en grados; tiempos del tajo en fracción (0..1).
    /// </summary>
    [CreateAssetMenu(fileName = "ScytheMotion", menuName = "Gran Vía/Arsenal/Movimiento de la guadaña")]
    public sealed class ScytheMotion : ScriptableObject
    {
        [Header("Reposo")]
        [Tooltip("Dónde va la empuñadura (la mano derecha).")]
        public Vector3 restPosition = new Vector3(0.11f, -0.14f, 0.46f);

        [Tooltip("Hacia dónde apunta el mástil, de la mano a la hoja.")]
        public Vector3 restShaft = new Vector3(0.855f, 0.245f, 0.457f);

        [Tooltip("Hacia dónde sale la hoja desde lo alto del mástil (se corrige para que quede perpendicular al mástil). Hacia arriba: se ve la cara de la hoja.")]
        public Vector3 restBlade = new Vector3(-0.515f, 0.51f, 0.69f);

        [Tooltip("Respiración: velocidad, subida (m) y cabeceo (grados).")]
        public float breathSpeed = 1.6f;

        public float breathLift = 0.004f;
        public float breathPitch = 0.6f;

        [Tooltip("Tamaño sin mejorar y del todo mejorada.")]
        public float scaleMin = 0.92f;

        public float scaleMax = 1.12f;

        [Header("Tajo: gira en el plano de mástil y hoja, de arriba a la derecha a abajo a la izquierda")]
        [Tooltip("El mástil al empezar el giro del tajo (ángulo 0): desde el reposo se pasa a esta postura.")]
        public Vector3 swingShaft = new Vector3(0.85f, 0.3f, 0.45f);

        [Tooltip("La hoja al empezar el giro: también es hacia dónde barre el tajo, con el filo por delante. Casi sin y: barre de derecha a izquierda, no en vertical.")]
        public Vector3 swingBlade = new Vector3(-0.45f, -0.15f, 0.88f);

        [Tooltip("Cuánto se usa la inclinación distinta de cada tajo que pide ScytheAttack (0 = todos iguales).")]
        public float tiltVariation = 0f;

        [Tooltip("Cuándo pasa la hoja por delante y mata.")]
        [Range(0f, 1f)] public float hitMoment = 0.36f;

        [Tooltip("Fin de la preparación (coge impulso).")]
        [Range(0f, 1f)] public float windEnd = 0.2f;

        [Tooltip("Fin del tajo; después vuelve al reposo.")]
        [Range(0f, 1f)] public float cutEnd = 0.54f;

        [Tooltip("Hasta cuándo cuenta como que está segando.")]
        [Range(0f, 1f)] public float swingingUntil = 0.6f;

        [Tooltip("Cuánto se echa atrás al coger impulso (grados, hacia arriba a la derecha).")]
        public float windAngle = 25f;

        [Tooltip("Cuánto gira el tajo desde el reposo (grados, hacia abajo a la izquierda).")]
        public float cutAngle = 120f;

        [Tooltip("La empuñadura va de aquí (al coger impulso)... Bajo para que no se vea el final del mango.")]
        public Vector3 swingStart = new Vector3(0.18f, -0.18f, 0.35f);

        [Tooltip("...a aquí (al acabar el tajo)...")]
        public Vector3 swingEnd = new Vector3(-0.09f, -0.44f, 0.44f);

        [Tooltip("...abombándose esto en el centro del arco.")]
        public Vector3 swingBulge = new Vector3(0f, -0.03f, 0.1f);

        [Header("Final del mango (lo que queda por debajo de la mano)")]
        [Tooltip("Durante el tajo, bajar la guadaña lo justo para que el final del mango no entre en cuadro.")]
        public bool hideShaftEnd = true;

        [Tooltip("Trozo del mango que no debe verse, en el espacio del arma (y, la mano está en 0): desde aquí...")]
        public float shaftEndFrom = -0.2f;

        [Tooltip("...hasta la punta del regatón.")]
        public float shaftEndTo = -0.34f;

        [Tooltip("Grosor del mango y del regatón (m).")]
        public float shaftEndRadius = 0.03f;

        [Tooltip("Margen de pantalla (fracción): por el balanceo y el retroceso.")]
        public float shaftEndMargin = 0.05f;

        [Header("Al sacarla: la trae la derecha barriendo, la izquierda la coge y las dos la afirman (toma ScytheDraw)")]
        public TakeMotion draw = new TakeMotion
        {
            time = 0.36f,
            holsterTime = 0.18f,
            awayPosition = new Vector3(0.16f, -0.52f, -0.05f),
            awayRotation = new Vector3(30f, -14f, -48f),
        };

        [Tooltip("Lo que se encienden las runas al afirmarla.")]
        public float drawEmber = 2.2f;

        [Header("Manos (las ajusta rig_flat_gun_hands.py al exportar la guadaña desde Blender)")]
        [Tooltip("Dónde agarra la derecha (m mástil arriba desde el origen del arma).")]
        public float rightGrip = 0f;

        [Tooltip("Dónde agarra la izquierda (m mástil arriba desde el origen del arma).")]
        public float leftGrip = 0.36f;

        [Tooltip("De dónde viene cada antebrazo.")]
        public Vector3 rightShoulder = new Vector3(0.24f, -0.62f, 0.02f);

        public Vector3 leftShoulder = new Vector3(-0.30f, -0.62f, 0.10f);

        [Tooltip("Cuánto cede la muñeca hacia el hombro (grados).")]
        public float wristGive = 22f;

        [Header("Estela")]
        [Range(0f, 1f)] public float trailFrom = 0.18f;

        [Range(0f, 1f)] public float trailUntil = 0.6f;

        [Tooltip("Lomo y punta de la hoja, en el espacio del arma.")]
        public Vector3 trailBack = new Vector3(-0.25f, 0.92f, 0f);

        public Vector3 trailTip = new Vector3(-0.544f, 0.19f, 0f);

        [Tooltip("Lo que dura cada trozo (s).")]
        public float trailLife = 0.13f;

        public float trailAlpha = 0.6f; // La tinta tapa: con poco alfa apenas se ve.
        public Color trailCold = Color.black; // Tinta negra, como las almas.
        public Color trailHot = Color.black;

        [Tooltip("Brillito violeta que se suma encima de la tinta (lineal; el violeta del juego es #AD8AFF).")]
        public Color trailGlow = new Color(0.42f, 0.25f, 1f);

        [Tooltip("Fuerza del brillito sin mejoras y lo que suma del todo mejorada.")]
        public float trailGlowBase = 0.35f;

        public float trailGlowPower = 0.5f;

        [Header("Brasas de la hoja")]
        [ColorUsage(false, true)] public Color emberColor = new Color(1.3f, 0.75f, 2.6f); // Violeta del juego (#AD8AFF) en HDR.

        public float emberBase = 0.35f;

        [Tooltip("Lo que suma del todo mejorada.")]
        public float emberPower = 2.4f;

        public float emberFlicker = 0.18f;
        public float emberFlickerSpeed = 2.7f;

        [Tooltip("Lo que suma mientras siega.")]
        public float emberSwing = 1.6f;

        /// <summary>El giro del arma en reposo.</summary>
        public Quaternion RestPose() => Pose(restShaft, restBlade, 0f);

        /// <summary>El giro del arma en el tajo, <paramref name="angle"/> grados hacia la hoja (negativo: hacia atrás).</summary>
        public Quaternion SwingPose(float angle) => Pose(swingShaft, swingBlade, angle);

        /// <summary>
        /// El giro del arma con el mástil girado <paramref name="angle"/> grados desde <paramref name="shaftDirection"/>
        /// hacia la hoja. En el arma, el mástil es +y y la hoja sale hacia -x.
        /// </summary>
        private static Quaternion Pose(Vector3 shaftDirection, Vector3 bladeDirection, float angle)
        {
            Vector3 shaft = shaftDirection.sqrMagnitude > 1e-6f ? shaftDirection.normalized : Vector3.up;
            Vector3 blade = Vector3.ProjectOnPlane(bladeDirection, shaft);
            blade = blade.sqrMagnitude > 1e-6f ? blade.normalized : Vector3.Cross(shaft, Vector3.forward).normalized;
            float radians = angle * Mathf.Deg2Rad;
            Vector3 up = shaft * Mathf.Cos(radians) + blade * Mathf.Sin(radians);
            Vector3 left = blade * Mathf.Cos(radians) - shaft * Mathf.Sin(radians);
            return Quaternion.LookRotation(Vector3.Cross(-left, up), up);
        }
    }
}
