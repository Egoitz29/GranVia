using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números del báculo de la plaga encadenada: cómo se lleva y se mueve (<see cref="PlagueRig"/>). Lo que hace el
    /// rayo está en <see cref="Lab.PlagueChain"/>. En Resources/Arsenal/Plague/PlagueMotion.asset; se puede cambiar con el
    /// juego en marcha. Posiciones en metros respecto a la cámara de brazos (x derecha, y arriba, z delante).
    /// </summary>
    [CreateAssetMenu(fileName = "PlagueMotion", menuName = "Gran Vía/Arsenal/Movimiento del báculo de la plaga")]
    public sealed class PlagueMotion : ScriptableObject
    {
        [Header("Postura")]
        public Vector3 restPosition = new Vector3(0.23f, -0.25f, 0.46f);

        public Vector3 restRotation = new Vector3(0f, -6f, 5f);

        [Tooltip("Segundos en sacarlo.")]
        [Min(0.05f)] public float raiseTime = 0.36f;

        [Header("Disparo")]
        [Tooltip("La embestida: el báculo se echa hacia delante y se inclina hacia el blanco, y vuelve.")]
        public Vector3 thrustOffset = new Vector3(-0.045f, 0.02f, 0.11f);

        public Vector3 thrustRotation = new Vector3(24f, -5f, 3f);

        [Tooltip("Segundos que tarda en llegar delante y en volver.")]
        [Min(0.01f)] public float thrustIn = 0.055f;

        [Min(0.05f)] public float thrustOut = 0.42f;

        [Tooltip("Retroceso: el arma (fuerza del golpe) y la cámara (grados).")]
        [Min(0f)] public float modelKick = 0.55f;

        [Min(0f)] public float cameraKick = 0.9f;

        [Header("Cristal")]
        [Tooltip("Grados por segundo que gira en calma y, de más, con toda la energía.")]
        public float spin = 45f;

        public float spinFire = 900f;

        [Tooltip("Cuánto sube y baja flotando (m).")]
        [Min(0f)] public float hover = 0.004f;

        [Tooltip("Brillo en calma y con toda la energía.")]
        [ColorUsage(false, true)] public Color restGlow = new Color(0.22f, 0.1f, 0.55f);

        [ColorUsage(false, true)] public Color fireGlow = new Color(1.5f, 0.8f, 3.6f);

        [Tooltip("Lo rápido que se le va la energía (1/s).")]
        [Min(0.1f)] public float glowFade = 3.2f;
    }
}
