using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El cuchillo de caza (tecla 6): cada clic, una puñalada de arriba abajo; con <see cref="Arsenal.HoldToAttack"/>,
    /// manteniéndolo apuñala una y otra vez. Al empezar cada puñalada busca al que tenga delante y, si está a unos pasos, la
    /// Muerte se le echa encima. La primera que entra lo mata (cae como muñeco empujado hacia abajo y atrás); las
    /// siguientes se ensañan con el cuerpo. Sin nadie delante, remata a los caídos o saca chispas a la pared.
    /// Mientras baja, le va diciendo al rig dónde tiene que entrar la hoja. La cámara no se mueve con él.
    /// La maneja <see cref="Arsenal"/>; cómo se ve lo lleva <see cref="KnifeRig"/>.
    /// </summary>
    internal sealed class Knife
    {
        private const float BaseStabDuration = 0.36f;

        /// <summary>A quién se le echa encima al empezar la puñalada: hasta dónde (m, desde los pies) y en qué ángulo.</summary>
        private const float LungeReach = 3.1f;

        private const float LungeHalfAngle = 24f;

        /// <summary>Cada metro a un lado cuenta como estos más lejos: se elige al de enfrente, no al que pasa rozando.</summary>
        private const float SideWeight = 2.5f;

        /// <summary>Distancia (m, pies a pies) a la que se queda de la víctima: con sitio para verla morir, no pegado a su cara.</summary>
        private const float LungeStop = 1.2f;

        private const float LungeMaxSpeed = 7f;

        /// <summary>Lo que corre de más (m/s) por cada metro de alcance mejorado: si no, no llegaría a tiempo.</summary>
        private const float LungeSpeedPerMeter = 5f;

        /// <summary>Más cerca que esto (m) no se le ve morir: se retrocede hasta ahí mientras baja la hoja, a esta velocidad (m/s).</summary>
        private const float TooClose = 0.85f;

        private const float BackStepSpeed = 3f;

        /// <summary>
        /// Lo que alcanza la hoja al llegar abajo (m, desde los pies) y su ángulo. La pantalla llega a unos 43 grados por lado
        /// (16:9): con menos, a quien muere siempre se le ve.
        /// </summary>
        private const float HitReach = 1.9f;

        private const float HitHalfAngle = 26f;

        /// <summary>Hasta dónde llega contra un cuerpo caído y contra una pared (desde los ojos, m).</summary>
        private const float BodyReach = 2.1f;

        private const float WallReach = 1.3f;

        private const float Impulse = 3.4f;
        private const float ScareRadius = 9f;

        /// <summary>Un sitio donde clavarla: altura (m, en alguien de estatura normal), a qué lado y cuánto toca.</summary>
        private readonly struct Zone
        {
            public readonly float Height;
            public readonly float Side;
            public readonly float Weight;

            public Zone(float height, float side, float weight)
            {
                Height = height;
                Side = side;
                Weight = weight;
            }
        }

        private static readonly Zone[] Zones =
        {
            new Zone(1.60f, 0f, 1.5f), // Cabeza.
            new Zone(1.42f, 0.02f, 0.8f), // Cuello.
            new Zone(1.33f, -0.16f, 0.7f), // Hombros.
            new Zone(1.33f, 0.16f, 0.7f),
            new Zone(1.24f, -0.07f, 1f), // Pecho.
            new Zone(1.20f, 0.08f, 1f),
            new Zone(1.02f, 0f, 1f), // Tripa.
        };

        /// <summary>Lo que se mueve cada puñalada dentro de su sitio (m).</summary>
        private const float ZoneJitter = 0.03f;

        /// <summary>Hasta cuánto por debajo o por encima del centro de la pantalla (grados) se clava: lo que no se vería no toca.</summary>
        private const float ZoneView = 17f;

        /// <summary>Lo que tira el sitio al que se mira (grados): cuanto menor, más manda la puntería.</summary>
        private const float ZoneAim = 20f;

        private readonly Arsenal _arsenal;

        private float StabDuration => BaseStabDuration * _arsenal.MeleeTime;

        private readonly FirstPersonPlayer _player;
        private readonly CharacterController _controller;
        private Entity _target;
        private int _zone = -1;
        private Vector2 _woundOffset = new Vector2(0f, 1.3f); // A un lado y altura (m), en alguien de estatura normal.
        private float _lungeLeft;
        private bool _wasInHand;
        private bool _held;
        private bool _recovering;
        private float _asked; // Hasta cuándo vale el último clic (ver Arsenal.ClickMemory).

        public Knife(Arsenal arsenal, FirstPersonPlayer player)
        {
            _arsenal = arsenal;
            _player = player;
            _controller = player.GetComponent<CharacterController>();
        }

        /// <summary>0 al empezar la puñalada, 1 cuando se puede dar otra: lo que pinta el anillo del punto de mira.</summary>
        public float Readiness => _arsenal.View.Knife.StabProgress;

        /// <summary>Momento (<c>Time.time</c>) en que se pudo volver a apuñalar.</summary>
        public float RecoveredAt { get; private set; } = -10f;

        /// <param name="inHand">Es el arma elegida y se puede jugar (sin menús ni cinemáticas).</param>
        /// <param name="trigger">Clic apretado.</param>
        /// <param name="repeat">Mantenerlo apretado sigue apuñalando (ver <see cref="Arsenal.HoldToAttack"/>).</param>
        public void Tick(bool inHand, bool trigger, bool repeat, float deltaTime)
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
            if (trigger && !_held)
            {
                _asked = Time.time + Arsenal.ClickMemory;
            }

            _held = trigger;
            if (!inHand)
            {
                _asked = 0f;
                _lungeLeft = 0f;
                _recovering = false;
                return;
            }

            if (_recovering && !rig.IsStabbing)
            {
                _recovering = false;
                RecoveredAt = Time.time;
            }

            if (((trigger && repeat) || Time.time < _asked) && view.CanAct && !rig.IsStabbing)
            {
                _asked = 0f;
                Begin(view, rig);
            }

            Lunge(deltaTime);
            if (rig.IsStriking)
            {
                StepBack(deltaTime);
                Aim(view, rig);
            }
        }

        /// <summary>Con la víctima encima da un paso atrás, para que se la vea caer. La cámara no se toca.</summary>
        private void StepBack(float deltaTime)
        {
            if (!CrowdCommands.TryGetLivingAgentPosition(_target, out float3 victim))
            {
                return;
            }

            Vector3 offset = (Vector3)victim - _player.transform.position;
            offset.y = 0f;
            float close = TooClose - offset.magnitude;
            if (close > 0f && _controller != null && _controller.enabled)
            {
                _controller.Move(Flat(offset) * -Mathf.Min(close, BackStepSpeed * deltaTime));
            }
        }

        /// <summary>¿Llega la hoja hasta él y está delante, a la vista?</summary>
        private static bool InReach(Vector3 victim, Vector3 feet, Vector3 forward)
        {
            Vector3 offset = victim - feet;
            offset.y = 0f;
            return offset.magnitude <= HitReach && Vector3.Angle(forward, Flat(offset)) <= HitHalfAngle;
        }

        /// <summary>Mientras baja la hoja: la herida de la víctima o, sin víctima, el cuerpo o la pared que haya delante.</summary>
        private void Aim(WeaponView view, KnifeRig rig)
        {
            if (CrowdCommands.TryGetLivingAgentPosition(_target, out float3 victim))
            {
                AimAt(rig, _target, victim, _player.transform.position);
            }
            else if (TryFindSolid(view.Eye, out RaycastHit hit, out _, out bool body))
            {
                rig.Aim(hit.point, hit.normal, body);
            }
            else
            {
                rig.ClearAim();
            }
        }

        /// <summary>
        /// Dónde se le clava esta vez: al azar entre los sitios que se ven en pantalla, con más papeletas cuanto más cerca de
        /// adonde se mira, y sin repetir el de antes.
        /// </summary>
        private void ChooseZone(Transform eye, Entity agent, Vector3 victim)
        {
            float scale = CrowdCommands.GetAgentScale(agent);
            Vector3 offset = victim - eye.position;
            float feet = offset.y;
            offset.y = 0f;
            float distance = Mathf.Clamp(offset.magnitude, TooClose, LungeStop);
            float lookDown = -Mathf.Asin(Mathf.Clamp(eye.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            var weights = new float[Zones.Length];
            float total = 0f, closest = float.MaxValue;
            int chosen = 0;
            for (int i = 0; i < Zones.Length; i++)
            {
                float below = Mathf.Atan2(-(feet + Zones[i].Height * scale), distance) * Mathf.Rad2Deg - lookDown;
                if (Mathf.Abs(below) < closest)
                {
                    closest = Mathf.Abs(below);
                    chosen = i; // Si no se ve ninguno, el que menos se sale.
                }

                if (i != _zone && Mathf.Abs(below) <= ZoneView)
                {
                    weights[i] = Zones[i].Weight * Mathf.Exp(-(below / ZoneAim) * (below / ZoneAim));
                    total += weights[i];
                }
            }

            float pick = UnityEngine.Random.value * total;
            for (int i = 0; i < weights.Length && total > 0f; i++)
            {
                if (weights[i] > 0f)
                {
                    chosen = i;
                    pick -= weights[i];
                    if (pick <= 0f)
                    {
                        break;
                    }
                }
            }

            _zone = chosen;
            _woundOffset = new Vector2(Zones[chosen].Side, Zones[chosen].Height) + UnityEngine.Random.insideUnitCircle * ZoneJitter;
        }

        private void AimAt(KnifeRig rig, Entity agent, Vector3 victim, Vector3 feet)
        {
            Vector3 toVictim = Flat(victim - feet);
            rig.Aim(WoundOf(agent, victim, toVictim), -toVictim, true);
        }

        /// <summary>El sitio elegido, según lo alto que sea.</summary>
        private Vector3 WoundOf(Entity agent, Vector3 victim, Vector3 toVictim)
        {
            float scale = CrowdCommands.GetAgentScale(agent);
            return victim + (Vector3.up * _woundOffset.y + Vector3.Cross(Vector3.up, toVictim) * _woundOffset.x - toVictim * 0.12f) * scale;
        }

        private void Begin(WeaponView view, KnifeRig rig)
        {
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(view.Eye.forward);
            _target = Entity.Null;
            _lungeLeft = 0f;
            if (CrowdCommands.TryFindAgentInCone(feet, forward, LungeReach + _arsenal.MeleeReach, LungeHalfAngle, out Entity agent, out float3 position, sideWeight: SideWeight))
            {
                _target = agent;
                ChooseZone(view.Eye, agent, position);
                float distance = Vector2.Distance(new Vector2(position.x, position.z), new Vector2(feet.x, feet.z));
                if (distance > LungeStop + 0.1f)
                {
                    _lungeLeft = rig.TimeToHit(StabDuration); // Llega justo cuando baja la hoja.
                }
            }

            _recovering = true;
            rig.Stab(StabDuration, () => Hit(view));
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
            float step = Mathf.Min(gap, Mathf.Min(gap / Mathf.Max(_lungeLeft + deltaTime, deltaTime) * deltaTime, (LungeMaxSpeed + LungeSpeedPerMeter * _arsenal.MeleeReach) / _arsenal.MeleeTime * deltaTime));
            _controller.Move(offset.normalized * step);
        }

        private KnifeImpact Hit(WeaponView view)
        {
            Transform eye = view.Eye;
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(eye.forward);
            _lungeLeft = 0f;

            // El elegido si sigue vivo, a mano y a la vista; si no, el que haya justo delante. Nunca alguien de al lado que no se ve.
            bool found = CrowdCommands.TryGetLivingAgentPosition(_target, out float3 position)
                         && InReach(position, feet, forward);
            Entity agent = _target;
            if (!found)
            {
                found = CrowdCommands.TryFindAgentInCone(feet, forward, HitReach, HitHalfAngle, out agent, out position, sideWeight: SideWeight);
                if (found)
                {
                    ChooseZone(eye, agent, position);
                }
            }

            if (found)
            {
                // De arriba abajo y hacia delante: cae hacia atrás doblándose.
                Vector3 toVictim = Flat((Vector3)position - feet);
                Vector3 wound = WoundOf(agent, position, toVictim);
                Vector3 push = (toVictim * 0.9f + Vector3.down * 0.55f) * Impulse;
                if (CrowdCommands.KillWithImpact(agent, wound, push, ownSplash: true))
                {
                    AimAt(view.Knife, agent, position, feet);
                    view.Knife.BloodLevel++; // La hoja se mancha un poco más con cada muerte.
                    StabWounds.Open(wound, (toVictim + Vector3.down * 0.25f).normalized, true, view.Knife.Follow);
                    Rumble.Pulse(0.35f, 0.6f, 0.12f);
                    _arsenal.Sounds.KnifeStab(true);
                    CrowdCommands.Scare(feet, ScareRadius);
                    _target = Entity.Null;
                    return KnifeImpact.Flesh;
                }
            }

            // Nadie de pie: lo que haya delante y algo abajo (los caídos están en el suelo).
            _target = Entity.Null;
            if (!TryFindSolid(eye, out RaycastHit hit, out Vector3 direction, out bool body))
            {
                view.Knife.ClearAim();
                _arsenal.Sounds.KnifeMiss();
                return KnifeImpact.Miss;
            }

            view.Knife.Aim(hit.point, hit.normal, body);
            _arsenal.HitSolid(hit, direction, 4f); // El muerto que aún cae sangra; contra la piedra, chispas.
            if (body)
            {
                StabWounds.Open(hit.point, direction, false, view.Knife.Follow);
                Rumble.Pulse(0.2f, 0.5f, 0.1f);
                _arsenal.Sounds.KnifeStab(false);
            }
            else
            {
                _arsenal.Sounds.KnifeClink();
            }

            return body ? KnifeImpact.Flesh : KnifeImpact.Solid;
        }

        /// <summary>El cuerpo caído o la pared al alcance de la hoja: de frente o, si no, algo más abajo.</summary>
        private static bool TryFindSolid(Transform eye, out RaycastHit hit, out Vector3 direction, out bool body)
        {
            direction = eye.forward;
            if (TryFindSolid(eye.position, direction, out hit, out body))
            {
                return true;
            }

            direction = Quaternion.AngleAxis(35f, eye.right) * eye.forward;
            return TryFindSolid(eye.position, direction, out hit, out body);
        }

        private static bool TryFindSolid(Vector3 from, Vector3 direction, out RaycastHit hit, out bool body)
        {
            body = false;
            if (!Physics.Raycast(from, direction, out hit, BodyReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            body = hit.rigidbody != null && hit.rigidbody.GetComponentInParent<CrowdRagdoll>() != null;
            return body || hit.distance <= WallReach;
        }

        private static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0f;
            return direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
        }
    }
}
