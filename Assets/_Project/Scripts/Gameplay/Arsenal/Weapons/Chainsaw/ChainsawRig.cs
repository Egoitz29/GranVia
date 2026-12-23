using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La motosierra en la mano: tiembla con el motor, la cadena corre y se adelanta al acelerar. Los gestos son tomas de Blender
    /// (<see cref="WeaponTakes"/>, Tools/Blender/tomas_chainsaw.py): al sacarla la izquierda la arranca de un tirón de la cuerda; si se ha
    /// calado, tira dos veces; y los tres tajos. Los números están en <see cref="ChainsawMotion"/>; cuándo corta y cuánto se calienta
    /// lo lleva <see cref="Chainsaw"/>.
    /// </summary>
    internal sealed class ChainsawRig : WeaponRig
    {
        /// <summary>Distancia entre dientes (m) y giro de la punta por diente: los del modelo (create_arsenal_toon.py).</summary>
        private const float ChainPitch = Mathf.PI * 0.036f / 4f;

        private const float TipPitch = 45f;

        private const string StartTake = "Start";

        /// <summary>Las tomas de los tajos, en el orden de <see cref="ChainsawSwingKind"/>.</summary>
        private static readonly string[] SwingTakes = { "Vertical", "Diagonal", "Horizontal" };

        private readonly ChainsawMotion _motion;
        private readonly WeaponTakes _takes;
        private readonly float _started; // Cuándo está ya la izquierda en el asa después de arrancarla: lo que queda de toma es asentarse.
        private readonly Transform _rope;
        private float _chain;
        private float _sweep;
        private float _steady = 1f;
        private float _saw;
        private float _sawYaw;
        private float _sawYawTarget;
        private float _sawRoll;
        private bool _sawBack;
        private float _sinceCaught = 100f;
        private bool _cold = true;

        /// <summary>Factor sobre lo que tardan los tajos (1 = normal; menos, más rápidos).</summary>
        public float SwingTime { get; set; } = 1f;

        private int _bloodLevel;
        private int _bloodShown = -1;

        /// <summary>Niveles de sangre del modelo (Chainsaw_Blood1, 2...): cada uno se enciende con una muerte más.</summary>
        public const int BloodLevels = 8;

        /// <summary>Los tramos de la cadena: su sangre (Chainsaw_Blood1_ChainTop...) corre con ellos.</summary>
        private static readonly string[] ChainRuns = { "ChainTop", "ChainLow", "ChainTip" };

        public ChainsawRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Chainsaw", holder, parts)
        {
            _motion = LoadMotion<ChainsawMotion>(Name);
            _takes = new WeaponTakes(view, Name, _motion.draw, Part, StartTake, SwingTakes[0], SwingTakes[1], SwingTakes[2]);
            _started = _takes.Moment(StartTake, "lista");

            // La cuerda viene de largo 1 hacia delante, desde el casquillo: cuelga de un giro propio que la apunta al tirador y la estira.
            WeaponPart rope = Part("Rope");
            _rope = new GameObject("Chainsaw_Rope_Giro").transform;
            _rope.SetParent(Holder, false);
            _rope.localPosition = rope.Position;
            rope.Transform.SetParent(_rope, false);
            rope.Transform.localPosition = Vector3.zero;
            StretchRope();

            foreach (string run in ChainRuns)
            {
                for (int i = 1; i <= BloodLevels; i++)
                {
                    Part("Blood" + i + "_" + run)?.Transform.SetParent(Part(run).Transform, true);
                }
            }

            BloodLevel = 0; // Sale limpia.
        }

        /// <summary>
        /// 0 limpia; cada nivel enciende unas manchas más (hasta <see cref="BloodLevels"/>). Con la sangre del juego quitada
        /// (<see cref="BloodStains.BloodEnabled"/>) no se ve ninguna.
        /// </summary>
        public override int BloodLevel
        {
            get => _bloodLevel;
            set
            {
                _bloodLevel = Mathf.Clamp(value, 0, BloodLevels);
                ShowBlood();
            }
        }

        /// <summary>Enciende las manchas del nivel que toca, si ha cambiado (o se ha puesto o quitado la sangre).</summary>
        private void ShowBlood()
        {
            int shown = BloodStains.Instance == null || BloodStains.Instance.BloodEnabled ? _bloodLevel : 0;
            if (shown == _bloodShown)
            {
                return;
            }

            _bloodShown = shown;
            for (int i = 1; i <= BloodLevels; i++)
            {
                Part("Blood" + i)?.Transform.gameObject.SetActive(i <= shown);
                foreach (string run in ChainRuns)
                {
                    Part("Blood" + i + "_" + run)?.Transform.gameObject.SetActive(i <= shown);
                }
            }
        }

        public override void Tick(float deltaTime)
        {
            ShowBlood();
            _cold |= !Holder.gameObject.activeSelf; // Guardada, se para.
        }

        public override bool Busy => IsStarting;

        public override bool AnimatesRaise => true;

        public override float RaiseTime => _motion.draw.time;

        public override float LowerTime => _motion.draw.holsterTime;

        /// <summary>El motor está parado porque estaba guardada: lo arranca la izquierda al sacarla (o empezar a usarla antes).</summary>
        public bool Cold => _cold;

        /// <summary>0..1: el acelerón que da al arrancar (suena y corre la cadena, pero no corta).</summary>
        public float StartRev { get; private set; }

        public bool IsStarting => _takes.Is(StartTake) && _takes.Time < _started;

        /// <summary>La izquierda tira de la cuerda (y si con ese tirón arranca), y el motor arranca: para que suene.</summary>
        public Action<bool> Pulled { get; set; }

        public Action Caught { get; set; }

        /// <summary>0 parada o al ralentí, 1 a todo gas.</summary>
        public float Throttle { get; set; }

        /// <summary>El motor está en marcha.</summary>
        public bool Running { get; set; }

        /// <summary>0..1: está mordiendo carne.</summary>
        public float Bite { get; set; }

        public Vector3 Exhaust => MarkerPosition("Exhaust");

        /// <summary>Está dando un tajo (ver <see cref="Swing"/>).</summary>
        public bool IsChopping => SwingClock < _takes.Moment(SwingTakes[(int)SwingKind], "lista");

        /// <summary>El tajo ya ha dado el golpe y está volviendo: se puede empezar otro sin esperar (encadenar).</summary>
        public bool CanChain => !IsChopping || SwingClock >= _takes.Moment(SwingTakes[(int)SwingKind], "sigue");

        /// <summary>Segundos que lleva del tajo; nunca, si no está dando ninguno.</summary>
        private float SwingClock => _takes.Is(SwingTakes[(int)SwingKind]) ? _takes.Time : float.PositiveInfinity;

        /// <summary>El tajo que está dando (o el último).</summary>
        public ChainsawSwingKind SwingKind { get; private set; }

        /// <summary>
        /// Del último golpe, en el espacio de la cámara de brazos (x derecha, y arriba, z delante): la normal del plano que
        /// barre la espada al llegar abajo y hacia dónde iba la punta. De la animación misma, así que el corte es el que se ve.
        /// </summary>
        public Vector3 CutNormal { get; private set; } = Vector3.right;

        public Vector3 CutSweep { get; private set; } = Vector3.down;

        /// <summary>Largo de la espada desde el asa (m): con él se sigue la punta.</summary>
        private const float BarLength = 0.55f;

        /// <summary>Cortando seguido: la espada se queda delante, tumbada.</summary>
        public bool Sawing { get; set; }

        /// <summary>El plano de la espada cortando seguido y hacia dónde va, como <see cref="CutNormal"/> y <see cref="CutSweep"/>.</summary>
        public Vector3 SawNormal => Quaternion.AngleAxis(_sawBack ? 24f : -10f, Vector3.forward) * Vector3.up;

        public Vector3 SawSweep => Quaternion.AngleAxis(_sawBack ? 24f : -10f, Vector3.forward) * (_sawBack ? Vector3.right : Vector3.left);

        /// <summary>Cortando seguido, muerde a alguien a <paramref name="yaw"/> grados de la mirada: se gira hacia él y cambia de inclinación.</summary>
        public void SawInto(float yaw)
        {
            _sawBack = !_sawBack;
            _sawYawTarget = Mathf.Clamp(yaw, -_motion.sawTurn, _motion.sawTurn);
        }

        private Action _onChop;

        /// <summary>
        /// Un tajo: sale de donde esté la sierra (también a medio volver de otro, así se encadenan), coge impulso y cae de golpe;
        /// <paramref name="onHit"/> se llama una vez, cuando la espada da el golpe. Ahí <see cref="CutNormal"/> y <see cref="CutSweep"/>
        /// ya dicen el plano del corte.
        /// </summary>
        public void Swing(ChainsawSwingKind kind, Action onHit)
        {
            SwingKind = kind;
            string take = SwingTakes[(int)kind];
            _takes.Play(take, _takes.Length(take) * SwingTime);
            _onChop = onHit;
            MeasureCut(take);
        }

        /// <summary>Calada: tira de la cuerda dos veces (<see cref="Pulled"/>, <see cref="Caught"/>) y en <paramref name="duration"/> segundos se puede volver a usar.</summary>
        public void StartEngine(float duration) => _takes.Play(StartTake, duration, "lista");

        public override void Cancel()
        {
            _onChop = null;
            _takes.Stop();
        }

        public override void Animate(float deltaTime)
        {
            ChainsawMotion m = _motion;
            _takes.Step(deltaTime);
            if (Throttle > 0.05f && _takes.Is(WeaponTakes.Draw))
            {
                _takes.Stop(); // Se está usando ya: deja de sacarla.
            }

            Follow(deltaTime);
            float gas = Mathf.SmoothStep(0f, 1f, Throttle);
            float motor = Mathf.Max(gas, StartRev);

            // El vaivén de ir cortando, quieto mientras da un tajo.
            _steady = Mathf.MoveTowards(_steady, IsChopping ? 0f : 1f, deltaTime * 8f);
            _sweep += deltaTime * m.sweepSpeed;
            Quaternion sway = Quaternion.Euler(Mathf.Sin(_sweep * 1.7f) * m.sweep.y * gas * _steady, Mathf.Sin(_sweep) * m.sweep.x * gas * _steady, 0f);
            float still = Mathf.Min(Time.timeScale, 1f); // En pausa no tiembla.
            Vector3 rattle = UnityEngine.Random.insideUnitSphere * (Running ? (Mathf.Lerp(m.shakeIdle, m.shakeFull, motor) + m.shakeBite * Bite * gas) * still : 0f);
            Vector3 chop = UnityEngine.Random.insideUnitSphere * (m.chopShake * Biting() * still);

            Vector3 position = Vector3.Lerp(m.restPosition, m.cutPosition, gas) + Vector3.back * (m.biteBack * Bite * gas);
            Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(m.restRotation), Quaternion.Euler(m.cutRotation), gas);

            // Cortando seguido: delante y tumbada, metiéndose en quien muerde.
            _saw = Mathf.MoveTowards(_saw, Sawing ? 1f : 0f, deltaTime * 6f);
            float ease = 1f - Mathf.Exp(-14f * deltaTime);
            _sawYawTarget = Mathf.MoveTowards(_sawYawTarget, 0f, deltaTime * 30f);
            _sawYaw = Mathf.Lerp(_sawYaw, _sawYawTarget, ease);
            _sawRoll = Mathf.Lerp(_sawRoll, _sawBack ? m.sawRolls.y : m.sawRolls.x, ease);
            float saw = Mathf.SmoothStep(0f, 1f, _saw);
            position = Vector3.Lerp(position, m.sawPosition + Vector3.forward * (m.sawPush * Bite), saw);
            rotation = Quaternion.Slerp(rotation, Quaternion.Euler(m.sawRotation.x, m.sawRotation.y + _sawYaw, _sawRoll), saw);
            _takes.Stow(ref position, ref rotation);
            View.Place(Holder, position + rattle + chop, sway * rotation * Quaternion.Euler(chop.y * 600f, 0f, rattle.x * 400f + chop.x * 600f), true);

            // La cadena no avanza más de 0,4 pasos por fotograma: con más parecería parada o marcha atrás.
            float speed = Running ? m.chainSpeed * Mathf.Lerp(m.chainIdle, 1f, motor) * (1f - 0.35f * Bite) : 0f;
            _chain = Mathf.Repeat(_chain + Mathf.Min(speed * deltaTime, 0.4f * ChainPitch), ChainPitch);
            Part("ChainTop").Move(new Vector3(0f, 0f, _chain));
            Part("ChainLow").Move(new Vector3(0f, 0f, -_chain));
            Part("ChainTip").Turn(_chain / ChainPitch * TipPitch);
            float pull = Mathf.Max(Throttle, StartRev);
            Part("Trigger").Turn(m.triggerAngle * pull);
            _takes.Squeeze("HandR_Index", m.fingerAngle * pull);
            _takes.Pose(Holder);
            StretchRope();
        }

        /// <summary>Lo que suena y lo que pasa en las tomas.</summary>
        private void Follow(float deltaTime)
        {
            _sinceCaught += deltaTime;
            if (_takes.At("tira"))
            {
                Pulled?.Invoke(_takes.Is(WeaponTakes.Draw)); // Al sacarla arranca a la primera; calada, el primer tirón solo la hace toser.
            }

            if (_takes.At("tira2"))
            {
                Pulled?.Invoke(true);
            }

            if (_takes.At("arranca"))
            {
                _sinceCaught = 0f;
                Caught?.Invoke();
            }

            if (_takes.At("agarra"))
            {
                View.NotifyBoltHome();
            }

            if (_takes.Hidden)
            {
                _cold = true;
            }
            else if (!_takes.Is(WeaponTakes.Draw) || _sinceCaught == 0f)
            {
                _cold = false;
            }

            float rev = _sinceCaught / _motion.revTime;
            StartRev = rev < 1f ? Mathf.SmoothStep(0f, 1f, rev * 6f) * (1f - rev) : 0f; // Sube de golpe y se va apagando.

            if (_onChop != null && _takes.At("golpe"))
            {
                Action hit = _onChop;
                _onChop = null;
                hit();
            }
        }

        /// <summary>1..0: la espada está pasando por lo que corta, cada vez con menos fuerza.</summary>
        private float Biting()
        {
            string take = SwingTakes[(int)SwingKind];
            float k = Mathf.InverseLerp(_takes.Moment(take, "golpe"), _takes.Moment(take, "sigue"), SwingClock);
            return k > 0f && k < 1f ? 1f - k * 0.6f : 0f;
        }

        /// <summary>El plano que barre la espada justo al dar el golpe: el eje de la espada y hacia dónde va su punta.</summary>
        private void MeasureCut(string take)
        {
            float hit = _takes.Moment(take, "golpe");
            Matrix4x4 held = Matrix4x4.TRS(_motion.cutPosition, Quaternion.Euler(_motion.cutRotation), Vector3.one);
            Matrix4x4 now = _takes.Displacement(take, "Holder", hit) * held;
            Matrix4x4 before = _takes.Displacement(take, "Holder", hit - 0.03f) * held;
            Vector3 tip = Vector3.forward * BarLength;
            Vector3 sweep = now.MultiplyPoint3x4(tip) - before.MultiplyPoint3x4(tip);
            Vector3 normal = Vector3.Cross(now.MultiplyVector(Vector3.forward), sweep);
            if (normal.sqrMagnitude < 1e-8f || sweep.sqrMagnitude < 1e-8f)
            {
                return;
            }

            CutNormal = normal.normalized;
            CutSweep = sweep.normalized;
        }

        /// <summary>La cuerda, del casquillo a donde esté el tirador.</summary>
        private void StretchRope()
        {
            Vector3 cord = Part("Pull").Transform.localPosition - _rope.localPosition;
            _rope.localRotation = Quaternion.LookRotation(cord);
            _rope.localScale = new Vector3(1f, 1f, cord.magnitude);
        }
    }
}
