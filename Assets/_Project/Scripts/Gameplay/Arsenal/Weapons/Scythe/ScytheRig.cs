using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La guadaña: reposo con respiración, el tajo en diagonal que siega, las dos manos de hueso agarrando el mástil,
    /// la estela de la hoja y sus brasas. Los números están en <see cref="ScytheMotion"/>.
    /// </summary>
    internal sealed class ScytheRig : WeaponRig
    {
        private const int TrailSamples = 14;

        /// <summary>Niveles de sangre del modelo (Scythe_Blood1, 2...): cada uno se enciende con una muerte más.</summary>
        public const int BloodLevels = 10;

        private readonly ScytheMotion _motion;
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
        private Action _swingHit;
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

        public override Transform Hand => _handRight;

        /// <summary>0..1: lo mejorada que está la siega. La hoja crece y sus runas arden más.</summary>
        public float Power { get; set; }

        public bool IsSwinging => _swingTime >= 0f && _swingTime < _swingDuration * _motion.swingingUntil;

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
            _swingHit = hit;
            _trailCount = 0;
        }

        /// <summary>Dónde está ahora la punta de la hoja en el mundo (la cámara de brazos va en la misma pose que la principal).</summary>
        public Vector3 TipPosition => Holder.TransformPoint(_motion.trailTip);

        /// <summary>
        /// Una copia de la guadaña sin las manos, en la capa normal, para lanzarla al mundo. Su espacio local es el del
        /// soporte (el mástil a lo largo de Y), así que <paramref name="tip"/> y <paramref name="heel"/> (punta y talón
        /// de la hoja) y <paramref name="bounds"/> vienen en ese espacio.
        /// </summary>
        public GameObject CloneForThrow(out Vector3 tip, out Vector3 heel, out Bounds bounds)
        {
            var copy = new GameObject("Guadaña lanzada");
            bool any = false;
            bounds = default;
            foreach (Transform child in Holder)
            {
                if (child.name.EndsWith("_Giro", StringComparison.Ordinal))
                {
                    continue; // Las manos.
                }

                GameObject part = UnityEngine.Object.Instantiate(child.gameObject, copy.transform, false);
                part.transform.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
                part.transform.localScale = child.localScale;
                for (int i = 1; i <= BloodLevels; i++)
                {
                    if (Part("Blood" + i)?.Transform == child)
                    {
                        _thrownBlood[i - 1] = part; // Así la que vuela se sigue manchando.
                    }
                }

                foreach (Transform piece in part.GetComponentsInChildren<Transform>(true))
                {
                    piece.gameObject.layer = 0;
                }

                foreach (MeshFilter filter in part.GetComponentsInChildren<MeshFilter>(true))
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

                foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.shadowCastingMode = ShadowCastingMode.On;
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
        }

        public override void Animate(float deltaTime)
        {
            ScytheMotion m = _motion;
            float breath = Mathf.Sin(Time.time * m.breathSpeed);
            Vector3 restPosition = m.restPosition + new Vector3(0f, m.breathLift * breath, 0f);
            Quaternion restRotation = Quaternion.Euler(m.breathPitch * breath, 0f, 0f) * m.RestPose();
            Vector3 position = restPosition;
            Quaternion rotation = restRotation;
            float bothHands = 0f;

            if (_swingTime >= 0f)
            {
                _swingTime += deltaTime;
                float t = _swingTime / _swingDuration;
                if (t >= m.hitMoment && _swingHit != null)
                {
                    Action hit = _swingHit;
                    _swingHit = null;
                    hit();
                }

                float wind = Mathf.SmoothStep(0f, 1f, t / m.windEnd);
                float cut = Mathf.SmoothStep(0f, 1f, (t - m.windEnd) / (m.cutEnd - m.windEnd));
                float back = Mathf.SmoothStep(0f, 1f, (t - m.cutEnd) / (1f - m.cutEnd));
                // Se echa atrás hacia arriba a la derecha y baja en diagonal hacia abajo a la izquierda, filo por delante.
                Quaternion slash = Quaternion.Euler(0f, 0f, _swingTilt * m.tiltVariation) * m.SwingPose(Mathf.Lerp(-m.windAngle, m.cutAngle, cut));
                Vector3 arc = Vector3.Lerp(m.swingStart, m.swingEnd, cut) + m.swingBulge * Mathf.Sin(cut * Mathf.PI);
                float blend = wind * (1f - back);
                bothHands = blend;
                position = Vector3.Lerp(restPosition, arc, blend);
                rotation = Quaternion.Slerp(restRotation, slash, blend);
                if (t >= 1f)
                {
                    _swingTime = -1f;
                }
            }

            View.Place(Holder, position, rotation);
            Holder.localScale = Vector3.one * Mathf.Lerp(m.scaleMin, m.scaleMax, Power);
            if (m.hideShaftEnd && bothHands > 0f)
            {
                KeepShaftEndHidden(m, Mathf.SmoothStep(0f, 1f, bothHands * 4f));
            }

            _handRight.localPosition = new Vector3(0f, m.rightGrip, 0f);
            PoseHand(_handRight, m.rightShoulder);
            // En reposo la izquierda puede quedarse apartada leftHandRest; sube a agarrar el mástil al dar el tajo (leftHandJoin).
            _handLeft.localPosition = new Vector3(0f, m.leftGrip, 0f);
            PoseHand(_handLeft, m.leftShoulder);
            _handLeft.position += View.Root.TransformVector(m.leftHandRest) * (1f - Mathf.SmoothStep(0f, 1f, bothHands * m.leftHandJoin));

            if (_bladeEmber != null)
            {
                float heat = (m.emberBase + m.emberPower * Power) * (1f + m.emberFlicker * Mathf.Sin(Time.time * m.emberFlickerSpeed)) + (IsSwinging ? m.emberSwing : 0f);
                _bladeEmber.SetColor("_EmissionColor", m.emberColor * heat);
            }

            if (_swingTime >= 0f && _swingTime > m.trailFrom * _swingDuration && _swingTime < m.trailUntil * _swingDuration)
            {
                Transform root = View.Root;
                PushTrail(root.InverseTransformPoint(Holder.TransformPoint(m.trailBack)), root.InverseTransformPoint(Holder.TransformPoint(m.trailTip)));
            }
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
                float inside = Mathf.Clamp01((halfWidth + m.shaftEndRadius - Mathf.Abs(point.x)) / (0.15f * halfWidth))
                               * Mathf.Clamp01((halfHeight + m.shaftEndRadius - point.y) / (0.15f * halfHeight));
                push = Mathf.Max(push, (point.y + halfHeight + m.shaftEndRadius) * inside);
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
