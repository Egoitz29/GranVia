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
    /// guardarla, disparar y recargar salen de esa toma, cada trozo con lo que dura en el juego; si no, se anima por código,
    /// menos la recarga si la tiene hecha en Blender (<c>&lt;Arma&gt;Reload.asset</c>: <see cref="WeaponTakes"/>, Tools/Blender/tomas_smg.py).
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

        private const string ReloadTake = "Reload";

        private readonly GunMotion _motion;
        private readonly WeaponTakes _takes; // La recarga de Blender; null si no la tiene.
        private readonly float _reloaded; // Cuándo se puede volver a disparar en ella: lo que le queda es asentarse.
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
        private float _lastFrame; // El de la toma en el fotograma anterior, para saber por dónde acaba de pasar.
        private Vector3 _slideBack; // Hacia atrás en el espacio del padre de la corredera.

        // Sin animación: sacudidas con muelle (al sacar y meter el cargador, al soltar la palanca).
        private Jolt _joltPosition;
        private Jolt _joltRotation;
        private Jolt _joltHand;
        private bool _reloadEndSent;

        // Sin animación, con GunMotion.codeDraw: sacarla tirando de la palanca de carga.
        private float _chargeClock; // Desde que llegó a la mano.
        private float _chargeWeight = 1f; // 1 entera; baja a 0 si se dispara, se recarga o se guarda a medias.
        private bool _chargeCut;
        private bool _chargeGrabSent;
        private bool _chargePullSent;
        private bool _chargeReleaseSent;

        public GunRig(WeaponView view, string name, Transform holder, Dictionary<string, WeaponPart> parts, AnimationClip clip = null)
            : base(view, name, holder, parts)
        {
            _motion = LoadMotion<GunMotion>(name);
            if (clip == null)
            {
                if (WeaponTakes.Exists(name, ReloadTake))
                {
                    _takes = new WeaponTakes(view, name, null, Part, ReloadTake);
                    _reloaded = _takes.Moment(ReloadTake, "lista");
                }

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

        public override bool AnimatesRaise => _animated || CodeDraw;

        public override float RaiseTime => _animated ? _motion.drawTime : CodeDraw ? _motion.codeDrawTime : base.RaiseTime;

        public override float LowerTime => _animated ? _motion.holsterTime : CodeDraw ? _motion.codeHolsterTime : base.LowerTime;

        /// <summary>Se saca por código tirando de la palanca (solo sin la toma del FBX).</summary>
        private bool CodeDraw => !_animated && _motion.codeDraw;

        public bool IsReloading => _takes != null ? _takes.Is(ReloadTake) && _takes.Time < _reloaded : _reloadTime >= 0f;

        public float ReloadProgress => !IsReloading ? 1f : Mathf.Clamp01(_takes != null ? _takes.Time / _reloaded : _reloadTime / _reloadDuration);

        public Vector3 Muzzle => MarkerPosition("Muzzle");

        public Vector3 Ejector => MarkerPosition("Eject");

        public void Fired()
        {
            _slide = 1f;
            _shotTime = 0f;
            _settleClock = 10f; // Disparar corta el final de sacarla, y el de recargarla.
            _chargeCut = true;
            _takes?.Stop(0.1f);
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
            _settleClock = 10f;
            _chargeCut = true;
            _reloadDuration = Mathf.Max(duration, 0.2f);
            if (_takes != null)
            {
                _takes.Play(ReloadTake, _reloadDuration, "lista");
                return;
            }

            _reloadTime = 0f;
            _magazineOutSent = false;
            _magazineInSent = false;
            _reloadEndSent = false;
        }

        public override void Cancel()
        {
            _reloadTime = -1f;
            _takes?.Stop();
        }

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
            FollowReload(deltaTime);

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
                    if (!_animated)
                    {
                        // Sin el peso del cargador el arma salta, y la mano se va hacia abajo con él.
                        _joltPosition.Hit(m.magazineOutJoltPosition);
                        _joltRotation.Hit(m.magazineOutJoltRotation);
                        _joltHand.Hit(new Vector3(0f, -0.5f, 0f));
                    }
                }

                if (!_magazineInSent && t > inAt)
                {
                    _magazineInSent = true;
                    View.Nudge(m.magazineInKick);
                    View.NotifyMagazineIn();
                    if (!_animated)
                    {
                        _joltPosition.Hit(m.magazineInJoltPosition);
                        _joltRotation.Hit(m.magazineInJoltRotation);
                        _joltHand.Hit(m.handMagazineInJolt);
                    }
                }

                if (!_animated && !_reloadEndSent && t > m.tiltOutStart)
                {
                    _reloadEndSent = true;
                    _joltRotation.Hit(m.reloadEndJoltRotation); // Se echa a su sitio con un vaivén.
                }

                if (t >= 1f)
                {
                    _reloadTime = -1f;
                }
            }

            Vector3 position = m.holdPosition + m.reloadOffset * tilt;
            Vector3 euler = m.reloadTilt * tilt;
            if (!_animated)
            {
                if (reload >= 0f)
                {
                    // La mano tira del cargador (el arma baja con él) y, al traer el nuevo, el arma baja a buscarlo.
                    float t = reload;
                    float yank = Hump((t - (m.magazineOutStart - m.magazineYankLead)) / Mathf.Max(m.magazineYankLead * 1.4f, 0.01f));
                    float meet = Hump((t - m.magazineBackStart) / Mathf.Max(m.magazineInAt - m.magazineBackStart + 0.02f, 0.01f));
                    position += m.magazineYankPosition * yank + m.magazineMeetPosition * meet;
                    euler += m.magazineYankRotation * yank + m.magazineMeetRotation * meet;
                    // Mientras está ladeada no se queda clavada: se mece un poco.
                    float time = _reloadTime;
                    euler += new Vector3(Mathf.Sin(time * 5.1f) * 1.2f, Mathf.Sin(time * 3.7f + 1f) * 1.5f, Mathf.Sin(time * 4.3f + 2f) * 2f) * tilt;
                }

                if (CodeDraw)
                {
                    AnimateDraw(deltaTime, ref position, ref euler);
                }

                _joltPosition.Step(m.joltStiffness, m.joltDamping, deltaTime);
                _joltRotation.Step(m.joltStiffness * 0.85f, m.joltDamping, deltaTime);
                _joltHand.Step(m.joltStiffness * 1.2f, m.joltDamping, deltaTime);
                position += _joltPosition.Value;
                euler += _joltRotation.Value;
            }

            Quaternion rotation = _drawTurn * Quaternion.Euler(euler) * Quaternion.Euler(m.holdRotation);
            View.Place(Holder, position, rotation, _animated || CodeDraw);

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

            AnimateTrigger(m);
            bool posed = _takes != null && _takes.Pose(Holder);
            WeaponPart clip = _takes == null ? Part(m.magazinePart) : null;
            if (clip != null)
            {
                clip.Move(m.magazineDrop * magazine);
                clip.Transform.gameObject.SetActive(magazine < 0.98f);
            }

            Part(m.slidePart)?.Move(new Vector3(0f, 0f, -m.slideTravel * _slide) + _chargeBolt);
            WeaponPart hand = string.IsNullOrEmpty(m.supportHand) ? null : Part(m.supportHand);
            if (hand != null)
            {
                // La otra mano deja el arma y acompaña al cargador (o va como en la toma de recargar); al sacarla, va a la palanca.
                Vector3 follow = (m.supportHandReload + m.supportHandFollow * magazine) * tilt + _joltHand.Value;
                Vector3 from = posed ? hand.Transform.localPosition : hand.Position;
                Quaternion turned = posed ? hand.Transform.localRotation : hand.Rotation;
                hand.Transform.SetLocalPositionAndRotation(_chargeHandTurn * from + _chargeHand + follow, _chargeHandTurn * turned);
            }
        }

        /// <summary>La recarga de Blender: avanza, y lo que suena y lo que pasa en ella.</summary>
        private void FollowReload(float deltaTime)
        {
            if (_takes == null)
            {
                return;
            }

            _takes.Step(deltaTime);
            if (_takes.At("saca"))
            {
                View.NotifyMagazineOut();
            }

            if (_takes.At("mete"))
            {
                View.NotifyMagazineIn();
            }

            if (_takes.At("palmada"))
            {
                View.NotifyMagazineSlap();
                View.Nudge(_motion.magazineInKick);
            }
        }

        // Lo que AnimateDraw deja: el giro de más del arma entera (en el espacio de la cámara), la palanca
        // y la mano de apoyo (en el espacio del arma).
        private Quaternion _drawTurn = Quaternion.identity;
        private Vector3 _chargeBolt;
        private Vector3 _chargeHand;
        private Quaternion _chargeHandTurn = Quaternion.identity;

        /// <summary>
        /// Sacarla como la UMP: entra girando desde abajo a la derecha enseñando el costado, la mano de apoyo
        /// va a la palanca, tira de ella, la suelta de golpe (el arma da un respingo) y vuelve a su sitio.
        /// Disparar o recargar lo corta (se funde enseguida con la postura normal).
        /// </summary>
        private void AnimateDraw(float deltaTime, ref Vector3 position, ref Vector3 euler)
        {
            GunMotion m = _motion;
            float raise = View.Raise;
            bool lowering = View.Lowering;
            if (!lowering && raise <= 0.3f)
            {
                // Recién empezando a sacarla (aún no se puede disparar): empieza todo de nuevo.
                _chargeCut = false;
                _chargeWeight = 1f;
                _chargeGrabSent = _chargePullSent = _chargeReleaseSent = false;
            }

            if (lowering)
            {
                _chargeCut = true;
            }

            _chargeClock = raise < 1f || lowering ? 0f : _chargeClock + deltaTime;
            _chargeWeight = Mathf.MoveTowards(_chargeWeight, _chargeCut ? 0f : 1f, deltaTime / 0.12f);
            float w = _chargeWeight;
            float clock = raise < 1f ? raise * m.codeDrawTime : m.codeDrawTime + _chargeClock;

            Vector4 times = m.chargeTimes; // Sale hacia la palanca, la coge, ha tirado, la suelta.
            float letGo = times.w;

            if (m.HasDrawTake)
            {
                PlayDrawTake(clock, w, raise, lowering, ref position);
                DrawEvents(clock, times, false);
                return;
            }

            _drawTurn = Quaternion.identity;
            _chargeHandTurn = Quaternion.identity;

            // El arma: la postura de tirar de la palanca hasta soltarla; luego vuelve a la normal.
            float pose = 1f - Mathf.SmoothStep(0f, 1f, (clock - letGo - 0.05f) / Mathf.Max(m.chargeEnd - letGo - 0.05f, 0.01f));
            Vector3 chargeAt = m.chargePosition * (pose * w);
            Vector3 chargeTurn = m.chargeRotation * (pose * w);

            // La palanca: atrás mientras tira, y adelante de golpe (acelerando) al soltarla.
            float bolt;
            if (clock < letGo)
            {
                bolt = Mathf.SmoothStep(0f, 1f, (clock - times.y) / Mathf.Max(times.z - times.y, 0.01f));
            }
            else
            {
                float snap = Mathf.Clamp01((clock - letGo) / m.chargeSnapTime);
                bolt = 1f - snap * snap;
            }

            // La mano: va a la palanca, tira con ella, se queda un momento atrás al soltarla y vuelve.
            float reach = clock < letGo
                ? Mathf.SmoothStep(0f, 1f, (clock - times.x) / Mathf.Max(times.y - times.x, 0.01f))
                : 1f - Mathf.SmoothStep(0f, 1f, (clock - letGo - 0.06f) / Mathf.Max(m.chargeEnd - letGo - 0.1f, 0.01f));
            float pulled = clock < letGo ? bolt : 1f;
            _chargeBolt = Vector3.back * (m.chargeTravel * bolt * w);
            // Sin atravesar el arma: suelta el cargador bajando un poco, sale hacia fuera y después sube a la palanca
            // (y al volver, al revés). Agarrada, va atrás con la palanca.
            float lead = Mathf.Clamp(m.chargeHandLead, 0f, 0.9f);
            float side = Mathf.SmoothStep(0f, 1f, reach / (1f - lead));
            float up = Mathf.SmoothStep(0f, 1f, (reach - lead) / (1f - lead));
            float dip = Mathf.Sin(Mathf.PI * Mathf.Min(reach / 0.6f, 1f)) * m.chargeHandDip;
            Vector3 grab = m.chargeHandGrab;
            _chargeHand = (new Vector3(grab.x * side, grab.y * up - dip, grab.z * up) + Vector3.back * (m.chargeTravel * pulled * up)) * w;

            // Al tirar, el arma se va un poco con la mano.
            float pull = clock < letGo ? bolt : 1f - Mathf.SmoothStep(0f, 1f, (clock - letGo) / 0.12f);
            chargeAt += m.chargePullPosition * (pull * w);
            chargeTurn += m.chargePullRotation * (pull * w);

            if (lowering)
            {
                // Guardarla: se va hacia abajo a la derecha, por donde salió.
                float k = Mathf.SmoothStep(0f, 1f, raise);
                position += Vector3.LerpUnclamped(m.drawFromPosition, chargeAt, k);
                euler += Vector3.LerpUnclamped(m.drawFromRotation, chargeTurn, k);
            }
            else
            {
                // Sacarla: entra girando y se pasa un poco antes de quedarse.
                float k = BackOut(raise);
                position += Vector3.LerpUnclamped(m.drawFromPosition, chargeAt, k);
                euler += Vector3.LerpUnclamped(m.drawFromRotation, chargeTurn, k);
            }

            if (!lowering)
            {
                DrawEvents(clock, times, true);
            }
        }

        /// <summary>
        /// Los momentos de sacarla: coge la palanca, ha tirado (suena) y vuelve de golpe (suena y la vista da un respingo).
        /// Con la toma de Blender las sacudidas ya van en ella (<paramref name="jolts"/> false).
        /// </summary>
        private void DrawEvents(float clock, Vector4 times, bool jolts)
        {
            GunMotion m = _motion;
            if (_chargeCut || View.Lowering)
            {
                return;
            }

            if (!_chargeGrabSent && clock >= times.y)
            {
                _chargeGrabSent = true;
                if (jolts)
                {
                    _joltRotation.Hit(new Vector3(18f, 0f, -20f)); // La mano agarra la palanca.
                }
            }

            if (!_chargePullSent && clock >= times.z)
            {
                _chargePullSent = true;
                View.NotifyBoltBack();
            }

            if (!_chargeReleaseSent && clock >= times.w + m.chargeSnapTime)
            {
                _chargeReleaseSent = true;
                View.Nudge(m.chargeKick);
                if (jolts)
                {
                    _joltPosition.Hit(m.chargeJoltPosition);
                    _joltRotation.Hit(m.chargeJoltRotation);
                }

                View.NotifyBoltHome();
            }
        }

        /// <summary>
        /// La toma de Blender (<see cref="GunMotion.HasDrawTake"/>): el arma entera, la palanca y la mano de apoyo, fotograma a
        /// fotograma; con <paramref name="weight"/> &lt; 1 se funde con la postura normal (al disparar a medias). Al guardarla
        /// se va por donde se va sin toma.
        /// </summary>
        private void PlayDrawTake(float clock, float weight, float raise, bool lowering, ref Vector3 position)
        {
            GunMotion m = _motion;
            int count = m.drawGunPosition.Length;
            float at = clock * Mathf.Max(m.drawSampleRate, 1f);
            Vector3 gunAt = Vector3.zero, boltAt = Vector3.zero, handAt = Vector3.zero;
            Quaternion gunTurn = Quaternion.identity, handTurn = Quaternion.identity;
            if (at < count - 1)
            {
                int i = Mathf.Max((int)at, 0);
                float t = Mathf.Clamp01(at - i);
                gunAt = Vector3.Lerp(m.drawGunPosition[i], m.drawGunPosition[i + 1], t) * weight;
                gunTurn = Quaternion.Slerp(Quaternion.identity, Quaternion.Slerp(m.drawGunRotation[i], m.drawGunRotation[i + 1], t), weight);
                boltAt = Vector3.Lerp(m.drawBoltPosition[i], m.drawBoltPosition[i + 1], t) * weight;
                handAt = Vector3.Lerp(m.drawHandPosition[i], m.drawHandPosition[i + 1], t) * weight;
                handTurn = Quaternion.Slerp(Quaternion.identity, Quaternion.Slerp(m.drawHandRotation[i], m.drawHandRotation[i + 1], t), weight);
            }

            // La toma está en el espacio del arma en reposo; se pasa al de la cámara, donde se coloca.
            Quaternion hold = Quaternion.Euler(m.holdRotation);
            Vector3 offset = hold * gunAt;
            Quaternion turn = hold * gunTurn * Quaternion.Inverse(hold);
            if (lowering)
            {
                float k = Mathf.SmoothStep(0f, 1f, raise);
                position += Vector3.LerpUnclamped(m.drawFromPosition, offset, k);
                _drawTurn = Quaternion.Slerp(Quaternion.Euler(m.drawFromRotation), turn, k);
            }
            else
            {
                position += offset;
                _drawTurn = turn;
            }

            _chargeBolt = boltAt;
            _chargeHand = handAt;
            _chargeHandTurn = handTurn;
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
                _lastFrame = 0f;
            }

            if (pose == Pose.Settle)
            {
                SlideSounds(m.animDrawSlideFrames, frame);
            }
            else if (pose == Pose.Reload)
            {
                SlideSounds(m.animReloadSlideFrames, frame);
            }

            _lastFrame = frame;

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

        /// <summary>Amartillarla: suena la corredera al ir atrás (x) y al cerrarse (y). Si se dispara a medias, la toma se corta y no suena.</summary>
        private void SlideSounds(Vector2 frames, float frame)
        {
            if (_lastFrame < frames.x && frame >= frames.x)
            {
                View.NotifyBoltBack();
            }

            if (_lastFrame < frames.y && frame >= frames.y)
            {
                View.NotifyBoltHome();
            }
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
                WeaponPart finger = string.IsNullOrEmpty(m.fingerPart) ? null : Part(m.fingerPart);
                if (finger != null)
                {
                    finger.Bend(m.fingerAngle * pull);
                }
                else
                {
                    _takes?.Squeeze(m.fingerPart + "1", m.fingerAngle * pull); // Falange a falange: gira entero desde el nudillo.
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
