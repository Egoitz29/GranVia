using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números de la minigun: cómo se lleva y se mueve (<see cref="MinigunRig"/>) y cómo dispara (<see cref="Minigun"/>).
    /// En Resources/Arsenal/Minigun/MinigunMotion.asset; se puede cambiar con el juego en marcha. Posiciones en metros
    /// respecto a la cámara de brazos (x derecha, y arriba, z delante).
    /// </summary>
    [CreateAssetMenu(fileName = "MinigunMotion", menuName = "Gran Vía/Arsenal/Movimiento de la minigun")]
    public sealed class MinigunMotion : ScriptableObject
    {
        [Header("Postura")]
        [Tooltip("Parada: baja y algo ladeada, pesa.")]
        public Vector3 restPosition = new Vector3(0.24f, -0.40f, 0.48f);

        public Vector3 restRotation = new Vector3(-3f, -14f, 6f);

        [Tooltip("Girando o disparando: se sube y los cañones se ponen en línea con la mira (hacia dónde miran lo calcula MinigunRig).")]
        public Vector3 firePosition = new Vector3(0.22f, -0.37f, 0.51f);

        [Tooltip("Lo que se ladea disparando (grados).")]
        public float fireRoll = 2f;

        [Header("Al sacarla (el gesto, en Tools/Blender/tomas_minigun.py)")]
        public TakeMotion draw = new TakeMotion
        {
            time = 0.36f,
            holsterTime = 0.2f,
            awayPosition = new Vector3(0.10f, -0.36f, -0.14f),
            awayRotation = new Vector3(42f, -16f, -34f),
        };

        [Tooltip("El tirón que dan los cañones al agarrarla y al encajarle la caja (fracción de su velocidad).")]
        [Range(0f, 1f)] public float drawSpin = 0.4f;

        [Header("Cañones")]
        [Tooltip("Vueltas por segundo a toda velocidad.")]
        [Min(0f)] public float spinRate = 9f;

        [Tooltip("Segundos hasta coger toda la velocidad, y hasta pararse al soltar.")]
        [Min(0.05f)] public float spinUp = 0.4f;

        [Min(0.05f)] public float spinDown = 1.4f;

        [Tooltip("Grados que entra el gatillo.")]
        public float triggerAngle = 14f;

        [Header("Disparo")]
        [Tooltip("Balas por segundo con los cañones a toda velocidad (la metralleta echa unas 12).")]
        [Min(1f)] public float fireRate = 40f;

        [Tooltip("Empieza a disparar con los cañones a esta fracción de su velocidad, más despacio, y acelera hasta fireRate.")]
        [Range(0.05f, 1f)] public float fireSpin = 0.35f;

        [Tooltip("Balas por segundo al empezar a disparar (fracción de fireRate).")]
        [Range(0.05f, 1f)] public float startRate = 0.4f;

        [Tooltip("Cuerpos de más que atraviesa cada bala (se suma a las mejoras de bala).")]
        [Min(0)] public int pierce = 1;

        [Min(1)] public int magazine = 200;
        [Min(1f)] public float range = 80f;
        [Min(0f)] public float impact = 8.5f;

        [Tooltip("Desvío de las balas (grados): al empezar y con la ráfaga ya larga.")]
        [Min(0f)] public float spreadMin = 1.2f;

        [Min(0f)] public float spreadMax = 3.2f;

        [Tooltip("Segundos disparando hasta llegar al desvío máximo.")]
        [Min(0.1f)] public float spreadTime = 1.5f;

        [Tooltip("Retroceso por bala: el arma (fuerza del golpe) y la cámara (grados).")]
        [Min(0f)] public float modelKick = 0.12f;

        [Min(0f)] public float cameraKick = 0.13f;

        [Tooltip("Tamaño del fogonazo.")]
        [Min(0f)] public float flashSize = 0.27f;

        [Tooltip("Lo que se frena el jugador disparando (0..1).")]
        [Range(0f, 1f)] public float slowdown = 0.45f;

        [Min(0f)] public float scareRadius = 26f;

        [Header("Vibración (m)")]
        [Min(0f)] public float shakeSpin = 0.0012f;
        [Min(0f)] public float shakeFire = 0.0045f;

        [Header("Recarga (el gesto, en Tools/Blender/tomas_minigun.py)")]
        [Tooltip("Segundos hasta que puede volver a disparar.")]
        [Min(0.3f)] public float reloadTime = 2.6f;
    }
}
