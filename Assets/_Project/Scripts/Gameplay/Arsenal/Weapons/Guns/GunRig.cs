using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Pistola y metralleta: la corredera al disparar y el cambio de cargador. Los números de cada una
    /// están en su <see cref="GunMotion"/> (Resources/Arsenal/Pistol/PistolMotion, Smg/SmgMotion).
    /// </summary>
    internal sealed class GunRig : WeaponRig
    {
        private readonly GunMotion _motion;
        private float _slide;
        private float _shotTime = 10f; // Desde el último disparo: mueve el martillo.
        private float _triggerTime = 10f; // Desde que se apretó el gatillo: mueve el gatillo y el dedo.
        private float _reloadTime = -1f;
        private float _reloadDuration;
        private bool _magazineOutSent;
        private bool _magazineInSent;

        public GunRig(WeaponView view, string name, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, name, holder, parts)
        {
            _motion = LoadMotion<GunMotion>(name);
        }

        public GunMotion Motion => _motion;

        public override bool Busy => IsReloading;

        public bool IsReloading => _reloadTime >= 0f;

        public float ReloadProgress => _reloadTime < 0f ? 1f : Mathf.Clamp01(_reloadTime / _reloadDuration);

        public Vector3 Muzzle => MarkerPosition("Muzzle");

        public Vector3 Ejector => MarkerPosition("Eject");

        public void Fired()
        {
            _slide = 1f;
            _shotTime = 0f;
            // En ráfaga el dedo no suelta: si sigue apretado, vuelve a "apretado" sin empezar desde cero.
            Vector3 times = _motion.triggerTimes;
            _triggerTime = _triggerTime < times.x + times.y + times.z * 0.5f ? Mathf.Min(_triggerTime, times.x) : 0f;
        }

        public void Reload(float duration)
        {
            _reloadTime = 0f;
            _reloadDuration = Mathf.Max(duration, 0.2f);
            _magazineOutSent = false;
            _magazineInSent = false;
        }

        public override void Cancel() => _reloadTime = -1f;

        public override void Animate(float deltaTime)
        {
            GunMotion m = _motion;
            _slide = Mathf.MoveTowards(_slide, m.slideLocksWhenEmpty && View.SlideLocked ? 1f : 0f, deltaTime * m.slideReturn);
            _shotTime += deltaTime;
            _triggerTime += deltaTime;

            float magazine = 0f; // 0 puesto, 1 fuera.
            float tilt = 0f;
            if (_reloadTime >= 0f)
            {
                _reloadTime += deltaTime;
                float t = _reloadTime / _reloadDuration;
                tilt = Mathf.SmoothStep(0f, 1f, t / m.tiltInEnd) * Mathf.SmoothStep(1f, 0f, (t - m.tiltOutStart) / Mathf.Max(1f - m.tiltOutStart, 0.01f));
                magazine = t < m.magazineBackStart
                    ? Mathf.Clamp01((t - m.magazineOutStart) / m.magazineOutDuration)
                    : 1f - Mathf.Clamp01((t - m.magazineBackStart) / m.magazineBackDuration);
                magazine *= magazine;
                if (!_magazineOutSent && t > m.magazineOutStart)
                {
                    _magazineOutSent = true;
                    View.NotifyMagazineOut();
                }

                if (!_magazineInSent && t > m.magazineInAt)
                {
                    _magazineInSent = true;
                    View.Nudge(m.magazineInKick);
                    View.NotifyMagazineIn();
                }

                if (t >= 1f)
                {
                    _reloadTime = -1f;
                }
            }

            Vector3 position = m.holdPosition + m.reloadOffset * tilt;
            Quaternion rotation = Quaternion.Euler(m.reloadTilt * tilt) * Quaternion.Euler(m.holdRotation);
            View.Place(Holder, position, rotation);

            WeaponPart clip = Part(m.magazinePart);
            if (clip != null)
            {
                clip.Move(m.magazineDrop * magazine);
                clip.Transform.gameObject.SetActive(magazine < 0.98f);
            }

            Part(m.slidePart)?.Move(new Vector3(0f, 0f, -m.slideTravel * _slide));
            AnimateTrigger(m);
            if (!string.IsNullOrEmpty(m.supportHand))
            {
                // La otra mano deja el arma y acompaña al cargador.
                Part(m.supportHand)?.Move((m.supportHandReload + m.supportHandFollow * magazine) * tilt);
            }
        }

        /// <summary>El dedo aprieta el gatillo, el martillo cae y la corredera lo vuelve a amartillar despacio.</summary>
        private void AnimateTrigger(GunMotion m)
        {
            float t = _triggerTime;
            Vector3 times = m.triggerTimes;
            float pull = t < times.x
                ? Mathf.SmoothStep(0f, 1f, t / Mathf.Max(times.x, 0.001f))
                : 1f - Mathf.SmoothStep(0f, 1f, (t - times.x - times.y) / Mathf.Max(times.z, 0.001f));
            Turn(m.triggerPart, m.triggerAngle * pull);
            if (m.fingerBends)
            {
                if (!string.IsNullOrEmpty(m.fingerPart))
                {
                    Part(m.fingerPart)?.Bend(m.fingerAngle * pull);
                }
            }
            else
            {
                Turn(m.fingerPart, m.fingerAngle * pull);
            }

            t = _shotTime;
            Vector2 hammerTimes = m.hammerTimes;
            float fall = t < hammerTimes.x
                ? Mathf.Pow(Mathf.Clamp01(t / Mathf.Max(hammerTimes.x, 0.001f)), 2f) // Cae acelerando.
                : 1f - Mathf.SmoothStep(0f, 1f, (t - hammerTimes.x) / Mathf.Max(hammerTimes.y, 0.001f));
            Turn(m.hammerPart, m.hammerAngle * fall);
        }

        /// <summary>Sin nombre no hay pieza (Part sin sufijo sería el arma entera).</summary>
        private void Turn(string part, float degrees)
        {
            if (!string.IsNullOrEmpty(part))
            {
                Part(part)?.Turn(degrees);
            }
        }
    }
}
