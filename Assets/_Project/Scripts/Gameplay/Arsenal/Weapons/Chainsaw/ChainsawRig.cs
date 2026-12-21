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
        private int _pulls;
        private Action<int> _onPull;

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
        }

        public override bool Busy => IsStarting;

        public bool IsStarting => _startTime >= 0f;

        /// <summary>0 parada o al ralentí, 1 a todo gas.</summary>
        public float Throttle { get; set; }

        /// <summary>El motor está en marcha.</summary>
        public bool Running { get; set; }

        /// <summary>0..1: está mordiendo carne.</summary>
        public float Bite { get; set; }

        public Vector3 Exhaust => MarkerPosition("Exhaust");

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

            Vector3 position = Vector3.Lerp(m.restPosition, m.cutPosition, gas) + m.startOffset * lean + rattle + Vector3.back * (m.biteBack * Bite * gas);
            Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(m.restRotation), Quaternion.Euler(m.cutRotation), gas)
                                  * Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(m.startRotation), lean);
            View.Place(Holder, position, sway * rotation * Quaternion.Euler(0f, 0f, rattle.x * 400f));

            // La cadena no avanza más de 0,4 pasos por fotograma: con más parecería parada o marcha atrás.
            float speed = Running ? m.chainSpeed * Mathf.Lerp(m.chainIdle, 1f, gas) * (1f - 0.35f * Bite) : 0f;
            _chain = Mathf.Repeat(_chain + Mathf.Min(speed * deltaTime, 0.4f * ChainPitch), ChainPitch);
            Part("ChainTop").Move(new Vector3(0f, 0f, _chain));
            Part("ChainLow").Move(new Vector3(0f, 0f, -_chain));
            Part("ChainTip").Turn(_chain / ChainPitch * TipPitch);
            Part("Trigger").Turn(m.triggerAngle * Throttle);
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
