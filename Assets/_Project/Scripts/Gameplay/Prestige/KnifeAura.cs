using GranVia.Gameplay.Lab;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El aura del cuchillo de «Siete sombras»: humo de tinta que se le escapa de la hoja, como el que envuelve a las metralletas del coro, y
    /// chispazos de electricidad estática que saltan de un punto a otro de ella. Se aviva cuando salen las sombras y cuando vuelven a entrar.
    /// </summary>
    internal sealed class KnifeAura
    {
        private const int ArcCount = 4;
        private const int ArcPoints = 8;
        private const float ArcWidth = 0.0022f;
        private const float JitterTime = 0.035f;
        private const float PuffsPerSecond = 24f;
        private const int FlarePuffs = 4;
        private const float FlareTime = 0.18f;

        private static readonly Color Dark = InkFx.Hex(0x24123F);

        private static Material _darkMaterial;
        private static Material _lightMaterial;
        private static Material _smokeMaterial;

        private sealed class Arc
        {
            public LineRenderer Dark;
            public LineRenderer Light;
            public float Left; // Lo que le queda encendido; en negativo, apagado.
            public float Wait;
            public float Jitter;
            public float FromZ, ToZ, FromAngle, ToAngle, Height;
        }

        private readonly Arc[] _arcs = new Arc[ArcCount];
        private readonly Vector3[] _points = new Vector3[ArcPoints];
        private Transform _root; // En el centro del cuchillo, con la punta en +z y la hoja a lo ancho en y.
        private Vector3 _half;
        private ParticleSystem _smoke;
        private float _puffs;
        private float _flare;

        public void Tick(Arsenal arsenal, KnifeRig knife)
        {
            if (_root == null)
            {
                Build(knife);
            }

            _root.gameObject.SetActive(true);
            _flare = Mathf.MoveTowards(_flare, 0f, Time.deltaTime / FlareTime);
            if (!knife.Holder.gameObject.activeInHierarchy || Time.deltaTime <= 0f)
            {
                return;
            }

            foreach (Arc arc in _arcs)
            {
                Crackle(arc);
            }

            _puffs += PuffsPerSecond * Time.deltaTime;
            int count = Mathf.Min((int)_puffs, 4);
            _puffs -= (int)_puffs;
            Puff(arsenal.View.Eye, count, 0.05f);
        }

        /// <summary>Un fogonazo de sombra: salen o entran todas a la vez.</summary>
        public void Flare(Arsenal arsenal, KnifeRig knife)
        {
            if (_root == null || !knife.Holder.gameObject.activeInHierarchy)
            {
                return;
            }

            _flare = 1f;
            foreach (Arc arc in _arcs)
            {
                arc.Wait = 0f;
            }

            Puff(arsenal.View.Eye, FlarePuffs, 0.22f);
        }

        public void Hide()
        {
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
            }
        }

        public void Drop()
        {
            if (_root != null)
            {
                Object.Destroy(_root.gameObject);
            }

            if (_smoke != null)
            {
                Object.Destroy(_smoke.gameObject);
            }

            _root = null;
            _smoke = null;
        }

        private void Build(KnifeRig knife)
        {
            if (_darkMaterial == null)
            {
                _darkMaterial = LabBolt.Solid("Estática: tinta", 1f, 3011);
                _lightMaterial = LabBolt.Solid("Estática: violeta", 1.7f, 3012);
                _smokeMaterial = new Material(ChoirSkill.Smoke) { name = "Sombra del cuchillo" };
                _smokeMaterial.SetFloat("_Soft", 0f); // Los brazos se pintan encima de todo: no se funde con lo que haya detrás.
                _smokeMaterial.SetFloat("_EdgeWidth", 0.014f); // En bocanadas tan pequeñas, el filo del coro se comería el humo.
                _smokeMaterial.SetFloat("_Opacity", 0.8f);
            }

            _root = new GameObject("Aura").transform;
            knife.AttachToBlade(_root, out _half);
            for (int i = 0; i < ArcCount; i++)
            {
                _arcs[i] = new Arc { Dark = Line("Tinta", _darkMaterial, Dark, 2.8f), Light = Line("Violeta", _lightMaterial, Color.white, 1f), Wait = i * 0.05f };
            }

            _smoke = InkFx.NewSystem("Sombra del cuchillo", _smokeMaterial, 120, 0f);
            _smoke.gameObject.layer = _root.gameObject.layer;
            InkFx.SetFade(_smoke, 0.6f, 0.08f);
            InkFx.SetSize(_smoke, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.15f));
            InkFx.UsePuffSheet(_smoke);
        }

        private LineRenderer Line(string name, Material material, Color color, float width)
        {
            var line = new GameObject(name) { layer = _root.gameObject.layer }.AddComponent<LineRenderer>();
            line.transform.SetParent(_root, false);
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.positionCount = ArcPoints;
            line.widthMultiplier = ArcWidth * width;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.4f, 1f), new Keyframe(1f, 0.15f));
            line.startColor = line.endColor = color;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        // ------------------------------------------------------------ Estática

        private void Crackle(Arc arc)
        {
            float dt = Time.deltaTime;
            if (arc.Left <= 0f)
            {
                arc.Wait -= dt * (1f + 4f * _flare);
                if (arc.Wait > 0f)
                {
                    return;
                }

                Strike(arc);
            }

            arc.Left -= dt;
            arc.Jitter -= dt;
            if (arc.Left <= 0f)
            {
                arc.Wait = Random.Range(0.02f, 0.22f);
                arc.Dark.enabled = arc.Light.enabled = false;
            }
            else if (arc.Jitter <= 0f)
            {
                arc.Jitter = JitterTime;
                Shape(arc);
            }
        }

        /// <summary>Salta de un punto de la hoja a otro.</summary>
        private void Strike(Arc arc)
        {
            arc.Left = Random.Range(0.06f, 0.15f);
            arc.Jitter = 0f;
            arc.FromZ = Random.Range(-0.7f, 0.95f);
            arc.ToZ = Mathf.Clamp(arc.FromZ + Random.Range(0.4f, 1f) * (arc.FromZ > 0.1f ? -1f : 1f), -0.9f, 1.05f);
            arc.FromAngle = Random.Range(0f, 360f);
            arc.ToAngle = arc.FromAngle + Random.Range(-150f, 150f);
            arc.Height = Random.Range(0.008f, 0.022f) * (1f + _flare);
            Color color = Color.Lerp(InkFx.ShadowViolet, InkFx.Hex(0xEFE6FF), Random.value * 0.8f);
            arc.Light.startColor = arc.Light.endColor = color;
            arc.Dark.enabled = arc.Light.enabled = true;
        }

        private void Shape(Arc arc)
        {
            for (int i = 0; i < ArcPoints; i++)
            {
                float t = i / (ArcPoints - 1f);
                float inside = Mathf.Sin(t * Mathf.PI); // Las puntas tocan la hoja; el medio se despega.
                float angle = (Mathf.Lerp(arc.FromAngle, arc.ToAngle, t) + Random.Range(-14f, 14f) * inside) * Mathf.Deg2Rad;
                float away = arc.Height * inside + Random.Range(-0.005f, 0.007f) * inside;
                float z = Mathf.Lerp(arc.FromZ, arc.ToZ, t) * _half.z + Random.Range(-0.008f, 0.008f) * inside;
                _points[i] = new Vector3(Mathf.Cos(angle) * (_half.x + away), Mathf.Sin(angle) * (_half.y * 0.7f + away), z);
            }

            arc.Dark.SetPositions(_points);
            arc.Light.SetPositions(_points);
        }

        // ------------------------------------------------------------ Humo

        /// <summary>Bocanadas pequeñas, por detrás de la hoja para no taparla. Van con la cámara, como las del coro.</summary>
        private void Puff(Transform eye, int count, float speed)
        {
            ParticleSystem.MainModule main = _smoke.main;
            if (main.customSimulationSpace != eye)
            {
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
                main.customSimulationSpace = eye;
            }

            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 at = _root.TransformPoint(new Vector3(0f, Random.Range(-0.6f, 0.6f) * _half.y, Random.Range(-0.5f, 1f) * _half.z));
                Vector3 outward = Vector3.ProjectOnPlane(Random.onUnitSphere, eye.forward).normalized;
                emit.position = eye.InverseTransformPoint(at + eye.forward * 0.03f + outward * 0.008f);
                emit.velocity = eye.InverseTransformDirection(outward * (speed * Random.Range(0.5f, 1.2f)) + eye.up * 0.06f);
                emit.startSize = Random.Range(0.1f, 0.16f);
                emit.startLifetime = Random.Range(0.3f, 0.5f);
                emit.startColor = InkFx.Hex(0x7A5AD0);
                emit.rotation = Random.Range(-35f, 35f);
                _smoke.Emit(emit, 1);
            }
        }
    }
}
