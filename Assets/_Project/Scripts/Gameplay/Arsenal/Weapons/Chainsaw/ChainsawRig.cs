using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La motosierra en la mano: tiembla con el motor, la cadena corre, se adelanta al acelerar y, si se ha calado,
    /// la izquierda suelta el asa y tira dos veces de la cuerda. Los números están en <see cref="ChainsawMotion"/>;
    /// cuándo corta y cuánto se calienta lo lleva <see cref="Chainsaw"/>.
    /// </summary>
    internal sealed class ChainsawRig : WeaponRig
    {
        /// <summary>Distancia entre dientes (m) y giro de la punta por diente: los del modelo (create_arsenal_toon.py).</summary>
        private const float ChainPitch = Mathf.PI * 0.036f / 4f;

        private const float TipPitch = 45f;

        /// <summary>Donde agarra la izquierda el asa de delante (el del modelo).</summary>
        private static readonly Vector3 GripLeft = new Vector3(-0.102f, 0.088f, 0.164f);

        private readonly ChainsawMotion _motion;
        private readonly Transform _rope;
        private readonly Vector3 _pullHome;
        private float _chain;
        private float _sweep;
        private float _startTime = -1f;
        private float _startDuration;

        /// <summary>Factor sobre lo que tardan los tajos (1 = normal; menos, más rápidos).</summary>
        public float SwingTime { get; set; } = 1f;

        private int _pulls;
        private Action<int> _onPull;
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

            // La cuerda viene de largo 1 hacia delante: cuelga de un giro propio que la apunta y la estira.
            _pullHome = Part("Pull").Position;
            _rope = new GameObject("Chainsaw_Rope_Giro").transform;
            _rope.SetParent(Holder, false);
            Part("Rope").Transform.SetParent(_rope, false);
            _rope.localPosition = _pullHome;
            _rope.gameObject.SetActive(false);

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

        public override void Tick(float deltaTime) => ShowBlood();

        public override bool Busy => IsStarting;

        public bool IsStarting => _startTime >= 0f;

        /// <summary>0 parada o al ralentí, 1 a todo gas.</summary>
        public float Throttle { get; set; }

        /// <summary>El motor está en marcha.</summary>
        public bool Running { get; set; }

        /// <summary>0..1: está mordiendo carne.</summary>
        public float Bite { get; set; }

        public Vector3 Exhaust => MarkerPosition("Exhaust");
        /// <summary>Está dando un tajo (ver <see cref="Swing"/>).</summary>
        public bool IsChopping => _chopTime >= 0f;

        /// <summary>0..1: lo que lleva del tajo; 0 si no está dando ninguno.</summary>
        public float ChopProgress => IsChopping ? Mathf.Clamp01(_chopTime / _swing.duration) : 0f;

        /// <summary>El tajo ya ha dado el golpe y está volviendo: se puede empezar otro sin esperar (encadenar).</summary>
        public bool CanChain => !IsChopping || ChopProgress >= _swing.recover;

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

        private float _chopTime = -1f;
        private ChainsawSwing _swing;
        private Action _onChop;
        private Vector3 _fromPosition;
        private Quaternion _fromRotation = Quaternion.identity;
        private Vector3 _shownPosition;
        private Quaternion _shownRotation = Quaternion.identity;

        /// <summary>
        /// Un tajo (ver <see cref="ChainsawSwing"/>): sale de donde esté la sierra (también a medio volver de otro, así se
        /// encadenan), coge impulso y baja de golpe; <paramref name="onHit"/> se llama una vez, cuando la espada llega al
        /// final del golpe. Ahí <see cref="CutNormal"/> y <see cref="CutSweep"/> ya dicen el plano del corte.
        /// </summary>
        public void Swing(ChainsawSwingKind kind, Action onHit)
        {
            SwingKind = kind;
            _swing = _motion.Swing(kind);
            _chopTime = 0f;
            _onChop = onHit;
            _fromPosition = _shownPosition;
            _fromRotation = _shownRotation;
            MeasureCut();
        }

        /// <summary>Tira de la cuerda; <paramref name="onPull"/> recibe 1 y 2 al empezar cada tirón y 3 al acabar.</summary>
        public void StartEngine(float duration, Action<int> onPull)
        {
            _startTime = 0f;
            _startDuration = duration;
            _pulls = 0;
            _onPull = onPull;
        }

        public override void Cancel()
        {
            _startTime = -1f;
            _onPull = null;
            _chopTime = -1f;
            _onChop = null;
            PoseStart(0f, 0f);
        }

        public override void Animate(float deltaTime)
        {
            ChainsawMotion m = _motion;
            float lean = AnimateStart(deltaTime);
            float gas = Mathf.SmoothStep(0f, 1f, Throttle);

            _sweep += deltaTime * m.sweepSpeed;
            Quaternion sway = Quaternion.Euler(Mathf.Sin(_sweep * 1.7f) * m.sweep.y * gas, Mathf.Sin(_sweep) * m.sweep.x * gas, 0f);
            float shake = Running ? Mathf.Lerp(m.shakeIdle, m.shakeFull, gas) + m.shakeBite * Bite * gas : 0f;
            shake *= Mathf.Min(Time.timeScale, 1f); // En pausa no tiembla.
            Vector3 rattle = UnityEngine.Random.insideUnitSphere * shake;

            Vector3 position = Vector3.Lerp(m.restPosition, m.cutPosition, gas) + m.startOffset * lean + Vector3.back * (m.biteBack * Bite * gas);
            Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(m.restRotation), Quaternion.Euler(m.cutRotation), gas)
                                  * Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(m.startRotation), lean);
            AnimateChop(deltaTime, ref position, ref rotation, ref sway);
            _shownPosition = position;
            _shownRotation = rotation;
            View.Place(Holder, position + rattle, sway * rotation * Quaternion.Euler(0f, 0f, rattle.x * 400f));

            // La cadena no avanza más de 0,4 pasos por fotograma: con más parecería parada o marcha atrás.
            float speed = Running ? m.chainSpeed * Mathf.Lerp(m.chainIdle, 1f, gas) * (1f - 0.35f * Bite) : 0f;
            _chain = Mathf.Repeat(_chain + Mathf.Min(speed * deltaTime, 0.4f * ChainPitch), ChainPitch);
            Part("ChainTop").Move(new Vector3(0f, 0f, _chain));
            Part("ChainLow").Move(new Vector3(0f, 0f, -_chain));
            Part("ChainTip").Turn(_chain / ChainPitch * TipPitch);
            Part("Trigger").Turn(m.triggerAngle * Throttle);
        }

        /// <summary>
        /// El tajo encima de la postura de siempre: sale de donde estaba, sube cogiendo impulso hacia atrás, baja de golpe
        /// acelerando, se queda mordiendo (temblando) y vuelve. Sin tajo no toca nada.
        /// </summary>
        private void AnimateChop(float deltaTime, ref Vector3 position, ref Quaternion rotation, ref Quaternion sway)
        {
            if (_chopTime < 0f)
            {
                return;
            }

            ChainsawSwing s = _swing;
            float before = _chopTime / s.duration;
            _chopTime += deltaTime / SwingTime;
            float t = _chopTime / s.duration;
            if (before < s.hit && t >= s.hit)
            {
                Action hit = _onChop;
                _onChop = null;
                View.Nudge(SwingKind == ChainsawSwingKind.Horizontal ? -1.5f : -4f); // La vista da un tirón con el golpe.
                hit?.Invoke();
            }

            if (t >= 1f)
            {
                _chopTime = -1f;
                _onChop = null;
                return;
            }

            Vector3 target;
            Quaternion turn;
            float weight = 1f;
            if (t < s.hit)
            {
                StrikePose(s, t, out target, out turn);
            }
            else if (t < s.recover)
            {
                // Mordiendo: tiembla y se hunde un poco más.
                float k = (t - s.hit) / (s.recover - s.hit);
                Vector3 shake = UnityEngine.Random.insideUnitSphere * (_motion.chopShake * (1f - k * 0.6f) * Mathf.Min(Time.timeScale, 1f));
                target = s.lowPosition + Vector3.down * (0.025f * Mathf.Sin(k * Mathf.PI)) + shake;
                turn = Quaternion.Euler(s.lowRotation) * Quaternion.Euler(shake.y * 600f, 0f, shake.x * 600f);
            }
            else
            {
                // Vuelve a la postura.
                float k = (t - s.recover) / (1f - s.recover);
                weight = 1f - Mathf.SmoothStep(0f, 1f, k);
                target = s.lowPosition;
                turn = Quaternion.Euler(s.lowRotation);
            }

            position = Vector3.Lerp(position, target, weight);
            rotation = Quaternion.Slerp(rotation, turn, weight);
            sway = Quaternion.Slerp(sway, Quaternion.identity, weight);
        }

        /// <summary>Hasta el golpe: de donde salió a la pose de impulso y de ahí, de golpe, a la de abajo.</summary>
        private void StrikePose(ChainsawSwing s, float t, out Vector3 position, out Quaternion rotation)
        {
            Vector3 raise = s.raisePosition + Vector3.back * s.windBack;
            Quaternion raiseTurn = Quaternion.Euler(s.raiseRotation);
            if (t < s.top)
            {
                // Sube decelerando y se echa atrás al final, cogiendo impulso.
                float k = Mathf.Clamp01(t / s.top);
                float ease = 1f - (1f - k) * (1f - k);
                position = Vector3.Lerp(_fromPosition, s.raisePosition + Vector3.back * (s.windBack * ease * ease), ease);
                rotation = Quaternion.Slerp(_fromRotation, raiseTurn, ease);
                return;
            }

            // Baja de golpe, acelerando: casi todo el recorrido al final.
            float d = Mathf.Clamp01((t - s.top) / (s.hit - s.top));
            float fall = d * d * d;
            position = Vector3.Lerp(raise, s.lowPosition, fall);
            rotation = Quaternion.Slerp(raiseTurn, Quaternion.Euler(s.lowRotation), fall);
        }

        /// <summary>El plano que barre la espada justo al dar el golpe: el eje de la espada y hacia dónde va su punta.</summary>
        private void MeasureCut()
        {
            ChainsawSwing s = _swing;
            StrikePose(s, s.hit, out Vector3 endPosition, out Quaternion endTurn);
            StrikePose(s, s.hit - (s.hit - s.top) * 0.25f, out Vector3 earlyPosition, out Quaternion earlyTurn);
            Vector3 axis = endTurn * Vector3.forward;
            Vector3 sweep = endPosition + axis * BarLength - (earlyPosition + earlyTurn * Vector3.forward * BarLength);
            Vector3 normal = Vector3.Cross(axis, sweep);
            if (normal.sqrMagnitude < 1e-8f || sweep.sqrMagnitude < 1e-8f)
            {
                return;
            }

            CutNormal = normal.normalized;
            CutSweep = sweep.normalized;
        }

        /// <summary>Los dos tirones de la cuerda. Devuelve cuánto se ladea la sierra (0..1).</summary>
        private float AnimateStart(float deltaTime)
        {
            if (_startTime < 0f)
            {
                return 0f;
            }

            ChainsawMotion m = _motion;
            _startTime += deltaTime;
            float t = _startTime / _startDuration;
            if (t >= 1f)
            {
                Action<int> done = _onPull;
                Cancel();
                done?.Invoke(3);
                return 0f;
            }

            if ((_pulls == 0 && t >= m.firstPull) || (_pulls == 1 && t >= m.secondPull))
            {
                _pulls++;
                View.Nudge(-3f);
                _onPull?.Invoke(_pulls);
            }

            float reach = Mathf.SmoothStep(0f, 1f, t / m.handOn) * (1f - Mathf.SmoothStep(0f, 1f, (t - m.handOff) / (1f - m.handOff)));
            PoseStart(reach, Mathf.Max(Pull(t - m.firstPull), Pull(t - m.secondPull)));
            return reach;
        }

        /// <summary>Un tirón: sale de golpe y la cuerda se recoge más despacio.</summary>
        private float Pull(float since)
        {
            float p = since / _motion.pullDuration;
            if (p <= 0f || p >= 1f)
            {
                return 0f;
            }

            return p < 0.4f ? 1f - (1f - p / 0.4f) * (1f - p / 0.4f) : 1f - Mathf.SmoothStep(0f, 1f, (p - 0.4f) / 0.6f);
        }

        /// <param name="reach">0 la izquierda en el asa, 1 en el tirador.</param>
        /// <param name="pull">0 la cuerda recogida, 1 estirada del todo.</param>
        private void PoseStart(float reach, float pull)
        {
            Vector3 offset = _motion.pull * pull;
            Part("Pull").Move(offset);
            Part("HandL").Move((_pullHome + offset - GripLeft) * reach);
            bool stretched = offset.sqrMagnitude > 1e-5f;
            _rope.gameObject.SetActive(stretched);
            if (stretched)
            {
                _rope.localRotation = Quaternion.LookRotation(offset);
                _rope.localScale = new Vector3(1f, 1f, offset.magnitude);
            }
        }
    }
}
