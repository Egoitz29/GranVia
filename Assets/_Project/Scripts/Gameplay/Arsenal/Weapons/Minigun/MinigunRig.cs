using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La minigun en la mano: los cañones giran (Minigun_Barrels, sobre su eje), el arma se sube y tiembla al girar y
    /// disparar, y en la recarga se ladea, la caja vacía cae y sube la nueva. Los números están en
    /// <see cref="MinigunMotion"/>; cuándo dispara lo lleva <see cref="Minigun"/>.
    /// </summary>
    internal sealed class MinigunRig : WeaponRig
    {
        private readonly MinigunMotion _motion;
        private float _angle;
        private float _reloadTime = -1f;
        private float _reloadDuration;
        private bool _outSent;
        private bool _inSent;
        private Action _onMagazineIn;

        public MinigunRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Minigun", holder, parts)
        {
            _motion = LoadMotion<MinigunMotion>(Name);
        }

        public MinigunMotion Motion => _motion;

        /// <summary>0 parados, 1 a toda velocidad.</summary>
        public float Spin { get; set; }

        /// <summary>0..1: disparando (tiembla más).</summary>
        public float Firing { get; set; }

        /// <summary>Gatillo apretado.</summary>
        public bool Trigger { get; set; }

        public override bool Busy => IsReloading;

        public bool IsReloading => _reloadTime >= 0f;

        public float ReloadProgress => _reloadTime < 0f ? 1f : Mathf.Clamp01(_reloadTime / _reloadDuration);

        public Vector3 Muzzle => MarkerPosition("Muzzle");

        public Vector3 Ejector => MarkerPosition("Eject");

        /// <summary>Cambia la caja; <paramref name="magazineIn"/> se llama cuando encaja la nueva.</summary>
        public void Reload(float duration, Action magazineIn)
        {
            _reloadTime = 0f;
            _reloadDuration = Mathf.Max(duration, 0.3f);
            _outSent = false;
            _inSent = false;
            _onMagazineIn = magazineIn;
        }

        public override void Cancel()
        {
            _reloadTime = -1f;
            _onMagazineIn = null;
            PoseMagazine(0f, true);
        }

        public override void Animate(float deltaTime)
        {
            MinigunMotion m = _motion;
            float spin = Mathf.SmoothStep(0f, 1f, Spin);
            float reload = AnimateReload(deltaTime);

            float shake = (m.shakeSpin * spin + m.shakeFire * Firing) * Mathf.Min(Time.timeScale, 1f); // En pausa no tiembla.
            Vector3 rattle = UnityEngine.Random.insideUnitSphere * shake;
            Vector3 position = Vector3.Lerp(m.restPosition, m.firePosition, spin) + m.reloadOffset * reload + rattle;
            Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(m.restRotation), Quaternion.Euler(m.fireRotation), spin)
                                  * Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(m.reloadRotation), reload)
                                  * Quaternion.Euler(rattle.y * 300f, 0f, rattle.x * 300f);
            View.Place(Holder, position, rotation);

            // Los cañones no giran más de 1/12 de vuelta por fotograma: con más parecerían parados o marcha atrás.
            float turn = Mathf.Min(Spin * m.spinRate * 360f * deltaTime, 30f);
            _angle = Mathf.Repeat(_angle + turn, 360f);
            WeaponPart barrels = Part("Barrels");
            barrels?.Transform.SetLocalPositionAndRotation(barrels.Position, Quaternion.AngleAxis(_angle, Vector3.forward) * barrels.Rotation);
            Part("Trigger")?.Turn(Trigger ? m.triggerAngle : 0f);
        }

        /// <summary>La recarga: se ladea, suelta la caja, sube la nueva. Devuelve cuánto está ladeada (0..1).</summary>
        private float AnimateReload(float deltaTime)
        {
            if (_reloadTime < 0f)
            {
                return 0f;
            }

            MinigunMotion m = _motion;
            _reloadTime += deltaTime;
            float t = _reloadTime / _reloadDuration;
            if (!_outSent && t >= m.magazineOutAt)
            {
                _outSent = true;
                View.NotifyMagazineOut();
                View.Nudge(1.5f); // Sin el peso de la caja salta un poco.
            }

            if (!_inSent && t >= m.magazineInAt)
            {
                _inSent = true;
                View.Nudge(-2.5f);
                Action done = _onMagazineIn;
                _onMagazineIn = null;
                done?.Invoke();
            }

            if (t >= 1f)
            {
                _reloadTime = -1f;
                PoseMagazine(0f, true);
                return 0f;
            }

            // La caja cae acelerando, desaparece abajo y la nueva sube decelerando hasta encajar.
            float fallEnd = m.magazineOutAt + 0.18f;
            float riseStart = Mathf.Max(fallEnd, m.magazineInAt - 0.22f);
            if (t < m.magazineOutAt)
            {
                PoseMagazine(0f, true);
            }
            else if (t < fallEnd)
            {
                float k = (t - m.magazineOutAt) / (fallEnd - m.magazineOutAt);
                PoseMagazine(k * k, true);
            }
            else if (t < riseStart)
            {
                PoseMagazine(1f, false);
            }
            else if (t < m.magazineInAt)
            {
                float k = (t - riseStart) / Mathf.Max(m.magazineInAt - riseStart, 0.01f);
                PoseMagazine(1f - (1f - (1f - k) * (1f - k)), true);
            }
            else
            {
                PoseMagazine(0f, true);
            }

            return Mathf.SmoothStep(0f, 1f, t / 0.18f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.85f) / 0.15f));
        }

        /// <param name="out">0 puesta, 1 abajo del todo.</param>
        private void PoseMagazine(float @out, bool visible)
        {
            WeaponPart mag = Part("Mag");
            if (mag == null)
            {
                return;
            }

            mag.Move(_motion.magazineDrop * @out);
            if (mag.Transform.gameObject.activeSelf != visible)
            {
                mag.Transform.gameObject.SetActive(visible);
            }
        }
    }
}
