using GranVia.Core;
using GranVia.Environment;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Lo que se mueve sin ser gente: bandadas de palomas que dan vueltas entre los tejados (y se van
    /// volviendo cuervos que siguen a la Muerte según muere la ciudad), hojas que caen, los chorros de la
    /// fuente y el vapor de los carritos de café. Se crea sola al cargar la escena.
    /// </summary>
    public sealed class CityLife : MonoBehaviour
    {
        private const int Flocks = 6;
        private const int BirdsPerFlock = 15;
        private const int JetCount = 12;

        private static readonly int FlapId = Shader.PropertyToID("_Flap");
        private static readonly int DarkId = Shader.PropertyToID("_Dark");

        private struct Bird
        {
            public Transform Body;
            public MeshRenderer Renderer;
            public Vector3 Offset;
            public float Seed;
        }

        private struct Flock
        {
            public Vector3 Center;
            public float Radius;
            public float Height;
            public float Speed;
            public float Phase;
            public float Fright;
        }

        private readonly Bird[] _birds = new Bird[Flocks * BirdsPerFlock];
        private readonly Flock[] _flocks = new Flock[Flocks];
        private StreetEnvironment _street;
        private Mesh _birdMesh;
        private Material _softMaterial;
        private Texture2D _softTexture;
        private MaterialPropertyBlock _block;
        private ParticleSystem _leaves;
        private ParticleSystem _water;
        private ParticleSystem[] _steam;
        private float _waterDebt;
        private int _lastDead;
        private bool _ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<CityLife>() == null)
            {
                new GameObject(nameof(CityLife)).AddComponent<CityLife>();
            }
        }

        private void Start()
        {
            _street = FindAnyObjectByType<StreetEnvironment>();
            StreetKit kit = _street != null ? _street.Kit : null;
            if (kit == null || _street.Dresser == null || kit.bird == null || kit.softParticle == null || kit.leafParticle == null)
            {
                enabled = false;
                return;
            }

            _block = new MaterialPropertyBlock();
            _softTexture = SoftDot(64);
            _softMaterial = new Material(kit.softParticle) { mainTexture = _softTexture };
            CreateBirds(kit.bird);
            CreateLeaves(kit.leafParticle);
            CreateWater();
            CreateSteam();
            _ready = true;
        }

        private void OnDestroy()
        {
            Destroy(_birdMesh);
            Destroy(_softMaterial);
            Destroy(_softTexture);
        }

        private void Update()
        {
            Camera view = Camera.main;
            if (!_ready || view == null)
            {
                return;
            }

            MoveBirds(view.transform.position);
            BlowLeaves(view.transform);
            PourWater(view.transform.position);
        }

        // ------------------------------------------------------------ Aves

        private void CreateBirds(Material material)
        {
            _birdMesh = BirdMesh();
            Rect walkable = _street.WalkableBounds;
            var random = new System.Random(91);
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            for (int f = 0; f < Flocks; f++)
            {
                _flocks[f] = new Flock
                {
                    Center = new Vector3(Mathf.Lerp(walkable.xMin + 50f, walkable.xMax - 50f, (f + 0.5f) / Flocks), 0f, walkable.center.y + Range(-14f, 14f)),
                    Radius = Range(20f, 33f),
                    Height = Range(17f, 34f),
                    Speed = Range(8f, 11f) * (random.Next(2) == 0 ? 1f : -1f),
                    Phase = Range(0f, 6f),
                };
                for (int i = 0; i < BirdsPerFlock; i++)
                {
                    var body = new GameObject("Paloma");
                    body.transform.SetParent(transform, false);
                    body.AddComponent<MeshFilter>().sharedMesh = _birdMesh;
                    var meshRenderer = body.AddComponent<MeshRenderer>();
                    meshRenderer.sharedMaterial = material;
                    meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _birds[f * BirdsPerFlock + i] = new Bird
                    {
                        Body = body.transform,
                        Renderer = meshRenderer,
                        Offset = new Vector3(Range(-5f, 5f), Range(-2f, 2f), Range(-4f, 4f)),
                        Seed = Range(0f, 10f),
                    };
                }
            }
        }

        private void MoveBirds(Vector3 eye)
        {
            // Una matanza las espanta.
            int dead = 0;
            if (Crowd.CrowdCommands.TryGetPopulation(out Crowd.CrowdPopulation population))
            {
                dead = population.Dead;
            }

            bool slaughter = dead - _lastDead >= 4 && dead - _lastDead < 4000;
            _lastDead = dead;

            float gone = 1f - CityState.Alive;
            float dark = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.6f, gone));
            float time = Time.time;
            for (int f = 0; f < Flocks; f++)
            {
                Flock flock = _flocks[f];

                // Con la ciudad medio muerta, los cuervos hacen corro sobre la Muerte.
                Vector3 home = Vector3.Lerp(flock.Center, new Vector3(eye.x, 0f, eye.z), f < 3 ? dark : 0f);
                if (slaughter && Vector2.Distance(new Vector2(home.x, home.z), new Vector2(eye.x, eye.z)) < 70f)
                {
                    flock.Fright = 1f;
                }

                flock.Fright = Mathf.MoveTowards(flock.Fright, 0f, Time.deltaTime / 6f);
                flock.Phase += Time.deltaTime * flock.Speed * (1f + 1.1f * flock.Fright) / flock.Radius;
                _flocks[f] = flock;

                float ground = _street.Layout.GroundHeight(home.x, home.z);
                for (int i = 0; i < BirdsPerFlock; i++)
                {
                    Bird bird = _birds[f * BirdsPerFlock + i];
                    float angle = flock.Phase + i * 0.055f + 0.1f * Mathf.Sin(time * 0.5f + bird.Seed);
                    float radius = flock.Radius * (1f + 0.2f * Mathf.Sin(angle * 2f + flock.Center.x));
                    Vector3 position = home + new Vector3(Mathf.Cos(angle) * radius * 1.35f, 0f, Mathf.Sin(angle) * radius * 0.85f) + bird.Offset;
                    position.y = ground + flock.Height + bird.Offset.y + 2.5f * Mathf.Sin(angle * 1.3f + flock.Center.x) + 9f * flock.Fright
                        + 0.4f * Mathf.Sin(time * 2f + bird.Seed * 3f);
                    Vector3 step = position - bird.Body.position;
                    bird.Body.position = position;
                    if (step.sqrMagnitude > 1e-6f && step.sqrMagnitude < 25f)
                    {
                        bird.Body.rotation = Quaternion.Slerp(bird.Body.rotation, Quaternion.LookRotation(step), 8f * Time.deltaTime)
                            * Quaternion.identity;
                    }

                    // Aletea a rachas y planea entre medias.
                    float glide = Mathf.Clamp01(0.5f + 1.6f * Mathf.Sin(time * 0.6f + bird.Seed * 2f) + flock.Fright);
                    bird.Body.localScale = Vector3.one * Mathf.Lerp(1f, 1.7f, dark);
                    _block.SetFloat(FlapId, Mathf.Sin(time * Mathf.Lerp(17f, 11f, dark) + bird.Seed * 6f) * Mathf.Lerp(0.12f, 1f, glide));
                    _block.SetFloat(DarkId, dark);
                    bird.Renderer.SetPropertyBlock(_block);
                }
            }
        }

        /// <summary>Un ave de pocos triángulos: cuerpo en rombo, cola y dos alas. En uv.x va cuánto se mueve cada punto al aletear.</summary>
        private static Mesh BirdMesh()
        {
            var vertices = new[]
            {
                new Vector3(0f, 0.01f, 0.22f), new Vector3(0.055f, 0f, 0.04f), new Vector3(0f, -0.055f, 0.03f), new Vector3(-0.055f, 0f, 0.04f),
                new Vector3(0f, 0.05f, 0.04f), new Vector3(0f, 0.01f, -0.16f), new Vector3(0.07f, 0.01f, -0.28f), new Vector3(-0.07f, 0.01f, -0.28f),
                new Vector3(0.04f, 0.02f, 0.1f), new Vector3(0.04f, 0.02f, -0.08f), new Vector3(0.22f, 0.02f, 0.12f), new Vector3(0.22f, 0.02f, -0.06f), new Vector3(0.42f, 0.02f, -0.06f),
                new Vector3(-0.04f, 0.02f, 0.1f), new Vector3(-0.04f, 0.02f, -0.08f), new Vector3(-0.22f, 0.02f, 0.12f), new Vector3(-0.22f, 0.02f, -0.06f), new Vector3(-0.42f, 0.02f, -0.06f),
            };
            var uv = new Vector2[vertices.Length];
            for (int i = 8; i < vertices.Length; i++)
            {
                uv[i] = new Vector2(Mathf.Max(0f, Mathf.Abs(vertices[i].x) - 0.04f), 1f);
            }

            var mesh = new Mesh { name = "Ave" };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = new[]
            {
                0, 4, 1, 0, 1, 2, 0, 2, 3, 0, 3, 4, 5, 1, 4, 5, 2, 1, 5, 3, 2, 5, 4, 3, 5, 7, 6,
                8, 11, 10, 8, 9, 11, 10, 11, 12, 13, 15, 16, 13, 16, 14, 15, 17, 16,
            };
            var normals = new Vector3[vertices.Length];
            for (int i = 0; i < normals.Length; i++)
            {
                normals[i] = Vector3.up;
            }

            mesh.normals = normals;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one);
            return mesh;
        }

        // ------------------------------------------------------------ Hojas

        private void CreateLeaves(Material material)
        {
            _leaves = NewSystem("Hojas", material, 420);
            ParticleSystem.MainModule main = _leaves.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.17f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.gravityModifier = 0f;

            ParticleSystem.ShapeModule shape = _leaves.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(44f, 2f, 44f);

            ParticleSystem.VelocityOverLifetimeModule velocity = _leaves.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.9f, 0.3f);
            velocity.y = new ParticleSystem.MinMaxCurve(-1.25f, -0.7f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);

            ParticleSystem.NoiseModule noise = _leaves.noise;
            noise.enabled = true;
            noise.strength = 0.55f;
            noise.frequency = 0.35f;

            ParticleSystem.RotationOverLifetimeModule rotation = _leaves.rotationOverLifetime;
            rotation.enabled = true;
            rotation.separateAxes = true;
            rotation.x = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
            rotation.y = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
            rotation.z = new ParticleSystem.MinMaxCurve(-2f, 2f);

            _leaves.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Mesh;
            _leaves.GetComponent<ParticleSystemRenderer>().mesh = LeafMesh();
            _leaves.Play();
        }

        private void BlowLeaves(Transform view)
        {
            Vector3 position = view.position + new Vector3(view.forward.x, 0f, view.forward.z).normalized * 14f;
            position.y = view.position.y + 7f;
            _leaves.transform.position = position;

            // Unas pocas siempre; muchas cuando los árboles se secan; ninguna cuando ya no quedan.
            float gone = 1f - CityState.Alive;
            float fall = 2f + 46f * Mathf.Clamp01(gone * 2.2f) * Mathf.Clamp01((1.02f - gone) * 4f);
            ParticleSystem.EmissionModule emission = _leaves.emission;
            emission.rateOverTime = fall;
            ParticleSystem.MainModule main = _leaves.main;
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(new Color(0.42f, 0.55f, 0.2f), new Color(0.72f, 0.36f, 0.12f), gone * 2.2f),
                Color.Lerp(new Color(0.6f, 0.62f, 0.25f), new Color(0.82f, 0.55f, 0.2f), gone * 2.2f));
        }

        private static Mesh LeafMesh()
        {
            var mesh = new Mesh { name = "Hoja" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, -0.6f), new Vector3(0.32f, 0.1f, -0.05f), new Vector3(0f, 0f, 0.6f), new Vector3(-0.32f, 0.1f, -0.05f),
            };
            mesh.uv = new Vector2[4];
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            return mesh;
        }

        // ------------------------------------------------------------ Agua y vapor

        private void CreateWater()
        {
            _water = NewSystem("Chorros", _softMaterial, 2600);
            ParticleSystem.MainModule main = _water.main;
            main.startLifetime = 1.1f;
            main.gravityModifier = 1f;
            main.startSpeed = 0f;
            ParticleSystem.EmissionModule emission = _water.emission;
            emission.enabled = false;
            ParticleSystem.ColorOverLifetimeModule color = _water.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(0.05f, 0.75f);
            var waterRenderer = _water.GetComponent<ParticleSystemRenderer>();
            waterRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            waterRenderer.velocityScale = 0.045f;
            waterRenderer.lengthScale = 1.4f;
            _water.Play();
        }

        private void PourWater(Vector3 eye)
        {
            Vector3 fountain = _street.Dresser.FountainPosition;
            if (Vector3.Distance(eye, fountain) > 160f)
            {
                return;
            }

            // La fuente pierde fuerza con la ciudad y al final se seca.
            float strength = Mathf.Clamp01(CityState.Alive * 2.5f);
            if (strength <= 0.02f)
            {
                return;
            }

            _waterDebt = Mathf.Min(_waterDebt + 1500f * strength * Time.deltaTime, 120f);
            float light = Mathf.Lerp(0.95f, 0.5f, CityState.Night);
            while (_waterDebt >= 1f)
            {
                _waterDebt -= 1f;
                float angle = (Random.Range(0, JetCount) + 0.5f) * Mathf.PI * 2f / JetCount;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var emit = new ParticleSystem.EmitParams
                {
                    position = fountain + outward * 5.1f + Vector3.up * 0.75f + Random.insideUnitSphere * 0.04f,
                    velocity = (Vector3.up * 4.6f - outward * 2.7f) * Mathf.Sqrt(strength) + Random.insideUnitSphere * 0.22f,
                    startSize = Random.Range(0.05f, 0.11f),
                    startLifetime = 0.95f * Mathf.Sqrt(strength),
                    startColor = new Color(light, light, light * 1.05f, 0.6f),
                };
                _water.Emit(emit, 1);
            }
        }

        private void CreateSteam()
        {
            _steam = new ParticleSystem[_street.Dresser.Carts.Count];
            for (int i = 0; i < _steam.Length; i++)
            {
                ParticleSystem steam = NewSystem("Vapor", _softMaterial, 60);
                steam.transform.position = _street.Dresser.Carts[i] + Vector3.up * 1.55f;
                ParticleSystem.MainModule main = steam.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.35f);
                main.startColor = new Color(1f, 1f, 1f, 0.2f);
                ParticleSystem.EmissionModule emission = steam.emission;
                emission.rateOverTime = 14f;
                ParticleSystem.VelocityOverLifetimeModule velocity = steam.velocityOverLifetime;
                velocity.enabled = true;
                velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
                velocity.y = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                velocity.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
                ParticleSystem.SizeOverLifetimeModule size = steam.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.6f));
                ParticleSystem.ColorOverLifetimeModule color = steam.colorOverLifetime;
                color.enabled = true;
                color.color = Fade(0.2f, 0.35f);
                steam.Play();
                _steam[i] = steam;
            }
        }

        // ------------------------------------------------------------ Ayudas

        private ParticleSystem NewSystem(string name, Material material, int capacity)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(transform, false);
            var system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.maxParticles = capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            var particleRenderer = system.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = material;
            particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return system;
        }

        private static ParticleSystem.MinMaxGradient Fade(float rise, float fall)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, rise), new GradientAlphaKey(1f, fall), new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(gradient);
        }

        private static Texture2D SoftDot(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Punto suave", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f).magnitude;
                    float a = Mathf.Clamp01(1f - r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
