using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El cuchillo de caza (tecla 6): cada clic, una puñalada de arriba abajo; con <see cref="Arsenal.HoldToAttack"/>,
    /// manteniéndolo apuñala una y otra vez. Al empezar cada puñalada elige al que tenga delante y a mano; al jugador no lo
    /// mueve nunca: acercarse es cosa suya. La primera que entra lo mata (cae como muñeco empujado hacia abajo y atrás); las
    /// siguientes se ensañan con el cuerpo. Sin nadie delante, remata a los caídos o saca chispas a la pared.
    /// Mientras baja, le va diciendo al rig dónde tiene que entrar la hoja. La cámara no se mueve con él.
    /// La maneja <see cref="Arsenal"/>; cómo se ve lo lleva <see cref="KnifeRig"/>.
    /// </summary>
    internal sealed class Knife
    {
        private const float BaseStabDuration = 0.36f;

        /// <summary>Cada metro a un lado cuenta como estos más lejos: se elige al de enfrente, no al que pasa rozando.</summary>
        private const float SideWeight = 2.5f;

        /// <summary>
        /// Lo que alcanza la hoja (m, desde los pies, sin mejoras) y su ángulo. La pantalla llega a unos 43 grados por lado
        /// (16:9): con menos, a quien muere siempre se le ve.
        /// </summary>
        private const float BaseReach = 1.9f;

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

        private float Reach => BaseReach + _arsenal.MeleeReach;

        private float StabDuration => BaseStabDuration * _arsenal.MeleeTime;

        private readonly FirstPersonPlayer _player;
        private Entity _target;
        private int _zone = -1;
        private Vector2 _woundOffset = new Vector2(0f, 1.3f); // A un lado y altura (m), en alguien de estatura normal.
        private bool _wasInHand;
        private bool _held;
        private bool _recovering;
        private float _asked; // Hasta cuándo vale el último clic (ver Arsenal.ClickMemory).

        public Knife(Arsenal arsenal, FirstPersonPlayer player)
        {
            _arsenal = arsenal;
            _player = player;
        }

        /// <summary>0 al empezar la puñalada, 1 cuando se puede dar otra: lo que pinta el anillo del punto de mira.</summary>
        public float Readiness => _arsenal.View.Knife.StabProgress;

        /// <summary>Momento (<c>Time.time</c>) en que se pudo volver a apuñalar.</summary>
        public float RecoveredAt { get; private set; } = -10f;

        /// <param name="inHand">Es el arma elegida y se puede jugar (sin menús ni cinemáticas).</param>
        /// <param name="trigger">Clic apretado.</param>
        /// <param name="repeat">Mantenerlo apretado sigue apuñalando (ver <see cref="Arsenal.HoldToAttack"/>).</param>
        public void Tick(bool inHand, bool trigger, bool repeat)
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
                _recovering = false;
                _travelling = false;
                Visits = 0;
                return;
            }

            if (_recovering && !rig.IsStabbing)
            {
                _recovering = false;
                RecoveredAt = Time.time;
            }

            if (Prestige.Has(PrestigeSkill.Visit))
            {
                Visit(view, rig, trigger);
            }
            else if (((trigger && repeat) || Time.time < _asked) && view.CanAct && !rig.IsStabbing)
            {
                _asked = 0f;
                Begin(view, rig);
            }

            if (rig.IsStriking)
            {
                Aim(view, rig);
            }
        }

        // ------------------------------------------------------------ La visita

        private const float VisitHalfAngle = 60f;
        private const float VisitSideWeight = 1.3f;
        private const float VisitStop = 1.15f; // A qué distancia de él se para.
        private const float VisitWidth = 0.75f;
        private const int VisitsToFast = 14;

        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly List<(Entity agent, float3 point, float along)> _crossed = new List<(Entity, float3, float)>();
        private Vector3 _visitFrom;
        private float _arrives;
        private float _nextVisit;
        private bool _travelling;

        /// <summary>Saltos seguidos, sin quedarse sin nadie a tiro.</summary>
        internal int Visits { get; private set; }

        /// <summary>Con el clic apretado, cada puñalada lleva hasta la siguiente persona. Cada salto seguido es más rápido.</summary>
        private void Visit(WeaponView view, KnifeRig rig, bool trigger)
        {
            if (_travelling && Time.time >= _arrives)
            {
                _travelling = false;
                Arrive(view);
            }

            if (_travelling || Time.time < _nextVisit)
            {
                return;
            }

            if (!trigger)
            {
                if (Time.time > _nextVisit + 0.4f)
                {
                    Visits = 0;
                }

                return;
            }

            if (!view.CanAct)
            {
                return;
            }

            if (!FindNext(view.Eye, out Entity agent, out Vector3 victim))
            {
                Visits = 0;
                if (!rig.IsStabbing)
                {
                    Begin(view, rig); // Nadie a tiro: una puñalada normal.
                    _nextVisit = Time.time + StabDuration;
                }

                return;
            }

            Prestige.Tuning values = Prestige.Values;
            float interval = _arsenal.MeleeTime / Mathf.Max(0.5f, Mathf.Lerp(values.VisitSlow, values.VisitFast, Visits / (float)VisitsToFast));
            Vector3 feet = _player.transform.position;
            _target = agent;
            ChooseZone(view.Eye, agent, victim);
            _visitFrom = feet;
            float travel = interval * 0.6f;
            _player.Dash(victim - Flat(victim - feet) * VisitStop, travel);
            _travelling = true;
            _arrives = Time.time + travel;
            _nextVisit = Time.time + interval;
            _recovering = true;
            rig.Stab(Mathf.Max(interval, 0.14f), () => KnifeImpact.Flesh);
            Visits++;
        }

        /// <summary>El más cercano a donde se mira, sin una pared en medio.</summary>
        private bool FindNext(Transform eye, out Entity agent, out Vector3 victim)
        {
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(eye.forward);
            CrowdCommands.CollectNearestAgents(feet, Prestige.Values.VisitReach + _arsenal.MeleeReach, _near);
            for (int tries = 0; tries < 5; tries++)
            {
                int best = -1;
                float bestScore = float.MaxValue;
                for (int i = 0; i < _near.Count; i++)
                {
                    Vector3 to = Vector3.ProjectOnPlane((Vector3)_near[i].Position - feet, Vector3.up);
                    float angle = Vector3.Angle(forward, to);
                    float score = to.magnitude * (1f + VisitSideWeight * Mathf.Sin(Mathf.Min(angle, 90f) * Mathf.Deg2Rad));
                    if (angle <= VisitHalfAngle && score < bestScore)
                    {
                        best = i;
                        bestScore = score;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                victim = _near[best].Position;
                agent = _near[best].Agent;
                if (Lab.PlagueChain.Clear(eye.position, victim + Vector3.up * 1.3f))
                {
                    return true;
                }

                _near.RemoveAt(best);
            }

            agent = Entity.Null;
            victim = default;
            return false;
        }

        /// <summary>Llega: cae él y todos los que ha cruzado por el camino.</summary>
        private void Arrive(WeaponView view)
        {
            Vector3 feet = _player.transform.position;
            Vector3 along = Flat(feet - _visitFrom);
            if (CrowdCommands.TryGetLivingAgentPosition(_target, out float3 victim) && Vector3.Distance(victim, feet) < 2.8f)
            {
                along = Flat((Vector3)victim - feet);
                Vector3 wound = WoundOf(_target, victim, along);
                if (CrowdCommands.KillWithImpact(_target, wound, (along * 0.9f + Vector3.down * 0.4f) * Impulse, ownSplash: true))
                {
                    StabWounds.Open(wound, (along + Vector3.down * 0.25f).normalized, true, null);
                    view.Knife.BloodLevel++;
                    _arsenal.Sounds.KnifeStab(true);
                    Rumble.Pulse(0.25f, 0.4f, 0.08f);
                }
            }

            CrowdCommands.CollectAgentsInSweep(_visitFrom + Vector3.up * 1.2f, feet + Vector3.up * 1.2f, VisitWidth, 0.6f, _crossed);
            foreach ((Entity agent, float3 point, float _) in _crossed)
            {
                if (agent != _target && CrowdCommands.KillWithSlash(agent, point, along * 2f, Vector3.up))
                {
                    BloodStains.Instance?.Spray(point, along, 1f);
                }
            }

            _target = Entity.Null;
        }

        /// <summary>¿Llega la hoja hasta él y está delante, a la vista?</summary>
        private bool InReach(Vector3 victim, Vector3 feet, Vector3 forward)
        {
            Vector3 offset = victim - feet;
            offset.y = 0f;
            return offset.magnitude <= Reach && Vector3.Angle(forward, Flat(offset)) <= HitHalfAngle;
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
            float distance = Mathf.Max(offset.magnitude, 0.3f);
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
            if (CrowdCommands.TryFindAgentInCone(feet, forward, Reach, HitHalfAngle, out Entity agent, out float3 position, sideWeight: SideWeight))
            {
                _target = agent;
                ChooseZone(view.Eye, agent, position);
            }

            _recovering = true;
            rig.Stab(StabDuration, () => Hit(view));
        }

        private KnifeImpact Hit(WeaponView view)
        {
            Transform eye = view.Eye;
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(eye.forward);

            // El elegido si sigue vivo, a mano y a la vista; si no, el que haya justo delante. Nunca alguien de al lado que no se ve.
            bool found = CrowdCommands.TryGetLivingAgentPosition(_target, out float3 position)
                         && InReach(position, feet, forward);
            Entity agent = _target;
            if (!found)
            {
                found = CrowdCommands.TryFindAgentInCone(feet, forward, Reach, HitHalfAngle, out agent, out position, sideWeight: SideWeight);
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
