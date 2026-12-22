using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El cuchillo de caza (arma de prueba, tecla 6; no está en el árbol de mejoras): manteniendo el clic apuñala de
    /// arriba abajo una y otra vez. Al empezar cada puñalada busca al que tenga delante y, si está a unos pasos, la
    /// Muerte se le echa encima. La primera que entra lo mata (cae como muñeco empujado hacia abajo y atrás); las
    /// siguientes se ensañan con el cuerpo. Sin nadie delante, remata a los caídos o saca chispas a la pared.
    /// La maneja <see cref="Arsenal"/>; cómo se ve lo lleva <see cref="KnifeRig"/>.
    /// </summary>
    internal sealed class Knife
    {
        private const float StabDuration = 0.36f;

        /// <summary>A quién se le echa encima al empezar la puñalada: hasta dónde (m, desde los pies) y en qué ángulo.</summary>
        private const float LungeReach = 2.6f;

        private const float LungeHalfAngle = 32f;

        /// <summary>Distancia (m, pies a pies) a la que se queda de la víctima tras echársele encima.</summary>
        private const float LungeStop = 0.75f;

        private const float LungeMaxSpeed = 7f;

        /// <summary>Lo que alcanza la hoja al llegar abajo (m, desde los pies) y su ángulo.</summary>
        private const float HitReach = 1.45f;

        private const float HitHalfAngle = 45f;

        /// <summary>Hasta dónde llega contra un cuerpo caído o una pared (desde los ojos, m).</summary>
        private const float SolidReach = 1.6f;

        private const float Impulse = 3.4f;
        private const float ScareRadius = 9f;

        private readonly Arsenal _arsenal;
        private readonly FirstPersonPlayer _player;
        private readonly CharacterController _controller;
        private Entity _target;
        private float _lungeLeft;
        private bool _wasInHand;

        public Knife(Arsenal arsenal, FirstPersonPlayer player)
        {
            _arsenal = arsenal;
            _player = player;
            _controller = player.GetComponent<CharacterController>();
        }

        /// <param name="inHand">Es el arma elegida y se puede jugar (sin menús ni cinemáticas).</param>
        /// <param name="trigger">Clic apretado.</param>
        public void Tick(bool inHand, bool trigger, float deltaTime)
        {
            WeaponView view = _arsenal.View;
            KnifeRig rig = view.Knife;
            if (inHand && !_wasInHand)
            {
                rig.Tossed ??= _arsenal.Sounds.KnifeToss;
                rig.Caught ??= _arsenal.Sounds.KnifeCatch;
                _arsenal.Sounds.KnifeDraw();
            }

            _wasInHand = inHand;
            if (!inHand)
            {
                _lungeLeft = 0f;
                return;
            }

            if (trigger && view.CanAct && !rig.IsStabbing)
            {
                Begin(view, rig);
            }

            Lunge(deltaTime);
        }

        private void Begin(WeaponView view, KnifeRig rig)
        {
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(view.Eye.forward);
            _target = Entity.Null;
            _lungeLeft = 0f;
            if (CrowdCommands.TryFindAgentInCone(feet, forward, LungeReach, LungeHalfAngle, out Entity agent, out float3 position))
            {
                _target = agent;
                float distance = Vector2.Distance(new Vector2(position.x, position.z), new Vector2(feet.x, feet.z));
                if (distance > LungeStop + 0.1f)
                {
                    _lungeLeft = rig.TimeToHit(StabDuration); // Llega justo cuando baja la hoja.
                }
            }

            rig.Stab(StabDuration, () => Hit(view));
            _arsenal.Sounds.KnifeSwish();
        }

        /// <summary>Se echa encima de la víctima elegida al empezar la puñalada (si sigue viva).</summary>
        private void Lunge(float deltaTime)
        {
            if (_lungeLeft <= 0f || _controller == null || !_controller.enabled)
            {
                return;
            }

            _lungeLeft -= deltaTime;
            if (!CrowdCommands.TryGetLivingAgentPosition(_target, out float3 victim))
            {
                _lungeLeft = 0f;
                return;
            }

            Vector3 feet = _player.transform.position;
            Vector3 offset = new Vector3(victim.x - feet.x, 0f, victim.z - feet.z);
            float gap = offset.magnitude - LungeStop;
            if (gap <= 0.02f)
            {
                _lungeLeft = 0f;
                return;
            }

            // Lo que falta, repartido en el tiempo que queda, sin pasar de un arreón de pocos pasos.
            float step = Mathf.Min(gap, Mathf.Min(gap / Mathf.Max(_lungeLeft + deltaTime, deltaTime) * deltaTime, LungeMaxSpeed * deltaTime));
            _controller.Move(offset.normalized * step);
        }

        private void Hit(WeaponView view)
        {
            Transform eye = view.Eye;
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(eye.forward);
            _lungeLeft = 0f;

            // El elegido si sigue vivo y a mano; si no, el que haya justo delante.
            bool found = CrowdCommands.TryGetLivingAgentPosition(_target, out float3 position)
                         && Vector2.Distance(new Vector2(position.x, position.z), new Vector2(feet.x, feet.z)) <= HitReach;
            Entity agent = _target;
            if (!found)
            {
                found = CrowdCommands.TryFindAgentInCone(feet, forward, HitReach, HitHalfAngle, out agent, out position);
            }

            if (found)
            {
                // Entra por arriba del pecho, de arriba abajo y hacia delante: cae hacia atrás doblándose.
                Vector3 toVictim = Flat((Vector3)position - feet);
                Vector3 wound = (Vector3)position + Vector3.up * 1.32f - toVictim * 0.12f;
                Vector3 push = (toVictim * 0.9f + Vector3.down * 0.55f) * Impulse;
                if (CrowdCommands.KillWithImpact(agent, wound, push))
                {
                    view.Knife.BloodLevel++; // La hoja se mancha un poco más con cada muerte.
                    StabWounds.Open(wound, toVictim, true);
                    Bleed(wound, toVictim, 1.6f);
                    _arsenal.Sounds.KnifeFlesh(true);
                    _player.AddRecoil(-0.6f, UnityEngine.Random.Range(-0.3f, 0.3f)); // La vista baja con el golpe.
                    _player.AddShake(0.08f);
                    CrowdCommands.Scare(feet, ScareRadius);
                    _target = Entity.Null;
                    return;
                }
            }

            // Nadie de pie: lo que haya delante y algo abajo (los caídos están en el suelo).
            Vector3 down = Quaternion.AngleAxis(35f, eye.right) * eye.forward;
            if (TryStabSolid(eye.position, eye.forward) || TryStabSolid(eye.position, down))
            {
                return;
            }

            _target = Entity.Null;
        }

        private bool TryStabSolid(Vector3 from, Vector3 direction)
        {
            if (!Physics.Raycast(from, direction, out RaycastHit hit, SolidReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            bool body = hit.rigidbody != null && hit.rigidbody.GetComponentInParent<CrowdRagdoll>() != null;
            if (!body && hit.distance > SolidReach * 0.8f)
            {
                return false;
            }

            _arsenal.HitSolid(hit, direction, 4f); // El muerto que aún cae sangra; contra la piedra, chispas.
            if (body)
            {
                StabWounds.Open(hit.point, direction, false);
                Bleed(hit.point, direction, 0.8f);
                _arsenal.Sounds.KnifeFlesh(false);
                _player.AddShake(0.04f);
            }
            else
            {
                _arsenal.Sounds.KnifeClink();
                _player.AddRecoil(0.4f, 0f);
            }

            return true;
        }

        /// <summary>La sangre de una puñalada (la de todas las muertes, <see cref="BloodStains"/>): hacia quien apuñala y hacia abajo.</summary>
        private static void Bleed(Vector3 wound, Vector3 forward, float amount)
        {
            BloodStains.Instance?.Spray(wound, (Vector3.up * 0.6f - forward).normalized, amount);
            BloodStains.Instance?.Spray(wound, (forward + Vector3.down * 0.4f).normalized, amount * 0.7f);
        }

        private static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0f;
            return direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
        }
    }
}
