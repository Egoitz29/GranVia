using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números del movimiento del cuchillo de caza. En Resources/Arsenal/Knife/KnifeMotion.asset; se puede
    /// cambiar con el juego en marcha. Lo usa <see cref="KnifeRig"/>. Posiciones en metros respecto a la cámara de
    /// brazos (x derecha, y arriba, z delante); giros en grados. Los gestos (sacarlo y apuñalar) son las tomas de
    /// Tools/Blender/tomas_knife.py, que salen de esta postura: si se cambia, hay que volver a hacerlas.
    /// El cuchillo se lleva al revés: el puño de pie y la hoja saliendo por debajo del meñique.
    /// </summary>
    [CreateAssetMenu(fileName = "KnifeMotion", menuName = "Gran Vía/Arsenal/Movimiento del cuchillo")]
    public sealed class KnifeMotion : ScriptableObject
    {
        [Header("Postura")]
        [Tooltip("En guardia: el puño a la derecha, a media altura, con la punta hacia delante y abajo.")]
        public Vector3 restPosition = new Vector3(0.20f, -0.08f, 0.46f);

        public Vector3 restRotation = new Vector3(-32f, -10f, -8f);

        [Header("Al sacarlo: lo lanza y lo coge al vuelo (toma KnifeDraw)")]
        public TakeMotion draw = new TakeMotion
        {
            time = 0.28f,
            holsterTime = 0.13f,
            awayPosition = new Vector3(0.10f, -0.36f, -0.04f),
            awayRotation = new Vector3(24f, -10f, -50f),
        };

        [Header("Puntería")]
        [Tooltip("Lo que entra la punta en el cuerpo (m). Lo que queda dentro no se ve.")]
        [Min(0f)] public float sink = 0.13f;

        [Tooltip("Lo más que se estira el brazo para llegar a la herida (m) y lo que gira hacia ella (grados).")]
        [Min(0f)] public float aimReach = 0.34f;

        [Range(0f, 60f)] public float aimTurn = 30f;

        [Header("Al dar en carne")]
        [Tooltip("Parada en seco con la hoja dentro (segundos, aparte de la duración).")]
        [Range(0f, 0.2f)] public float fleshStop = 0.05f;

        [Tooltip("Cuánto se hunde de más (m) mientras está dentro y lo que tiembla.")]
        [Min(0f)] public float thrust = 0.03f;

        [Min(0f)] public float stuckShake = 0.004f;

        [Header("Contra la pared")]
        [Tooltip("Contra algo duro rebota: hacia dónde (m) y cuánto levanta la punta (grados).")]
        public Vector3 bounce = new Vector3(0.03f, 0.06f, -0.13f);

        public float bounceTurn = -20f;
    }
}
