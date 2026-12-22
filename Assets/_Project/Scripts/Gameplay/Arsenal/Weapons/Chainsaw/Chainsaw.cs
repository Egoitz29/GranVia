using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La motosierra (arma de prueba, tecla 5; no está en el árbol de mejoras). Cada clic es un tajo (ver
    /// <see cref="ChainsawRig.Swing"/>); mantener solo acelera el motor. Los tajos se encadenan: un clic a medio tajo
    /// deja el siguiente en cola y sale en cuanto la espada empieza a volver. Qué tajo sale:
    /// <list type="bullet">
    /// <item>Apuntando a la cabeza o a las piernas, el horizontal (de derecha a izquierda, plano).</item>
    /// <item>Si no, uno tras otro: vertical, diagonal, horizontal (y vuelta a empezar si se deja de cortar un rato).</item>
    /// </list>
    /// Qué corta lo decide por dónde pasa la espada: el plano que barre en la animación (<see cref="ChainsawRig.CutNormal"/>)
    /// llevado al mundo por la mirada, por el punto de mira a la distancia del peatón. El vertical de lleno lo parte en dos
    /// (<see cref="CrowdCommands.KillWithHalve"/>); rozando un lado se lleva el brazo; los demás cortan por las
    /// articulaciones que cruza el plano (<see cref="CrowdCommands.KillWithSlash"/>, ver DismemberPlanner): el horizontal a
    /// la altura de la cabeza la cabeza, del vientre la cintura y bajo las piernas; el diagonal, en inclinado.
    /// No gasta munición: se calienta y, si se pasa, se cala y hay que volver a tirar de la cuerda. La maneja
    /// <see cref="Arsenal"/>; cómo se ve lo lleva <see cref="ChainsawRig"/>.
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

        /// <summary>Lo que puede haberse alejado el elegido mientras la sierra coge impulso y aún le alcanza (m).</summary>
        private const float ChopSlack = 0.7f;

        private const float Impulse = 3.2f;

        /// <summary>Hasta dónde llega la espada contra una pared (desde los ojos, m).</summary>
        private const float SolidReach = 1.4f;

        private const float ScareRadius = 16f;
        private const float BiteSlowdown = 0.45f;

        /// <summary>Apuntando por encima de esto (m sobre sus pies) sale el horizontal a la cabeza; por debajo de lo otro, a las piernas.</summary>
        private const float HeadAim = 1.45f;

        private const float LegAim = 0.62f;

        /// <summary>Alturas del corte horizontal a la cabeza (lo más bajo) y a las piernas (lo más alto), m sobre sus pies.</summary>
        private const float HeadCut = 1.52f;

        private const float LegCut = 0.5f;

        /// <summary>Vertical: si el plano de la espada pasa a menos de esto del eje del cuerpo, lo parte en dos (m).</summary>
        private const float CenterBand = 0.13f;

        /// <summary>Vertical rozando: a qué distancia del eje pasa el plano (por fuera del tronco, por el hombro).</summary>
        private const float GrazeNear = 0.17f;

        private const float GrazeFar = 0.24f;

        /// <summary>Sin cortar este rato desde el último golpe, el combo vuelve a empezar por el vertical (s).</summary>
        private const float ComboReset = 0.9f;

        private static readonly ChainsawSwingKind[] Combo = { ChainsawSwingKind.Vertical, ChainsawSwingKind.Diagonal, ChainsawSwingKind.Horizontal };

        private readonly Arsenal _arsenal;
        private readonly ChainsawSound _sound;
        private readonly FirstPersonPlayer _player;
        private float _throttle;
        private float _bite;
        private float _nextScare;
        private float _nextSmoke;
        private bool _held;
        private bool _queued;
        private int _combo;
        private float _lastHit = -10f;
        private Entity _victim;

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

        /// <summary>Pruebas: el próximo tajo será este, apunte a donde apunte (una vez).</summary>
        public static ChainsawSwingKind? DebugNextSwing { get; set; }

        /// <summary>Pruebas: qué hizo el último golpe (tajo y corte).</summary>
        public static string LastCut { get; private set; } = "";

        /// <summary>Pruebas: los pies del último cortado y hacia dónde miraba quien cortaba.</summary>
        public static Vector3 LastCutFeet { get; private set; }

        public static Vector3 LastCutForward { get; private set; } = Vector3.forward;

        /// <param name="inHand">Es el arma elegida y se puede jugar (sin menús ni cinemáticas).</param>
        /// <param name="trigger">Clic apretado.</param>
        public void Tick(bool inHand, bool trigger, float deltaTime)
        {
            WeaponView view = _arsenal.View;
            ChainsawRig rig = view.Chainsaw;
            bool ready = inHand && view.CanAct;
            bool press = trigger && !_held;
            _held = trigger;
            if (ready && Stalled)
            {
                rig.StartEngine(StartTime, OnPull);
                ready = false;
                _queued = false;
            }

            // Cada clic, un tajo; a medio tajo queda en cola y sale en cuanto la espada empieza a volver.
            if (ready && press)
            {
                _queued = true;
            }

            if (!inHand)
            {
                _queued = false;
            }

            if (ready && _queued && rig.CanChain)
            {
                _queued = false;
                StartSwing(view, rig);
            }

            // Un tajo empezado se acaba aunque se suelte el clic: el motor sigue a todo gas hasta que vuelve.
            bool gas = (ready && trigger) || (inHand && rig.IsChopping);
            _throttle = Mathf.MoveTowards(_throttle, gas ? 1f : 0f, deltaTime / (gas ? SpinUp : SpinDown));
            _bite = Mathf.MoveTowards(_bite, 0f, deltaTime * 4.5f);
            Heat = Mathf.Clamp01(Heat + (gas ? deltaTime / HeatTime : -deltaTime / CoolTime));

            if (gas && _throttle > 0.5f)
            {
                _player.HoldShake(Mathf.Lerp(0.2f, 0.5f, _bite));
                if (Time.time >= _nextScare)
                {
                    _nextScare = Time.time + 0.4f;
                    CrowdCommands.Scare(_player.transform.position, ScareRadius);
                }
            }

            if (gas && Heat >= 1f && !Stalled)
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

        /// <summary>
        /// Empieza un tajo: elige a quién (el más cercano delante) y qué tajo según a qué altura de su cuerpo se apunta
        /// (ver la clase). Corta al llegar la espada al final del golpe (<see cref="Hit"/>).
        /// </summary>
        private void StartSwing(WeaponView view, ChainsawRig rig)
        {
            Transform eye = view.Eye;
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(eye.forward);
            float aim;
            if (CrowdCommands.TryFindAgentInCone(feet, forward, Reach, HalfAngle, out Entity victim, out float3 position))
            {
                _victim = victim;
                aim = AimPoint(eye, position).y - position.y;
            }
            else
            {
                _victim = Entity.Null;
                aim = AimPoint(eye, feet + forward * 2f).y - feet.y;
            }

            if (Time.time - _lastHit > ComboReset && !rig.IsChopping)
            {
                _combo = 0;
            }

            ChainsawSwingKind kind;
            if (DebugNextSwing.HasValue)
            {
                kind = DebugNextSwing.Value;
                DebugNextSwing = null;
            }
            else if (aim >= HeadAim || aim <= LegAim)
            {
                kind = ChainsawSwingKind.Horizontal;
            }
            else
            {
                kind = Combo[_combo % Combo.Length];
                _combo++;
            }

            rig.Swing(kind, () => Hit(view, rig));
        }

        /// <summary>
        /// La espada llega al final del golpe: corta al elegido (si sigue a tiro; si no, al más cercano) por donde le cruza
        /// el plano de la espada. Solo a uno.
        /// </summary>
        private void Hit(WeaponView view, ChainsawRig rig)
        {
            _lastHit = Time.time;
            Transform eye = view.Eye;
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(eye.forward);
            Entity victim = _victim;
            _victim = Entity.Null;
            if (!CrowdCommands.TryGetLivingAgentPosition(victim, out float3 found)
                || Vector2.Distance(new Vector2(found.x, found.z), new Vector2(feet.x, feet.z)) > Reach + ChopSlack)
            {
                if (!CrowdCommands.TryFindAgentInCone(feet, forward, Reach + ChopSlack, HalfAngle, out victim, out found))
                {
                    LastCut = $"{rig.SwingKind}: al aire";
                    BiteSolid(eye); // No hay nadie: la hoja da en lo que haya.
                    return;
                }
            }

            // El plano de la espada en el mundo: el de la animación, girado con la mirada, y pasa por el punto de mira a la
            // distancia del peatón.
            Vector3 body = found;
            Vector3 normal = (eye.rotation * rig.CutNormal).normalized;
            Vector3 sweep = (eye.rotation * rig.CutSweep).normalized;
            Vector3 aimPoint = AimPoint(eye, body);
            float aimHeight = aimPoint.y - body.y;
            Vector3 push = (sweep * 0.6f + forward * 0.4f).normalized * Impulse;
            Vector3 point;
            string cut;
            if (rig.SwingKind == ChainsawSwingKind.Vertical)
            {
                // De arriba abajo: el plano es vertical. Cuánto se aparta su eje del plano decide: de lleno, partido.
                Vector3 side = Flat(normal);
                if (side.sqrMagnitude < 0.5f)
                {
                    side = Flat(eye.right);
                }

                float offset = Vector3.Dot(body - aimPoint, side);
                float height = Mathf.Clamp(aimHeight, 0.9f, 1.45f);
                if (Mathf.Abs(offset) < CenterBand)
                {
                    point = body + Vector3.up * 1f;
                    CrowdCommands.KillWithHalve(victim, point, forward * Impulse * 0.4f + Vector3.down * 0.6f, side);
                    cut = "partido en dos";
                }
                else
                {
                    // Rozando: el plano pasa por fuera del tronco, por el hombro de ese lado (se lleva el brazo).
                    float graze = Mathf.Clamp(Mathf.Abs(offset), GrazeNear, GrazeFar);
                    point = body - side * (Mathf.Sign(offset) * graze) + Vector3.up * height;
                    CrowdCommands.KillWithSlash(victim, point, push - side * (Mathf.Sign(offset) * 1.2f), side);
                    cut = $"rozando ({offset:+0.00;-0.00} m)";
                }
            }
            else
            {
                // Donde el plano cruza la vertical de su cuerpo; apuntando a la cabeza o a las piernas, a esa altura.
                float height = Mathf.Abs(normal.y) > 0.2f
                    ? aimHeight - Vector3.Dot(new Vector3(normal.x, 0f, normal.z), body - new Vector3(aimPoint.x, body.y, aimPoint.z)) / normal.y
                    : aimHeight;
                if (rig.SwingKind == ChainsawSwingKind.Horizontal)
                {
                    height = aimHeight >= HeadAim ? Mathf.Max(height, HeadCut) : aimHeight <= LegAim ? Mathf.Min(height, LegCut) : height;
                }

                height = Mathf.Clamp(height, 0.3f, 1.66f);
                point = body + Vector3.up * height;
                CrowdCommands.KillWithSlash(victim, point, push, normal);
                cut = $"a {height:0.00} m";
            }

            LastCut = $"{rig.SwingKind}: {cut} (apuntando a {aimHeight:0.00} m; plano de la espada {rig.CutNormal:F2})";
            LastCutFeet = body;
            LastCutForward = forward;

            // La cadena escupe la sangre hacia donde va la espada, hacia arriba y hacia quien la lleva.
            BloodStains.Instance?.Spray(point, (sweep + Vector3.up * 0.5f).normalized, 2.2f);
            BloodStains.Instance?.Spray(point, (Vector3.up * 1.2f - forward * 0.5f).normalized, 1.6f);
            BloodStains.Instance?.Spray(point, (-sweep + Vector3.up * 0.8f).normalized, 1.2f);
            _arsenal.Sounds.CutBody();
            Vector3 kick = Quaternion.Inverse(eye.rotation) * sweep;
            _player.AddRecoil(-0.6f * Mathf.Abs(kick.y), kick.x * 0.8f);
            _player.AddShake(0.25f);
            _bite = 1f;
        }

        /// <summary>Donde la mirada llega a la distancia (en planta) de <paramref name="target"/>.</summary>
        private static Vector3 AimPoint(Transform eye, Vector3 target)
        {
            Vector3 forward = Flat(eye.forward);
            float distance = Mathf.Max(0.3f, Vector3.Dot(target - eye.position, forward));
            return eye.position + eye.forward * (distance / Mathf.Max(0.25f, Vector3.Dot(eye.forward, forward)));
        }

        private static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0f;
            return direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.zero;
        }

        private void BiteSolid(Transform eye)
        {
            if (Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, Reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && (hit.rigidbody != null || hit.distance < SolidReach))
            {
                _arsenal.HitSolid(hit, eye.forward, 3.5f); // Remata a los caídos; contra la piedra, chispas.
                _bite = Mathf.Max(_bite, 0.5f);
            }
        }
    }
}
