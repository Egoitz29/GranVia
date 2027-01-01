using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La minigun en la mano: los cañones giran (Minigun_Barrels, sobre su eje) y el arma se sube y tiembla al girar y disparar.
    /// Al sacarla la derecha la sube a pulso por el asa y la izquierda llega a agarrar el puño de delante; en la recarga la derecha
    /// levanta la palanca del alimentador, saca la caja vacía por su asa, la tira, mete la nueva por la corredera y baja la palanca de un manotazo: son tomas de Blender (<see cref="WeaponTakes"/>,
    /// Tools/Blender/tomas_minigun.py). Los números están en <see cref="MinigunMotion"/>; cuándo dispara lo lleva <see cref="Minigun"/>.
    /// </summary>
    internal sealed class MinigunRig : WeaponRig
    {
        private const string ReloadTake = "Reload";

        private readonly MinigunMotion _motion;
        private readonly WeaponTakes _takes;
        private readonly float _reloaded; // Cuándo tiene ya la mano en el asa: lo que queda de toma es asentarse.
        private readonly float _removed; // La caja vacía se despega, sale de la vista y la nueva encaja, en la recarga.
        private readonly float _brought;
        private readonly float _home;
        private float _charge = 1f;
        private readonly WeaponPart[] _belt = new WeaponPart[4]; // Los cartuchos de la ventanilla del alimentador, de dentro afuera.
        private readonly Transform[] _stack = new Transform[7]; // Los de la ventana de la caja, de abajo arriba.
        private float _rounds = float.MaxValue;
        private float _advance; // 0..1: lo que ha entrado ya el primero de la cinta.
        private float _due; // Lo disparado que la cinta aún no ha avanzado.
        private float _pulled; // Cuántos sitios está sacada la cinta: sale con la caja vacía y entra con la nueva.
        private float _angle;
        private Action _onMagazineIn;

        public MinigunRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Minigun", holder, parts)
        {
            _motion = LoadMotion<MinigunMotion>(Name);
            _takes = new WeaponTakes(view, Name, _motion.draw, Part, ReloadTake);
            _reloaded = _takes.Moment(ReloadTake, "lista");
            _removed = _takes.Moment(ReloadTake, "fuera");
            _home = _takes.Moment(ReloadTake, "dentro");
            _brought = Mathf.Lerp(_takes.Moment(ReloadTake, "tira"), _takes.Moment(ReloadTake, "toca"), 0.4f);
            for (int i = 0; i < _belt.Length; i++)
            {
                _belt[i] = Part($"Round{i + 1}");
            }

            Transform box = Part("Mag")?.Transform;
            for (int i = 0; box != null && i < _stack.Length; i++)
            {
                _stack[i] = box.Find($"Minigun_Stack{i + 1}");
                if (_stack[i] != null)
                {
                    _stack[i].gameObject.layer = box.gameObject.layer;
                }
            }
        }

        public MinigunMotion Motion => _motion;

        /// <summary>0 parados, 1 a toda velocidad.</summary>
        public float Spin { get; set; }

        /// <summary>0..1: disparando (tiembla más).</summary>
        public float Firing { get; set; }

        /// <summary>0..1: los cañones encendidos en violeta, como el cristal del báculo («Amén»).</summary>
        public float Glow { get; set; }

        /// <summary>Metros hasta donde se apunta: los cañones miran justo ahí, no en paralelo a la vista.</summary>
        public float AimDistance { get; set; } = FarAim;

        /// <summary>El láser está encendido: los cañones no se salen de la línea del rayo ni con el vaivén ni al girar la vista.</summary>
        public bool Locked { get; set; }

        /// <summary>0..1: lo que queda en la caja que se ve. Las luces de la de «Amén» bajan con ella; en la recarga, la nueva llega llena.</summary>
        public float Charge
        {
            get => IsReloading && _takes.Time > _brought ? 1f : _charge;
            set => _charge = value;
        }

        /// <summary>0..1: lo que le llega al arma de la caja: nada mientras no hay ninguna puesta.</summary>
        public float Fed => IsReloading && _takes.Time > _removed && _takes.Time < _home ? 0f : Charge;

        /// <summary>Cartuchos que le quedan a la cinta, de los que se ven (uno por cada <see cref="ShotsPerRound"/> balas); en la recarga, los de la caja nueva.</summary>
        public float Rounds
        {
            get => IsReloading && _takes.Time > _brought ? float.MaxValue : _rounds;
            set => _rounds = value;
        }

        /// <summary>La cinta pasa un cartucho por cada tantas balas: a 40 por segundo, de uno en uno no se vería moverse.</summary>
        public const float ShotsPerRound = 8f;

        private const float BeltOut = 3.6f; // Sitios que hay que sacarla para que no asome ninguno.

        private const float FarAim = 60f;
        private const float NearAim = 3f; // Más cerca no: con la cara en una pared, el arma se cruzaría.

        private float _inverseAim = 1f / FarAim;
        private float _lock;
        private float _shownGlow;
        private MaterialPropertyBlock _glowBlock;

        /// <summary>Gatillo apretado.</summary>
        public bool Trigger { get; set; }

        /// <summary>0..1: el tirón que dan los cañones al agarrarla (giran y suenan, pero no dispara).</summary>
        public float DrawSpin { get; private set; }

        /// <summary>En la recarga: se abre la palanca o la caja nueva toca la boca, y la palmada que la cierra (para que suenen).</summary>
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

        /// <summary>Una bala menos: la cinta entra un poco hacia el arma.</summary>
        public void Feed() => _due += 1f / ShotsPerRound;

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
            shake *= 1f - 0.7f * _lock; // El láser no es una ráfaga: el arma zumba, no traquetea.
            Vector3 rattle = UnityEngine.Random.insideUnitSphere * shake;
            Vector3 position = Vector3.Lerp(m.restPosition, m.firePosition, spin) + rattle;
            WeaponPart barrels = Part("Barrels");
            Vector3 axis = barrels != null ? new Vector3(barrels.Position.x, barrels.Position.y, 0f) : Vector3.zero;
            _inverseAim = Mathf.Lerp(_inverseAim, 1f / Mathf.Clamp(AimDistance, NearAim, FarAim), 1f - Mathf.Exp(-22f * deltaTime));
            Quaternion aimed = PointAt(position, Quaternion.Euler(0f, 0f, m.fireRoll), axis);
            Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(m.restRotation), aimed, spin) * Quaternion.Euler(rattle.y * 300f, 0f, rattle.x * 300f);
            _takes.Stow(ref position, ref rotation);
            View.Place(Holder, position, rotation, true);
            _takes.Pose(Holder);
            _lock = Mathf.MoveTowards(_lock, Locked ? 1f : 0f, deltaTime * (Locked ? 16f : 5f));
            if (_lock > 0f)
            {
                Holder.localRotation = Quaternion.Slerp(Holder.localRotation, PointAt(Holder.localPosition, Holder.localRotation, axis), _lock);
            }

            // Los cañones no giran más de 1/12 de vuelta por fotograma: con más parecerían parados o marcha atrás.
            float turn = Mathf.Min(Mathf.Max(Spin, DrawSpin) * m.spinRate * 360f * deltaTime, 30f);
            _angle = Mathf.Repeat(_angle + turn, 360f);
            barrels?.Transform.SetLocalPositionAndRotation(barrels.Position, Quaternion.AngleAxis(_angle, Vector3.forward) * barrels.Rotation);
            Part("Trigger")?.Turn(Trigger ? m.triggerAngle : 0f);
            Light(barrels);
            MoveBelt(deltaTime);
        }

        /// <summary>
        /// Los cartuchos entran hacia el arma según se dispara, suben por el borde de fuera de la ventanilla y se hunden por el de dentro. Cuando se
        /// acaba la cinta, se ve pasar el último; los de la caja bajan con ella.
        /// </summary>
        private void MoveBelt(float deltaTime)
        {
            if (_belt[0] == null || _belt[2] == null)
            {
                return;
            }

            float step = Mathf.Min(_due, Mathf.Max(_due * 18f, 2f) * deltaTime);
            _due -= step;
            _advance = Mathf.Repeat(_advance + step, 1f);
            bool away = IsReloading && _takes.Time > _removed && _takes.Time < _home;
            _pulled = Mathf.MoveTowards(_pulled, away ? BeltOut : 0f, BeltOut * deltaTime / (away ? 0.12f : 0.32f));

            Vector3 pitch = (_belt[2].Position - _belt[0].Position) / 2f;
            Vector3 up = Vector3.Cross(Vector3.forward, pitch).normalized;
            up = up.y < 0f ? -up : up;
            float left = Rounds + _due + _advance; // Lo que aún no ha avanzado, todavía se ve.
            for (int i = 0; i < _belt.Length; i++)
            {
                if (_belt[i] == null)
                {
                    continue;
                }

                float place = i - _advance + _pulled;
                bool seen = i < left - 0.01f && place < 3.2f;
                if (_belt[i].Transform.gameObject.activeSelf != seen)
                {
                    _belt[i].Transform.gameObject.SetActive(seen);
                }

                float over = Mathf.Max(-place, place - 2f, 0f); // Lo que se ha salido de la ventanilla.
                _belt[i].Move(_belt[0].Position + pitch * place - _belt[i].Position - up * (0.012f * Mathf.SmoothStep(0f, 1f, over / 0.9f)));
            }

            for (int i = 0; i < _stack.Length; i++)
            {
                bool seen = Charge * _stack.Length > _stack.Length - 1 - i;
                if (_stack[i] != null && _stack[i].gameObject.activeSelf != seen)
                {
                    _stack[i].gameObject.SetActive(seen);
                }
            }
        }

        /// <summary>
        /// El giro con el que los cañones miran al punto al que se apunta, con el soporte en <paramref name="position"/>. Van abajo a la derecha de
        /// la vista: en paralelo a ella, o con un giro fijo, el láser salía torcido de la boca.
        /// </summary>
        private Quaternion PointAt(Vector3 position, Quaternion rotation, Vector3 axis)
        {
            Transform eye = View.Eye;
            Vector3 target = Holder.parent.InverseTransformPoint(eye.position + eye.forward / _inverseAim);
            for (int i = 0; i < 3; i++) // El eje de los cañones se corre al girar: a la tercera ya no se nota.
            {
                rotation = Quaternion.FromToRotation(rotation * Vector3.forward, target - (position + rotation * axis)) * rotation;
            }

            return rotation;
        }

        private void Light(WeaponPart barrels)
        {
            if (barrels == null || Glow == _shownGlow)
            {
                return;
            }

            _shownGlow = Glow;
            _glowBlock ??= new MaterialPropertyBlock();
            _glowBlock.SetColor("_EmissionColor", new Color(1.3f, 0.75f, 2.6f) * (0.14f * Glow * Glow)); // El del cristal, más bajo: son muchos más y taparían el dibujo.
            foreach (Renderer renderer in barrels.Transform.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.name.Contains(PrestigeDress.Mark)) // Los adornos de prestigio ya brillan por su cuenta.
                {
                    renderer.SetPropertyBlock(Glow > 0f ? _glowBlock : null);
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

            if (_takes.At("palanca") || _takes.At("toca"))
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
