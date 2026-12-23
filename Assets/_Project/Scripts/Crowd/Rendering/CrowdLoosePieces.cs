using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// El LateUpdate de todos los muñecos en uno solo: mueve los sombreros y las gafas que siguen puestos o rodando
    /// (ver <see cref="CrowdRagdoll.StepLoosePieces"/>). Va en LateUpdate para que sigan a la cabeza donde la física la acaba de dejar.
    /// </summary>
    public sealed class CrowdLoosePieces : MonoBehaviour
    {
        private readonly List<CrowdRagdoll> _ragdolls = new List<CrowdRagdoll>();

        public void Add(CrowdRagdoll ragdoll) => _ragdolls.Add(ragdoll);

        private void LateUpdate()
        {
            foreach (CrowdRagdoll ragdoll in _ragdolls)
            {
                ragdoll.StepLoosePieces();
            }
        }
    }
}
