using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>En qué ha dado una puñalada.</summary>
    internal enum KnifeImpact
    {
        Miss,
        Flesh,
        Solid,
    }

    /// <summary>
    /// El cuchillo de caza en la mano, empuñado al revés. En guardia respira con la punta hacia delante; cada
    /// puñalada carga el puño y lo baja de golpe hacia la herida (<see cref="Aim"/>). Si da en carne se para en seco
    /// con la hoja dentro y sale de un tirón; al aire, sigue de largo; contra algo duro, rebota. Hay tres puñaladas y,
    /// encadenadas, la vuelta de una ya va hacia la carga de la siguiente. Al sacarlo gira sobre el mango.
    /// Los números están en <see cref="KnifeMotion"/>; cuándo y a quién se apuñala lo lleva <see cref="Knife"/>.
    /// </summary>
    internal sealed class KnifeRig : WeaponRig
    {
        private const int Strokes = 3;
        private const float ChainSpeed = 8f;
        private const float FollowSpeed = 5f;

        private static readonly int SinkPlaneId = Shader.PropertyToID("_SinkPlane");

        private readonly KnifeMotion _motion;
        private readonly List<Renderer> _blade = new List<Renderer>(); // El cuchillo y su sangre, sin la mano.
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private float _stabTime = -1f;
        private float _stabDuration;
        private float _stop; // Lo que queda de la parada en seco.
        private bool _hitDone;
        private KnifeImpact _impact;
        private Func<KnifeImpact> _onHit;
        private float _side;
        private int _stroke;
        private int _nextStroke;
        private float _chain; // 0 vuelve a la guardia; 1 va hacia la carga de la siguiente.
        private Vector3 _position; // La última postura, de donde sale la puñalada siguiente.
        private Quaternion _rotation = Quaternion.identity;
        private Vector3 _fromPosition;
        private Quaternion _fromRotation;
        private Vector3? _aim;
        private Vector3 _aimNormal;
        private bool _aimSinks;
        private Transform _wound; // Clavada: la herida, que se mueve con el cuerpo.
        private bool _sunk;
        private int _bloodLevel;

        /// <summary>Niveles de sangre del modelo (Knife_Blood1, 2...): cada uno se enciende con una muerte más.</summary>
        public const int BloodLevels = 6;

        public KnifeRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Knife", holder, parts)
        {
            _motion = LoadMotion<KnifeMotion>(Name);
            _position = _motion.restPosition;
            _rotation = Quaternion.Euler(_motion.restRotation);
            AddBlade(Part());
            for (int i = 1; i <= BloodLevels; i++)
            {
                AddBlade(Part("Blood" + i));
            }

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

        public bool IsStabbing => _stabTime >= 0f;

        /// <summary>La hoja aún no ha llegado abajo: se puede seguir apuntando.</summary>
        public bool IsStriking => IsStabbing && !_hitDone;

        /// <summary>Se mantiene el clic: al acabar esta puñalada viene otra.</summary>
        public bool Chaining { get; set; }

        /// <summary>Hacia dónde lleva la puñalada la vista (grados: x abajo, z ladeo), sin suavizar.</summary>
        public Vector3 Look { get; private set; }

        /// <summary>Lo que tarda desde que empieza la puñalada hasta que entra la hoja.</summary>
        public float TimeToHit(float duration) => duration * _motion.strikeEnd;

        /// <summary>La punta de la hoja en el mundo.</summary>
        public Vector3 Tip => MarkerPosition("Tip");

        public override float RaiseTime => 0.32f;

        /// <summary>Una puñalada; <paramref name="hit"/> se llama cuando la hoja llega abajo y dice en qué ha dado.</summary>
        public void Stab(float duration, Func<KnifeImpact> hit)
        {
            _stabTime = 0f;
            _stabDuration = Mathf.Max(duration, 0.05f);
            _stop = 0f;
            _hitDone = false;
            _impact = KnifeImpact.Miss;
            _onHit = hit;
            _aim = null;
            _side = UnityEngine.Random.Range(-1f, 1f); // Cada una baja por un sitio algo distinto.
            _fromPosition = _position;
            _fromRotation = _rotation;
            _stroke = _chain > 0.01f ? _nextStroke : 0; // Suelta, siempre la de arriba abajo.
            _nextStroke = (_stroke + UnityEngine.Random.Range(1, Strokes)) % Strokes; // Nunca dos iguales seguidas.
        }

        /// <summary>
        /// Dónde tiene que entrar la punta (mundo), con la normal de la superficie. Con <paramref name="sinks"/> es
        /// carne: la hoja entra y lo de dentro no se ve.
        /// </summary>
        public void Aim(Vector3 point, Vector3 normal, bool sinks)
        {
            _aim = point;
            _aimNormal = normal.normalized;
            _aimSinks = sinks;
            _wound = null;
        }

        /// <summary>La hoja ya está dentro: se va con la herida <paramref name="wound"/> mientras el cuerpo cae.</summary>
        public void Follow(Transform wound)
        {
            if (IsStabbing && _hitDone && _impact == KnifeImpact.Flesh)
            {
                _wound = wound;
            }
        }

        public void ClearAim() => _aim = null;

        /// <summary>Adonde va la punta (mundo) mientras baja y hasta que empieza a sacarla.</summary>
        public bool TryGetAim(out Vector3 point)
        {
            point = _aim ?? default;
            return _aim.HasValue && IsStabbing && _stabTime < _motion.holdEnd * _stabDuration;
        }

        /// <summary>Cuántas puñaladas han dado en carne y dónde la última (lo miran las capturas).</summary>
        public int FleshHits { get; private set; }

        public Vector3 LastFlesh { get; private set; }

        public override void Cancel()
        {
            _stabTime = -1f;
            _onHit = null;
            _aim = null;
            _wound = null;
            _chain = 0f;
            Chaining = false;
            Look = Vector3.zero;
            Sink(false);
        }

        public override void Animate(float deltaTime)
        {
            KnifeMotion m = _motion;
            _chain = Mathf.MoveTowards(_chain, Chaining && IsStabbing ? 1f : 0f, deltaTime * ChainSpeed);
            Look = Vector3.zero;
            bool sunk = false;

            if (IsStabbing)
            {
                // La parada en seco: el tiempo de la puñalada no corre mientras dura.
                float stopped = Mathf.Min(_stop, deltaTime);
                _stop -= stopped;
                _stabTime += deltaTime - stopped;
                if (!_hitDone && _stabTime >= m.strikeEnd * _stabDuration)
                {
                    _hitDone = true;
                    Func<KnifeImpact> hit = _onHit;
                    _onHit = null;
                    _impact = hit?.Invoke() ?? KnifeImpact.Miss;
                    if (_impact == KnifeImpact.Flesh)
                    {
                        _stop = m.fleshStop;
                        FleshHits++;
                        LastFlesh = _aim ?? Tip;
                        _stabTime = m.strikeEnd * _stabDuration; // Que se vea clavada aunque el fotograma sea largo.
                    }
                }

                if (_wound != null && _aim.HasValue)
                {
                    _aim = Vector3.MoveTowards(_aim.Value, _wound.position, FollowSpeed * deltaTime);
                }

                if (_stabTime >= _stabDuration)
                {
                    _stabTime = -1f;
                    _aim = null;
                }
            }

            if (IsStabbing)
            {
                Pose(_stabTime / _stabDuration, out _position, out _rotation, out sunk);
            }
            else
            {
                Guard(out _position, out _rotation);
            }

            // Al sacarlo da una vuelta sobre el mango, como quien lo hace girar entre los dedos.
            Quaternion rotation = _rotation;
            float draw = 1f - Mathf.SmoothStep(0f, 1f, View.Raise);
            if (!View.Lowering && draw > 0f)
            {
                rotation *= Quaternion.AngleAxis(m.flipRoll * draw, Vector3.up);
            }

            View.Place(Holder, _position, rotation);
            Sink(sunk);
        }

        private KnifeStroke Stroke(int index) => index == 1 ? _motion.cross : index == 2 ? _motion.jab : _motion.overhead;

        /// <summary>Adonde se vuelve: la guardia o, si se encadena, camino de la carga de la siguiente.</summary>
        private void Guard(out Vector3 position, out Quaternion rotation)
        {
            KnifeStroke next = Stroke(_nextStroke);
            float k = Mathf.SmoothStep(0f, 1f, _chain) * _motion.chain;
            position = Vector3.Lerp(_motion.restPosition, next.raisePosition, k);
            rotation = Quaternion.Slerp(Quaternion.Euler(_motion.restRotation), Quaternion.Euler(next.raiseRotation), k);
        }

        /// <summary>La postura de abajo del todo, girada y estirada para que la punta entre en la herida.</summary>
        private void Struck(KnifeStroke stroke, out Vector3 position, out Quaternion rotation)
        {
            KnifeMotion m = _motion;
            position = stroke.strikePosition;
            rotation = Quaternion.Euler(stroke.strikeRotation);
            if (!_aim.HasValue)
            {
                position += new Vector3(0.035f * _side, 0.01f * _side, 0f);
                return;
            }

            Vector3 tip = Holder.InverseTransformPoint(Tip);
            Vector3 aim = View.Root.InverseTransformPoint(_aim.Value);
            Vector3 reached = position + rotation * tip;
            float turn = Mathf.DeltaAngle(Mathf.Atan2(reached.x, reached.z) * Mathf.Rad2Deg, Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg);
            Quaternion toward = Quaternion.AngleAxis(Mathf.Clamp(turn, -m.aimTurn, m.aimTurn), Vector3.up);
            position = toward * position;
            rotation = toward * rotation;

            Vector3 inside = _aimSinks ? rotation * Vector3.down * m.sink : Vector3.zero;
            position += Vector3.ClampMagnitude(aim + inside - (position + rotation * tip), m.aimReach);
        }

        /// <summary>La postura en el instante <paramref name="t"/> (0..1) de una puñalada, y si la hoja está entrando en carne.</summary>
        private void Pose(float t, out Vector3 position, out Quaternion rotation, out bool sunk)
        {
            KnifeMotion m = _motion;
            KnifeStroke stroke = Stroke(_stroke);
            Quaternion raised = Quaternion.Euler(stroke.raiseRotation);
            Struck(stroke, out Vector3 strike, out Quaternion struck);
            float fall = _impact == KnifeImpact.Flesh ? m.lookFlesh : _impact == KnifeImpact.Solid ? m.lookSolid : m.lookMiss;
            sunk = false;

            if (t < m.raiseEnd)
            {
                // Sube deprisa y frena arriba.
                float k = 1f - (1f - t / m.raiseEnd) * (1f - t / m.raiseEnd);
                position = Vector3.Lerp(_fromPosition, stroke.raisePosition, k);
                rotation = Quaternion.Slerp(_fromRotation, raised, k);
                Look = new Vector3(-m.lookRaise * k, 0f, 0f);
                return;
            }

            if (t < m.strikeEnd)
            {
                // Baja de golpe, acelerando hasta el final; el puño traza un arco.
                float p = (t - m.raiseEnd) / (m.strikeEnd - m.raiseEnd);
                float k = p * p;
                position = Vector3.Lerp(stroke.raisePosition, strike, k) + stroke.arc * Mathf.Sin(p * Mathf.PI);
                rotation = Quaternion.Slerp(raised, struck, k);
                Look = new Vector3(Mathf.Lerp(-m.lookRaise, m.lookMiss, k), 0f, stroke.lookRoll * k);
                sunk = _aim.HasValue && _aimSinks && p > 0.5f;
                return;
            }

            float hold = Mathf.Clamp01((t - m.strikeEnd) / (m.holdEnd - m.strikeEnd));
            float ease = 1f - (1f - hold) * (1f - hold);
            position = strike;
            rotation = struck;
            Vector3 blade = struck * Vector3.down;
            switch (_impact)
            {
                case KnifeImpact.Flesh: // Clavado: empuja un poco más y tiembla.
                    position += blade * (m.thrust * ease)
                                + UnityEngine.Random.insideUnitSphere * (m.stuckShake * (1f - hold) * Mathf.Min(Time.timeScale, 1f));
                    break;
                case KnifeImpact.Solid: // Rebota.
                    position += m.bounce * ease;
                    rotation = Quaternion.AngleAxis(m.bounceTurn * ease, Vector3.right) * struck;
                    break;
                default: // Nada lo para: sigue de largo.
                    position += m.followThrough * ease;
                    rotation = Quaternion.AngleAxis(m.followTurn * ease, Vector3.right) * struck;
                    break;
            }

            Look = new Vector3(fall, 0f, stroke.lookRoll);
            sunk = _impact == KnifeImpact.Flesh && _aim.HasValue;
            if (t < m.holdEnd)
            {
                return;
            }

            // Vuelve a la guardia o hacia la siguiente. De la carne sale de un tirón, por donde entró: primero recta, luego gira.
            float back = Mathf.Clamp01((t - m.holdEnd) / (1f - m.holdEnd));
            bool flesh = _impact == KnifeImpact.Flesh;
            float move = Mathf.SmoothStep(0f, 1f, back);
            float twist = flesh ? Mathf.SmoothStep(0f, 1f, (back - 0.2f) / 0.8f) : move;
            Guard(out Vector3 guard, out Quaternion guardRotation);
            position = Vector3.Lerp(position, guard, move);
            position += flesh ? blade * (-m.pull * Mathf.Sin(Mathf.Clamp01(back / 0.7f) * Mathf.PI)) : Vector3.back * (Mathf.Sin(back * Mathf.PI) * 0.03f);
            rotation = Quaternion.Slerp(rotation, guardRotation, twist);
            Look *= 1f - move;
            sunk &= back < 0.5f;
        }

        // ------------------------------------------------------------ La hoja dentro del cuerpo

        private void AddBlade(WeaponPart part)
        {
            if (part != null && part.Transform.TryGetComponent(out Renderer renderer))
            {
                _blade.Add(renderer);
            }
        }

        /// <summary>
        /// Las armas se pintan encima de todo, así que la hoja clavada se vería entera por delante del cuerpo: el
        /// shader recorta lo que pasa del plano de la herida.
        /// </summary>
        private void Sink(bool sunk)
        {
            if (!sunk && !_sunk)
            {
                return;
            }

            _sunk = sunk;
            Vector4 plane = Vector4.zero; // Sin plano no se recorta nada.
            if (sunk)
            {
                plane = _aimNormal;
                plane.w = -Vector3.Dot(_aimNormal, _aim.Value);
            }

            _block.SetVector(SinkPlaneId, plane);
            foreach (Renderer renderer in _blade)
            {
                renderer.SetPropertyBlock(sunk ? _block : null);
            }
        }
    }
}
