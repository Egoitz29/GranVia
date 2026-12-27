using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La ayuda al apuntar con el mando: con la mira encima de alguien a quien se le puede dar, la palanca gira más despacio.
    /// Solo frena, nunca lleva la mira. Y solo los gestos finos: con la palanca a fondo se gira igual de rápido que siempre,
    /// que entre tanta gente la mira está casi siempre encima de alguien. Por eso mismo casi no frena en el gentío, donde pasa
    /// de uno a otro sin hueco y da igual a quién se le dé: es para quien va suelto.
    /// </summary>
    internal static class AimAssist
    {
        /// <summary>Lo que queda de velocidad con el freno entero.</summary>
        private const float Slowest = 0.45f;

        /// <summary>Hasta dónde se inclina la palanca con el freno entero, y desde dónde ya no frena.</summary>
        private const float FineStick = 0.55f;
        private const float FastStick = 0.92f;

        private const float GunRange = 28f; // Más lejos, un cuerpo cruza la mira antes de que dé tiempo a frenar.
        private const float HandRange = 4f;
        private const float LookEvery = 0.03f; // Buscar a quién se apunta recorre a la gente: no hace falta en cada fotograma.
        private const float BrakeSeconds = 0.06f;
        private const float ReleaseSeconds = 0.14f;

        /// <summary>Lo que cuenta pasar de una persona a otra sin hueco, lo que tarda en olvidarse y el freno que queda entre el gentío.</summary>
        private const float CrowdStep = 0.3f;
        private const float CrowdSeconds = 2.5f;
        private const float CrowdBrake = 0.2f;

        private static float _nextLook;
        private static Entity _who;
        private static float _crowd; // De 0 (alguien suelto) a 1 (todos seguidos, sin hueco).

        /// <summary>Cuánto frena ahora mismo, de 0 a 1.</summary>
        internal static float Amount { get; private set; }

        /// <summary>Por cuánto multiplicar el giro de la palanca (<see cref="Controls.PadLook"/>) en este fotograma.</summary>
        public static float Factor(Camera camera)
        {
            float stick = Controls.LookStick;
            float range = GameSettings.AimHelp && camera != null && stick > 0f ? Range() : 0f;
            if (range <= 0f)
            {
                _who = Entity.Null;
            }
            else if (Time.unscaledTime >= _nextLook || Time.unscaledTime < _nextLook - LookEvery)
            {
                _nextLook = Time.unscaledTime + LookEvery;
                Entity who = Pointed(camera.transform, range);
                if (who != _who && who != Entity.Null && _who != Entity.Null)
                {
                    _crowd = Mathf.Min(1f, _crowd + CrowdStep);
                }

                _who = who;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _crowd = Mathf.MoveTowards(_crowd, 0f, dt / CrowdSeconds);
            float brake = _who != Entity.Null ? Mathf.Lerp(1f, CrowdBrake, _crowd) : 0f;
            Amount = Mathf.MoveTowards(Amount, brake, dt / (brake > Amount ? BrakeSeconds : ReleaseSeconds));
            float fine = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FineStick, FastStick, stick));
            return Mathf.Lerp(1f, Slowest, Amount * fine);
        }

        /// <summary>Hasta dónde ayuda lo que se lleva en la mano. Lo que barre o estalla no necesita apuntar a uno.</summary>
        private static float Range()
        {
            Arsenal arsenal = Arsenal.Instance;
            if (arsenal == null)
            {
                return 0f;
            }

            return arsenal.UsingGun || arsenal.UsingMinigun ? GunRange : arsenal.HandFree && !arsenal.WieldsScythe ? HandRange : 0f;
        }

        private static Entity Pointed(Transform eye, float range)
        {
            var ray = new Ray(eye.position, eye.forward);
            float reach = CrowdRagdollSystem.RaycastSolid(ray, out RaycastHit hit, range) ? hit.distance : range;
            return CrowdCommands.TryPickAgent(ray, reach, out Entity who, out float3 _) ? who : Entity.Null;
        }
    }
}
