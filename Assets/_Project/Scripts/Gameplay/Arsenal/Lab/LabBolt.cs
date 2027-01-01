using System;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Rayo quebrado de tinta violeta entre dos puntos (ver <see cref="LabWeapon"/>): un trazo de tinta oscura (sin él, de
    /// día no se ve sobre la calle clara), el violeta encima, el corazón casi blanco y una hebra fina que se enreda. Sale
    /// disparado de un extremo al otro, tiembla y se apaga adelgazando, no transparentándose. Los extremos se pueden mover.
    /// </summary>
    public sealed class LabBolt : MonoBehaviour
    {
        private const float JitterTime = 0.045f;
        private const float GrowTime = 0.05f;
        private const float PointEvery = 0.34f;
        private const int MaxPoints = 48;

        private static readonly Color Dark = InkFx.Hex(0x3A1F78);
        private static readonly Color Core = InkFx.Hex(0xEFE6FF);

        private static Material _inkMaterial;
        private static Material _bodyMaterial;
        private static Material _coreMaterial;
        private static Material _starMaterial;
        private static Material _sparkMaterial;
        private static ParticleSystem _stars;
        private static ParticleSystem _sparks;

        private readonly Vector3[] _offsets = new Vector3[MaxPoints];
        private readonly Vector3[] _strandOffsets = new Vector3[MaxPoints];
        private readonly Vector3[] _points = new Vector3[MaxPoints];
        private LineRenderer _ink;
        private LineRenderer _body;
        private LineRenderer _core;
        private LineRenderer _strand;
        private Func<Vector3> _from;
        private Func<Vector3> _to;
        private float _life;
        private float _fadeStart;
        private float _age;
        private float _width;
        private float _nextJitter;
        private bool _fromHand;

        /// <summary>Un rayo entre dos puntos quietos, que se apaga en <paramref name="life"/> segundos.</summary>
        public static LabBolt Spawn(Vector3 from, Vector3 to, Color color, float life, float width) =>
            Spawn(() => from, () => to, color, life, width);

        /// <summary>
        /// Un rayo entre dos puntos que pueden moverse. Con <paramref name="life"/> infinita dura hasta
        /// <see cref="Release"/>. <paramref name="fromHand"/>: sale del arma, así que empieza fino y casi recto (de cerca
        /// taparía la vista).
        /// </summary>
        public static LabBolt Spawn(Func<Vector3> from, Func<Vector3> to, Color color, float life, float width, bool fromHand = false)
        {
            if (_inkMaterial == null)
            {
                _inkMaterial = InkFx.Painted("Rayo: tinta", InkFx.Stroke);
                _bodyMaterial = Solid("Rayo: violeta", 1.5f, 3001);
                _coreMaterial = Solid("Rayo: corazón", 2.4f, 3002);
            }

            var bolt = new GameObject("Rayo").AddComponent<LabBolt>();
            bolt._from = from;
            bolt._to = to;
            bolt._life = Mathf.Max(0.05f, life);
            bolt._width = width;
            bolt._fromHand = fromHand;
            bolt._ink = bolt.Line("Tinta", _inkMaterial, Dark);
            bolt._strand = bolt.Line("Hebra", _bodyMaterial, color);
            bolt._body = bolt.Line("Violeta", _bodyMaterial, color);
            bolt._core = bolt.Line("Corazón", _coreMaterial, Core);
            bolt.Jitter();
            bolt.Draw();
            return bolt;
        }

        /// <summary>El rayo se apaga ya, en <paramref name="fade"/> segundos.</summary>
        public void Release(float fade)
        {
            _fadeStart = _age;
            _life = _age + Mathf.Max(fade, 0.02f);
        }

        /// <summary>Donde pega: un destello violeta y unas chispas del mismo color (nada de goterones negros).</summary>
        public static void Hit(Vector3 point, float size = 0.75f)
        {
            if (_stars == null)
            {
                _starMaterial = InkFx.Painted("Rayo: destello", InkFx.Star, 1.8f);
                _sparkMaterial = InkFx.Additive("Rayo: chispas", InkFx.Drop, 2.6f, true);
                _stars = InkFx.NewSystem("Destellos del rayo", _starMaterial, 48, 0f);
                _sparks = InkFx.NewSystem("Chispas del rayo", _sparkMaterial, 160, 0.35f);
                InkFx.SetFade(_stars, 0.25f);
                InkFx.SetFade(_sparks, 0.4f);
            }

            var emit = new ParticleSystem.EmitParams
            {
                position = point,
                startSize = size * Random.Range(0.85f, 1.2f),
                startLifetime = 0.16f,
                startColor = InkFx.ShadowViolet,
                rotation = Random.Range(0f, 360f),
            };
            _stars.Emit(emit, 1);
            emit.startSize = size * 0.45f;
            emit.startColor = Core;
            _stars.Emit(emit, 1);
            for (int i = 0; i < 7; i++)
            {
                Vector3 direction = Random.onUnitSphere;
                emit.position = point + direction * 0.12f;
                emit.velocity = direction * Random.Range(1.5f, 3.8f);
                emit.startSize = Random.Range(0.025f, 0.05f);
                emit.startLifetime = Random.Range(0.16f, 0.34f);
                emit.startColor = i % 2 == 0 ? InkFx.ShadowViolet : Core;
                _sparks.Emit(emit, 1);
            }
        }

        internal static Material Solid(string name, float intensity, int queue)
        {
            Material material = InkFx.Additive(name, Texture2D.whiteTexture, intensity, true);
            material.SetFloat("_Additive", 0f);
            material.renderQueue = queue;
            return material;
        }

        private LineRenderer Line(string name, Material material, Color color)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            var line = child.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 0;
            line.numCornerVertices = 0; // Las esquinas vivas: es un rayo, y low poly.
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startColor = line.endColor = color;
            return line;
        }

        /// <summary>Otra forma quebrada: cada punto se va a un lado distinto que el anterior.</summary>
        private void Jitter()
        {
            Zigzag(_offsets, 0.75f);
            Zigzag(_strandOffsets, 1.5f);
            _nextJitter = _age + JitterTime * Random.Range(0.7f, 1.4f);
        }

        private static void Zigzag(Vector3[] offsets, float scale)
        {
            float angle = Random.Range(0f, 360f);
            for (int i = 0; i < offsets.Length; i++)
            {
                angle += Random.Range(120f, 240f);
                offsets[i] = Quaternion.AngleAxis(angle, Vector3.forward) * Vector3.right * (Random.Range(0.35f, 1f) * scale);
            }
        }

        private void Draw()
        {
            Vector3 from = _from();
            Vector3 to = _to();
            Vector3 along = to - from;
            float length = along.magnitude;
            if (length < 0.01f)
            {
                return;
            }

            float fade = _life <= _fadeStart || float.IsInfinity(_life) ? 1f : 1f - Mathf.Clamp01((_age - _fadeStart) / (_life - _fadeStart));
            float width = _width * Mathf.Sqrt(fade) * Random.Range(0.85f, 1.15f);
            _ink.widthMultiplier = width * 2f;
            _body.widthMultiplier = width;
            _core.widthMultiplier = width * 0.36f;
            _strand.widthMultiplier = width * 0.34f;

            if (_fromHand)
            {
                // Pegado a la cámara taparía la vista: engorda con la distancia y a los 5 m ya va entero.
                float full = Mathf.Min(1f, 0.1f + length * 0.18f);
                float reach = Mathf.Clamp(5f / length, 0.1f, 1f);
                AnimationCurve curve = reach < 0.99f
                    ? new AnimationCurve(new Keyframe(0f, 0.1f, 0f, 0.9f / reach), new Keyframe(reach, 1f, 0.9f / reach, 0f), new Keyframe(1f, 1f))
                    : AnimationCurve.Linear(0f, 0.1f, 1f, full);
                _ink.widthCurve = _body.widthCurve = _core.widthCurve = _strand.widthCurve = curve;
            }

            int count = Mathf.Clamp(Mathf.CeilToInt(length / PointEvery) + 1, 5, MaxPoints);
            float grown = Mathf.Clamp01((_age + 0.012f) / GrowTime);
            Quaternion turn = Quaternion.LookRotation(along);
            float amplitude = Mathf.Min(0.2f, length * 0.09f);
            float arch = _fromHand ? 0f : Mathf.Min(0.55f, 0.12f + length * 0.16f); // De uno a otro pasa por encima de los hombros: entre el gentío se ve.
            Fill(_points, _offsets, count, from, along, turn, amplitude, arch, grown);
            Set(_ink, count);
            Set(_body, count);
            Set(_core, count);
            Fill(_points, _strandOffsets, count, from, along, turn, amplitude, arch, grown);
            Set(_strand, count);
        }

        private void Fill(Vector3[] points, Vector3[] offsets, int count, Vector3 from, Vector3 along, Quaternion turn, float amplitude, float arch, float grown)
        {
            for (int i = 0; i < count; i++)
            {
                float t = i / (count - 1f);
                float wobble = i == 0 || i == count - 1 ? 0f : amplitude;
                if (_fromHand)
                {
                    wobble *= Mathf.Clamp01(along.magnitude * t * 0.25f);
                }

                points[i] = from + along * Mathf.Min(t, grown) + turn * offsets[i] * (t <= grown ? wobble : 0f)
                            + Vector3.up * (arch * 4f * Mathf.Min(t, grown) * (1f - Mathf.Min(t, grown)));
            }
        }

        private void Set(LineRenderer line, int count)
        {
            line.positionCount = count;
            line.SetPositions(_points);
        }

        private void LateUpdate()
        {
            _age += Time.deltaTime;
            if (_age >= _life)
            {
                Destroy(gameObject);
                return;
            }

            if (_age >= _nextJitter)
            {
                Jitter();
            }

            Draw();
        }
    }
}
