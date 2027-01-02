using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La motosierra (tecla 5). El clic da un tajo (ver <see cref="ChainsawRig.Swing"/>). Se encadenan: un clic a medio tajo deja
    /// el siguiente en cola y sale en cuanto la espada empieza a volver. Con <see cref="Arsenal.HoldToAttack"/>, mantenerlo apretado
    /// hace lo mismo que ir clicando: los mismos tajos, en el mismo orden y al mismo ritmo, acierten o no.
    /// Cada tajo corta a todos los que haya delante a su alcance. Qué tajo sale:
    /// <list type="bullet">
    /// <item>Apuntando a la cabeza o a las piernas, el horizontal (de derecha a izquierda, plano).</item>
    /// <item>Si no, uno tras otro: vertical, diagonal, horizontal (y vuelta a empezar si se deja de cortar un rato).</item>
    /// </list>
    /// Qué corta lo decide por dónde pasa la espada: el plano que barre en la animación (<see cref="ChainsawRig.CutNormal"/>)
    /// llevado al mundo por la mirada, por el punto de mira a la distancia del peatón. El vertical siempre lo parte en dos
    /// (<see cref="CrowdCommands.KillWithHalve"/>), aunque le pase por un lado; los demás cortan por las
    /// articulaciones que cruza el plano (<see cref="CrowdCommands.KillWithSlash"/>, ver DismemberPlanner): el horizontal a
    /// la altura de la cabeza la cabeza, del vientre la cintura y bajo las piernas; el diagonal, en inclinado.
    /// No gasta munición: dando tajos se calienta siempre al mismo paso, corte a alguien o no, y parada se enfría; si llega al tope se
    /// sobrecalienta: no corta hasta que la barra baja del todo, y entonces hay que volver a tirar de la cuerda. La maneja
    /// <see cref="Arsenal"/>; cómo se ve lo lleva <see cref="ChainsawRig"/>.
    /// </summary>
    internal sealed class Chainsaw
    {
        private const float SpinUp = 0.3f;
        private const float SpinDown = 0.45f;

        /// <summary>Segundos a todo gas hasta calarse y segundos al ralentí hasta enfriarse del todo.</summary>
        private const float HeatTime = 10f;

        private const float CoolTime = 3.5f;

        /// <summary>Sobrecalentada: lo que tarda la barra en bajar del todo, sin poder cortar.</summary>
        private const float OverheatTime = 3f;
        private const float StartTime = 1.2f;

        private const float BaseReach = 2.8f;
        private const float HalfAngle = 40f;

        /// <summary>Lo que puede haberse alejado el elegido mientras la sierra coge impulso y aún le alcanza (m).</summary>
        private const float ChopSlack = 0.7f;

        private const float Impulse = 3.2f;

        /// <summary>Hasta dónde llega la espada contra una pared (desde los ojos, m).</summary>
        private const float SolidReach = 1.4f;

        private const float ScareRadius = 16f;
        private const float BiteSlowdown = 0.5f;

        /// <summary>Lo que tarda en soltar cada cuerpo (1/s).</summary>
        private const float BiteFade = 4.5f;

        /// <summary>Apuntando por encima de esto (m sobre sus pies) sale el horizontal a la cabeza; por debajo de lo otro, a las piernas.</summary>
        private const float HeadAim = 1.45f;

        private const float LegAim = 0.62f;

        /// <summary>Alturas del corte horizontal a la cabeza (lo más bajo) y a las piernas (lo más alto), m sobre sus pies.</summary>
        private const float HeadCut = 1.52f;

        private const float LegCut = 0.5f;

        /// <summary>Sin cortar este rato desde el último golpe, el combo vuelve a empezar por el vertical (s).</summary>
        private const float ComboReset = 0.9f;

        private static readonly ChainsawSwingKind[] Combo = { ChainsawSwingKind.Vertical, ChainsawSwingKind.Diagonal, ChainsawSwingKind.Horizontal };

        private float Reach => BaseReach + _arsenal.MeleeReach;

        private readonly Arsenal _arsenal;
        private readonly ChainsawSound _sound;
        private readonly FirstPersonPlayer _player;
        private float _throttle;
        private float _bite;
        private float _nextScare;
        private float _nextSmoke;
        private bool _held;
        private float _asked; // Hasta cuándo vale el último clic (ver Arsenal.ClickMemory).
        private bool _queued;
        private int _combo;
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private float _lastHit = -10f;
        private Entity _victim;

        public Chainsaw(Arsenal arsenal, FirstPersonPlayer player)
        {
            _arsenal = arsenal;
            _player = player;
            _sound = new ChainsawSound(arsenal.gameObject);
        }

        /// <summary>0 fría, 1 se sobrecalienta.</summary>
        public float Heat { get; private set; }

        /// <summary>Pruebas: la pone así de caliente.</summary>
        public void DebugHeat(float heat) => Heat = heat;

        /// <summary>Sobrecalentada: no corta hasta que se enfría del todo y se arranca otra vez.</summary>
        public bool Stalled { get; private set; }

        /// <summary>Pruebas: el próximo tajo será este, apunte a donde apunte (una vez).</summary>
        public static ChainsawSwingKind? DebugNextSwing { get; set; }

        /// <summary>Pruebas: qué hizo el último golpe (tajo y corte).</summary>
        public static string LastCut => _lastCut.Kind == null ? "" : _lastCut.Missed ? $"{_lastCut.Kind}: al aire"
            : $"{_lastCut.Kind}: {(_lastCut.Kind == ChainsawSwingKind.Vertical ? $"partido en dos (a {_lastCut.At:+0.00;-0.00} m de su eje)" : $"a {_lastCut.At:0.00} m")} (apuntando a {_lastCut.Aim:0.00} m; plano de la espada {_lastCut.Plane:F2})";

        /// <summary>Los números de <see cref="LastCut"/>: el texto solo se escribe si una captura lo pide, no en cada corte.</summary>
        private static (ChainsawSwingKind? Kind, bool Missed, float At, float Aim, Vector3 Plane) _lastCut;

        /// <summary>Pruebas: los pies del último cortado y hacia dónde miraba quien cortaba.</summary>
        public static Vector3 LastCutFeet { get; private set; }

        public static Vector3 LastCutForward { get; private set; } = Vector3.forward;

        /// <summary>Pruebas: cuántos ha cortado y cuántas veces se ha calado.</summary>
        public static int TotalCuts { get; private set; }

        public static int TotalStalls { get; private set; }

        /// <param name="inHand">Es el arma elegida y se puede jugar (sin menús ni cinemáticas).</param>
        /// <param name="trigger">Clic apretado.</param>
        /// <param name="repeat">Mantenerlo apretado sigue dando tajos (ver <see cref="Arsenal.HoldToAttack"/>).</param>
        public void Tick(bool inHand, bool trigger, bool repeat, float deltaTime)
        {
            WeaponView view = _arsenal.View;
            ChainsawRig rig = view.Chainsaw;
            rig.Pulled ??= _sound.Pull;
            rig.Caught ??= OnCaught;
            bool ready = inHand && view.CanAct;
            bool press = trigger && !_held;
            _held = trigger;
            _asked = !inHand || Stalled ? 0f : press ? Time.time + Arsenal.ClickMemory : _asked;
            if (ready && Stalled)
            {
                if (Heat <= 0f && !rig.Cold) // Recién sacada ya la está arrancando.
                {
                    rig.StartEngine(StartTime);
                }

                ready = false;
                _queued = false;
            }

            // Cada clic, un tajo; a medio tajo queda en cola y sale en cuanto la espada empieza a volver. Mantenerlo es un clic tras otro.
            bool wild = Prestige.Has(PrestigeSkill.NoBrakes);
            bool holding = trigger && (repeat || wild);
            bool canal = Prestige.Has(PrestigeSkill.Canal);
            bool charging = canal && ChargeCanal(view, rig, ready, trigger, inHand, deltaTime);
            if (ready && Time.time < _asked)
            {
                _asked = 0f;
                _queued = true;
            }

            if (!inHand || canal)
            {
                _queued = false; // En canal, el tajo sale al soltar.
            }

            if (ready && !canal && (_queued || holding) && rig.CanChain)
            {
                _queued = false;
                StartSwing(view, rig);
            }

            // Un tajo empezado se acaba aunque se suelte el clic: el motor sigue a todo gas hasta que vuelve.
            bool gas = !Stalled && ((ready && holding && !canal) || charging || (inHand && rig.IsChopping));
            _throttle = Mathf.MoveTowards(_throttle, gas ? 1f : 0f, deltaTime / (gas ? SpinUp : SpinDown));
            _bite = Mathf.MoveTowards(_bite, 0f, deltaTime * BiteFade);
            bool ride = wild && gas && holding && ready;
            Ride(view, rig, ride, deltaTime);
            bool cool = (ride || canal) && Time.time - _lastRideKill < (canal ? CanalPatience : RidePatience); // Mientras mate, no se calienta.
            Heat = Mathf.Clamp01(Heat + (gas && !cool ? deltaTime / HeatTime : -deltaTime / (Stalled ? OverheatTime : CoolTime)));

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
                TotalStalls++;
                _sound.Stall();
                for (int i = 0; i < 4; i++)
                {
                    _arsenal.Effects.Exhaust(rig.Exhaust, view.Eye.forward, 1f);
                }
            }

            bool running = inHand && !Stalled && !rig.Cold;
            if ((running || (inHand && Heat > 0f)) && view.CanAct && Time.time >= _nextSmoke)
            {
                _nextSmoke = Time.time + Mathf.Lerp(0.45f, 0.09f, Mathf.Max(_throttle, rig.StartRev, Stalled ? Heat : 0f));
                _arsenal.Effects.Exhaust(rig.Exhaust, view.Eye.forward, Mathf.Max(_throttle * 0.6f, Heat));
            }

            rig.Running = running;
            rig.Throttle = _throttle;
            rig.Bite = _bite;
            _player.Slowdown = ride ? 0f : _bite * BiteSlowdown;
            _sound.Tick(running, Mathf.Max(_throttle, rig.StartRev), _bite, Heat, Time.unscaledDeltaTime);
        }

        // ------------------------------------------------------------ Abrir en canal

        private const float CanalPatience = 2.5f;

        private bool _canalArmed; // Apretado desde que la sierra podía: así no se carga con el clic de antes.

        /// <summary>Una habilidad suya acaba de cortar a alguien lejos de la mano: también cuenta para no calentarse.</summary>
        internal void Fed() => _lastRideKill = Time.time;

        /// <summary>Lo que suena al cortar a alguien.</summary>
        internal void CutSound() => _sound.Cut();

        /// <summary>Coge fuerza mientras se aprieta; al soltar, o al tope, da el tajo que abre la calle. Devuelve si está cargando.</summary>
        private bool ChargeCanal(WeaponView view, ChainsawRig rig, bool ready, bool trigger, bool inHand, float deltaTime)
        {
            if (PrestigeRunner.Instance == null)
            {
                return false;
            }

            CanalSkill canal = PrestigeRunner.Instance.Canal;
            if (!inHand || Stalled)
            {
                canal.Charge = 0f;
                _canalArmed = false;
                return false;
            }

            if (ready && rig.CanChain && (trigger || Time.time < _asked))
            {
                _canalArmed = true;
                canal.Charge = Mathf.Clamp01(canal.Charge + deltaTime / Mathf.Max(0.1f, Prestige.Values.CanalTime * _arsenal.MeleeTime));
            }

            if (!_canalArmed || (trigger && canal.Charge < 1f))
            {
                return _canalArmed;
            }

            float charge = canal.Charge;
            canal.Charge = 0f;
            _canalArmed = false;
            _asked = 0f;
            StartSwing(view, rig, ChainsawSwingKind.Vertical, () => canal.Launch(_arsenal, charge));
            return false;
        }

        // ------------------------------------------------------------ Sin frenos

        /// <summary>Desde qué parte de lo que puede acelerar se derrapa al soltar.</summary>
        internal const float SkidShare = 0.4f;

        private const int SkidMost = 40;

        private const float RidePatience = 1.2f;
        private const float RideTick = 0.06f;
        private const float RideHalfAngle = 70f;
        private const int RideMostPerTick = 12;

        private static readonly Vector3[] RideNormals = { Vector3.right, new Vector3(0.7f, 0.7f, 0f), Vector3.up };
        private static readonly Vector3[] RideSweeps = { Vector3.down, new Vector3(-0.7f, -0.7f, 0f), Vector3.left };

        private float _lastRideKill = -10f;
        private float _rideExtra;
        private float _nextRideCut;
        private float _stuck;
        private int _rideCuts;

        /// <summary>«Sin frenos»: a cuánto tira la sierra ahora (m/s); 0 si no tira.</summary>
        internal float RideSpeed { get; private set; }

        /// <summary>0..1: lo que ha ganado ya de lo que puede acelerar.</summary>
        internal float RideShare => Mathf.Clamp01(_rideExtra / Mathf.Max(0.1f, Prestige.Values.RideMax - Prestige.Values.RideSpeed));

        private float _nextRush;

        /// <summary>Clava la sierra y da la vuelta: un tajo en redondo, más grande cuanto más lanzado iba.</summary>
        private void Skid(WeaponView view, ChainsawRig rig)
        {
            float share = RideShare;
            _rideExtra = 0f;
            if (share < SkidShare || !_arsenal.UsingChainsaw || GameInput.MenuOpen)
            {
                return;
            }

            Transform eye = view.Eye;
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(eye.forward);
            float reach = Mathf.Lerp(0.6f, 1f, share) * Prestige.Values.RideSkid + _arsenal.MeleeReach;
            MoonArc.Spawn(feet, forward, reach, 180f);
            InkFx.Instance.Enso(feet + Vector3.up * 0.05f, reach * 0.3f, reach * 0.9f, 0.3f, InkFx.ShadowViolet, 0.14f, 0.12f, 0.4f);
            for (int i = 0; i < 10; i++)
            {
                Vector3 out_ = Quaternion.Euler(0f, i * 36f, 0f) * forward;
                InkFx.Instance.Smoke(feet + out_ * (reach * 0.55f) + Vector3.up * 0.3f, 1, 0.3f, new Vector2(0.6f, 1.1f), new Vector2(0.4f, 0.7f), out_ * 2.5f + Vector3.up * 0.6f, InkFx.Hex(0x6A54B0));
            }

            CrowdCommands.CollectNearestAgents(feet, reach, _near);
            for (int i = 0; i < _near.Count && i < SkidMost; i++)
            {
                Vector3 out_ = Flat((Vector3)_near[i].Position - feet);
                Vector3 point = (Vector3)_near[i].Position + Vector3.up * UnityEngine.Random.Range(0.8f, 1.2f);
                CrowdCommands.KillWithImpact(_near[i].Agent, point, (out_ + Vector3.Cross(Vector3.up, out_) * -0.7f + Vector3.up * 0.3f) * 5f, massive: true);
                if (i < 12)
                {
                    BloodStains.Instance?.Spray(point, out_, 1.4f);
                }
            }

            _arsenal.Sounds.ScytheThrow();
            if (_near.Count > 0)
            {
                _arsenal.Sounds.ScytheFlesh();
            }

            _player.AddShake(0.5f);
            Rumble.Pulse(0.7f, 0.5f, 0.25f);
        }

        /// <summary>La sierra tira del jugador hacia donde mira y corta a todos los que pilla delante. Cada muerto la acelera.</summary>
        private void Ride(WeaponView view, ChainsawRig rig, bool riding, float deltaTime)
        {
            if (!riding)
            {
                if (RideSpeed > 0f)
                {
                    RideSpeed = 0f;
                    _player.Drive = 0f;
                    Skid(view, rig);
                }

                _rideExtra = Mathf.MoveTowards(_rideExtra, 0f, deltaTime * 6f);
                return;
            }

            Prestige.Tuning values = Prestige.Values;
            if (Time.time - _lastRideKill > RidePatience)
            {
                _rideExtra = Mathf.MoveTowards(_rideExtra, 0f, deltaTime * 3f);
            }

            RideSpeed = Mathf.Min(values.RideSpeed + _rideExtra, Mathf.Max(values.RideSpeed, values.RideMax)) * _player.SpeedMultiplier * Mathf.Max(0.3f, _throttle);
            _stuck = _player.GroundSpeed < RideSpeed * 0.35f ? _stuck + deltaTime : 0f;
            if (_stuck > 0.2f)
            {
                Skid(view, rig); // Contra una pared pierde lo ganado, pero se lleva por delante a los de alrededor.
            }

            _player.Drive = RideSpeed;
            if (RideShare > 0.15f && Time.time >= _nextRush)
            {
                _nextRush = Time.time + Mathf.Lerp(0.16f, 0.045f, RideShare);
                Vector3 ahead = Flat(view.Eye.forward);
                InkRush.Past(view.Eye.position, ahead, RideSpeed);
                InkFx.Instance.Splash(_player.transform.position + ahead * 1.6f + Vector3.up * 0.1f, (Vector3.up - ahead * 0.3f).normalized, 3, new Vector2(3f, 6f), new Vector2(0.03f, 0.08f), InkFx.Ink, 0.9f);
            }

            if (Time.time < _nextRideCut)
            {
                return;
            }

            _nextRideCut = Time.time + RideTick;
            Transform eye = view.Eye;
            Vector3 feet = _player.transform.position;
            Vector3 forward = Flat(eye.forward);
            CrowdCommands.CollectNearestAgents(feet + forward * 0.4f, Reach, _near);
            int cut = 0;
            foreach (CrowdCommands.NearAgent near in _near)
            {
                Vector3 to = Vector3.ProjectOnPlane((Vector3)near.Position - feet, Vector3.up);
                if (to.magnitude > 0.8f && Vector3.Angle(to, forward) > RideHalfAngle)
                {
                    continue;
                }

                int kind = _rideCuts++ % 3;
                Cut(eye, rig, near.Agent, near.Position, Combo[kind], RideNormals[kind].normalized, RideSweeps[kind].normalized, cut == 0);
                if (++cut >= RideMostPerTick)
                {
                    break;
                }
            }

            if (cut > 0)
            {
                _lastRideKill = Time.time;
                _rideExtra = Mathf.Min(_rideExtra + cut * values.RidePerKill, Mathf.Max(0f, values.RideMax - values.RideSpeed));
            }
        }

        /// <summary>El motor arranca de un tirón de la cuerda: humo. Si aún está sobrecalentada (la guardó y la volvió a sacar), no coge.</summary>
        private void OnCaught()
        {
            if (Heat <= 0f)
            {
                Stalled = false;
            }

            WeaponView view = _arsenal.View;
            for (int i = 0; i < 3; i++)
            {
                _arsenal.Effects.Exhaust(view.Chainsaw.Exhaust, view.Eye.forward, 0.7f);
            }
        }

        /// <summary>
        /// Empieza un tajo: elige a quién (el más cercano delante) y qué tajo según a qué altura de su cuerpo se apunta
        /// (ver la clase). Corta al llegar la espada al final del golpe (<see cref="Hit"/>).
        /// </summary>
        private void StartSwing(WeaponView view, ChainsawRig rig, ChainsawSwingKind? forced = null, System.Action then = null)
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
            if (forced.HasValue)
            {
                kind = forced.Value;
            }
            else if (DebugNextSwing.HasValue)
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

            rig.SwingTime = _arsenal.MeleeTime;
            rig.Swing(kind, () =>
            {
                Hit(view, rig);
                then?.Invoke();
            });
        }

        /// <summary>
        /// La espada llega al final del golpe: corta al elegido (si sigue a tiro; si no, al más cercano) y a todos los demás que
        /// tenga delante a su alcance, a cada uno por donde le cruza el plano de la espada.
        /// </summary>
        private void Hit(WeaponView view, ChainsawRig rig)
        {
            if (Stalled)
            {
                return; // Se sobrecalentó a medio tajo: el golpe se queda en nada.
            }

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
                    _lastCut = (rig.SwingKind, true, 0f, 0f, default);
                    BiteSolid(eye, Reach); // No hay nadie: la hoja da en lo que haya.
                    return;
                }
            }

            CrowdCommands.CollectNearestAgents(feet, Reach, _near);
            Cut(eye, rig, victim, found, rig.SwingKind, rig.CutNormal, rig.CutSweep, true);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                Vector3 to = Vector3.ProjectOnPlane((Vector3)near.Position - feet, Vector3.up);
                if (near.Agent != victim && Vector3.Angle(to, forward) < HalfAngle)
                {
                    Cut(eye, rig, near.Agent, near.Position, rig.SwingKind, rig.CutNormal, rig.CutSweep, false);
                }
            }

            Vector3 kick = rig.CutSweep;
            _player.AddRecoil(-0.6f * Mathf.Abs(kick.y), kick.x * 0.8f);
            _player.AddShake(0.25f);
        }

        /// <summary>
        /// Corta a <paramref name="victim"/>, con los pies en <paramref name="found"/>, por donde le cruza la espada:
        /// <paramref name="planeNormal"/> y <paramref name="planeSweep"/> son su plano y hacia dónde va, vistos desde los ojos.
        /// El sonido y casi toda la sangre van solo con el elegido (<paramref name="main"/>): los demás caen en el mismo tajo.
        /// </summary>
        private void Cut(Transform eye, ChainsawRig rig, Entity victim, float3 found, ChainsawSwingKind kind, Vector3 planeNormal, Vector3 planeSweep, bool main)
        {
            // El plano de la espada en el mundo: el de la animación, girado con la mirada, y pasa por el punto de mira a la
            // distancia del peatón.
            Vector3 forward = Flat(eye.forward);
            Vector3 body = found;
            Vector3 normal = (eye.rotation * planeNormal).normalized;
            Vector3 sweep = (eye.rotation * planeSweep).normalized;
            Vector3 aimPoint = AimPoint(eye, body);
            float aimHeight = aimPoint.y - body.y;
            Vector3 push = (sweep * 0.6f + forward * 0.4f).normalized * Impulse;
            Vector3 point;
            float cutAt;
            bool killed;
            if (kind == ChainsawSwingKind.Vertical)
            {
                // De arriba abajo: siempre lo parte en dos (lo que se aparta su eje del plano es solo para las pruebas).
                Vector3 side = Flat(normal);
                if (side.sqrMagnitude < 0.5f)
                {
                    side = Flat(eye.right);
                }

                float offset = Vector3.Dot(body - aimPoint, side);
                point = body + Vector3.up * 1f;
                killed = CrowdCommands.KillWithHalve(victim, point, forward * Impulse * 0.4f + Vector3.down * 0.6f, side);
                cutAt = offset;
            }
            else
            {
                // Donde el plano cruza la vertical de su cuerpo; apuntando a la cabeza o a las piernas, a esa altura.
                float height = Mathf.Abs(normal.y) > 0.2f
                    ? aimHeight - Vector3.Dot(new Vector3(normal.x, 0f, normal.z), body - new Vector3(aimPoint.x, body.y, aimPoint.z)) / normal.y
                    : aimHeight;
                if (kind == ChainsawSwingKind.Horizontal)
                {
                    height = aimHeight >= HeadAim ? Mathf.Max(height, HeadCut) : aimHeight <= LegAim ? Mathf.Min(height, LegCut) : height;
                }

                height = Mathf.Clamp(height, 0.3f, 1.66f);
                point = body + Vector3.up * height;
                killed = CrowdCommands.KillWithSlash(victim, point, push, normal);
                cutAt = height;
            }

            if (killed)
            {
                TotalCuts++;
                if (BloodStains.Instance == null || BloodStains.Instance.BloodEnabled)
                {
                    rig.BloodLevel++; // Se mancha un poco más con cada muerte.
                }

                if (Prestige.Has(PrestigeSkill.Splinter) && PrestigeRunner.Instance != null)
                {
                    PrestigeRunner.Instance.Splinter.Cut(_arsenal, victim, body, forward);
                }
            }

            // La cadena escupe la sangre hacia donde va la espada, hacia arriba y hacia quien la lleva.
            BloodStains.Instance?.Spray(point, (sweep + Vector3.up * 0.5f).normalized, 2.2f);
            if (!main)
            {
                return;
            }

            _lastCut = (kind, false, cutAt, aimHeight, planeNormal);
            LastCutFeet = body;
            LastCutForward = forward;
            BloodStains.Instance?.Spray(point, (Vector3.up * 1.2f - forward * 0.5f).normalized, 1.6f);
            BloodStains.Instance?.Spray(point, (-sweep + Vector3.up * 0.8f).normalized, 1.2f);
            _sound.Cut();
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

        private void BiteSolid(Transform eye, float reach)
        {
            if (Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && (hit.rigidbody != null || hit.distance < SolidReach))
            {
                _arsenal.HitSolid(hit, eye.forward, 3.5f); // Remata a los caídos; contra la piedra, chispas.
                _bite = Mathf.Max(_bite, 0.5f);
            }
        }
    }
}
