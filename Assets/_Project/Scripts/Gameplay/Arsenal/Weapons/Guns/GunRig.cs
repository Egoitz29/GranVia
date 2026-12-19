using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Pistola y metralleta: la corredera al disparar y el cambio de cargador. Los números de cada una
    /// están en su <see cref="GunMotion"/> (Resources/Arsenal/Pistol/PistolMotion, Smg/SmgMotion).
    /// Si el arma trae animación (<c>&lt;Arma&gt;ToonAnim.fbx</c>, con sus manos colgadas de sus huesos), sacarla,
    /// guardarla, disparar y recargar salen de esa toma, cada trozo con lo que dura en el juego; si no, se anima por código.
    /// </summary>
    internal sealed class GunRig : WeaponRig
    {
        private enum Pose
        {
            Idle,
            Draw,
            Settle, // Ya en la mano: el final de sacarla (revisa la corredera).
            Holster,
            Reload,
        }

        private readonly GunMotion _motion;
        private float _slide;
        private float _shotTime = 10f; // Desde el último disparo: mueve el martillo.
        private float _triggerTime = 10f; // Desde que se apretó el gatillo: mueve el gatillo y el dedo.
        private float _reloadTime = -1f;
        private float _reloadDuration;
        private bool _magazineOutSent;
        private bool _magazineInSent;

        // Con animación: una toma con todo; cada entrada de la mezcla la muestra en un momento distinto.
        private readonly bool _animated;
        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private AnimationClipPlayable _current; // Lo que toca ahora (sacar, guardar, recargar o quieta).
        private AnimationClipPlayable _previous; // Lo de antes, mientras se funde con lo de ahora.
        private AnimationClipPlayable _shot; // El retroceso del disparo, por encima.
        private Pose _pose = Pose.Idle;
        private float _fade = 1f; // 0 recién cambiado, 1 ya solo lo de ahora.
        private float _attackClock = 10f;
        private float _settleClock = 10f;
        private Vector3 _slideBack; // Hacia atrás en el espacio del padre de la corredera.

        public GunRig(WeaponView view, string name, Transform holder, Dictionary<string, WeaponPart> parts, AnimationClip clip = null)
            : base(view, name, holder, parts)
        {
            _motion = LoadMotion<GunMotion>(name);
            if (clip == null)
            {
                return;
            }

            _animated = true;
            // Las rutas de la toma van desde la raíz del FBX (el hijo del soporte), que ya trae su Animator.
            Transform model = holder.childCount > 0 ? holder.GetChild(0) : holder;
            if (!model.TryGetComponent(out Animator animator))
            {
                animator = model.gameObject.AddComponent<Animator>();
            }

            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _graph = PlayableGraph.Create(name + "Rig");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _mixer = AnimationMixerPlayable.Create(_graph, 3);
            _current = AnimationClipPlayable.Create(_graph, clip);
            _previous = AnimationClipPlayable.Create(_graph, clip);
            _shot = AnimationClipPlayable.Create(_graph, clip);
            _graph.Connect(_current, 0, _mixer, 0);
            _graph.Connect(_previous, 0, _mixer, 1);
            _graph.Connect(_shot, 0, _mixer, 2);
            var output = AnimationPlayableOutput.Create(_graph, name, animator);
            output.SetSourcePlayable(_mixer);
            _current.SetTime(FrameTime(_motion.animIdleFrame));
            _mixer.SetInputWeight(0, 1f);
            _graph.Evaluate();

            // La corredera va atrás por el eje del arma: hacia -z del soporte cuando el arma está en reposo.
            WeaponPart slide = Part(_motion.slidePart);
            if (slide != null && slide.Transform.parent != null)
            {
                _slideBack = slide.Transform.parent.InverseTransformDirection(holder.TransformDirection(Vector3.back)).normalized;
            }
        }

        public GunMotion Motion => _motion;

        public bool Animated => _animated;

        public override bool Busy => IsReloading;

        public override bool AnimatesRaise => _animated;

        public override float RaiseTime => _animated ? _motion.drawTime : base.RaiseTime;

        public override float LowerTime => _animated ? _motion.holsterTime : base.LowerTime;

        public bool IsReloading => _reloadTime >= 0f;

        public float ReloadProgress => _reloadTime < 0f ? 1f : Mathf.Clamp01(_reloadTime / _reloadDuration);

        public Vector3 Muzzle => MarkerPosition("Muzzle");

        public Vector3 Ejector => MarkerPosition("Eject");

        public void Fired()
        {
            _slide = 1f;
            _shotTime = 0f;
            _settleClock = 10f; // Disparar corta el final de sacarla.
            // En ráfaga el dedo no suelta: si sigue apretado, vuelve a "apretado" sin empezar desde cero.
            Vector3 times = _motion.triggerTimes;
            _triggerTime = _triggerTime < times.x + times.y + times.z * 0.5f ? Mathf.Min(_triggerTime, times.x) : 0f;

            // El retroceso de la animación: si aún está volviendo de otro, sube desde donde va (sin saltos).
            GunMotion m = _motion;
            float rise = Mathf.Min(m.attackRiseTime, m.attackTime);
            if (_attackClock >= m.attackTime)
            {
                _attackClock = 0f;
            }
            else if (_attackClock > rise)
            {
                float left = 1f - (_attackClock - rise) / Mathf.Max(m.attackTime - rise, 0.001f);
                _attackClock = rise * Mathf.Clamp01(left);
            }
        }

        public void Reload(float duration)
        {
            _reloadTime = 0f;
            _reloadDuration = Mathf.Max(duration, 0.2f);
            _magazineOutSent = false;
            _magazineInSent = false;
            _settleClock = 10f;
        }

        public override void Cancel() => _reloadTime = -1f;

        public override void Dispose()
        {
            if (_graph.IsValid())
            {
                _graph.Destroy();
            }
        }

        public override void Animate(float deltaTime)
        {
            GunMotion m = _motion;
            _slide = Mathf.MoveTowards(_slide, m.slideLocksWhenEmpty && View.SlideLocked ? 1f : 0f, deltaTime * m.slideReturn);
            _shotTime += deltaTime;
            _triggerTime += deltaTime;
            _attackClock += deltaTime;
            _settleClock += deltaTime;

            float magazine = 0f; // 0 puesto, 1 fuera.
            float tilt = 0f;
            float reload = -1f;
            if (_reloadTime >= 0f)
            {
                _reloadTime += deltaTime;
                float t = _reloadTime / _reloadDuration;
                reload = Mathf.Clamp01(t);
                float outAt = _animated ? m.animMagazineOutAt : m.magazineOutStart;
                float inAt = _animated ? m.animMagazineInAt : m.magazineInAt;
                if (!_animated)
                {
                    tilt = Mathf.SmoothStep(0f, 1f, t / m.tiltInEnd) * Mathf.SmoothStep(1f, 0f, (t - m.tiltOutStart) / Mathf.Max(1f - m.tiltOutStart, 0.01f));
                    magazine = t < m.magazineBackStart
                        ? Mathf.Clamp01((t - m.magazineOutStart) / m.magazineOutDuration)
                        : 1f - Mathf.Clamp01((t - m.magazineBackStart) / m.magazineBackDuration);
                    magazine *= magazine;
                }

                if (!_magazineOutSent && t > outAt)
                {
                    _magazineOutSent = true;
                    View.NotifyMagazineOut();
                }

                if (!_magazineInSent && t > inAt)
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
            View.Place(Holder, position, rotation, _animated);

            if (_animated)
            {
                AnimateClip(deltaTime, reload);
                WeaponPart slide = Part(m.slidePart);
                if (slide != null)
                {
                    slide.Transform.localPosition += _slideBack * (m.slideTravel * _slide);
                }

                Turn(m.triggerPart, m.triggerAngle * TriggerPull(m));
                return;
            }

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

        /// <summary>Elige el trozo de la toma que toca, lo funde con el anterior y le suma el retroceso del disparo.</summary>
        private void AnimateClip(float deltaTime, float reload)
        {
            GunMotion m = _motion;
            float raise = View.Raise;
            if (_pose == Pose.Draw && raise >= 1f && !View.Lowering)
            {
                _settleClock = 0f; // Acaba de llegar a la mano: sigue con el final de sacarla.
            }

            Pose pose;
            float frame;
            if (View.Lowering)
            {
                pose = Pose.Holster;
                frame = Mathf.Lerp(m.animHolsterFrames.x, m.animHolsterFrames.y, 1f - raise);
            }
            else if (raise < 1f)
            {
                pose = Pose.Draw;
                frame = Mathf.Lerp(m.animDrawFrames.x, m.animDrawFrames.y, raise);
            }
            else if (reload >= 0f)
            {
                pose = Pose.Reload;
                frame = Mathf.Lerp(m.animReloadFrames.x, m.animReloadFrames.y, reload);
            }
            else if (_settleClock < m.drawSettleTime && m.animDrawSettleEnd > m.animDrawFrames.y)
            {
                pose = Pose.Settle;
                frame = Mathf.Lerp(m.animDrawFrames.y, m.animDrawSettleEnd, _settleClock / m.drawSettleTime);
            }
            else
            {
                pose = Pose.Idle;
                frame = m.animIdleFrame;
            }

            if (pose != _pose)
            {
                // Lo de antes se queda quieto donde estaba y se va fundiendo con lo nuevo.
                _previous.SetTime(_current.GetTime());
                // Sin fundido al empezar a sacarla (sale de fuera) ni al pasar de sacarla a su final (sigue la misma toma).
                bool continues = (pose == Pose.Draw && raise <= 0.001f) || (pose == Pose.Settle && _pose == Pose.Draw);
                _fade = m.animBlendTime > 0f && !continues ? 0f : 1f;
                _pose = pose;
            }

            _fade = m.animBlendTime > 0f ? Mathf.MoveTowards(_fade, 1f, deltaTime / m.animBlendTime) : 1f;
            _current.SetTime(FrameTime(frame));

            float shot = 0f;
            if (_attackClock < m.attackTime && pose == Pose.Idle)
            {
                float rise = Mathf.Min(m.attackRiseTime, m.attackTime);
                Vector3 frames = m.animAttackFrames;
                float attackFrame = _attackClock < rise
                    ? Mathf.Lerp(frames.x, frames.y, Mathf.SmoothStep(0f, 1f, _attackClock / Mathf.Max(rise, 0.001f)))
                    : Mathf.Lerp(frames.y, frames.z, (_attackClock - rise) / Mathf.Max(m.attackTime - rise, 0.001f));
                _shot.SetTime(FrameTime(attackFrame));
                shot = m.attackWeight;
            }

            float fade = Mathf.SmoothStep(0f, 1f, _fade);
            _mixer.SetInputWeight(0, (1f - shot) * fade);
            _mixer.SetInputWeight(1, (1f - shot) * (1f - fade));
            _mixer.SetInputWeight(2, shot);
            _graph.Evaluate();
        }

        private double FrameTime(float frame) => Mathf.Max(frame - 1f, 0f) / Mathf.Max(_motion.animFps, 1f);

        private float TriggerPull(GunMotion m)
        {
            float t = _triggerTime;
            Vector3 times = m.triggerTimes;
            return t < times.x
                ? Mathf.SmoothStep(0f, 1f, t / Mathf.Max(times.x, 0.001f))
                : 1f - Mathf.SmoothStep(0f, 1f, (t - times.x - times.y) / Mathf.Max(times.z, 0.001f));
        }

        /// <summary>El dedo aprieta el gatillo, el martillo cae y la corredera lo vuelve a amartillar despacio.</summary>
        private void AnimateTrigger(GunMotion m)
        {
            float pull = TriggerPull(m);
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

            float t = _shotTime;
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
