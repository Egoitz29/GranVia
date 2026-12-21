using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La motosierra (arma de prueba, tecla 5; no está en el árbol de mejoras): manteniendo el clic acelera y corta sin
    /// parar a quien tenga justo delante. No gasta munición: se calienta y, si se pasa, se cala y hay que volver a tirar
    /// de la cuerda. La maneja <see cref="Arsenal"/>; cómo se ve lo lleva <see cref="ChainsawRig"/>.
    /// </summary>
    internal sealed class Chainsaw
    {
        private const float SpinUp = 0.3f;
        private const float SpinDown = 0.45f;

        /// <summary>Segundos a todo gas hasta calarse y segundos al ralentí hasta enfriarse del todo.</summary>
        private const float HeatTime = 5f;

        private const float CoolTime = 3.5f;
        private const float StartTime = 1.2f;

        /// <summary>El calor con el que se queda al volver a arrancar.</summary>
        private const float HeatAfterStart = 0.25f;

        private const float Reach = 2.8f;
        private const float HalfAngle = 40f;
        private const float CutInterval = 0.11f;

        /// <summary>Cada mordisco alcanza al más cercano y a los que estén como mucho esto detrás (m).</summary>
        private const float BiteDepth = 0.8f;

        private const float Impulse = 3.2f;

        /// <summary>Hasta dónde llega la espada contra una pared (desde los ojos, m).</summary>
        private const float SolidReach = 1.4f;

        private const float ScareRadius = 16f;
        private const float BiteSlowdown = 0.45f;

        private readonly Arsenal _arsenal;
        private readonly ChainsawSound _sound;
        private readonly FirstPersonPlayer _player;
        private float _throttle;
        private float _bite;
        private float _nextCut;
        private float _nextScare;
        private float _nextSmoke;

        public Chainsaw(Arsenal arsenal, FirstPersonPlayer player)
        {
            _arsenal = arsenal;
            _player = player;
            _sound = new ChainsawSound(arsenal.gameObject);
        }

        /// <summary>0 fría, 1 se cala.</summary>
        public float Heat { get; private set; }

        /// <summary>Calada: hay que arrancarla otra vez.</summary>
        public bool Stalled { get; private set; }

        /// <param name="inHand">Es el arma elegida y se puede jugar (sin menús ni cinemáticas).</param>
        /// <param name="trigger">Clic apretado.</param>
        public void Tick(bool inHand, bool trigger, float deltaTime)
        {
            WeaponView view = _arsenal.View;
            ChainsawRig rig = view.Chainsaw;
            bool ready = inHand && view.CanAct;
            if (ready && Stalled)
            {
                rig.StartEngine(StartTime, OnPull);
                ready = false;
            }

            bool gas = ready && trigger;
            _throttle = Mathf.MoveTowards(_throttle, gas ? 1f : 0f, deltaTime / (gas ? SpinUp : SpinDown));
            _bite = Mathf.MoveTowards(_bite, 0f, deltaTime * 4.5f);
            Heat = Mathf.Clamp01(Heat + (gas ? deltaTime / HeatTime : -deltaTime / CoolTime));

            if (gas && _throttle > 0.8f)
            {
                _player.HoldShake(Mathf.Lerp(0.2f, 0.5f, _bite));
                if (Time.time >= _nextCut)
                {
                    _nextCut = Time.time + CutInterval;
                    Cut(view);
                }

                if (Time.time >= _nextScare)
                {
                    _nextScare = Time.time + 0.4f;
                    CrowdCommands.Scare(_player.transform.position, ScareRadius);
                }
            }

            if (gas && Heat >= 1f)
            {
                Stalled = true;
                _sound.Stall();
                for (int i = 0; i < 4; i++)
                {
                    _arsenal.Effects.Exhaust(rig.Exhaust, view.Eye.forward, 1f);
                }
            }

            bool running = inHand && !Stalled;
            if (running && view.CanAct && Time.time >= _nextSmoke)
            {
                _nextSmoke = Time.time + Mathf.Lerp(0.45f, 0.09f, _throttle);
                _arsenal.Effects.Exhaust(rig.Exhaust, view.Eye.forward, Mathf.Max(_throttle * 0.6f, Heat));
            }

            rig.Running = running;
            rig.Throttle = _throttle;
            rig.Bite = _bite;
            _player.Slowdown = _bite * BiteSlowdown;
            _sound.Tick(running, _throttle, _bite, Heat, Time.unscaledDeltaTime);
        }

        private void OnPull(int step)
        {
            if (step < 3)
            {
                _sound.Pull(step == 2);
                return;
            }

            Stalled = false;
            Heat = Mathf.Min(Heat, HeatAfterStart);
        }

        private void Cut(WeaponView view)
        {
            Transform eye = view.Eye;
            Vector3 feet = _player.transform.position;
            Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            if (CrowdCommands.TryFindAgentInCone(feet, forward, Reach, HalfAngle, out _, out Unity.Mathematics.float3 nearest))
            {
                // El tajo va de lado a lado, con otra inclinación en cada mordisco.
                float distance = Vector2.Distance(new Vector2(nearest.x, nearest.z), new Vector2(feet.x, feet.z));
                float side = Random.value < 0.5f ? -1f : 1f;
                Vector3 cutNormal = Quaternion.AngleAxis(Random.Range(-34f, 34f), forward) * Vector3.up;
                Vector3 push = (forward + eye.right * (side * 0.7f)).normalized;
                CrowdCommands.KillInArc(feet, forward, Mathf.Min(distance + BiteDepth, Reach), HalfAngle, push, Impulse, feet.y + 1.1f, cutNormal);

                // La cadena escupe la sangre hacia los lados y hacia quien la lleva.
                Vector3 wound = (Vector3)nearest + Vector3.up * 1.1f;
                BloodStains.Instance?.Spray(wound, (eye.right * side + Vector3.up * 0.7f).normalized, 2f);
                BloodStains.Instance?.Spray(wound, (Vector3.up - forward * 0.8f).normalized, 1.4f);
                _arsenal.Sounds.CutBody();
                _player.AddRecoil(0.12f, side * 0.35f);
                _bite = 1f;
                return;
            }

            if (Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, Reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && (hit.rigidbody != null || hit.distance < SolidReach))
            {
                _arsenal.HitSolid(hit, eye.forward, 3.5f); // Remata a los caídos; contra la piedra, chispas.
                _bite = Mathf.Max(_bite, 0.5f);
            }
        }
    }
}
