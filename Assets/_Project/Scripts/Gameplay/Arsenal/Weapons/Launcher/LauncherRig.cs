using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El lanzagranadas en la mano: el tambor (Launcher_Cylinder, sobre su eje) gira un sexto de vuelta tras cada
    /// disparo, el gatillo entra y, en la recarga, el arma se ladea y el tambor va pasando recámara a recámara mientras
    /// se cargan. Las manos vienen pegadas al arma en el FBX: se mueven con ella y no se separan. Los números están en
    /// <see cref="LauncherMotion"/>; cuándo dispara lo lleva <see cref="GrenadeLauncher"/>.
    /// </summary>
    internal sealed class LauncherRig : WeaponRig
    {
        private const float Step = 60f;

        private readonly LauncherMotion _motion;
        private float _angle;
        private float _targetAngle;
        private float _reloadTime = -1f;
        private float _reloadDuration;
        private int _loaded;
        private int _toLoad;
        private Action _onLoaded;
        private Action _onShellIn;

        public LauncherRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Launcher", holder, parts)
        {
            _motion = LoadMotion<LauncherMotion>(Name);
        }

        public LauncherMotion Motion => _motion;

        /// <summary>Gatillo apretado.</summary>
        public bool Trigger { get; set; }

        public override bool Busy => IsReloading;

        public bool IsReloading => _reloadTime >= 0f;

        public float ReloadProgress => _reloadTime < 0f ? 1f : Mathf.Clamp01(_reloadTime / _reloadDuration);

        public Vector3 Muzzle => MarkerPosition("Muzzle");

        /// <summary>Tras un disparo: el tambor pasa a la recámara siguiente.</summary>
        public void Fired() => _targetAngle += Step;

        /// <summary>
        /// Recarga <paramref name="shells"/> recámaras: el tambor gira una por cada una (<paramref name="shellIn"/> a cada
        /// granada que entra) y <paramref name="loaded"/> se llama al acabar.
        /// </summary>
        public void Reload(float duration, int shells, Action shellIn, Action loaded)
        {
            _reloadTime = 0f;
            _reloadDuration = Mathf.Max(duration, 0.3f);
            _toLoad = Mathf.Max(shells, 1);
            _loaded = 0;
            _onShellIn = shellIn;
            _onLoaded = loaded;
        }

        public override void Cancel()
        {
            _reloadTime = -1f;
            _onLoaded = null;
            _onShellIn = null;
        }

        public override void Animate(float deltaTime)
        {
            LauncherMotion m = _motion;
            float reload = AnimateReload(deltaTime);
            Vector3 position = m.restPosition + m.reloadOffset * reload;
            Quaternion rotation = Quaternion.Euler(m.restRotation) * Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(m.reloadRotation), reload);
            View.Place(Holder, position, rotation);

            // El tambor salta a la recámara siguiente y se frena al encajar.
            _angle = Mathf.MoveTowards(_angle, _targetAngle, Step / m.cylinderTurn * deltaTime);
            if (_angle >= 360f && _targetAngle >= 360f)
            {
                _angle -= 360f;
                _targetAngle -= 360f;
            }

            float settle = Mathf.Repeat(_angle, Step) / Step;
            float shown = _angle - Mathf.Repeat(_angle, Step) + Step * (1f - (1f - settle) * (1f - settle));
            if (Mathf.Approximately(_angle, _targetAngle))
            {
                shown = _angle;
            }

            WeaponPart cylinder = Part("Cylinder");
            cylinder?.Transform.SetLocalPositionAndRotation(cylinder.Position, Quaternion.AngleAxis(-shown, Vector3.forward) * cylinder.Rotation);
            Part("Trigger")?.Turn(Trigger ? m.triggerAngle : 0f);
        }

        /// <summary>La recarga: se ladea y va metiendo granadas con el tambor girando. Devuelve cuánto está ladeada (0..1).</summary>
        private float AnimateReload(float deltaTime)
        {
            if (_reloadTime < 0f)
            {
                return 0f;
            }

            LauncherMotion m = _motion;
            _reloadTime += deltaTime;
            float t = _reloadTime / _reloadDuration;
            float span = Mathf.Max(m.loadEnd - m.loadStart, 0.05f);
            int due = Mathf.Clamp(Mathf.FloorToInt((t - m.loadStart) / span * _toLoad) + 1, 0, _toLoad);
            while (_loaded < due)
            {
                _loaded++;
                _targetAngle += Step;
                View.Nudge(-0.8f); // Cada granada que entra da un golpecito.
                _onShellIn?.Invoke();
            }

            if (t >= 1f)
            {
                _reloadTime = -1f;
                Action done = _onLoaded;
                _onLoaded = null;
                _onShellIn = null;
                done?.Invoke();
                return 0f;
            }

            return Mathf.SmoothStep(0f, 1f, t / 0.15f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.86f) / 0.14f));
        }
    }
}
