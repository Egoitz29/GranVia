using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La granada, con el arma que haya guardada mientras tanto: suben las dos manos, la izquierda le arranca la anilla y la derecha
    /// coge impulso y la lanza. Es una toma de Blender (<see cref="WeaponTakes"/>, Tools/Blender/tomas_grenade.py). No es un arma que
    /// se lleve en la mano (no tiene <see cref="WeaponId"/>). Los números están en <see cref="GrenadeMotion"/>.
    /// </summary>
    internal sealed class GrenadeRig : WeaponRig
    {
        private const string ThrowTake = "Throw";

        private readonly GrenadeMotion _motion;
        private readonly WeaponTakes _takes;
        private Action _throwRelease;

        public GrenadeRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Grenade", holder, parts)
        {
            _motion = LoadMotion<GrenadeMotion>(Name);
            _takes = new WeaponTakes(view, Name, null, name => name == "Body" ? Part() : Part(name), ThrowTake);
        }

        public GrenadeMotion Motion => _motion;

        public override bool Busy => IsThrowing;

        public bool IsThrowing { get; private set; }

        /// <summary>Saca una granada, le quita la anilla y la lanza; <paramref name="release"/> al soltarla.</summary>
        public void Throw(Action release)
        {
            IsThrowing = true;
            _throwRelease = release;
            _takes.Play(ThrowTake, _motion.duration, null, 0f);
            Part().Transform.gameObject.SetActive(true);
            Part("Lever")?.Transform.gameObject.SetActive(true);
        }

        /// <summary>Una copia de la granada (sin mano ni anilla) para lanzarla al mundo.</summary>
        public GameObject Clone(Vector3 position)
        {
            var grenade = new GameObject("Granada");
            grenade.transform.position = position;
            WeaponPart body = Part();
            GameObject copy = UnityEngine.Object.Instantiate(body.Transform.gameObject, grenade.transform);
            copy.transform.SetLocalPositionAndRotation(Vector3.zero, body.Rotation);
            copy.layer = 0;
            copy.SetActive(true);
            copy.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
            return grenade;
        }

        public override void Tick(float deltaTime)
        {
            if (!IsThrowing)
            {
                return;
            }

            _takes.Step(deltaTime);
            bool over = !_takes.Is(ThrowTake);
            if (_throwRelease != null && (over || _takes.At("suelta")))
            {
                Action release = _throwRelease;
                _throwRelease = null;
                release();
                Part().Transform.gameObject.SetActive(false); // Ya vuela la copia.
            }

            if (_takes.At("fuera"))
            {
                Part("Lever")?.Transform.gameObject.SetActive(false); // Ha saltado y se ha ido de la pantalla.
            }

            IsThrowing = !over;
            Holder.gameObject.SetActive(IsThrowing);
            Holder.SetLocalPositionAndRotation(_motion.restPosition, Quaternion.Euler(_motion.restRotation));
            _takes.Pose(Holder);
        }
    }
}
