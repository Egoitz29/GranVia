using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números del movimiento de la motosierra. En Resources/Arsenal/Chainsaw/ChainsawMotion.asset; se puede
    /// cambiar con el juego en marcha. Lo usa <see cref="ChainsawRig"/>. Posiciones en metros respecto a la
    /// cámara de brazos (x derecha, y arriba, z delante); tiempos del arranque en fracción (0..1).
    /// </summary>
    [CreateAssetMenu(fileName = "ChainsawMotion", menuName = "Gran Vía/Arsenal/Movimiento de la motosierra")]
    public sealed class ChainsawMotion : ScriptableObject
    {
        [Header("Postura")]
        [Tooltip("Al ralentí.")]
        public Vector3 restPosition = new Vector3(0.23f, -0.30f, 0.36f);

        public Vector3 restRotation = new Vector3(-15f, -24f, 8f);

        [Tooltip("Acelerando: se adelanta y se pone recta.")]
        public Vector3 cutPosition = new Vector3(0.22f, -0.28f, 0.41f);

        public Vector3 cutRotation = new Vector3(-14f, -24f, 0f);

        [Tooltip("Vaivén al cortar (grados a los lados y arriba) y su rapidez.")]
        public Vector2 sweep = new Vector2(5f, 2.5f);

        [Min(0f)] public float sweepSpeed = 5f;

        [Header("Vibración (m)")]
        [Min(0f)] public float shakeIdle = 0.0007f;
        [Min(0f)] public float shakeFull = 0.0022f;
        [Min(0f)] public float shakeBite = 0.0055f;

        [Tooltip("Cuánto la echa atrás morder carne (m).")]
        [Min(0f)] public float biteBack = 0.035f;

        [Header("Cadena")]
        [Tooltip("Metros por segundo a todo gas.")]
        [Min(0f)] public float chainSpeed = 2.6f;

        [Tooltip("Al ralentí, fracción de esa velocidad.")]
        [Range(0f, 1f)] public float chainIdle = 0.04f;

        [Tooltip("Grados que entra el gatillo.")]
        public float triggerAngle = 16f;

        [Header("Arranque")]
        public Vector3 startOffset = new Vector3(-0.05f, 0.02f, 0.04f);
        public Vector3 startRotation = new Vector3(10f, 14f, -14f);

        [Tooltip("Hasta dónde llega el tirador de la cuerda.")]
        public Vector3 pull = new Vector3(-0.12f, 0.15f, -0.20f);

        [Tooltip("Cuándo está la mano en el tirador y cuándo vuelve al asa.")]
        [Range(0.01f, 1f)] public float handOn = 0.18f;

        [Range(0f, 0.99f)] public float handOff = 0.82f;

        [Tooltip("Los dos tirones: cuándo empiezan y lo que duran.")]
        [Range(0f, 1f)] public float firstPull = 0.22f;

        [Range(0f, 1f)] public float secondPull = 0.54f;
        [Range(0.05f, 0.5f)] public float pullDuration = 0.26f;
    }
}
