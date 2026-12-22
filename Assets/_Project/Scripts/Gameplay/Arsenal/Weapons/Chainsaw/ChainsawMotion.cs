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

        [Header("Tajos (uno por clic; ver ChainsawSwing)")]
        [Tooltip("De arriba abajo: de lleno parte en dos; rozando un lado, se lleva el brazo.")]
        public ChainsawSwing vertical = new ChainsawSwing
        {
            duration = 0.62f,
            raisePosition = new Vector3(0.20f, -0.08f, 0.42f),
            raiseRotation = new Vector3(-44f, -20f, 6f),
            lowPosition = new Vector3(0.16f, -0.28f, 0.45f),
            lowRotation = new Vector3(7f, -5f, 0f),
            top = 0.36f,
            hit = 0.54f,
            recover = 0.74f,
            windBack = 0.05f,
        };

        [Tooltip("De arriba a la derecha abajo a la izquierda: corte inclinado (tronco o cuello y un brazo).")]
        public ChainsawSwing diagonal = new ChainsawSwing
        {
            duration = 0.52f,
            raisePosition = new Vector3(0.30f, -0.05f, 0.44f),
            raiseRotation = new Vector3(-40f, -4f, -30f),
            lowPosition = new Vector3(0.14f, -0.27f, 0.45f),
            lowRotation = new Vector3(16f, -32f, -28f),
            top = 0.32f,
            hit = 0.5f,
            recover = 0.72f,
            windBack = 0.04f,
        };

        [Tooltip("De derecha a izquierda, con la espada plana: cabeza, cintura o piernas según a qué altura se apunte.")]
        public ChainsawSwing horizontal = new ChainsawSwing
        {
            duration = 0.5f,
            raisePosition = new Vector3(0.35f, -0.22f, 0.45f),
            raiseRotation = new Vector3(4f, 34f, -20f),
            lowPosition = new Vector3(0.14f, -0.23f, 0.45f),
            lowRotation = new Vector3(4f, -46f, -22f),
            top = 0.3f,
            hit = 0.5f,
            recover = 0.72f,
            windBack = 0.04f,
        };

        [Min(0f)] public float chopShake = 0.009f;

        public ChainsawSwing Swing(ChainsawSwingKind kind) => kind switch
        {
            ChainsawSwingKind.Diagonal => diagonal,
            ChainsawSwingKind.Horizontal => horizontal,
            _ => vertical,
        };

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

    /// <summary>
    /// Un tajo: sale de donde esté la sierra, coge impulso hasta la pose de arriba (<see cref="raisePosition"/>), baja de
    /// golpe hasta la de abajo (ahí corta: el plano del corte es el que barre la espada en ese momento), muerde y vuelve.
    /// Posiciones y giros como los del resto de <see cref="ChainsawMotion"/>; tiempos en fracción del tajo.
    /// </summary>
    [System.Serializable]
    public sealed class ChainsawSwing
    {
        [Min(0.1f)] public float duration = 0.6f;

        [Tooltip("Donde coge impulso.")]
        public Vector3 raisePosition;

        public Vector3 raiseRotation;

        [Tooltip("Donde acaba el golpe (ahí corta).")]
        public Vector3 lowPosition;

        public Vector3 lowRotation;

        [Tooltip("Cuándo llega a la pose de impulso, cuándo da el golpe y cuándo empieza a volver (y se puede encadenar otro).")]
        [Range(0.05f, 0.9f)] public float top = 0.34f;

        [Range(0.1f, 0.95f)] public float hit = 0.5f;
        [Range(0.2f, 0.98f)] public float recover = 0.74f;

        [Tooltip("Lo que se echa atrás al coger impulso (m).")]
        public float windBack = 0.05f;
    }
}
