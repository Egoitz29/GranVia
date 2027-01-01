using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El báculo de la plaga encadenada en la mano. Al sacarlo sube girando en el aire delante de la palma abierta, la derecha lo caza y
    /// la izquierda tapa el cristal y lo enciende al abrir los dedos; al disparar embiste hacia delante y el rayo lo echa hacia atrás.
    /// Son tomas de Blender (<see cref="WeaponTakes"/>, Tools/Blender/tomas_plague.py). El cristal de tinta (Plague_Crystal, sobre el eje
    /// del báculo) flota y gira, y con cada salto de la cadena coge energía: brilla y gira más, y con él las cuencas de la calavera y
    /// las piedras. Los números están en <see cref="PlagueMotion"/>; el rayo lo lleva <see cref="Lab.PlagueChain"/>.
    /// </summary>
    internal sealed class PlagueRig : WeaponRig
    {
        private const string FireTake = "Fire";

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly PlagueMotion _motion;
        private readonly WeaponTakes _takes;
        private readonly Material _glowMaterial;
        private readonly Vector3 _axis;
        private readonly float _lights; // Cuándo se enciende el cristal al sacarlo.
        private float _awake = 1f;
        private float _energy;
        private float _angle;

        public PlagueRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Plague", holder, parts)
        {
            _motion = LoadMotion<PlagueMotion>(Name);
            _takes = new WeaponTakes(view, Name, _motion.draw, Part, FireTake);
            _lights = _takes.Moment(WeaponTakes.Draw, "enciende");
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

        /// <summary>Al sacarlo: cuando la mano lo caza al vuelo y cuando se enciende el cristal (para que suene).</summary>
        public Action Caught { get; set; }

        public Action Lit { get; set; }

        public override bool AnimatesRaise => true;

        public override float RaiseTime => _motion.draw.time;

        public override float LowerTime => _motion.draw.holsterTime;

        /// <summary>De donde sale el rayo: el cristal.</summary>
        public Vector3 Muzzle => MarkerPosition("Crystal");

        /// <summary>La embestida del disparo, con el cristal a tope.</summary>
        public void Fire()
        {
            _energy = 1f;
            _takes.Play(FireTake, 0f, null, _takes.Is(WeaponTakes.Draw) ? 0.09f : 0.03f);
        }

        /// <summary>0..1: la energía que le queda al cristal del último rayo.</summary>
        public float Energy => _energy;

        /// <summary>Con el cristal encendido: al sacarlo, desde que la mano izquierda abre los dedos.</summary>
        public bool Awake => _awake >= 1f;

        /// <summary>El cristal da un latido (cada salto de la cadena).</summary>
        public void Pulse(float energy) => _energy = Mathf.Max(_energy, energy);

        public override void Cancel() => _takes.Stop();

        public override void Animate(float deltaTime)
        {
            PlagueMotion m = _motion;
            _takes.Step(deltaTime);
            if (_takes.At("coge"))
            {
                Caught?.Invoke();
            }

            if (_takes.At("enciende"))
            {
                Pulse(1f);
                Lit?.Invoke();
            }

            Vector3 position = m.restPosition;
            Quaternion rotation = Quaternion.Euler(m.restRotation);
            _takes.Stow(ref position, ref rotation);
            View.Place(Holder, position, rotation, true);
            _takes.Pose(Holder);

            bool asleep = _takes.Is(WeaponTakes.Draw) && _takes.Time < _lights;
            _awake = asleep ? m.asleep : Mathf.MoveTowards(_awake, 1f, deltaTime / 0.08f);
            _energy *= Mathf.Exp(-m.glowFade * deltaTime);
            _angle = Mathf.Repeat(_angle + (m.spin * _awake + m.spinFire * _energy) * deltaTime, 360f);
            WeaponPart crystal = Part("Crystal");
            crystal?.Transform.SetLocalPositionAndRotation(crystal.Position + _axis * (Mathf.Sin(Time.time * 2.1f) * m.hover), Quaternion.AngleAxis(_angle, _axis) * crystal.Rotation);
            if (_glowMaterial != null)
            {
                float breath = 1f + 0.25f * Mathf.Sin(Time.time * 2.7f);
                _glowMaterial.SetColor(EmissionColorId, Color.Lerp(m.restGlow * (breath * _awake), m.fireGlow, _energy));
            }
        }
    }
}
