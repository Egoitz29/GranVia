using GranVia.Crowd;
using GranVia.Gameplay.Upgrades.Tree;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Disco de tinta: una cuchilla de tinta con el filo violeta que vuela recta hacia donde apuntas, rebota en paredes,
    /// farolas y suelo, y vuelve a la mano como un búmeran. A quien cruza le corta lo que haya a la altura del disco
    /// (apuntando al cuello, cabezas; a las rodillas, piernas; al tronco, partido en dos) y sigue, también a la vuelta.
    /// Clic con el disco en el aire: vuelve ya.
    /// </summary>
    public sealed class InkDisc : LabWeapon
    {
        internal static float Speed = 26f;
        internal static int Bounces = 3;
        internal static float Range = 45f;
        internal static int Pierce = 12;

        private InkDiscFlight _disc;

        public override string Name => "Disco de tinta";
        public override string Description => "Clic: lanza el disco (corta lo que haya a su altura, rebota y vuelve). Clic con el disco fuera: que vuelva.";
        public override UpgradeGlyph Glyph => UpgradeGlyph.Scythe;
        public override float Interval => 0.25f;
        public override bool Hand => true;

        public override void OnPress()
        {
            if (_disc != null)
            {
                _disc.Recall();
                return;
            }

            Vector3 start = Muzzle;
            if (Physics.Linecast(Eye.position, start, out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                start = wall.point + wall.normal * 0.1f;
            }

            // Hacia el punto de mira, no hacia delante de la mano: así corta a la altura que se apunta.
            Vector3 target = AimPoint(Range, out RaycastHit hit) ? hit.point : Eye.position + Eye.forward * Range;
            if (PickAgent(Range, out _, out Vector3 chest, 2f))
            {
                // Apuntando a alguien, a la altura exacta del punto de mira sobre él.
                float along = Vector3.Dot(chest - Eye.position, Eye.forward);
                target = Eye.position + Eye.forward * Mathf.Max(along, 1f);
            }

            _disc = InkDiscFlight.Launch(start, (target - start).normalized * Speed, Eye, Arsenal.Sounds);
            Arsenal.Sounds.SwingBlade();
            Recoil(0.25f, 0.4f);
        }

        public override void Settings()
        {
            Speed = Slider("Velocidad", Speed, 8f, 60f);
            Bounces = Mathf.RoundToInt(Slider("Rebotes", Bounces, 0f, 10f));
            Range = Slider("Alcance (m)", Range, 10f, 100f);
            Pierce = Mathf.RoundToInt(Slider("Cortes por lanzamiento", Pierce, 1f, 40f));
        }
    }

    /// <summary>El disco en el aire: vuela, corta, rebota y vuelve a <see cref="_hand"/>.</summary>
    internal sealed class InkDiscFlight : MonoBehaviour
    {
        private const float Radius = 0.3f;
        private const float MaxTime = 6f;

        /// <summary>Cortes de todos los discos desde que empezó la partida (para las capturas de prueba).</summary>
        internal static int TotalCuts;

        private static Mesh _mesh;
        private static Material _inkMaterial;
        private static Material _edgeMaterial;

        private Transform _hand;
        private WeaponSounds _sounds;
        private Vector3 _velocity;
        private float _travelled;
        private float _age;
        private int _bounces;
        private int _cuts;
        private bool _returning;
        private float _nextCutSound;
        private Transform _blade;

        public static InkDiscFlight Launch(Vector3 position, Vector3 velocity, Transform hand, WeaponSounds sounds)
        {
            var root = new GameObject("Disco de tinta");
            root.transform.position = position;
            var disc = root.AddComponent<InkDiscFlight>();
            disc._velocity = velocity;
            disc._hand = hand;
            disc._sounds = sounds;
            disc.Build();
            return disc;
        }

        public void Recall() => _returning = true;

        private void Build()
        {
            if (_mesh == null)
            {
                _mesh = BladeMesh();
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                _inkMaterial = new Material(unlit) { name = "Disco: tinta" };
                _inkMaterial.SetColor("_BaseColor", InkFx.Ink);
                _edgeMaterial = new Material(unlit) { name = "Disco: filo" };
                _edgeMaterial.SetColor("_BaseColor", InkFx.ShadowViolet * 2.4f); // Por encima de 1: brilla con el bloom.
                _inkMaterial.SetFloat("_Cull", 0f);
                _edgeMaterial.SetFloat("_Cull", 0f);
            }

            var blade = new GameObject("Hoja");
            blade.transform.SetParent(transform, false);
            blade.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var meshRenderer = blade.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterials = new[] { _inkMaterial, _edgeMaterial };
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _blade = blade.transform;

            WeaponEffects effects = Arsenal.Instance != null ? Arsenal.Instance.Effects : null;
            if (effects != null && effects.InkTrailMaterial != null)
            {
                var trail = gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = effects.InkTrailMaterial;
                trail.time = 0.12f;
                trail.minVertexDistance = 0.05f;
                trail.widthMultiplier = 0.5f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f));
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(InkFx.Ink, 0f), new GradientColorKey(InkFx.Hex(0x2A2236), 1f) },
                    new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
                trail.colorGradient = gradient;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _age += dt;
            if (_hand == null)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 handPoint = _hand.position + _hand.forward * 0.4f - _hand.up * 0.2f;
            if (!_returning && (_travelled > InkDisc.Range || _age > MaxTime))
            {
                _returning = true;
            }

            if (_returning)
            {
                Vector3 toHand = handPoint - transform.position;
                if (toHand.magnitude < 1.2f || _age > MaxTime * 2f)
                {
                    Destroy(gameObject); // Vuelve a la mano: se puede lanzar otra vez.
                    return;
                }

                // Gira hacia la mano en vez de dar media vuelta en seco: hace una curva.
                float speed = InkDisc.Speed * 1.15f;
                _velocity = Vector3.RotateTowards(_velocity, toHand.normalized * speed, 9f * dt, speed * dt * 4f);
            }

            Vector3 from = transform.position;
            Vector3 step = _velocity * dt;
            float length = step.magnitude;
            if (length < 1e-5f)
            {
                return;
            }

            Vector3 direction = step / length;
            Cut(from, direction, length);

            int solid = Physics.DefaultRaycastLayers & ~(1 << CrowdRagdoll.BodyLayer);
            if (!_returning && Physics.SphereCast(from, 0.08f, direction, out RaycastHit hit, length, solid, QueryTriggerInteraction.Ignore))
            {
                if (_bounces >= InkDisc.Bounces)
                {
                    _returning = true;
                }

                _bounces++;
                Vector3 reflected = Vector3.Reflect(_velocity, hit.normal);
                if (hit.normal.y > 0.6f)
                {
                    reflected.y = Mathf.Min(reflected.y, Mathf.Abs(_velocity.y) * 0.4f); // Del suelo sale rasante, no al cielo.
                }

                _velocity = reflected;
                transform.position = hit.point + hit.normal * 0.12f;
                InkFx.Instance?.Splash(hit.point, hit.normal, 5, new Vector2(1.5f, 3f), new Vector2(0.02f, 0.05f), InkFx.ShadowViolet, 0.7f);
                _sounds?.Bounce(0.8f);
            }
            else
            {
                transform.position = from + step;
            }

            _travelled += length;

            // Plano y girando como una sierra, algo inclinado hacia donde va.
            Vector3 flat = Vector3.ProjectOnPlane(_velocity, Vector3.up);
            Quaternion tilt = flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat) * Quaternion.Euler(-8f, 0f, 0f) : Quaternion.identity;
            transform.rotation = tilt;
            _blade.localRotation = Quaternion.Euler(0f, _age * 1500f, 0f);
        }

        /// <summary>Corta a los vivos que cruza el disco en este paso.</summary>
        private void Cut(Vector3 from, Vector3 direction, float length)
        {
            Vector3 origin = from;
            float left = length + Radius;
            for (int i = 0; i < 6 && left > 0f && _cuts < InkDisc.Pierce; i++)
            {
                if (!CrowdCommands.TryPickAgent(new Ray(origin, direction), left, out Entity agent, out float3 hitPoint))
                {
                    return;
                }

                Vector3 point = hitPoint;
                point.y = origin.y + direction.y * Vector3.Dot((Vector3)hitPoint - origin, direction); // A la altura del disco.
                if (CrowdCommands.KillWithSever(agent, point, direction * InkDisc.Speed * 0.2f + Vector3.up))
                {
                    _cuts++;
                    TotalCuts++;
                    if (InkFx.Instance != null)
                    {
                        InkFx.Instance.Splash(point, Vector3.up + direction, 10, new Vector2(1.5f, 3.5f), new Vector2(0.03f, 0.07f), InkFx.Ink, 0.8f);
                        InkFx.Instance.Splash(point, -direction, 4, new Vector2(1f, 2f), new Vector2(0.02f, 0.05f), InkFx.ShadowViolet, 0.6f);
                    }

                    if (Time.time >= _nextCutSound)
                    {
                        _sounds?.CutBody();
                        _nextCutSound = Time.time + 0.06f;
                    }
                }

                float advanced = Vector3.Dot((Vector3)hitPoint - origin, direction) + 0.05f;
                origin += direction * Mathf.Max(advanced, 0.05f);
                left -= Mathf.Max(advanced, 0.05f);
            }
        }

        /// <summary>Sierra plana de 12 dientes: centro de tinta (submalla 0) y corona de filo violeta (submalla 1).</summary>
        private static Mesh BladeMesh()
        {
            const int teeth = 12;
            const float hub = 0.17f;
            var vertices = new System.Collections.Generic.List<Vector3> { Vector3.zero };
            var inner = new System.Collections.Generic.List<int>();
            var edge = new System.Collections.Generic.List<int>();
            for (int i = 0; i < teeth * 2; i++)
            {
                float angle = i * Mathf.PI / teeth;
                float outer = i % 2 == 0 ? Radius : Radius * 0.78f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * hub, 0f, Mathf.Sin(angle) * hub));
                vertices.Add(new Vector3(Mathf.Cos(angle + 0.12f) * outer, 0f, Mathf.Sin(angle + 0.12f) * outer));
            }

            int count = teeth * 2;
            for (int i = 0; i < count; i++)
            {
                int a = 1 + i * 2, b = 1 + ((i + 1) % count) * 2;
                inner.AddRange(new[] { 0, b, a });
                edge.AddRange(new[] { a, b, b + 1 });
                edge.AddRange(new[] { a, b + 1, a + 1 });
            }

            var mesh = new Mesh { name = "Disco de tinta" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(inner, 0);
            mesh.SetTriangles(edge, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
