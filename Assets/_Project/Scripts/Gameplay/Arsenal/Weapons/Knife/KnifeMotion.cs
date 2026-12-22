using System;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Un tipo de puñalada: dónde se carga el puño y dónde acaba si no hay nadie a quien clavársela.</summary>
    [Serializable]
    public struct KnifeStroke
    {
        [Tooltip("Cargado, antes de bajar.")]
        public Vector3 raisePosition;

        public Vector3 raiseRotation;

        [Tooltip("Abajo del todo, clavado (si hay víctima, se corrige para que la punta entre en la herida).")]
        public Vector3 strikePosition;

        public Vector3 strikeRotation;

        [Tooltip("Lo que se abomba el camino de la bajada (m).")]
        public Vector3 arc;

        [Tooltip("Lo que se ladea la vista con el golpe (grados; positivo, hacia la izquierda).")]
        public float lookRoll;
    }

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

        [Header("Las tres puñaladas")]
        [Tooltip("De arriba abajo: el puño junto a la sien. La primera es siempre esta.")]
        public KnifeStroke overhead = new KnifeStroke
        {
            raisePosition = new Vector3(0.15f, 0.10f, 0.40f),
            raiseRotation = new Vector3(-80f, -14f, -4f),
            strikePosition = new Vector3(0.05f, -0.12f, 0.68f),
            strikeRotation = new Vector3(-34f, -6f, -6f),
            arc = new Vector3(0f, 0f, 0.06f),
            lookRoll = 0.3f,
        };

        [Tooltip("Cruzada: se abre a la derecha y entra en diagonal hacia la izquierda.")]
        public KnifeStroke cross = new KnifeStroke
        {
            raisePosition = new Vector3(0.31f, 0.05f, 0.40f),
            raiseRotation = new Vector3(-66f, 4f, -44f),
            strikePosition = new Vector3(0.09f, -0.13f, 0.66f),
            strikeRotation = new Vector3(-40f, -12f, -32f),
            arc = new Vector3(0.05f, 0f, 0.05f),
            lookRoll = 1.1f,
        };

        [Tooltip("Corta, de rabia: apenas recoge el puño y lo clava de frente.")]
        public KnifeStroke jab = new KnifeStroke
        {
            raisePosition = new Vector3(0.17f, -0.01f, 0.33f),
            raiseRotation = new Vector3(-62f, -10f, 6f),
            strikePosition = new Vector3(0.05f, -0.14f, 0.70f),
            strikeRotation = new Vector3(-50f, -8f, 4f),
            arc = new Vector3(0f, 0.03f, 0f),
            lookRoll = -0.5f,
        };

        [Header("Puñalada (fracción de su duración)")]
        [Tooltip("Hasta aquí sube el puño.")]
        [Range(0.05f, 0.9f)] public float raiseEnd = 0.34f;

        [Tooltip("Aquí llega abajo: es cuando entra la hoja.")]
        [Range(0.1f, 0.95f)] public float strikeEnd = 0.52f;

        [Tooltip("Hasta aquí se queda clavado (o sigue de largo, o rebota) antes de volver.")]
        [Range(0.1f, 0.99f)] public float holdEnd = 0.62f;

        [Tooltip("Manteniendo el clic, cuánto se adelanta la vuelta hacia la carga de la siguiente (0: pasa por la guardia).")]
        [Range(0f, 1f)] public float chain = 0.65f;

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

        [Tooltip("El tirón para sacarla: hacia atrás por el eje de la hoja (m).")]
        [Min(0f)] public float pull = 0.11f;

        [Header("Al fallar y contra la pared")]
        [Tooltip("Sin nadie delante, el brazo sigue de largo: hacia dónde (m) y cuánto gira la muñeca (grados).")]
        public Vector3 followThrough = new Vector3(-0.05f, -0.11f, -0.02f);

        public float followTurn = 24f;

        [Tooltip("Contra algo duro rebota: hacia dónde (m) y cuánto levanta la punta (grados).")]
        public Vector3 bounce = new Vector3(0.03f, 0.06f, -0.13f);

        public float bounceTurn = -20f;

        [Header("La vista (grados)")]
        [Tooltip("Lo que se levanta al cargar.")]
        public float lookRaise = 0.7f;

        [Tooltip("Lo que cae con el golpe: en carne, al aire y contra algo duro.")]
        public float lookFlesh = 2f;

        public float lookMiss = 1.1f;

        public float lookSolid = -0.6f;

        [Header("Al sacarlo")]
        [Tooltip("Giro de muñeca al sacarlo (grados alrededor de su eje): lo hace girar en la mano.")]
        public float flipRoll = 360f;
    }
}
