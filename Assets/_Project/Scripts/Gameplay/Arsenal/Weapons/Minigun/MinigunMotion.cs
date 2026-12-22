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
        public Vector3 restPosition = new Vector3(0.20f, -0.275f, 0.47f);

        public Vector3 restRotation = new Vector3(-3f, -4f, 3f);

        [Tooltip("Girando o disparando: se sube y se pone recta, apuntando.")]
        public Vector3 firePosition = new Vector3(0.19f, -0.255f, 0.49f);

        public Vector3 fireRotation = new Vector3(-1f, -3f, 0f);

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

        [Header("Recarga")]
        [Min(0.3f)] public float reloadTime = 2.6f;

        [Tooltip("Hasta dónde cae la caja vacía.")]
        public Vector3 magazineDrop = new Vector3(0.05f, -0.30f, -0.04f);

        [Tooltip("Cuándo se suelta la caja, cuándo encaja la nueva (fracción de la recarga).")]
        [Range(0f, 1f)] public float magazineOutAt = 0.15f;

        [Range(0f, 1f)] public float magazineInAt = 0.78f;

        [Tooltip("Durante la recarga el arma se ladea para mirar la caja.")]
        public Vector3 reloadOffset = new Vector3(-0.03f, 0.03f, -0.02f);

        public Vector3 reloadRotation = new Vector3(8f, 12f, -22f);
    }
}
