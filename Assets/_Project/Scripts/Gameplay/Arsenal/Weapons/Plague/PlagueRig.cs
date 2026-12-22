using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El báculo de la plaga encadenada en la mano: al disparar embiste hacia delante y vuelve; el cristal de tinta
    /// (Plague_Crystal, sobre el eje del báculo) flota y gira, y con cada salto de la cadena coge energía: brilla y gira
    /// más, y con él las cuencas de la calavera y las piedras. Los números están en <see cref="PlagueMotion"/>; el rayo
    /// lo lleva <see cref="Lab.PlagueChain"/>.
    /// </summary>
    internal sealed class PlagueRig : WeaponRig
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly PlagueMotion _motion;
        private readonly Material _glowMaterial;
        private readonly Vector3 _axis;
        private float _thrustTime = -1f;
        private float _energy;
        private float _angle;

        public PlagueRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Plague", holder, parts)
        {
            _motion = LoadMotion<PlagueMotion>(Name);
            WeaponPart crystal = Part("Crystal");
            WeaponPart muzzle = Part("Muzzle");
            _axis = crystal != null && muzzle != null ? (muzzle.Position - crystal.Position).normalized : Vector3.up;

            // El material del brillo (Rune) es uno para todo el báculo: el cristal, los ojos y las piedras van a la vez.
            if (crystal != null && crystal.Transform.TryGetComponent(out Renderer renderer))
            {
                _glowMaterial = renderer.sharedMaterial;
            }
        }

        public PlagueMotion Motion => _motion;

        public override float RaiseTime => _motion.raiseTime;

        /// <summary>De donde sale el rayo: el cristal.</summary>
        public Vector3 Muzzle => MarkerPosition("Crystal");

        /// <summary>La embestida del disparo, con el cristal a tope.</summary>
        public void Fire()
        {
            _thrustTime = 0f;
            _energy = 1f;
        }

        /// <summary>El cristal da un latido (cada salto de la cadena).</summary>
        public void Pulse(float energy) => _energy = Mathf.Max(_energy, energy);

        public override void Cancel() => _thrustTime = -1f;

        public override void Animate(float deltaTime)
        {
            PlagueMotion m = _motion;
            float thrust = 0f;
            if (_thrustTime >= 0f)
            {
                _thrustTime += deltaTime;
                float back = (_thrustTime - m.thrustIn) / m.thrustOut;
                thrust = back <= 0f ? Mathf.SmoothStep(0f, 1f, _thrustTime / m.thrustIn) : 1f - Mathf.SmoothStep(0f, 1f, back);
                if (back >= 1f)
                {
                    _thrustTime = -1f;
                }
            }

            Quaternion rotation = Quaternion.Euler(m.restRotation) * Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(m.thrustRotation), thrust);
            View.Place(Holder, m.restPosition + m.thrustOffset * thrust, rotation);

            _energy *= Mathf.Exp(-m.glowFade * deltaTime);
            _angle = Mathf.Repeat(_angle + (m.spin + m.spinFire * _energy) * deltaTime, 360f);
            WeaponPart crystal = Part("Crystal");
            crystal?.Transform.SetLocalPositionAndRotation(crystal.Position + _axis * (Mathf.Sin(Time.time * 2.1f) * m.hover), Quaternion.AngleAxis(_angle, _axis) * crystal.Rotation);
            if (_glowMaterial != null)
            {
                float breath = 1f + 0.25f * Mathf.Sin(Time.time * 2.7f);
                _glowMaterial.SetColor(EmissionColorId, Color.Lerp(m.restGlow * breath, m.fireGlow, _energy));
            }
        }
    }
}
