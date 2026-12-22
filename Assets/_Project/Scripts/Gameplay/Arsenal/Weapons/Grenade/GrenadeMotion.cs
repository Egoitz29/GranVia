using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los números del lanzamiento de la granada. En Resources/Arsenal/Grenade/GrenadeMotion.asset; se puede cambiar con el juego en
    /// marcha. Lo usa <see cref="GrenadeRig"/>; el gesto es la toma GrenadeThrow.asset (Tools/Blender/tomas_grenade.py).
    /// Posiciones en metros respecto a la cámara de brazos (x derecha, y arriba, z delante).
    /// </summary>
    [CreateAssetMenu(fileName = "GrenadeMotion", menuName = "Gran Vía/Arsenal/Movimiento de la granada")]
    public sealed class GrenadeMotion : ScriptableObject
    {
        [Tooltip("La postura en la mano sobre la que está hecha la toma.")]
        public Vector3 restPosition = new Vector3(0.14f, -0.13f, 0.42f);

        public Vector3 restRotation = new Vector3(0f, -6f, 0f);

        [Tooltip("Lo que dura todo el lanzamiento (s). La suelta a los dos tercios.")]
        [Min(0.1f)] public float duration = 0.66f;
    }
}
