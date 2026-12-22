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

        [Header("Al sacarlo (el gesto, en Tools/Blender/tomas_plague.py)")]
        public TakeMotion draw = new TakeMotion
        {
            time = 0.34f,
            holsterTime = 0.17f,
            awayPosition = new Vector3(0.10f, -0.50f, -0.06f),
            awayRotation = new Vector3(35f, -10f, -35f),
        };

        [Tooltip("Lo que brilla el cristal (parte de lo de en calma) hasta que la izquierda lo enciende.")]
        [Range(0f, 1f)] public float asleep = 0.1f;

        [Header("Disparo (la embestida, en la misma toma)")]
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
