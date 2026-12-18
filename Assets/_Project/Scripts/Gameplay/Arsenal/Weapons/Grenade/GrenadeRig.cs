using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La granada: sale, se le quita la anilla y se lanza, con el arma que haya guardada mientras tanto.
    /// No es un arma que se lleve en la mano (no tiene <see cref="WeaponId"/>). Los números están en
    /// <see cref="GrenadeMotion"/>.
    /// </summary>
    internal sealed class GrenadeRig : WeaponRig
    {
        private readonly GrenadeMotion _motion;
        private float _throwTime = -1f;
        private Action _throwRelease;

        public GrenadeRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Grenade", holder, parts)
        {
            _motion = LoadMotion<GrenadeMotion>(Name);
        }

        public GrenadeMotion Motion => _motion;

        public override bool Busy => IsThrowing;

        public bool IsThrowing => _throwTime >= 0f;

        /// <summary>Saca una granada, le quita la anilla y la lanza; <paramref name="release"/> al soltarla.</summary>
        public void Throw(Action release)
        {
            _throwTime = 0f;
            _throwRelease = release;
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
            copy.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
            return grenade;
        }

        public override void Tick(float deltaTime)
        {
            if (_throwTime < 0f)
            {
                return;
            }

            GrenadeMotion m = _motion;
            _throwTime += deltaTime;
            float t = _throwTime / m.duration;
            Holder.gameObject.SetActive(t > m.appearStart && t < 1f);
            float appear = Mathf.SmoothStep(0f, 1f, (t - m.appearStart) / m.appearDuration);
            float wind = Mathf.SmoothStep(0f, 1f, (t - m.windStart) / m.windDuration);
            float fling = Mathf.SmoothStep(0f, 1f, (t - m.flingStart) / m.flingDuration);
            float leave = Mathf.SmoothStep(0f, 1f, (t - m.leaveStart) / m.leaveDuration);
            Vector3 position = m.holdPosition + m.hiddenOffset * (1f - appear) + m.windOffset * (wind * (1f - fling))
                               + m.flingOffset * fling + m.leaveOffset * leave;
            Quaternion rotation = Quaternion.Euler(m.windPitch * wind + m.flingPitch * fling, m.yaw, 0f);
            Holder.SetLocalPositionAndRotation(position, rotation);

            bool released = t >= m.release;
            Part().Transform.gameObject.SetActive(!released);
            Part("Lever")?.Transform.gameObject.SetActive(!released);
            float pulled = Mathf.Clamp01((t - m.pinPullStart) / m.pinPullDuration);
            WeaponPart pin = Part("Pin");
            if (pin != null)
            {
                pin.Transform.gameObject.SetActive(pulled < 1f);
                pin.Move(m.pinPull * pulled);
            }

            if (released && _throwRelease != null)
            {
                Action release = _throwRelease;
                _throwRelease = null;
                release();
            }

            if (t >= 1f)
            {
                _throwTime = -1f;
                Holder.gameObject.SetActive(false);
            }
        }
    }
}
