using Unity.Entities;

namespace GranVia.Crowd
{
    public sealed partial class CrowdRagdollSystem
    {
        /// <summary>El muñeco de un muerto, para levantarse desde su postura (ver <see cref="CrowdPuppet"/>). Null si cayó lejos o ya lo ha cedido.</summary>
        public static CrowdRagdoll RagdollOf(Entity agent) => Current?.FindSlot(agent)?.Ragdoll;

        /// <summary>A qué velocidad (m/s) se mueve aún el cuerpo de un muerto; 0 si no tiene muñeco.</summary>
        public static float SpeedOf(Entity agent)
        {
            CrowdRagdollSystem ragdolls = Current;
            return ragdolls != null && ragdolls.TryGetBodyMotion(agent, out _, out float speed) ? speed : 0f;
        }
    }
}
