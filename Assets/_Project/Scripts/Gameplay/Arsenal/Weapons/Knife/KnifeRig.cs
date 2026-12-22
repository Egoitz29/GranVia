using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El cuchillo de caza en la mano, empuñado al revés. En guardia respira con la punta hacia delante; cada
    /// puñalada sube el puño, lo baja de golpe hasta clavar, se queda un instante dentro temblando y vuelve.
    /// Al sacarlo gira sobre el mango. Los números están en <see cref="KnifeMotion"/>; cuándo y a quién se
    /// apuñala lo lleva <see cref="Knife"/>.
    /// </summary>
    internal sealed class KnifeRig : WeaponRig
    {
        private readonly KnifeMotion _motion;
        private float _stabTime = -1f;
        private float _stabDuration;
        private bool _hitDone;
        private Action _onHit;
        private float _side;
        private int _bloodLevel;

        /// <summary>Niveles de sangre del modelo (Knife_Blood1, 2...): cada uno se enciende con una muerte más.</summary>
        public const int BloodLevels = 6;

        public KnifeRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Knife", holder, parts)
        {
            _motion = LoadMotion<KnifeMotion>(Name);
            BloodLevel = 0; // Sale limpio.
        }

        /// <summary>0 limpio; cada nivel enciende una mancha más (hasta <see cref="BloodLevels"/>).</summary>
        public override int BloodLevel
        {
            get => _bloodLevel;
            set
            {
                _bloodLevel = Mathf.Clamp(value, 0, BloodLevels);
                for (int i = 1; i <= BloodLevels; i++)
                {
                    Part("Blood" + i)?.Transform.gameObject.SetActive(i <= _bloodLevel);
                }
            }
        }

        public bool IsStabbing => _stabTime >= 0f;

        /// <summary>0..1 de la puñalada en curso (0 sin puñalada).</summary>
        public float StabProgress => IsStabbing ? Mathf.Clamp01(_stabTime / _stabDuration) : 0f;

        /// <summary>Lo que tarda desde que empieza la puñalada hasta que entra la hoja.</summary>
        public float TimeToHit(float duration) => duration * _motion.strikeEnd;

        /// <summary>La punta de la hoja en el mundo.</summary>
        public Vector3 Tip => MarkerPosition("Tip");

        public override float RaiseTime => 0.32f;

        /// <summary>Una puñalada de arriba abajo; <paramref name="hit"/> se llama cuando la hoja llega abajo.</summary>
        public void Stab(float duration, Action hit)
        {
            _stabTime = 0f;
            _stabDuration = Mathf.Max(duration, 0.05f);
            _hitDone = false;
            _onHit = hit;
            _side = UnityEngine.Random.Range(-1f, 1f); // Cada una baja por un sitio algo distinto.
        }

        public override void Cancel()
        {
            _stabTime = -1f;
            _onHit = null;
        }

        public override void Animate(float deltaTime)
        {
            KnifeMotion m = _motion;
            Vector3 position = m.restPosition;
            Quaternion rotation = Quaternion.Euler(m.restRotation);

            if (IsStabbing)
            {
                _stabTime += deltaTime;
                float t = _stabTime / _stabDuration;
                if (!_hitDone && t >= m.strikeEnd)
                {
                    _hitDone = true;
                    Action hit = _onHit;
                    _onHit = null;
                    hit?.Invoke();
                }

                if (t >= 1f)
                {
                    _stabTime = -1f;
                }
                else
                {
                    Pose(t, out position, out rotation);
                }
            }

            // Al sacarlo da una vuelta sobre el mango, como quien lo hace girar entre los dedos.
            float draw = 1f - Mathf.SmoothStep(0f, 1f, View.Raise);
            if (!View.Lowering && draw > 0f)
            {
                rotation *= Quaternion.AngleAxis(m.flipRoll * draw, Vector3.up);
            }

            View.Place(Holder, position, rotation);
        }

        /// <summary>La postura en el instante <paramref name="t"/> (0..1) de una puñalada.</summary>
        private void Pose(float t, out Vector3 position, out Quaternion rotation)
        {
            KnifeMotion m = _motion;
            Quaternion rest = Quaternion.Euler(m.restRotation);
            Quaternion raised = Quaternion.Euler(m.raiseRotation);
            Quaternion struck = Quaternion.Euler(m.strikeRotation);
            Vector3 aside = new Vector3(0.035f * _side, 0.01f * _side, 0f);
            Vector3 strike = m.strikePosition + aside;

            if (t < m.raiseEnd)
            {
                // Sube deprisa y frena arriba.
                float k = 1f - (1f - t / m.raiseEnd) * (1f - t / m.raiseEnd);
                position = Vector3.Lerp(m.restPosition, m.raisePosition, k);
                rotation = Quaternion.Slerp(rest, raised, k);
            }
            else if (t < m.strikeEnd)
            {
                // Baja de golpe, acelerando hasta el final; el puño traza un arco hacia delante.
                float p = (t - m.raiseEnd) / (m.strikeEnd - m.raiseEnd);
                float k = p * p;
                position = Vector3.Lerp(m.raisePosition, strike, k) + Vector3.forward * (Mathf.Sin(p * Mathf.PI) * 0.06f);
                rotation = Quaternion.Slerp(raised, struck, k);
            }
            else if (t < m.holdEnd)
            {
                // Clavado: empuja un poco más y tiembla.
                float p = (t - m.strikeEnd) / (m.holdEnd - m.strikeEnd);
                Vector3 shake = UnityEngine.Random.insideUnitSphere * (m.stuckShake * (1f - p) * Mathf.Min(Time.timeScale, 1f));
                position = strike + Vector3.forward * (m.thrust * Mathf.Sin(p * Mathf.PI * 0.5f)) + shake;
                rotation = struck;
            }
            else
            {
                // Lo saca y vuelve a la guardia.
                float p = Mathf.SmoothStep(0f, 1f, (t - m.holdEnd) / (1f - m.holdEnd));
                position = Vector3.Lerp(strike + Vector3.forward * m.thrust, m.restPosition, p) + Vector3.back * (Mathf.Sin(p * Mathf.PI) * 0.03f);
                rotation = Quaternion.Slerp(struck, rest, p);
            }
        }
    }
}
