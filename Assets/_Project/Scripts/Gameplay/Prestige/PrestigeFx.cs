using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Lo común de los efectos de prestigio, con el mismo lenguaje que el resto del juego: hilos de humo como los de las almas
    /// (<see cref="SoulCollectFx"/>) con un filo fino que brilla, volutas que se deshacen, tinta que salpica y pinceladas.
    /// </summary>
    internal static class PrestigeFx
    {
        private static Material _edge;
        private static Material _bone;
        private static Material _gold;
        private static Mesh _halo;
        private static Mesh _thinHalo;
        private static Mesh _needle;
        private static Mesh _bullet;

        /// <summary>El filo de luz que va por dentro del humo: fino y suave.</summary>
        public static Material Edge => _edge != null ? _edge : _edge = InkFx.Additive("Hilo: filo", InkFx.Glow, 2.6f, true);

        public static Material Bone
        {
            get
            {
                if (_bone == null)
                {
                    _bone = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Aguja de hueso" };
                    _bone.SetColor("_BaseColor", InkFx.BoneWarm);
                    _bone.SetFloat("_Smoothness", 0.4f);
                }

                return _bone;
            }
        }

        /// <summary>Aguja de hueso facetada, con la punta hacia +Z.</summary>
        public static Mesh Needle => _needle != null
            ? _needle
            : _needle = Spindle("Aguja", 5, (-0.26f, 0.012f), (-0.2f, 0.034f), (-0.08f, 0.028f), (0.3f, 0f));

        /// <summary>Bala de hueso, más grande que las de verdad: si no, de lejos no se vería.</summary>
        public static Mesh Bullet => _bullet != null
            ? _bullet
            : _bullet = Spindle("Bala", 7, (-0.17f, 0f), (-0.17f, 0.07f), (-0.13f, 0.07f), (-0.12f, 0.055f), (-0.1f, 0.068f), (0.04f, 0.066f), (0.13f, 0.042f), (0.19f, 0f));

        internal static Mesh Spindle(string name, int sides, params (float z, float r)[] rings)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int k = 0; k + 1 < rings.Length; k++)
            {
                for (int i = 0; i < sides; i++)
                {
                    Vector3 At(int ring, int side)
                    {
                        float angle = side * Mathf.PI * 2f / sides;
                        return new Vector3(Mathf.Cos(angle) * rings[ring].r, Mathf.Sin(angle) * rings[ring].r, rings[ring].z);
                    }

                    int v = vertices.Count;
                    vertices.AddRange(new[] { At(k, i), At(k + 1, i), At(k + 1, i + 1), At(k, i + 1) });
                    triangles.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2 });
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Una aureola de oro tumbada, de radio 1.</summary>
        public static Transform NewHalo(Transform parent, bool thin = false)
        {
            if (_gold == null)
            {
                _gold = new Material(Bone) { name = "Aureola" };
                _gold.SetColor("_BaseColor", InkFx.Gold);
                _gold.EnableKeyword("_EMISSION");
                _gold.SetColor("_EmissionColor", InkFx.Gold * 0.9f);
            }

            if (_halo == null)
            {
                _halo = Hoop(18, 5, 1f, 0.1f);
                _thinHalo = Hoop(24, 4, 1f, 0.05f);
            }

            var halo = new GameObject("Aureola");
            halo.transform.SetParent(parent, false);
            halo.AddComponent<MeshFilter>().sharedMesh = thin ? _thinHalo : _halo;
            var renderer = halo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _gold;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return halo.transform;
        }

        private static Mesh Hoop(int around, int sides, float radius, float thick)
        {
            var vertices = new Vector3[around * sides];
            var triangles = new int[around * sides * 6];
            for (int i = 0; i < around; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, i * 360f / around, 0f);
                for (int k = 0; k < sides; k++)
                {
                    float angle = k * Mathf.PI * 2f / sides;
                    vertices[i * sides + k] = turn * new Vector3(0f, Mathf.Sin(angle) * thick, radius + Mathf.Cos(angle) * thick);
                    int next = (i + 1) % around;
                    int up = (k + 1) % sides;
                    int at = (i * sides + k) * 6;
                    (triangles[at], triangles[at + 1], triangles[at + 2]) = (i * sides + k, i * sides + up, next * sides + k);
                    (triangles[at + 3], triangles[at + 4], triangles[at + 5]) = (next * sides + k, i * sides + up, next * sides + up);
                }
            }

            var mesh = new Mesh { name = "Aureola", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Volutas del mismo gas que las almas.</summary>
        public static void Wisps(Vector3 at, int count, float radius, Vector3 drift, float size, float life = 0.6f, float strength = 0.4f)
        {
            SoulCollectFx souls = SoulCollectFx.Instance;
            for (int i = 0; i < count && souls != null; i++)
            {
                Vector3 offset = Random.insideUnitSphere * radius;
                souls.Wisp(at + offset, drift + offset * 1.5f + Random.insideUnitSphere * 0.35f, size * Random.Range(0.7f, 1.3f), life * Random.Range(0.75f, 1.25f), strength);
            }
        }

        /// <summary>Reventón: una explosión como la de las granadas y, por encima de las cabezas, un surtidor de tinta.</summary>
        public static void InkBurst(Arsenal arsenal, Vector3 center, float radius)
        {
            Vector3 ground = center;
            if (SolidDistance(center, 8f, out RaycastHit floor))
            {
                ground = floor.point;
            }

            arsenal.Blast(ground + Vector3.up * 0.2f, radius, 9f);
            InkFx ink = InkFx.Instance;
            ink.Enso(ground, radius * 0.25f, radius, 0.16f + radius * 0.05f, InkFx.ShadowViolet, 0.12f, 0.1f, 0.35f);
            ink.Splash(center, Vector3.up, 18, new Vector2(3f, 8f), new Vector2(0.05f, 0.14f), InkFx.Ink, 1f);
            // Por encima de las cabezas: a ras de suelo la gente lo taparía.
            Vector3 high = ground + Vector3.up * 2f;
            ink.Smoke(high, 7, radius * 0.35f, new Vector2(0.8f, 1.5f), new Vector2(0.4f, 0.75f), Vector3.up * 1.6f, InkFx.Hex(0x6A54B0));
            Wisps(high, 14, radius * 0.4f, Vector3.up * 1.4f, 0.55f, 0.9f, 0.55f);
            InkRush.Fountain(center, ground, radius);
            Rumble.Pulse(0.6f, 0.5f, 0.25f);
        }

        private static bool SolidDistance(Vector3 from, float range, out RaycastHit floor) =>
            Prestige.SolidDistance(from, Vector3.down, range, out floor) < range;

        /// <summary>El alma de la familia: un hilo de humo de tinta que se deshace en violeta, con el filo de luz dentro.</summary>
        public static SmokeTrail AddTrail(Transform owner, float width, float time, float light = 1f) => new SmokeTrail(owner, width, time, light);
    }

    internal sealed class SmokeTrail
    {
        private static readonly Color Deep = Color.Lerp(InkFx.Ink, InkFx.ShadowViolet, 0.35f);
        private static readonly Color Veil = Color.Lerp(InkFx.Ink, InkFx.ShadowViolet, 0.75f);

        private readonly TrailRenderer _smoke;
        private readonly TrailRenderer _edge;

        public SmokeTrail(Transform owner, float width, float time, float light)
        {
            Time = time;
            _smoke = Line(owner, "Humo", SoulCollectFx.Instance != null ? SoulCollectFx.Instance.ThreadMaterial : InkFx.Instance.StrokeMaterial, time, width);
            _smoke.textureMode = LineTextureMode.Tile;
            _smoke.textureScale = new Vector2(0.45f, 1f);
            _smoke.widthCurve = new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.15f, 0.9f), new Keyframe(0.6f, 1.35f), new Keyframe(1f, 1.7f)); // Se hincha al deshacerse.
            _smoke.colorGradient = Fade((InkFx.Ink, 0f), (Deep, 0.5f), (Veil, 0.85f), (1f, 0f), (0.95f, 0.4f), (0.55f, 0.75f));

            _edge = Line(owner, "Filo", PrestigeFx.Edge, time * 0.55f, width * 0.34f);
            _edge.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.15f));
            _edge.colorGradient = Fade((InkFx.Hex(0xE9DDFF), 0f), (InkFx.ShadowViolet, 0.12f), (InkFx.Hex(0x7A4DFF), 0.8f), (light, 0f), (0.75f * light, 0.3f), (0.3f * light, 0.7f));
        }

        public float Time { get; }

        public bool Emitting
        {
            set => _smoke.emitting = _edge.emitting = value;
        }

        /// <summary>La suelta de su dueño para que acabe de deshacerse aunque él ya no esté.</summary>
        public void Release()
        {
            foreach (TrailRenderer trail in new[] { _smoke, _edge })
            {
                trail.transform.SetParent(null, true);
                Object.Destroy(trail.gameObject, trail.time + 0.1f);
            }
        }

        /// <summary>Un punto de paso, para que en un fotograma largo no corte la curva.</summary>
        public void Through(Vector3 point)
        {
            _smoke.AddPosition(point);
            _edge.AddPosition(point);
        }

        public void Clear()
        {
            _smoke.Clear();
            _edge.Clear();
        }

        private static TrailRenderer Line(Transform owner, string name, Material material, float time, float width)
        {
            var trail = new GameObject(name).AddComponent<TrailRenderer>();
            trail.transform.SetParent(owner, false);
            trail.sharedMaterial = material;
            trail.time = time;
            trail.minVertexDistance = 0.12f;
            trail.widthMultiplier = width;
            trail.numCornerVertices = 2;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            return trail;
        }

        private static Gradient Fade((Color color, float at) a, (Color color, float at) b, (Color color, float at) c,
            (float alpha, float at) x, (float alpha, float at) y, (float alpha, float at) z)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(a.color, a.at), new GradientColorKey(b.color, b.at), new GradientColorKey(c.color, c.at) },
                new[] { new GradientAlphaKey(x.alpha, x.at), new GradientAlphaKey(y.alpha, y.at), new GradientAlphaKey(z.alpha, z.at), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }
    }

    /// <summary>Ráfagas de humo que pasan rozando al lanzarse de un sitio a otro. Se reutilizan.</summary>
    internal sealed class InkRush : MonoBehaviour
    {
        private const float TailTime = 0.2f;

        private static readonly Stack<InkRush> Spare = new Stack<InkRush>();

        private SmokeTrail _trail;
        private Vector3 _from;
        private Vector3 _to;
        private float _arch; // Medias vueltas que da la comba: una, un arco; vuelta y media, una ese.
        private Vector3 _bow; // Lo que se comba el camino.
        private float _time;
        private float _age;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => Spare.Clear();

        public static void Spawn(Vector3 from, Vector3 to, float time, int count)
        {
            Vector3 along = (to - from).normalized;
            Quaternion facing = Quaternion.LookRotation(along);
            for (int i = 0; i < count; i++)
            {
                // Alrededor del camino y nunca por el centro, para no tapar a quién se va.
                float angle = (i + Random.value) * Mathf.PI * 2f / count;
                Vector3 side = facing * new Vector3(Mathf.Cos(angle) * 1.25f, Mathf.Sin(angle) * 0.75f + 0.1f, 0f) * Random.Range(0.8f, 1.35f);
                Take().Begin(from + side + along * Random.Range(0.8f, 1.8f), to + side * 0.55f + along * Random.Range(1f, 2.5f), time * Random.Range(0.6f, 0.9f));
            }
        }

        /// <summary>El humo que deja una bala: recto, de la boca del arma a donde pega.</summary>
        public static void Shot(Vector3 from, Vector3 to)
        {
            InkRush rush = Take();
            rush.Begin(from, to, 0.05f);
            rush._bow = Vector3.zero;
        }

        /// <summary>Ráfaga que viene de frente y pasa rozando hacia atrás: la velocidad, vista desde quien va lanzado.</summary>
        public static void Past(Vector3 eye, Vector3 forward, float speed)
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 side = right * ((Random.value < 0.5f ? -1f : 1f) * Random.Range(1f, 2.4f)) + Vector3.up * Random.Range(-1.1f, 0.9f);
            InkRush rush = Take();
            rush.Begin(eye + forward * Random.Range(9f, 13f) + side * 1.3f, eye - forward * 2f + side, 11f / Mathf.Max(12f, speed * 2.2f));
            rush._bow *= 0.3f;
        }

        /// <summary>Surtidor de un reventón: hilos de humo que saltan hacia fuera por encima de la gente y caen.</summary>
        public static void Fountain(Vector3 center, Vector3 ground, float radius)
        {
            const int Jets = 9;
            for (int i = 0; i < Jets; i++)
            {
                Vector3 out_ = Quaternion.Euler(0f, (i + Random.value * 0.6f) * 360f / Jets, 0f) * Vector3.forward;
                InkRush jet = Take();
                jet.Begin(center, ground + out_ * (radius * Random.Range(0.9f, 1.25f)) + Vector3.up * 0.3f, Random.Range(0.26f, 0.38f));
                jet._bow = Vector3.up * Random.Range(1.8f, 3f);
                jet._arch = 1f;
            }
        }

        private static InkRush Take()
        {
            while (Spare.Count > 0)
            {
                InkRush spare = Spare.Pop();
                if (spare != null)
                {
                    return spare;
                }
            }

            var rush = new GameObject("Ráfaga de tinta").AddComponent<InkRush>();
            rush._trail = PrestigeFx.AddTrail(rush.transform, 0.17f, TailTime, 0.3f);
            return rush;
        }

        private void Begin(Vector3 from, Vector3 to, float time)
        {
            (_from, _to, _time, _age) = (from, to, Mathf.Max(0.04f, time), 0f);
            _arch = 1.5f;
            _bow = Vector3.Cross(to - from, Random.onUnitSphere).normalized * Random.Range(0.35f, 0.7f);
            transform.position = from;
            gameObject.SetActive(true);
            _trail.Clear();
            _trail.Emitting = true;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / _time);
            transform.position = Vector3.Lerp(_from, _to, t) + _bow * Mathf.Sin(t * Mathf.PI * _arch);
            if (_age >= _time)
            {
                _trail.Emitting = false;
            }

            if (_age >= _time + TailTime)
            {
                gameObject.SetActive(false);
                Spare.Push(this);
            }
        }
    }

    /// <summary>
    /// Marcas pintadas en tinta sobre la cabeza de la gente, dentro de la calle: brotan, se mecen y al quitarse se secan desde el borde.
    /// Una puntada en cruz o un puñal que apunta hacia abajo.
    /// </summary>
    internal sealed class InkMarks
    {
        public enum Shape
        {
            Stitch,
            Dagger,
            Verdict, // El aro del sentenciado.
        }

        private const float GrowTime = 0.16f;
        private const float DryTime = 0.22f;

        private struct Mark
        {
            public Shape Shape;
            public Vector3 At;
            public Vector3 Place; // Donde se dibuja.
            public float Born;
            public float Gone; // Desde cuándo se seca; 0, sigue puesta.
            public float Seed;
        }

        // En tiempo real: con la calle congelada también brotan.
        private readonly Dictionary<Entity, Mark> _marks = new Dictionary<Entity, Mark>();
        private readonly List<Entity> _keys = new List<Entity>();
        private readonly ParticleSystem[] _systems = new ParticleSystem[3];
        private readonly ParticleSystem.Particle[][] _particles = { new ParticleSystem.Particle[96], new ParticleSystem.Particle[96], new ParticleSystem.Particle[96] };
        private readonly int[] _counts = new int[3];

        /// <summary>Las que tienen que verse: con <paramref name="first"/> puñal en la primera, y en las demás la puntada.</summary>
        public void Show(List<Entity> agents, bool first) => Show(agents, first ? Shape.Dagger : Shape.Stitch, Shape.Stitch);

        /// <summary>La primera con una forma y las demás con otra.</summary>
        public void Show(List<Entity> agents, Shape first, Shape rest)
        {
            _keys.Clear();
            _keys.AddRange(_marks.Keys);
            foreach (Entity agent in _keys)
            {
                if (!agents.Contains(agent))
                {
                    Dry(agent);
                }
            }

            for (int i = 0; i < agents.Count; i++)
            {
                Shape shape = i == 0 ? first : rest;
                if (!_marks.TryGetValue(agents[i], out Mark mark) || mark.Gone > 0f || mark.Shape != shape)
                {
                    _marks[agents[i]] = new Mark { Shape = shape, Born = Time.unscaledTime + (shape == Shape.Stitch ? i * 0.006f : 0f), Seed = Random.value * 10f };
                }
            }
        }

        /// <summary>Dónde está dibujada la de este.</summary>
        public Vector3 PlaceOf(Entity agent, Vector3 otherwise) =>
            _marks.TryGetValue(agent, out Mark mark) && mark.Place != Vector3.zero ? mark.Place : otherwise;

        public void Drop()
        {
            _marks.Clear();
            Tick();
        }

        private void Dry(Entity agent)
        {
            Mark mark = _marks[agent];
            if (mark.Gone <= 0f)
            {
                mark.Gone = Time.unscaledTime;
                _marks[agent] = mark;
            }
        }

        public void Tick()
        {
            if (_marks.Count == 0 && _counts[0] + _counts[1] + _counts[2] == 0)
            {
                return;
            }

            if (_systems[0] == null)
            {
                _systems[0] = System("Puntadas", InkFx.Stitch, 0.3f, 2f);
                _systems[1] = System("Puñal que señala", InkFx.Dagger, 0.14f, 1.5f);
                _systems[2] = System("Aros de sentencia", InkFx.Verdict, 0.24f, 3.2f);
            }

            Camera camera = Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            _counts[0] = _counts[1] = _counts[2] = 0;
            _keys.Clear();
            _keys.AddRange(_marks.Keys);
            foreach (Entity agent in _keys)
            {
                Mark mark = _marks[agent];
                if (CrowdCommands.TryGetLivingAgentPosition(agent, out float3 feet))
                {
                    mark.At = (Vector3)feet + Vector3.up * (2.02f * CrowdCommands.GetAgentScale(agent));
                }
                else if (mark.Gone <= 0f)
                {
                    mark.Gone = Time.unscaledTime;
                }

                float dry = mark.Gone > 0f ? (Time.unscaledTime - mark.Gone) / DryTime : 0f;
                if (dry >= 1f)
                {
                    _marks.Remove(agent);
                    continue;
                }

                _marks[agent] = mark;
                int system = (int)mark.Shape;
                float grown = Mathf.Clamp01((Time.unscaledTime - mark.Born) / GrowTime);
                if (grown <= 0f || mark.At == Vector3.zero || _counts[system] >= _particles[system].Length)
                {
                    continue;
                }

                // A quien se tiene encima no se le ve por encima de la cabeza: la marca baja y se pone delante.
                float distance = Vector3.Distance(eye, mark.At);
                float close = 1f - Mathf.Clamp01((distance - 1.4f) / 2.2f);
                Vector3 toEye = Vector3.ProjectOnPlane(eye - mark.At, Vector3.up).normalized;
                Vector3 place = mark.At + (toEye * 0.45f + Vector3.down * 0.42f) * close;
                float size = Mathf.Clamp(distance * 0.045f, 0.1f, 0.8f) * (mark.Shape == Shape.Dagger ? 1.9f : mark.Shape == Shape.Verdict ? 1.4f : 1.1f);
                size *= 1f + 0.35f * Mathf.Sin(grown * Mathf.PI) * (1f - 0.4f * grown); // Al brotar se pasa un poco y se asienta.
                float bob = Mathf.Sin(Time.unscaledTime * 3.2f + mark.Seed) * 0.035f;
                mark.Place = place + Vector3.up * (size * 0.5f + bob);
                _marks[agent] = mark;
                _particles[system][_counts[system]++] = new ParticleSystem.Particle
                {
                    position = mark.Place,
                    startSize = size * Mathf.Lerp(0.5f, 1f, grown),
                    startColor = InkFx.WithAlpha(mark.Shape == Shape.Dagger ? InkFx.BoneWarm : InkFx.ShadowViolet, Mathf.Min(grown, 1f - dry)),
                    rotation = mark.Shape == Shape.Dagger ? Mathf.Sin(Time.unscaledTime * 2.1f) * 5f : Mathf.Sin(mark.Seed * 7f) * 14f,
                    startLifetime = 1000f,
                    remainingLifetime = 1000f,
                };
            }

            for (int i = 0; i < _systems.Length; i++)
            {
                _systems[i].SetParticles(_particles[i], _counts[i]);
            }
        }

        private static ParticleSystem System(string name, Texture2D shape, float edge, float glow)
        {
            Material material = InkFx.Painted(name, shape);
            material.SetFloat("_Edge", 1f);
            material.SetFloat("_EdgeFromVertex", 1f);
            material.SetColor("_BodyColor", InkFx.Ink);
            material.SetFloat("_EdgeWidth", edge);
            material.SetFloat("_EdgeGlow", glow);
            material.renderQueue = 3050;
            return InkFx.NewSystem(name, material, 96, 0f);
        }
    }
}
