using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números del movimiento del cuchillo de caza. En Resources/Arsenal/Knife/KnifeMotion.asset; se puede
    /// cambiar con el juego en marcha. Lo usa <see cref="KnifeRig"/>. Posiciones en metros respecto a la cámara de
    /// brazos (x derecha, y arriba, z delante); giros en grados; tiempos de la puñalada en fracción (0..1).
    /// El cuchillo se lleva al revés: el puño de pie y la hoja saliendo por debajo del meñique.
    /// </summary>
    [CreateAssetMenu(fileName = "KnifeMotion", menuName = "Gran Vía/Arsenal/Movimiento del cuchillo")]
    public sealed class KnifeMotion : ScriptableObject
    {
        [Header("Postura")]
        [Tooltip("En guardia: el puño a la derecha, a media altura, con la punta hacia delante y abajo.")]
        public Vector3 restPosition = new Vector3(0.20f, -0.08f, 0.46f);

        public Vector3 restRotation = new Vector3(-32f, -10f, -8f);

        [Tooltip("Arriba del todo antes de bajar: el puño junto a la sien y la punta mirando al frente.")]
        public Vector3 raisePosition = new Vector3(0.15f, 0.10f, 0.40f);

        public Vector3 raiseRotation = new Vector3(-80f, -14f, -4f);

        [Tooltip("Abajo del todo, clavado: el puño delante del pecho y la hoja hacia abajo y hacia dentro.")]
        public Vector3 strikePosition = new Vector3(0.06f, -0.13f, 0.52f);

        public Vector3 strikeRotation = new Vector3(-12f, -6f, -6f);

        [Header("Puñalada (fracción de su duración)")]
        [Tooltip("Hasta aquí sube el puño.")]
        [Range(0.05f, 0.9f)] public float raiseEnd = 0.34f;

        [Tooltip("Aquí llega abajo: es cuando entra la hoja.")]
        [Range(0.1f, 0.95f)] public float strikeEnd = 0.52f;

        [Tooltip("Hasta aquí se queda clavado antes de volver.")]
        [Range(0.1f, 0.99f)] public float holdEnd = 0.62f;

        [Tooltip("Cuánto se hunde (m, hacia delante) al clavar y lo que tiembla mientras está dentro.")]
        [Min(0f)] public float thrust = 0.04f;

        [Min(0f)] public float stuckShake = 0.004f;

        [Header("Al sacarlo")]
        [Tooltip("Giro de muñeca al sacarlo (grados alrededor de su eje): lo hace girar en la mano.")]
        public float flipRoll = 360f;
    }
}
