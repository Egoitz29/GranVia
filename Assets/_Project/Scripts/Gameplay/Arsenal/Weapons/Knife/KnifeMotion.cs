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
    }
}
