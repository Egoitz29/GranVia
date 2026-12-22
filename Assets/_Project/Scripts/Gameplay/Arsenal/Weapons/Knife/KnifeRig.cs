using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El cuchillo de caza en la mano, empuñado al revés. Al sacarlo lo lanza con la muñeca, da media vuelta en el aire y lo coge al revés.
    /// Apuñala de arriba abajo: la primera cae desde la derecha y, si se encadenan, la siguiente cruza desde la izquierda; la última sacude
    /// la hoja y vuelve a la guardia. Son tomas de Blender (<see cref="WeaponTakes"/>, Tools/Blender/tomas_knife.py). Los números están en
    /// <see cref="KnifeMotion"/>; cuándo y a quién se apuñala lo lleva <see cref="Knife"/>.
    /// </summary>
    internal sealed class KnifeRig : WeaponRig
    {
        private const string FromRight = "Stab";
        private const string FromLeft = "Cross"; // Empieza donde la otra acaba de sacar la hoja.

        private readonly KnifeMotion _motion;
        private readonly WeaponTakes _takes;
        private Action _onHit;
        private int _bloodLevel;

        /// <summary>Niveles de sangre del modelo (Knife_Blood1, 2...): cada uno se enciende con una muerte más.</summary>
        public const int BloodLevels = 6;

        public KnifeRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Knife", holder, parts)
        {
            _motion = LoadMotion<KnifeMotion>(Name);

            // El cuchillo con sus manchas y la marca de la punta, sin la mano: en el aire va por su cuenta.
            var body = new WeaponPart { Transform = new GameObject("Knife_Suelto").transform, Rotation = Quaternion.identity };
            body.Transform.SetParent(Holder, false);
            Part().Transform.SetParent(body.Transform, true);
            Part("Tip")?.Transform.SetParent(body.Transform, true);
            for (int i = 1; i <= BloodLevels; i++)
            {
                Part("Blood" + i)?.Transform.SetParent(body.Transform, true);
            }

            _takes = new WeaponTakes(view, Name, _motion.draw, name => name == "Body" ? body : Part(name), FromRight, FromLeft);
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

        /// <summary>Al sacarlo: cuando lo lanza y cuando lo coge al vuelo (para que suene).</summary>
        public Action Tossed { get; set; }

        public Action Caught { get; set; }

        /// <summary>Hasta que la hoja sale y se puede encadenar otra (lo que queda de la toma es la vuelta a la guardia).</summary>
        public bool IsStabbing => (_takes.Is(FromRight) || _takes.Is(FromLeft)) && _takes.Time < _takes.Moment(FromRight, "sigue");

        /// <summary>Lo que tarda desde que empieza la puñalada hasta que entra la hoja.</summary>
        public float TimeToHit(float duration) => duration * _takes.Moment(FromRight, "golpe") / _takes.Moment(FromRight, "sigue");

        /// <summary>La punta de la hoja en el mundo.</summary>
        public Vector3 Tip => MarkerPosition("Tip");

        public override bool AnimatesRaise => true;

        public override float RaiseTime => _motion.draw.time;

        public override float LowerTime => _motion.draw.holsterTime;

        /// <summary>
        /// Una puñalada; <paramref name="duration"/>, hasta que se puede encadenar otra. <paramref name="hit"/> se llama cuando entra la hoja.
        /// </summary>
        public void Stab(float duration, Action hit)
        {
            _onHit = hit;
            bool chained = _takes.Is(FromRight) && _takes.Time < _takes.Moment(FromRight, "guardia");
            _takes.Play(chained ? FromLeft : FromRight, duration, "sigue", 0.06f);
        }

        public override void Cancel()
        {
            _onHit = null;
            _takes.Stop();
        }

        public override void Animate(float deltaTime)
        {
            _takes.Step(deltaTime);
            if (_takes.At("golpe"))
            {
                Action hit = _onHit;
                _onHit = null;
                hit?.Invoke();
            }

            if (_takes.At("suelta"))
            {
                Tossed?.Invoke();
            }

            if (_takes.At("coge"))
            {
                Caught?.Invoke();
            }

            Vector3 position = _motion.restPosition;
            Quaternion rotation = Quaternion.Euler(_motion.restRotation);
            _takes.Stow(ref position, ref rotation);
            View.Place(Holder, position, rotation, true);
            _takes.Pose(Holder);
        }
    }
}
