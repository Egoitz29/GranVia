using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La minigun en la mano: los cañones giran (Minigun_Barrels, sobre su eje) y el arma se sube y tiembla al girar y disparar.
    /// Al sacarla la derecha la sube a pulso por el asa y la izquierda llega a agarrar el puño de delante; en la recarga la derecha
    /// arranca la caja vacía, la tira, encaja la nueva y le da una palmada: son tomas de Blender (<see cref="WeaponTakes"/>,
    /// Tools/Blender/tomas_minigun.py). Los números están en <see cref="MinigunMotion"/>; cuándo dispara lo lleva <see cref="Minigun"/>.
    /// </summary>
    internal sealed class MinigunRig : WeaponRig
    {
        private const string ReloadTake = "Reload";

        private readonly MinigunMotion _motion;
        private readonly WeaponTakes _takes;
        private readonly float _reloaded; // Cuándo tiene ya la mano en el asa: lo que queda de toma es asentarse.
        private float _angle;
        private Action _onMagazineIn;

        public MinigunRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Minigun", holder, parts)
        {
            _motion = LoadMotion<MinigunMotion>(Name);
            _takes = new WeaponTakes(view, Name, _motion.draw, Part, ReloadTake);
            _reloaded = _takes.Moment(ReloadTake, "lista");
        }

        public MinigunMotion Motion => _motion;

        /// <summary>0 parados, 1 a toda velocidad.</summary>
        public float Spin { get; set; }

        /// <summary>0..1: disparando (tiembla más).</summary>
        public float Firing { get; set; }

        /// <summary>0..1: los cañones al rojo («Amén»).</summary>
        public float Heat { get; set; }

        private float _shownHeat;
        private MaterialPropertyBlock _glow;

        /// <summary>Gatillo apretado.</summary>
        public bool Trigger { get; set; }

        /// <summary>0..1: el tirón que dan los cañones al agarrarla (giran y suenan, pero no dispara).</summary>
        public float DrawSpin { get; private set; }

        /// <summary>En la recarga: la caja nueva toca el arma, y la palmada que la asienta (para que suenen).</summary>
        public Action Touched { get; set; }

        public Action Slapped { get; set; }

        public override bool Busy => IsReloading;

        public override bool AnimatesRaise => true;

        public override float RaiseTime => _motion.draw.time;

        public override float LowerTime => _motion.draw.holsterTime;

        public bool IsReloading => _takes.Is(ReloadTake) && _takes.Time < _reloaded;

        public float ReloadProgress => IsReloading ? Mathf.Clamp01(_takes.Time / _reloaded) : 1f;

        public Vector3 Muzzle => MarkerPosition("Muzzle");

        public Vector3 Ejector => MarkerPosition("Eject");

        /// <summary>Cambia la caja; <paramref name="magazineIn"/> se llama cuando encaja la nueva. En <paramref name="duration"/> segundos se puede volver a usar.</summary>
        public void Reload(float duration, Action magazineIn)
        {
            _onMagazineIn = magazineIn;
            _takes.Play(ReloadTake, Mathf.Max(duration, 0.3f), "lista");
        }

        public override void Cancel()
        {
            _onMagazineIn = null;
            _takes.Stop();
        }

        public override void Animate(float deltaTime)
        {
            MinigunMotion m = _motion;
            _takes.Step(deltaTime);
            DrawSpin = Mathf.MoveTowards(DrawSpin, 0f, deltaTime * 0.6f);
            Follow();

            float spin = Mathf.SmoothStep(0f, 1f, Spin);
            float shake = (m.shakeSpin * spin + m.shakeFire * Firing) * Mathf.Min(Time.timeScale, 1f); // En pausa no tiembla.
            Vector3 rattle = UnityEngine.Random.insideUnitSphere * shake;
            Vector3 position = Vector3.Lerp(m.restPosition, m.firePosition, spin) + rattle;
            Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(m.restRotation), Quaternion.Euler(m.fireRotation), spin)
                                  * Quaternion.Euler(rattle.y * 300f, 0f, rattle.x * 300f);
            _takes.Stow(ref position, ref rotation);
            View.Place(Holder, position, rotation, true);
            _takes.Pose(Holder);

            // Los cañones no giran más de 1/12 de vuelta por fotograma: con más parecerían parados o marcha atrás.
            float turn = Mathf.Min(Mathf.Max(Spin, DrawSpin) * m.spinRate * 360f * deltaTime, 30f);
            _angle = Mathf.Repeat(_angle + turn, 360f);
            WeaponPart barrels = Part("Barrels");
            barrels?.Transform.SetLocalPositionAndRotation(barrels.Position, Quaternion.AngleAxis(_angle, Vector3.forward) * barrels.Rotation);
            Part("Trigger")?.Turn(Trigger ? m.triggerAngle : 0f);
            Glow(barrels);
        }

        private void Glow(WeaponPart barrels)
        {
            if (barrels == null || Heat == _shownHeat)
            {
                return;
            }

            _shownHeat = Heat;
            _glow ??= new MaterialPropertyBlock();
            _glow.SetColor("_EmissionColor", new Color(2.6f, 0.3f, 0.07f) * (Heat * Heat));
            foreach (Renderer renderer in barrels.Transform.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.name.Contains(PrestigeDress.Mark)) // Los adornos de prestigio ya brillan por su cuenta.
                {
                    renderer.SetPropertyBlock(Heat > 0f ? _glow : null);
                }
            }
        }

        /// <summary>Lo que suena y lo que pasa en las tomas.</summary>
        private void Follow()
        {
            if (_takes.At("coge")) // La izquierda se cierra en el puño: los cañones dan un tirón.
            {
                DrawSpin = _motion.drawSpin;
                View.NotifyBoltHome();
            }

            if (_takes.At("fuera"))
            {
                View.NotifyMagazineOut();
            }

            if (_takes.At("toca"))
            {
                Touched?.Invoke();
            }

            if (_onMagazineIn != null && (_takes.At("dentro") || !_takes.Is(ReloadTake)))
            {
                Action done = _onMagazineIn;
                _onMagazineIn = null;
                done();
            }

            if (_takes.At("palmada"))
            {
                Slapped?.Invoke();
                DrawSpin = _motion.drawSpin; // Ya tiene balas: los cañones prueban a girar.
            }

            if (_takes.At("asa"))
            {
                View.NotifyBoltHome();
            }
        }
    }
}
