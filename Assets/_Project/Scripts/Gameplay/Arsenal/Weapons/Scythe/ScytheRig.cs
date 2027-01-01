using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La guadaña: reposo con respiración, las dos manos de hueso agarrando el mástil, la estela de la hoja y sus brasas. Los números
    /// están en <see cref="ScytheMotion"/>, y también los del tajo en diagonal que siega. Sacarla, lanzarla y recogerla
    /// (<see cref="Lab.ScytheBoomerang"/>) son tomas de Blender (<see cref="WeaponTakes"/>, Tools/Blender/tomas_scythe.py).
    /// </summary>
    internal sealed class ScytheRig : WeaponRig
    {
        private const int TrailSamples = 14;

        private const float SwingCutTime = 0.06f; // Lo que tarda en irse el tajo si se lanza a medias.

        private const string Throwing = "Throw";
        private const string Catching = "Catch";

        /// <summary>Niveles de sangre del modelo (Scythe_Blood1, 2...): cada uno se enciende con una muerte más.</summary>
        public const int BloodLevels = 10;

        private readonly ScytheMotion _motion;
        private readonly WeaponTakes _takes;
        private float _drawEmber;
        private readonly Transform _model; // La guadaña sin las manos.
        private readonly Transform _handRight;
        private readonly Transform _handLeft;
        private readonly Material _bladeEmber;
        private readonly Vector3[] _trailBase = new Vector3[TrailSamples];
        private readonly Vector3[] _trailTip = new Vector3[TrailSamples];
        private readonly float[] _trailAge = new float[TrailSamples];
        private Mesh _trailMesh;
        private Vector3[] _trailVertices;
        private Color[] _trailColors;
        private Mesh _glowMesh;
        private Color[] _glowColors;
        private Material _glowMaterial;
        private int _trailCount;

        private float _swingTime = -1f;
        private float _swingDuration;
        private float _swingTilt;
        private float _swingKeep = 1f; // Baja a 0 si la corta otro gesto.
        private Action _swingHit;
        private Action _release; // La que se está lanzando, cuando sale de las manos.
        private float _handsLeave; // Lo que tardan en salir de la pantalla después.
        private bool _empty; // Vuela: aquí solo están las manos.
        private Action _caught;
        private float _landTime; // Al volver: lo que tarda en pasar de como venía por el aire a las manos...
        private float _landed = 1f; // ...y lo que lleva (0..1).
        private Vector3 _flownPosition; // Como venía, visto desde la cámara.
        private Quaternion _flownRotation;
        private float _flownSize;
        private float _swingEmber;
        private readonly GameObject[] _thrownBlood = new GameObject[BloodLevels]; // Las manchas de la copia lanzada (ver CloneForThrow).
        private int _bloodLevel;
        private bool _bloodShown = true;

        public ScytheRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts, Material bladeEmber, Material trailMaterial, int layer)
            : base(view, "Scythe", holder, parts)
        {
            _motion = LoadMotion<ScytheMotion>(Name);
            _bladeEmber = bladeEmber;
            _handRight = MakeHandPivot("HandR", _motion.rightGrip);
            _handLeft = MakeHandPivot("HandL", _motion.leftGrip);
            _takes = new WeaponTakes(view, Name, _motion.draw, Part, Throwing, Catching);
            _takes.Placed("HandR", _handRight);
            _takes.Placed("HandL", _handLeft);
            _model = new GameObject("Modelo").transform;
            _model.SetParent(Holder, false);
            for (int i = Holder.childCount - 1; i >= 0; i--)
            {
                Transform child = Holder.GetChild(i);
                if (child != _model && child != _handRight && child != _handLeft)
                {
                    child.SetParent(_model, false);
                }
            }

            BuildTrail(trailMaterial, layer);
            BloodLevel = 0; // Sale limpia.
        }

        /// <summary>
        /// 0 limpia; cada nivel enciende una mancha más (hasta <see cref="BloodLevels"/>). Vale también para la que
        /// está volando: es la misma guadaña.
        /// </summary>
        public override int BloodLevel
        {
            get => _bloodLevel;
            set
            {
                _bloodLevel = Mathf.Clamp(value, 0, BloodLevels);
                ShowBlood();
            }
        }

        /// <summary>Volando está a la vista: no se limpia en el aire, sino al volver a sacarla.</summary>
        public override void CleanBlood()
        {
            if (_thrownBlood[0] == null)
            {
                base.CleanBlood();
            }
        }

        private static bool BloodEnabled => BloodStains.Instance == null || BloodStains.Instance.BloodEnabled;

        /// <summary>La hoja se mancha un poco más con cada muerte. Sin sangre en el juego, no se mancha.</summary>
        public void Stain(int deaths = 1)
        {
            if (deaths > 0 && BloodEnabled)
            {
                BloodLevel += deaths;
            }
        }

        private void ShowBlood()
        {
            _bloodShown = BloodEnabled;
            for (int i = 1; i <= BloodLevels; i++)
            {
                bool on = _bloodShown && i <= _bloodLevel;
                Part("Blood" + i)?.Transform.gameObject.SetActive(on);
                if (_thrownBlood[i - 1] != null)
                {
                    _thrownBlood[i - 1].SetActive(on);
                }
            }
        }

        public ScytheMotion Motion => _motion;

        public override bool AnimatesRaise => true;

        public override float RaiseTime => _motion.draw.time;

        /// <summary>Al lanzarla no se guarda nada: las manos acaban el gesto.</summary>
        public override float LowerTime => _empty && _takes.Is(Throwing) ? _handsLeave : _motion.draw.holsterTime;

        /// <summary>Se está lanzando, o las manos esperan a que vuelva.</summary>
        public override bool Busy => Holder.gameObject.activeSelf && (_empty || _release != null);

        public override Transform Hand => _handRight;

        /// <summary>0..1: lo mejorada que está la siega. La hoja crece y sus runas arden más.</summary>
        public float Power { get; set; }

        public bool IsSwinging => _swingTime >= 0f && _swingTime < _swingDuration * _motion.swingingUntil;

        /// <summary>La diagonal del tajo que se está dando, vista de frente (grados; positivo: más alto por la derecha).</summary>
        public float SwingRoll
        {
            get
            {
                Quaternion pose = Quaternion.Euler(0f, 0f, _swingTilt * _motion.tiltVariation) * _motion.SwingPose(0f);
                Vector3 across = Vector3.Cross(pose * Vector3.forward, Vector3.forward); // Donde el plano de la hoja corta al de la pantalla.
                return across.sqrMagnitude < 1e-6f ? 0f : Mathf.Atan(across.y / (Mathf.Abs(across.x) < 1e-4f ? 1e-4f : across.x)) * Mathf.Rad2Deg;
            }
        }

        /// <summary>Lo que le queda a la hoja para acabar de cruzar (s).</summary>
        public float CutTimeLeft => _swingTime < 0f ? 0f : Mathf.Max(0f, _motion.cutEnd * _swingDuration - _swingTime);

        /// <summary>Las manos están arriba, vacías, esperando a que vuelva (ver <see cref="Reach"/>).</summary>
        public bool IsWaiting => _empty && _takes.Is(Catching);

        /// <summary>Al sacarla: cuando entra barriendo y cuando la izquierda agarra el mástil (para que suene).</summary>
        public Action Swept { get; set; }

        public Action Grabbed { get; set; }

        private Transform MakeHandPivot(string suffix, float height)
        {
            Transform pivot = new GameObject($"{Name}_{suffix}_Giro").transform;
            pivot.SetParent(Holder, false);
            Part(suffix).Transform.SetParent(pivot, false); // La mano viene con el agarre en su origen.
            pivot.localPosition = new Vector3(0f, height, 0f);
            return pivot;
        }

        /// <summary>Barrido de derecha a izquierda; <paramref name="hit"/> se llama cuando la hoja cruza por delante.</summary>
        public void Swing(float duration, float tilt, Action hit)
        {
            _swingHit?.Invoke(); // Si se encadena otro antes de tiempo, el anterior no se pierde.
            _swingTime = 0f;
            _swingDuration = duration;
            _swingTilt = tilt;
            _swingKeep = 1f;
            _swingHit = hit;
            _trailCount = 0;
            _takes.Stop(Mathf.Min(0.1f, duration * 0.15f)); // Corta lo que quede de sacarla o de cogerla.
        }

        /// <summary>
        /// La lanza: coge impulso y a los <paramref name="time"/> segundos, a mitad del golpe, sale de las manos (<paramref name="release"/>,
        /// que la copia con <see cref="CloneForThrow"/> y avisa con <see cref="LetGo"/>). Las manos se van detrás.
        /// </summary>
        public void Throw(float time, Action release)
        {
            _swingHit?.Invoke();
            _swingHit = null;
            _release = release;
            _trailCount = 0;
            float leaves = _takes.Moment(Throwing, "suelta");
            _handsLeave = (_takes.Moment(Throwing, "fuera") - leaves) * time / leaves;
            _takes.Play(Throwing, time, "suelta", 0.06f);
        }

        /// <summary>Ya vuela: en las manos no se ve.</summary>
        public void LetGo()
        {
            _empty = true;
            _model.gameObject.SetActive(false);
        }

        /// <summary>Está a punto de volver: las manos suben abiertas y la esperan. Antes hay que ponerlas en la pantalla (<see cref="WeaponView.ShowNow"/>).</summary>
        public void Reach()
        {
            bool here = _takes.Is(Throwing) && _takes.Time < _takes.Moment(Throwing, "fuera") - 0.05f; // Vuelve enseguida: aún no se habían ido.
            _takes.Play(Catching, 0f, null, here ? 0.16f : 0f);
            if (here)
            {
                _takes.SkipTo("espera");
            }

            _takes.WaitAt("espera");
        }

        /// <summary>
        /// Llega a las manos: <paramref name="flown"/>, como venía por el aire (null: aparece ya en ellas); <paramref name="caught"/>, cuando se
        /// cierran los dedos.
        /// </summary>
        public void Catch(Transform flown, Action caught)
        {
            if (!_takes.Is(Catching) || _takes.Time < _takes.Moment(Catching, "espera"))
            {
                _takes.Play(Catching, 0f, null, 0.05f); // Las ha pillado subiendo.
                _takes.SkipTo("espera");
            }

            _takes.WaitAt(null);
            _caught = caught;
            Hold();
            if (flown == null)
            {
                return;
            }

            Transform root = View.Root;
            _flownPosition = root.InverseTransformPoint(flown.position);
            _flownRotation = Quaternion.Inverse(root.rotation) * flown.rotation;
            _flownSize = flown.lossyScale.x;
            _landTime = _takes.Moment(Catching, "coge") - _takes.Moment(Catching, "espera");
            _landed = 0f;
        }

        /// <summary>Está en las manos, en su sitio.</summary>
        private void Hold()
        {
            _empty = false;
            _landed = 1f;
            _model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            _model.localScale = Vector3.one;
            _model.gameObject.SetActive(true);
        }

        /// <summary>Del aire a las manos.</summary>
        private void Land(float deltaTime)
        {
            if (_landed >= 1f)
            {
                return;
            }

            _landed = Mathf.MoveTowards(_landed, 1f, deltaTime / _landTime);
            float k = _landed * (2f - _landed);
            Transform root = View.Root;
            _model.SetPositionAndRotation(Vector3.Lerp(root.TransformPoint(_flownPosition), Holder.position, k),
                Quaternion.Slerp(root.rotation * _flownRotation, Holder.rotation, k));
            _model.localScale = Vector3.one * Mathf.Lerp(_flownSize / Holder.localScale.x, 1f, k);
        }

        /// <summary>Dónde está ahora la punta de la hoja en el mundo (la cámara de brazos va en la misma pose que la principal).</summary>
        public Vector3 TipPosition => Holder.TransformPoint(_motion.trailTip);

        /// <summary>
        /// Una copia de la guadaña sin las manos, en la capa normal, para lanzarla al mundo: sale donde se ve ahora la de las manos.
        /// Su espacio local es el del soporte (el mástil a lo largo de Y), así que <paramref name="tip"/> y <paramref name="heel"/>
        /// (punta y talón de la hoja) y <paramref name="bounds"/> vienen en ese espacio.
        /// </summary>
        public GameObject CloneForThrow(out Vector3 tip, out Vector3 heel, out Bounds bounds)
        {
            GameObject copy = UnityEngine.Object.Instantiate(_model.gameObject);
            copy.name = "Guadaña lanzada";
            copy.transform.SetPositionAndRotation(_model.position, _model.rotation);
            copy.transform.localScale = Vector3.one * (Holder.localScale.x * _model.localScale.x); // Sin lo que estira la lente de los brazos.
            for (int i = 1; i <= BloodLevels; i++)
            {
                WeaponPart blood = Part("Blood" + i);
                _thrownBlood[i - 1] = blood != null ? copy.transform.Find(blood.Transform.name).gameObject : null; // Así la que vuela se sigue manchando.
            }

            foreach (Transform piece in copy.GetComponentsInChildren<Transform>(true))
            {
                piece.gameObject.layer = 0;
            }

            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }

            bool any = false;
            bounds = default;
            foreach (MeshFilter filter in copy.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Bounds local = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = local.center + Vector3.Scale(local.extents, new Vector3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1) * 2f - Vector3.one);
                    point = copy.transform.InverseTransformPoint(filter.transform.TransformPoint(point));
                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            tip = _motion.trailTip;
            heel = _motion.trailBack;
            return copy;
        }

        public override void Cancel()
        {
            _swingTime = -1f;
            _swingHit = null;
            _release = null;
            _caught = null;
            if (!_empty)
            {
                Hold();
                _takes.Stop();
            }
            else if (!_takes.Is(Throwing))
            {
                _takes.Stop(); // La estaban esperando.
            } // Recién lanzada, las manos acaban el gesto.
        }

        public override void Animate(float deltaTime)
        {
            ScytheMotion m = _motion;
            float breath = Mathf.Sin(Time.time * m.breathSpeed);
            Vector3 position = m.restPosition + new Vector3(0f, m.breathLift * breath, 0f);
            Quaternion rotation = Quaternion.Euler(m.breathPitch * breath, 0f, 0f) * m.RestPose();

            _takes.Step(deltaTime);
            if (_empty && (_takes.Is(WeaponTakes.Draw) || (!View.Lowering && !_takes.Is(Throwing) && !_takes.Is(Catching))))
            {
                // Se saca: ha vuelto con otra arma en la mano. O ha vuelto sin que las manos llegaran a guardarse ni a esperarla:
                // sin esto se quedaban vacías y ocupadas para siempre.
                Hold();
            }

            float swing = StepSwing(deltaTime, ref position, ref rotation);
            _drawEmber = Mathf.MoveTowards(_drawEmber, 0f, deltaTime * 2.5f);
            if (_takes.At("barre"))
            {
                Swept?.Invoke();
            }

            if (_takes.At("coge"))
            {
                if (_caught != null)
                {
                    Action caught = _caught;
                    _caught = null;
                    _drawEmber = 1f;
                    caught();
                }
                else
                {
                    Grabbed?.Invoke();
                }
            }

            if (_takes.At("afirma"))
            {
                _drawEmber = 1f; // Ya en las dos manos, las runas se encienden.
            }

            if (!_takes.Is(Throwing))
            {
                _takes.Stow(ref position, ref rotation);
            }

            View.Place(Holder, position, rotation, true);
            Holder.localScale = Vector3.one * Mathf.Lerp(m.scaleMin, m.scaleMax, Power);
            if (m.hideShaftEnd && swing > 0f)
            {
                KeepShaftEndHidden(m, Mathf.SmoothStep(0f, 1f, swing * 4f));
            }

            _handRight.localPosition = new Vector3(0f, m.rightGrip, 0f);
            PoseHand(_handRight, m.rightShoulder);
            _handLeft.localPosition = new Vector3(0f, m.leftGrip, 0f);
            PoseHand(_handLeft, m.leftShoulder);

            // La toma, sobre donde iría sin ella: así acaba (o se corta) justo en la postura normal.
            _takes.Pose(Holder);
            Land(deltaTime);
            if (_takes.At("suelta") && _release != null)
            {
                Action release = _release;
                _release = null;
                release();
            }

            _swingEmber = Mathf.MoveTowards(_swingEmber, IsSwinging || _release != null ? 1f : 0f, deltaTime * 9f);
            if (_bladeEmber != null)
            {
                float heat = (m.emberBase + m.emberPower * Power) * (1f + m.emberFlicker * Mathf.Sin(Time.time * m.emberFlickerSpeed)) + m.emberSwing * _swingEmber + m.drawEmber * _drawEmber * _drawEmber;
                _bladeEmber.SetColor("_EmissionColor", m.emberColor * heat);
            }

            // La estela, mientras la hoja cruza (al lanzarla, hasta que sale de las manos).
            bool cutting = _swingTime > m.trailFrom * _swingDuration && _swingTime < m.trailUntil * _swingDuration;
            bool throwing = !_empty && _takes.Is(Throwing) && _takes.Time > _takes.Moment(Throwing, "siega");
            if (cutting || throwing)
            {
                Transform root = View.Root;
                PushTrail(root.InverseTransformPoint(Holder.TransformPoint(m.trailBack)), root.InverseTransformPoint(Holder.TransformPoint(m.trailTip)));
            }
        }

        /// <summary>El tajo: lleva la postura a donde toque y devuelve cuánto manda sobre el reposo (0 sin tajo).</summary>
        private float StepSwing(float deltaTime, ref Vector3 position, ref Quaternion rotation)
        {
            if (_swingTime < 0f)
            {
                return 0f;
            }

            ScytheMotion m = _motion;
            _swingTime += deltaTime;
            float t = _swingTime / _swingDuration;
            if (t >= m.hitMoment && _swingHit != null)
            {
                Action hit = _swingHit;
                _swingHit = null;
                hit();
            }

            if (_takes.Is(Throwing))
            {
                _swingKeep = Mathf.MoveTowards(_swingKeep, 0f, deltaTime / SwingCutTime);
            }

            float wind = Mathf.SmoothStep(0f, 1f, t / m.windEnd);
            float cut = Mathf.SmoothStep(0f, 1f, (t - m.windEnd) / (m.cutEnd - m.windEnd));
            float back = Mathf.SmoothStep(0f, 1f, (t - m.cutEnd) / (1f - m.cutEnd));
            // Se echa atrás hacia arriba a la derecha y baja en diagonal hacia abajo a la izquierda, filo por delante.
            Quaternion slash = Quaternion.Euler(0f, 0f, _swingTilt * m.tiltVariation) * m.SwingPose(Mathf.Lerp(-m.windAngle, m.cutAngle, cut));
            Vector3 arc = Vector3.Lerp(m.swingStart, m.swingEnd, cut) + m.swingBulge * Mathf.Sin(cut * Mathf.PI);
            float blend = wind * (1f - back) * _swingKeep;
            position = Vector3.Lerp(position, arc, blend);
            rotation = Quaternion.Slerp(rotation, slash, blend);
            if (t >= 1f || _swingKeep <= 0f)
            {
                _swingTime = -1f;
            }

            return blend;
        }

        /// <summary>
        /// Durante el tajo, el final del mango (por debajo de la mano) no debe verse: si fuera a entrar en cuadro,
        /// se baja toda la guadaña lo justo para que quede por debajo del borde de la pantalla. Se calcula cada
        /// fotograma con la cámara de brazos, así vale para cualquier inclinación del tajo, tamaño de hoja o FOV.
        /// </summary>
        private void KeepShaftEndHidden(ScytheMotion m, float weight)
        {
            Camera camera = View.ArmsCamera;
            Transform eye = camera.transform;
            float tan = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * (1f + m.shaftEndMargin);
            float thickness = m.shaftEndRadius * View.Root.lossyScale.y; // La lente de los brazos también lo ensancha.
            float push = 0f;
            for (int i = 0; i <= 4; i++)
            {
                Vector3 point = eye.InverseTransformPoint(Holder.TransformPoint(new Vector3(0f, Mathf.Lerp(m.shaftEndFrom, m.shaftEndTo, i / 4f), 0f)));
                if (point.z <= camera.nearClipPlane)
                {
                    continue;
                }

                float halfHeight = point.z * tan;
                float halfWidth = halfHeight * camera.aspect;
                // Cerca de los lados o del borde de arriba se empuja menos, para que no haya saltos al cruzarlos.
                float inside = Mathf.Clamp01((halfWidth + thickness - Mathf.Abs(point.x)) / (0.15f * halfWidth))
                               * Mathf.Clamp01((halfHeight + thickness - point.y) / (0.15f * halfHeight));
                push = Mathf.Max(push, (point.y + halfHeight + thickness) * inside);
            }

            if (push > 0f)
            {
                Holder.position -= eye.up * (push * weight);
            }
        }

        /// <summary>La mano agarra el mástil y el antebrazo viene siempre del hombro, gire lo que gire el arma.</summary>
        private void PoseHand(Transform pivot, Vector3 shoulder)
        {
            Transform root = View.Root;
            Vector3 grip = root.InverseTransformPoint(pivot.position);
            Vector3 axis = root.InverseTransformDirection(pivot.parent.up);
            Vector3 forward = grip - shoulder;
            forward -= axis * Vector3.Dot(forward, axis);
            if (forward.sqrMagnitude > 1e-4f)
            {
                // La muñeca cede un poco hacia el hombro en vez de quedar en ángulo recto con el mástil.
                forward = Vector3.RotateTowards(forward.normalized, (grip - shoulder).normalized, _motion.wristGive * Mathf.Deg2Rad, 0f);
                axis = Vector3.ProjectOnPlane(axis, forward);
                pivot.rotation = root.rotation * Quaternion.LookRotation(forward, axis);
            }
        }

        // ------------------------------------------------------------ Estela de la hoja

        private void BuildTrail(Material material, int layer)
        {
            var trail = new GameObject("Estela de la guadaña") { layer = layer };
            trail.transform.SetParent(View.Root, false);
            _trailMesh = new Mesh { name = "Estela" };
            _trailMesh.MarkDynamic();
            _trailVertices = new Vector3[TrailSamples * 2];
            _trailColors = new Color[TrailSamples * 2];
            var uvs = new Vector2[TrailSamples * 2];
            var triangles = new int[(TrailSamples - 1) * 6];
            for (int i = 0; i < TrailSamples; i++)
            {
                uvs[2 * i] = new Vector2(0.5f, 0.02f);
                uvs[2 * i + 1] = new Vector2(0.5f, 0.62f);
                if (i < TrailSamples - 1)
                {
                    int v = 2 * i, k = 6 * i;
                    (triangles[k], triangles[k + 1], triangles[k + 2]) = (v, v + 1, v + 2);
                    (triangles[k + 3], triangles[k + 4], triangles[k + 5]) = (v + 1, v + 3, v + 2);
                }
            }

            _trailMesh.vertices = _trailVertices;
            _trailMesh.uv = uvs;
            _trailMesh.triangles = triangles;
            _trailMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
            trail.AddComponent<MeshFilter>().sharedMesh = _trailMesh;
            var trailRenderer = trail.AddComponent<MeshRenderer>();
            trailRenderer.sharedMaterial = material;
            trailRenderer.shadowCastingMode = ShadowCastingMode.Off;
            trailRenderer.receiveShadows = false;

            // Brillito violeta: la misma tira, aditiva y pintada justo después de la tinta para que luzca encima.
            var glow = new GameObject("Brillo de la estela") { layer = layer };
            glow.transform.SetParent(trail.transform, false);
            _glowMesh = new Mesh { name = "Brillo de la estela" };
            _glowMesh.MarkDynamic();
            _glowColors = new Color[TrailSamples * 2];
            _glowMesh.vertices = _trailVertices;
            _glowMesh.uv = uvs;
            _glowMesh.triangles = triangles;
            _glowMesh.bounds = _trailMesh.bounds;
            glow.AddComponent<MeshFilter>().sharedMesh = _glowMesh;
            _glowMaterial = InkFx.Additive("Brillo de la estela", InkFx.Glow, 1f, false);
            _glowMaterial.renderQueue = material.renderQueue + 1;
            var glowRenderer = glow.AddComponent<MeshRenderer>();
            glowRenderer.sharedMaterial = _glowMaterial;
            glowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            glowRenderer.receiveShadows = false;
        }

        private void PushTrail(Vector3 from, Vector3 tip)
        {
            for (int i = Mathf.Min(_trailCount, TrailSamples - 1); i > 0; i--)
            {
                (_trailBase[i], _trailTip[i], _trailAge[i]) = (_trailBase[i - 1], _trailTip[i - 1], _trailAge[i - 1]);
            }

            (_trailBase[0], _trailTip[0], _trailAge[0]) = (from, tip, 0f);
            _trailCount = Mathf.Min(_trailCount + 1, TrailSamples);
        }

        public override void Tick(float deltaTime)
        {
            if (_bloodShown != BloodEnabled)
            {
                ShowBlood(); // Se ha quitado o puesto la sangre con la hoja manchada.
            }

            if (_trailCount == 0)
            {
                return;
            }

            ScytheMotion m = _motion;
            Color color = Color.Lerp(m.trailCold, m.trailHot, Power);
            Color glow = m.trailGlow * (m.trailGlowBase + m.trailGlowPower * Power);
            bool any = false;
            for (int i = 0; i < TrailSamples; i++)
            {
                int source = Mathf.Min(i, _trailCount - 1);
                if (i < _trailCount)
                {
                    _trailAge[i] += deltaTime;
                }

                float alpha = i < _trailCount ? Mathf.Clamp01(1f - _trailAge[i] / m.trailLife) : 0f;
                any |= alpha > 0f;
                color.a = m.trailAlpha * alpha * alpha;
                _trailVertices[2 * i] = _trailBase[source];
                _trailVertices[2 * i + 1] = _trailTip[source];
                _trailColors[2 * i] = color;
                _trailColors[2 * i + 1] = color;
                glow.a = alpha * alpha;
                _glowColors[2 * i] = glow;
                _glowColors[2 * i + 1] = glow;
            }

            _trailMesh.vertices = _trailVertices;
            _trailMesh.colors = _trailColors;
            _glowMesh.vertices = _trailVertices;
            _glowMesh.colors = _glowColors;
            if (!any)
            {
                _trailCount = 0;
            }
        }

        public override void Dispose()
        {
            UnityEngine.Object.Destroy(_trailMesh);
            UnityEngine.Object.Destroy(_glowMesh);
            UnityEngine.Object.Destroy(_glowMaterial);
        }
    }
}
