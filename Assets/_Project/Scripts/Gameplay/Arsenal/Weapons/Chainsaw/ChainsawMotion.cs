using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números del movimiento de la motosierra. En Resources/Arsenal/Chainsaw/ChainsawMotion.asset; se puede
    /// cambiar con el juego en marcha. Lo usa <see cref="ChainsawRig"/>. Posiciones en metros respecto a la
    /// cámara de brazos (x derecha, y arriba, z delante).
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

        [Header("Cortando seguido (clic mantenido)")]
        [Tooltip("La espada delante, tumbada, para que la toquen.")]
        public Vector3 sawPosition = new Vector3(0.22f, -0.24f, 0.46f);

        [Tooltip("Cabeceo y giro; lo tumbada que va, en sawRolls.")]
        public Vector2 sawRotation = new Vector2(-9f, -31f);

        [Tooltip("Lo tumbada que va: cambia de una a otra con cada cuerpo (grados).")]
        public Vector2 sawRolls = new Vector2(12f, -28f);

        [Tooltip("Lo que se gira hacia el que corta, como mucho (grados).")]
        [Min(0f)] public float sawTurn = 22f;

        [Tooltip("Lo que se mete al morder (m).")]
        [Min(0f)] public float sawPush = 0.07f;

        [Header("Al sacarla (el gesto, en Tools/Blender/tomas_chainsaw.py)")]
        public TakeMotion draw = new TakeMotion
        {
            time = 0.34f,
            holsterTime = 0.18f,
            awayPosition = new Vector3(0.10f, -0.38f, -0.12f),
            awayRotation = new Vector3(44f, -10f, -40f),
        };

        [Tooltip("Lo que dura el acelerón que da al arrancar (segundos).")]
        [Min(0.05f)] public float revTime = 0.5f;

        [Tooltip("Grados que se dobla el índice con el gatillo.")]
        public float fingerAngle = 9f;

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

        [Header("Tajos (uno por clic; el gesto, en Tools/Blender/tomas_chainsaw.py)")]
        [Tooltip("Lo que tiembla mientras la espada pasa mordiendo (m).")]
        [Min(0f)] public float chopShake = 0.009f;
    }

    /// <summary>Por dónde pasa la espada en un tajo de la motosierra (ver <see cref="ChainsawMotion"/>).</summary>
    public enum ChainsawSwingKind
    {
        /// <summary>De arriba abajo.</summary>
        Vertical = 0,

        /// <summary>De arriba a la derecha abajo a la izquierda.</summary>
        Diagonal = 1,

        /// <summary>De derecha a izquierda, plana.</summary>
        Horizontal = 2,
    }
}
