using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números del lanzamiento de la granada. En Resources/Arsenal/Grenade/GrenadeMotion.asset; se puede
    /// cambiar con el juego en marcha. Lo usa <see cref="GrenadeRig"/>. Posiciones en metros respecto a la
    /// cámara de brazos (x derecha, y arriba, z delante); tiempos en fracción del lanzamiento (0..1).
    /// </summary>
    [CreateAssetMenu(fileName = "GrenadeMotion", menuName = "Gran Vía/Arsenal/Movimiento de la granada")]
    public sealed class GrenadeMotion : ScriptableObject
    {
        [Header("Tiempos")]
        [Tooltip("Lo que dura todo el lanzamiento (s).")]
        [Min(0.1f)] public float duration = 0.78f;

        [Tooltip("Cuándo sale de la mano.")]
        [Range(0f, 1f)] public float release = 0.5f;

        [Range(0f, 1f)] public float appearStart = 0.1f;
        [Min(0.01f)] public float appearDuration = 0.16f;
        [Range(0f, 1f)] public float pinPullStart = 0.24f;
        [Min(0.01f)] public float pinPullDuration = 0.08f;
        [Range(0f, 1f)] public float windStart = 0.28f;
        [Min(0.01f)] public float windDuration = 0.14f;
        [Range(0f, 1f)] public float flingStart = 0.42f;
        [Min(0.01f)] public float flingDuration = 0.14f;
        [Range(0f, 1f)] public float leaveStart = 0.62f;
        [Min(0.01f)] public float leaveDuration = 0.36f;

        [Header("Recorrido")]
        [Tooltip("Dónde se sostiene.")]
        public Vector3 holdPosition = new Vector3(0.14f, -0.13f, 0.42f);

        [Tooltip("De dónde sube al aparecer.")]
        public Vector3 hiddenOffset = new Vector3(0.06f, -0.40f, -0.05f);

        [Tooltip("Hacia dónde va al coger impulso.")]
        public Vector3 windOffset = new Vector3(0.05f, 0.07f, -0.09f);

        [Tooltip("Hacia dónde va al lanzarla.")]
        public Vector3 flingOffset = new Vector3(-0.04f, -0.09f, 0.20f);

        [Tooltip("Por dónde se va la mano vacía.")]
        public Vector3 leaveOffset = new Vector3(-0.04f, -0.55f, -0.10f);

        [Tooltip("Giros en grados.")]
        public float windPitch = -30f;

        public float flingPitch = 24f;
        public float yaw = -6f;

        [Tooltip("Hacia dónde sale la anilla.")]
        public Vector3 pinPull = new Vector3(0.09f, 0.02f, 0f);
    }
}
