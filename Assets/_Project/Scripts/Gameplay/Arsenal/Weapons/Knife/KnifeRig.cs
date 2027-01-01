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
    /// El cuchillo de caza en la mano, empuñado al revés. Al sacarlo lo lanza con la muñeca, da media vuelta en el aire y lo coge al revés.
    /// Apuñala de arriba abajo, siempre desde la derecha; si no se encadena otra, sacude la hoja y vuelve a la guardia. Son tomas de Blender (<see cref="WeaponTakes"/>, Tools/Blender/tomas_knife.py); encima, el brazo se
    /// desvía para que la punta entre en la herida (<see cref="Aim"/>): en carne se para en seco con la hoja dentro y contra algo duro rebota. Los números están en
    /// <see cref="KnifeMotion"/>; cuándo y a quién se apuñala lo lleva <see cref="Knife"/>.
    /// </summary>
    internal sealed class KnifeRig : WeaponRig
    {
        private const float FollowSpeed = 5f;

        private static readonly int SinkPlaneId = Shader.PropertyToID("_SinkPlane");

        private const string StabTake = "Stab";

        private readonly KnifeMotion _motion;
        private readonly WeaponTakes _takes;
        private readonly Transform _body;
        private readonly List<Renderer> _blade = new List<Renderer>(); // El cuchillo y su sangre, sin la mano.
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private Func<KnifeImpact> _onHit;
        private KnifeImpact _impact;
        private bool _hitDone = true;
        private float _stop; // Lo que queda de la parada en seco.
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

            // El cuchillo con sus manchas y la marca de la punta, sin la mano: en el aire va por su cuenta.
            var body = new WeaponPart { Transform = new GameObject("Knife_Suelto").transform, Rotation = Quaternion.identity };
            body.Transform.SetParent(Holder, false);
            Part().Transform.SetParent(body.Transform, true);
            Part("Tip")?.Transform.SetParent(body.Transform, true);
            AddBlade(Part());
            for (int i = 1; i <= BloodLevels; i++)
            {
                Part("Blood" + i)?.Transform.SetParent(body.Transform, true);
                AddBlade(Part("Blood" + i));
            }

            _body = body.Transform;
            _takes = new WeaponTakes(view, Name, _motion.draw, name => name == "Body" ? body : Part(name), StabTake);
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
        public bool IsStabbing => _takes.Is(StabTake) && _takes.Time < _takes.Moment(StabTake, "sigue");

        /// <summary>Lo que lleva de la puñalada: 0 al empezarla, 1 cuando se puede encadenar otra (o si no está dando ninguna).</summary>
        public float StabProgress => IsStabbing ? Mathf.Clamp01(_takes.Time / _takes.Moment(StabTake, "sigue")) : 1f;

        /// <summary>La hoja aún no ha llegado abajo: se puede seguir apuntando.</summary>
        public bool IsStriking => IsStabbing && !_hitDone;

        /// <summary>La punta de la hoja en el mundo.</summary>
        public Vector3 Tip => MarkerPosition("Tip");

        /// <summary>El centro del cuchillo en el mundo, tal como está en la mano.</summary>
        public Vector3 BladeCenter => _body.TransformPoint(Measure().center);

        /// <summary>Cómo está girado: la punta hacia +z y la hoja a lo ancho en y.</summary>
        public Quaternion BladeRotation => _body.rotation * Measure().rotation;

        public override bool AnimatesRaise => true;

        public override float RaiseTime => _motion.draw.time;

        public override float LowerTime => _motion.draw.holsterTime;

        /// <summary>
        /// Una puñalada; <paramref name="duration"/>, hasta que se puede encadenar otra. <paramref name="hit"/> se llama cuando entra la hoja
        /// y dice en qué ha dado.
        /// </summary>
        public void Stab(float duration, Func<KnifeImpact> hit)
        {
            _onHit = hit;
            _hitDone = false;
            _impact = KnifeImpact.Miss;
            _stop = 0f;
            ClearAim();
            _takes.Play(StabTake, duration, "sigue", 0.06f);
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

        public void ClearAim()
        {
            _aim = null;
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

        /// <summary>Cuántas puñaladas han dado en carne y dónde la última (lo miran las capturas).</summary>
        public int FleshHits { get; private set; }

        public Vector3 LastFlesh { get; private set; }

        public override void Cancel()
        {
            _onHit = null;
            _hitDone = true;
            _stop = 0f;
            ClearAim();
            Sink(false);
            _takes.Stop();
        }

        public override void Animate(float deltaTime)
        {
            // La parada en seco: la toma no corre mientras dura.
            float stopped = Mathf.Min(_stop, deltaTime);
            _stop -= stopped;
            _takes.Step(deltaTime - stopped);
            if (!_hitDone && _takes.At("golpe"))
            {
                Func<KnifeImpact> hit = _onHit;
                _onHit = null;
                _hitDone = true;
                _impact = hit?.Invoke() ?? KnifeImpact.Miss;
                if (_impact == KnifeImpact.Flesh)
                {
                    _stop = _motion.fleshStop;
                    FleshHits++;
                    LastFlesh = _aim ?? Tip;
                    _takes.SkipTo("golpe"); // Que se vea clavada aunque el fotograma sea largo.
                }
            }

            if (_wound != null && _aim.HasValue)
            {
                _aim = Vector3.MoveTowards(_aim.Value, _wound.position, FollowSpeed * deltaTime);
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
            Reach();
        }

        /// <summary>
        /// Desvía la toma hacia la herida: cada vez más mientras baja la hoja, del todo al entrar, y la suelta al salir.
        /// </summary>
        private void Reach()
        {
            if (!IsStabbing)
            {
                ClearAim();
                Sink(false);
                return;
            }

            KnifeMotion m = _motion;
            float enters = _takes.Moment(StabTake, "golpe");
            float after = Mathf.InverseLerp(enters, _takes.Moment(StabTake, "sigue"), _takes.Time); // 0 clavada, 1 ya fuera.
            float weight = Mathf.InverseLerp(enters * 0.4f, enters, _takes.Time);
            weight = _hitDone ? 1f - Mathf.SmoothStep(0f, 1f, after) : weight * weight;

            Vector3 position = Holder.localPosition;
            Quaternion rotation = Holder.localRotation;
            if (_aim.HasValue)
            {
                Vector3 tip = Holder.InverseTransformPoint(Tip);
                Vector3 aim = View.Root.InverseTransformPoint(_aim.Value);
                Vector3 reached = position + rotation * tip;
                float turn = Mathf.DeltaAngle(Mathf.Atan2(reached.x, reached.z) * Mathf.Rad2Deg, Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg);
                Quaternion toward = Quaternion.AngleAxis(Mathf.Clamp(turn, -m.aimTurn, m.aimTurn) * weight, Vector3.up);
                position = toward * position;
                rotation = toward * rotation;

                Vector3 inside = _aimSinks ? rotation * Vector3.down * m.sink : Vector3.zero;
                position += Vector3.ClampMagnitude(aim + inside - (position + rotation * tip), m.aimReach) * weight;
            }

            if (_hitDone && _impact == KnifeImpact.Flesh) // Clavado: empuja un poco más y tiembla.
            {
                float pushed = m.fleshStop > 0f ? 1f - Mathf.Clamp01(_stop / m.fleshStop) : 1f;
                position += rotation * Vector3.down * (m.thrust * pushed * weight)
                            + UnityEngine.Random.insideUnitSphere * (m.stuckShake * weight * Mathf.Min(Time.timeScale, 1f));
            }
            else if (_hitDone && _impact == KnifeImpact.Solid) // Rebota.
            {
                float back = Mathf.Sin(after * Mathf.PI);
                position += m.bounce * back;
                rotation = Quaternion.AngleAxis(m.bounceTurn * back, Vector3.right) * rotation;
            }

            Holder.SetLocalPositionAndRotation(position, rotation);
            Sink(_aim.HasValue && _aimSinks && (_hitDone ? _impact == KnifeImpact.Flesh && weight > 0.5f : weight > 0.25f));
        }

        // ------------------------------------------------------------ Siete sombras

        private (Vector3 center, Quaternion rotation, Vector3 half)? _measure;

        /// <summary>Centro, giro y medias medidas del cuchillo (sin la mano), en el espacio de <see cref="_body"/>.</summary>
        private (Vector3 center, Quaternion rotation, Vector3 half) Measure()
        {
            if (_measure.HasValue)
            {
                return _measure.Value;
            }

            Transform part = Part().Transform;
            Matrix4x4 toBody = Matrix4x4.TRS(part.localPosition, part.localRotation, part.localScale);
            Bounds mesh = part.GetComponent<MeshFilter>().sharedMesh.bounds;
            var box = new Bounds(toBody.MultiplyPoint3x4(mesh.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                var sign = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner >> 2) * 2 - 1);
                box.Encapsulate(toBody.MultiplyPoint3x4(mesh.center + Vector3.Scale(mesh.extents, sign)));
            }

            Vector3 e = box.extents;
            WeaponPart tip = Part("Tip");
            Vector3 along = e.y >= e.x && e.y >= e.z ? Vector3.up : e.x >= e.z ? Vector3.right : Vector3.forward;
            along *= tip == null || Vector3.Dot(tip.Transform.localPosition - box.center, along) >= 0f ? 1f : -1f;
            Vector3 broad = Vector3.zero; // De los otros dos ejes, el más ancho.
            foreach (Vector3 axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
            {
                if (Mathf.Abs(Vector3.Dot(axis, along)) < 0.5f && Vector3.Dot(axis, e) > Vector3.Dot(broad, e))
                {
                    broad = axis;
                }
            }

            Vector3 thin = Vector3.Cross(broad, along);
            var half = new Vector3(Mathf.Abs(Vector3.Dot(thin, e)), Vector3.Dot(broad, e), Mathf.Abs(Vector3.Dot(along, e)));
            _measure = (box.center, Quaternion.LookRotation(along, broad), half);
            return _measure.Value;
        }

        /// <summary>Cuelga algo del cuchillo, con la punta hacia +z: se mueve y se esconde con él.</summary>
        /// <param name="half">Medias medidas del cuchillo: grueso, ancho y largo.</param>
        public void AttachToBlade(Transform child, out Vector3 half)
        {
            (Vector3 center, Quaternion rotation, Vector3 size) = Measure();
            half = size;
            child.SetParent(_body, false);
            child.SetLocalPositionAndRotation(center, rotation);
            child.gameObject.layer = Part().Transform.gameObject.layer;
        }

        /// <summary>Una copia de sombra del cuchillo, sin mano ni sangre, para lanzarla al mundo: centrada y con la punta hacia +z.</summary>
        public GameObject CloneGhost(Func<Material, Material> ghost, Material depth)
        {
            (Vector3 center, Quaternion rotation, _) = Measure();
            Transform part = Part().Transform;
            var copy = new GameObject("Cuchillo de sombra");
            copy.transform.SetPositionAndRotation(center, rotation);
            GameObject piece = UnityEngine.Object.Instantiate(part.gameObject);
            piece.layer = 0;
            piece.transform.SetPositionAndRotation(part.localPosition, part.localRotation);
            piece.transform.localScale = part.localScale;
            piece.transform.SetParent(copy.transform, true);
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.ResetLocalBounds(); // Los de la mano van agrandados para que no los recorte la cámara.
            WeaponView.MakeGhost(renderer, piece.GetComponent<MeshFilter>(), ghost, depth);
            return copy;
        }

        // ------------------------------------------------------------ La hoja dentro del cuerpo

        private void AddBlade(WeaponPart part)
        {
            if (part != null && part.Transform.TryGetComponent(out Renderer renderer))
            {
                _blade.Add(renderer);
            }
        }

        /// <summary>Lo que se le cuelga (los adornos de prestigio) también se corta al entrar en un cuerpo. Con <paramref name="on"/> en false, deja de ser suyo.</summary>
        internal void Cover(Renderer renderer, bool on)
        {
            if (on)
            {
                _blade.Add(renderer);
            }
            else
            {
                _blade.Remove(renderer);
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
