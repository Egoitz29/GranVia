using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números del lanzagranadas: cómo se lleva y se mueve (<see cref="LauncherRig"/>) y cómo dispara
    /// (<see cref="GrenadeLauncher"/>). En Resources/Arsenal/Launcher/LauncherMotion.asset; se puede cambiar con el juego
    /// en marcha. Posiciones en metros respecto a la cámara de brazos (x derecha, y arriba, z delante).
    /// </summary>
    [CreateAssetMenu(fileName = "LauncherMotion", menuName = "Gran Vía/Arsenal/Movimiento del lanzagranadas")]
    public sealed class LauncherMotion : ScriptableObject
    {
        [Header("Postura")]
        public Vector3 restPosition = new Vector3(0.165f, -0.228f, 0.37f);

        public Vector3 restRotation = new Vector3(-2f, -3f, 2f);

        [Tooltip("Grados que entra el gatillo.")]
        public float triggerAngle = 14f;

        [Tooltip("Grados que se dobla el índice con él.")]
        public float fingerAngle = 8f;

        [Header("Al sacarlo (el gesto, en Tools/Blender/tomas_launcher.py)")]
        public TakeMotion draw = new TakeMotion
        {
            time = 0.32f,
            holsterTime = 0.17f,
            awayPosition = new Vector3(0.08f, -0.36f, -0.10f),
            awayRotation = new Vector3(48f, -14f, -42f),
        };

        [Tooltip("Segundos que tarda en pararse el tambor después del manotazo (da una vuelta entera).")]
        [Min(0.1f)] public float drumSpin = 0.45f;

        [Header("Disparo")]
        [Tooltip("Segundos entre disparos (lo que tarda el tambor en girar a la siguiente recámara).")]
        [Min(0.1f)] public float interval = 0.55f;

        [Tooltip("Recámaras del tambor.")]
        [Min(1)] public int magazine = 6;

        [Tooltip("Velocidad de salida de la granada (m/s): con la gravedad hace un arco.")]
        [Min(1f)] public float shellSpeed = 34f;

        [Tooltip("Cuánto le afecta la gravedad (1 = la del mundo).")]
        [Min(0f)] public float shellGravity = 0.6f;

        [Tooltip("Segundos en el aire sin chocar con nada hasta que estalla sola.")]
        [Min(0.2f)] public float shellFuse = 4f;

        [Tooltip("Radio de la explosión: el de la granada de mano (con sus mejoras) por esto.")]
        [Min(0.1f)] public float blastScale = 1f;

        [Min(0f)] public float blastImpulse = 11f;

        [Tooltip("Volumen de la explosión, respecto a la de la granada de mano.")]
        [Range(0f, 1f)] public float blastLoudness = 0.4f;

        [Tooltip("Retroceso: el arma (fuerza del golpe) y la cámara (grados).")]
        [Min(0f)] public float modelKick = 1.9f;

        [Min(0f)] public float cameraKick = 4.2f;

        [Tooltip("Sacudida de la cámara al disparar.")]
        [Min(0f)] public float shake = 0.18f;

        [Min(0f)] public float scareRadius = 22f;

        [Tooltip("Tamaño del fogonazo.")]
        [Min(0f)] public float flashSize = 0.34f;

        [Header("Tambor")]
        [Tooltip("Segundos que tarda el tambor en pasar a la recámara siguiente.")]
        [Min(0.02f)] public float cylinderTurn = 0.16f;

        [Tooltip("Lo mismo en la recarga, a cada granada que entra.")]
        [Min(0.02f)] public float loadTurn = 0.13f;

        [Header("Recarga (el gesto, en Tools/Blender/tomas_launcher.py)")]
        [Tooltip("Segundos hasta que puede volver a disparar, llenándolo entero.")]
        [Min(0.3f)] public float reloadTime = 2.8f;
    }
}
