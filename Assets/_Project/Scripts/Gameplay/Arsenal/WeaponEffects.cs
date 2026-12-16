using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Lo que se ve al usar las armas: fogonazo, estela de la bala, casquillos, polvo y chispas donde pega,
    /// y la explosión (destello, fuego, humo, cascotes y quemadura en el suelo).
    /// Todo sale de un puñado de sistemas de partículas compartidos: disparar no crea objetos.
    /// </summary>
    internal sealed class WeaponEffects : MonoBehaviour
    {
        private const int TracerCount = 16;
        private const int ScorchCount = 24;
        private const float TracerTime = 0.07f;

        private readonly LineRenderer[] _tracers = new LineRenderer[TracerCount];
        private readonly float[] _tracerAge = new float[TracerCount];
        private readonly Transform[] _scorches = new Transform[ScorchCount];
        private Texture2D _blob;
        private Texture2D _smokeShape;
        private Texture2D _star;
        private Material _glowMaterial;
        private Material _starMaterial;
        private Material _fireMaterial;
        private Material _smokeMaterial;
        private Material _debrisMaterial;
        private Material _brassMaterial;
        private Material _scorchMaterial;
        private ParticleSystem _flash;
        private ParticleSystem _fire;
        private ParticleSystem _sparks;
        private ParticleSystem _smoke;
        private ParticleSystem _debris;
        private ParticleSystem _casings;
        private int _nextTracer;
        private int _nextScorch;
        private Light _muzzleLight;
        private Light _blastLight;
        private float _muzzleGlow;
        private float _blastGlow;

        /// <summary>Material aditivo con forma de mancha suave (también lo usa la estela de la guadaña).</summary>
        public Material GlowMaterial => _glowMaterial;

        public bool Build(int armsLayer)
        {
            var shader = Resources.Load<Shader>("Arsenal/WeaponFx");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null || lit == null)
            {
                Debug.LogError("WeaponEffects: falta Resources/Arsenal/WeaponFx o URP/Lit.", this);
                return false;
            }

            _blob = Paint(64, (x, y) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), 1.8f));
            _smokeShape = Paint(128, (x, y) =>
            {
                float noise = 0.6f * Mathf.PerlinNoise(x * 2.1f + 7f, y * 2.1f + 3f) + 0.4f * Mathf.PerlinNoise(x * 5.3f + 11f, y * 5.3f + 9f);
                return Mathf.Clamp01((1f - Mathf.Sqrt(x * x + y * y)) * 1.9f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.72f, noise));
            });
            _star = Paint(128, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y);
                float spikes = Mathf.Pow(Mathf.Abs(Mathf.Cos(Mathf.Atan2(y, x) * 2.5f)), 7f) * 0.8f + 0.2f;
                return Mathf.Pow(Mathf.Clamp01(1f - r / spikes), 1.4f) + Mathf.Pow(Mathf.Clamp01(1f - r * 2.6f), 1.2f);
            });

            _glowMaterial = Fx(shader, _blob, 5f, 1f, 0f);
            _starMaterial = Fx(shader, _star, 9f, 1f, 0f);
            _fireMaterial = Fx(shader, _blob, 5f, 1f, 0f);
            _fireMaterial.SetFloat("_Soft", 0.7f);
            _smokeMaterial = Fx(shader, _smokeShape, 1f, 0f, 1f);
            _smokeMaterial.SetFloat("_Soft", 0.6f);
            _scorchMaterial = Fx(shader, _smokeShape, 0.03f, 0f, 1f);
            _scorchMaterial.renderQueue = 2460; // Sobre el suelo, por debajo de todo lo transparente.
            _debrisMaterial = Solid(lit, new Color(0.2f, 0.18f, 0.16f), 0f, 0.1f);
            _brassMaterial = Solid(lit, new Color(0.72f, 0.5f, 0.2f), 1f, 0.65f);

            _flash = NewSystem("Fogonazo", _starMaterial, 24, 0f, false);
            _flash.gameObject.layer = armsLayer;
            _fire = NewSystem("Fuego", _fireMaterial, 600, -0.15f, true);
            _sparks = NewSystem("Chispas", _glowMaterial, 900, 1.1f, false, 0.05f);
            _smoke = NewSystem("Humo", _smokeMaterial, 700, -0.04f, true);
            _debris = NewSystem("Cascotes", _debrisMaterial, 300, 1.4f, false);
            UseMesh(_debris, true);
            _casings = NewSystem("Casquillos", _brassMaterial, 200, 1.5f, false);
            UseMesh(_casings, false);

            for (int i = 0; i < TracerCount; i++)
            {
                var line = new GameObject("Estela").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.sharedMaterial = _glowMaterial;
                line.positionCount = 2;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                _tracers[i] = line;
            }

            _muzzleLight = PointLight("Luz del disparo", 9f);
            _blastLight = PointLight("Luz de la explosión", 26f);
            return true;
        }

        private void Update()
        {
            if (_blastLight == null)
            {
                return;
            }

            for (int i = 0; i < TracerCount; i++)
            {
                if (!_tracers[i].enabled)
                {
                    continue;
                }

                _tracerAge[i] += Time.deltaTime;
                float left = 1f - _tracerAge[i] / TracerTime;
                _tracers[i].enabled = left > 0f;
                _tracers[i].endColor = new Color(1f, 0.75f, 0.4f, 0.55f * Mathf.Clamp01(left));
            }

            _muzzleGlow = Mathf.MoveTowards(_muzzleGlow, 0f, Time.deltaTime * 16f);
            _muzzleLight.enabled = _muzzleGlow > 0f;
            _muzzleLight.intensity = 15f * _muzzleGlow;
            _blastGlow = Mathf.MoveTowards(_blastGlow, 0f, Time.deltaTime * 2.6f);
            _blastLight.enabled = _blastGlow > 0f;
            _blastLight.intensity = 420f * _blastGlow * _blastGlow;
        }

        // ------------------------------------------------------------ Disparos

        public void Muzzle(Vector3 position, Vector3 forward, float size)
        {
            Emit(_flash, position, Vector3.zero, size * Random.Range(0.8f, 1.25f), 0.045f, new Color(1f, 0.72f, 0.36f));
            Emit(_flash, position + forward * 0.03f, Vector3.zero, size * 0.5f, 0.06f, new Color(1f, 0.9f, 0.7f));
            for (int i = 0; i < 2; i++)
            {
                Emit(_smoke, position + forward * 0.08f, forward * Random.Range(0.6f, 1.6f) + Random.insideUnitSphere * 0.25f,
                    Random.Range(0.08f, 0.16f), Random.Range(0.35f, 0.7f), new Color(0.75f, 0.74f, 0.72f, 0.16f));
            }

            _muzzleLight.transform.position = position + forward * 1.1f; // Adelantada: de cerca quemaba la mano.
            _muzzleGlow = 1f;
        }

        public void Tracer(Vector3 from, Vector3 to)
        {
            LineRenderer line = _tracers[_nextTracer];
            _tracerAge[_nextTracer] = 0f;
            _nextTracer = (_nextTracer + 1) % TracerCount;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = 0.008f;
            line.endWidth = Mathf.Clamp(Vector3.Distance(from, to) * 0.0022f, 0.015f, 0.07f);
            line.startColor = new Color(1f, 0.7f, 0.35f, 0f);
            line.endColor = new Color(1f, 0.75f, 0.4f, 0.55f);
            line.enabled = true;
        }

        public void Casing(Vector3 position, Vector3 right, Vector3 up)
        {
            Vector3 velocity = right * Random.Range(1.3f, 2.1f) + up * Random.Range(1.2f, 2f) + Random.insideUnitSphere * 0.25f;
            EmitMesh(_casings, position, velocity, new Vector3(0.0075f, 0.0075f, 0.021f), 0.75f, 1400f);
        }

        /// <summary>Bala en piedra o asfalto: chispas y una nubecilla de polvo.</summary>
        public void StoneHit(Vector3 point, Vector3 normal)
        {
            for (int i = 0; i < 7; i++)
            {
                Emit(_sparks, point, (normal * 1.2f + Random.insideUnitSphere) * Random.Range(1.5f, 4.5f), Random.Range(0.012f, 0.026f),
                    Random.Range(0.12f, 0.3f), new Color(1f, 0.66f, 0.3f));
            }

            for (int i = 0; i < 4; i++)
            {
                Emit(_smoke, point + normal * 0.05f, normal * Random.Range(0.4f, 1.3f) + Random.insideUnitSphere * 0.3f, Random.Range(0.12f, 0.3f),
                    Random.Range(0.4f, 0.9f), new Color(0.62f, 0.58f, 0.52f, 0.34f));
            }

            for (int i = 0; i < 3; i++)
            {
                EmitDebris(point, (normal + Random.insideUnitSphere * 0.7f) * Random.Range(1.5f, 3.5f), Random.Range(0.008f, 0.022f), 0.8f);
            }
        }

        // ------------------------------------------------------------ Explosión

        public void Explosion(Vector3 ground, float radius)
        {
            Vector3 center = ground + Vector3.up * 0.35f;
            Emit(_fire, center + Vector3.up * (0.25f * radius), Vector3.zero, radius * 2f, 0.1f, new Color(1f, 0.85f, 0.6f));
            int count = Mathf.RoundToInt(Mathf.Lerp(8f, 34f, radius / 6f));
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = Dome();
                Color flame = Color.Lerp(new Color(1f, 0.26f, 0.06f, 0.65f), new Color(1f, 0.62f, 0.22f, 0.8f), Random.value);
                Emit(_fire, center + direction * (0.15f * radius), direction * (Random.Range(0.4f, 1.5f) * radius), radius * Random.Range(0.22f, 0.5f),
                    Random.Range(0.18f, 0.5f), flame);

                direction = Dome();
                float grey = Random.Range(0.10f, 0.26f);
                Emit(_smoke, center + direction * (0.25f * radius), direction * (Random.Range(0.2f, 0.85f) * radius) + Vector3.up * 0.8f,
                    radius * Random.Range(0.3f, 0.62f), Random.Range(0.9f, 2.6f), new Color(grey, grey * 0.96f, grey * 0.92f, Random.Range(0.35f, 0.62f)));

                EmitDebris(center, Dome() * (Random.Range(0.8f, 2f) * radius), Random.Range(0.012f, 0.045f), Random.Range(0.8f, 1.5f));
            }

            for (int i = 0; i < count * 2; i++)
            {
                Emit(_sparks, center, Dome() * (Random.Range(1.4f, 4.2f) * radius), Random.Range(0.02f, 0.055f), Random.Range(0.3f, 0.95f), new Color(1f, 0.55f, 0.2f));
            }

            _blastLight.transform.position = center + Vector3.up * 0.8f;
            _blastLight.range = radius * 5f;
            _blastGlow = Mathf.Max(_blastGlow, Mathf.Clamp01(radius / 4.5f));
            if (radius > 2.5f)
            {
                Scorch(ground, radius * 1.15f);
            }
        }

        private void Scorch(Vector3 ground, float size)
        {
            Vector3 normal = Vector3.up;
            if (Physics.Raycast(ground + Vector3.up, Vector3.down, out RaycastHit hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.rigidbody == null)
            {
                ground = hit.point;
                normal = hit.normal;
            }

            Transform mark = _scorches[_nextScorch];
            if (mark == null)
            {
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Quemadura";
                Destroy(quad.GetComponent<Collider>());
                var markRenderer = quad.GetComponent<MeshRenderer>();
                markRenderer.sharedMaterial = _scorchMaterial;
                markRenderer.shadowCastingMode = ShadowCastingMode.Off;
                mark = quad.transform;
                mark.SetParent(transform, false);
                _scorches[_nextScorch] = mark;
            }

            _nextScorch = (_nextScorch + 1) % ScorchCount;
            mark.SetPositionAndRotation(ground + normal * 0.03f, Quaternion.LookRotation(-normal, Random.onUnitSphere));
            mark.localScale = new Vector3(size, size, 1f);
        }

        /// <summary>Quita las quemaduras (al empezar otra partida).</summary>
        public void Clear()
        {
            foreach (Transform mark in _scorches)
            {
                if (mark != null)
                {
                    mark.localScale = Vector3.zero;
                }
            }
        }

        /// <summary>Estela de brasa de la granada en el aire.</summary>
        public void Ember(Vector3 position)
        {
            Emit(_fire, position, Random.insideUnitSphere * 0.2f, 0.07f, 0.28f, new Color(1f, 0.25f, 0.08f, 0.7f));
            Emit(_smoke, position, Random.insideUnitSphere * 0.15f, 0.1f, 0.6f, new Color(0.3f, 0.28f, 0.28f, 0.25f));
        }

        private static Vector3 Dome()
        {
            Vector3 direction = Random.insideUnitSphere;
            direction.y = Mathf.Abs(direction.y) * 0.9f + 0.1f;
            return direction;
        }

        private static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float size, float life, Color color)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = life,
                startColor = color,
                rotation = Random.Range(0f, 360f),
            };
            system.Emit(emit, 1);
        }

        private void EmitDebris(Vector3 position, Vector3 velocity, float size, float life)
        {
            EmitMesh(_debris, position, velocity, new Vector3(size, size * Random.Range(0.5f, 1f), size * Random.Range(0.6f, 1.4f)), life, 900f);
        }

        private static void EmitMesh(ParticleSystem system, Vector3 position, Vector3 velocity, Vector3 size, float life, float spin)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize3D = size,
                startLifetime = life,
                startColor = Color.white,
                rotation3D = Random.insideUnitSphere * 180f,
                angularVelocity3D = Random.insideUnitSphere * spin,
            };
            system.Emit(emit, 1);
        }

        // ------------------------------------------------------------ Preparación

        private ParticleSystem NewSystem(string label, Material material, int max, float gravity, bool grows, float stretch = 0f)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var system = child.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.maxParticles = max;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;

            if (material != _debrisMaterial && material != _brassMaterial)
            {
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.75f, 0.35f), new GradientAlphaKey(0f, 1f) });
                ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
                color.enabled = true;
                color.color = gradient;
            }

            if (grows)
            {
                ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 1.5f));
                ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.dampen = 0.12f;
                drag.limit = 0.4f;
            }

            var particles = system.GetComponent<ParticleSystemRenderer>();
            particles.sharedMaterial = material;
            particles.shadowCastingMode = ShadowCastingMode.Off;
            particles.receiveShadows = false;
            particles.maxParticleSize = 4f;
            if (stretch > 0f)
            {
                particles.renderMode = ParticleSystemRenderMode.Stretch;
                particles.velocityScale = stretch;
                particles.lengthScale = 1f;
            }

            system.Play();
            return system;
        }

        private static void UseMesh(ParticleSystem system, bool shadows)
        {
            ParticleSystem.MainModule main = system.main;
            main.startSize3D = true;
            main.startRotation3D = true;
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var particles = system.GetComponent<ParticleSystemRenderer>();
            particles.renderMode = ParticleSystemRenderMode.Mesh;
            particles.alignment = ParticleSystemRenderSpace.World;
            particles.mesh = cube.GetComponent<MeshFilter>().sharedMesh;
            particles.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            Destroy(cube);
        }

        private Light PointLight(string label, float range)
        {
            var source = new GameObject(label).AddComponent<Light>();
            source.transform.SetParent(transform, false);
            source.type = LightType.Point;
            source.range = range;
            source.color = new Color(1f, 0.66f, 0.36f);
            source.shadows = LightShadows.None;
            source.enabled = false;
            return source;
        }

        private static Material Fx(Shader shader, Texture2D shape, float intensity, float additive, float lit)
        {
            var material = new Material(shader) { mainTexture = shape };
            material.SetFloat("_Intensity", intensity);
            material.SetFloat("_Additive", additive);
            material.SetFloat("_Lit", lit);
            return material;
        }

        private static Material Solid(Shader lit, Color color, float metallic, float smoothness)
        {
            var material = new Material(lit);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        /// <summary>Textura blanca con la forma en el alfa; x e y van de -1 a 1.</summary>
        private static Texture2D Paint(int size, System.Func<float, float, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float value = alpha((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(value)));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private void OnDestroy()
        {
            foreach (Object item in new Object[]
                     {
                         _blob, _smokeShape, _star, _glowMaterial, _starMaterial, _fireMaterial, _smokeMaterial, _debrisMaterial, _brassMaterial, _scorchMaterial,
                     })
            {
                Destroy(item);
            }
        }
    }
}
