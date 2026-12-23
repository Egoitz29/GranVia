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

        /// <summary>Los que aún llevan algo puesto o rodando.</summary>
        private readonly CrowdSlotSet _loose = new CrowdSlotSet();

        /// <summary>En el orden del pool: su número es el que pide <see cref="Follow"/>.</summary>
        public void Add(CrowdRagdoll ragdoll) => _ragdolls.Add(ragdoll);

        /// <summary>El muñeco acaba de caer (<see cref="CrowdRagdoll.Activate"/>): se le lleva lo que tenga puesto hasta que se pare.</summary>
        public void Follow(int index) => _loose.Set(index, true);

        private void LateUpdate()
        {
            float deltaTime = Time.deltaTime;
            for (int i = _loose.Next(-1); i >= 0; i = _loose.Next(i))
            {
                if (!_ragdolls[i].StepLoosePieces(deltaTime))
                {
                    _loose.Set(i, false);
                }
            }
        }
    }
}
