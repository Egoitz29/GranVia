using System.Collections.Generic;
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
    public sealed partial class CityLife : MonoBehaviour
    {
        private const int Flocks = 6;
        private const int BirdsPerFlock = 15;
        private const int JetCount = 12;

        private static readonly int FlapId = Shader.PropertyToID("_Flap");
        private static readonly int FlapTipId = Shader.PropertyToID("_FlapTip");
        private static readonly int DarkId = Shader.PropertyToID("_Dark");
        private static readonly Color LeafDark = InkFx.Hex(0x4E7A3C);
        private static readonly Color LeafLight = InkFx.Hex(0x8DB359);
        private static readonly Color LeafRust = InkFx.Hex(0xC9773E);
        private static readonly Color LeafAmber = InkFx.Hex(0xE0A04F);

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
            public float Lift; // Lo que suben por el susto (0..1): sin saltos.
            public Vector3 Home; // El centro del corro ahora mismo, ya a su altura.
        }

        private readonly Bird[] _birds = new Bird[Flocks * BirdsPerFlock];
        private readonly Flock[] _flocks = new Flock[Flocks];
        private StreetEnvironment _street;
        private Mesh _birdMesh;
        private Material _waterMaterial;
        private Material _steamMaterial;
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
            if (kit == null || _street.Dresser == null || kit.bird == null || kit.leafParticle == null)
            {
                enabled = false;
                return;
            }

            _block = new MaterialPropertyBlock();
            // Agua y vapor de la misma familia que los efectos de la Muerte (InkFx, Docs/GuiaDeEstilo.md): goterones
            // pintados que se comen desde el borde y bocanadas de humo con sombra lila y filo de tinta parda.
            _waterMaterial = InkFx.Painted("Chorros", InkFx.Drop, 1f, 1f);
            _steamMaterial = InkFx.PaintedSmoke("Vapor", InkFx.Hex(0xC4B8E0), 0.35f, InkFx.InkBrown);
            CreateBirds(kit.bird);
            CreateHunters();
            CreateLeaves(kit.leafParticle);
            CreateWater();
            CreateSteam();
            _instance = this;
            _ready = true;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            Destroy(_wings);
            DestroyWave();
            Destroy(_birdMesh);
            Destroy(_waterMaterial);
            Destroy(_steamMaterial);
        }

        private void Update()
        {
            Camera view = Camera.main;
            if (!_ready || view == null)
            {
                return;
            }

            UpdateHuntBlend();
            UpdateCharge();
            MoveBirds(view.transform.position);
            StartHunts(view.transform);
            BlowLeaves(view.transform);
            PourWater(view.transform.position);
        }

        // ------------------------------------------------------------ Aves

        /// <summary>Para las capturas de prueba (DevCapture): la paloma número index.</summary>
        internal static Transform DebugBird(int index)
        {
            CityLife life = FindAnyObjectByType<CityLife>();
            return life != null && life._ready ? life._birds[Mathf.Clamp(index, 0, life._birds.Length - 1)].Body : null;
        }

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

                // Con la ciudad medio muerta (o con la bandada de la Muerte cazando), los cuervos hacen corro sobre la Muerte.
                float crow = f < HuntFlocks ? Mathf.Max(dark, HuntBlend) : dark;
                Vector3 home = Vector3.Lerp(flock.Center, new Vector3(eye.x, 0f, eye.z), f < 3 ? crow : 0f);
                float height = Mathf.Lerp(flock.Height, HuntHeight, f < HuntFlocks ? HuntBlend : 0f);
                if (slaughter && Vector2.Distance(new Vector2(home.x, home.z), new Vector2(eye.x, eye.z)) < 70f)
                {
                    flock.Fright = 1f;
                }

                flock.Fright = Mathf.MoveTowards(flock.Fright, 0f, Time.deltaTime / 6f);
                flock.Lift = Mathf.Lerp(flock.Lift, flock.Fright, 1f - Mathf.Exp(-1.2f * Time.deltaTime));
                flock.Phase += Time.deltaTime * flock.Speed * (1f + 1.1f * flock.Lift) / flock.Radius;
                flock.Home = new Vector3(home.x, _street.Layout.GroundHeight(home.x, home.z) + height, home.z);
                _flocks[f] = flock;

                for (int i = 0; i < BirdsPerFlock; i++)
                {
                    Bird bird = _birds[f * BirdsPerFlock + i];
                    Vector3 position = OrbitPoint(f * BirdsPerFlock + i, 0f);
                    position = HuntPosition(f * BirdsPerFlock + i, position, out float huntFlap);
                    position = ChargePosition(f * BirdsPerFlock + i, position, ref huntFlap);
                    Vector3 step = position - bird.Body.position;
                    bird.Body.position = position;
                    if (step.sqrMagnitude > 1e-6f && step.sqrMagnitude < 25f)
                    {
                        int index = f * BirdsPerFlock + i;
                        _birdVelocity[index] = Vector3.Lerp(_birdVelocity[index], step / Mathf.Max(Time.deltaTime, 1e-4f), 1f - Mathf.Exp(-12f * Time.deltaTime));

                        // En las curvas se tumba hacia dentro.
                        Vector3 lean = Vector3.ProjectOnPlane(step.normalized - bird.Body.forward, Vector3.up);
                        bird.Body.rotation = Quaternion.Slerp(bird.Body.rotation, Quaternion.LookRotation(step, Vector3.up + 2f * lean), 8f * Time.deltaTime);
                    }

                    // Aletea a rachas y planea entre medias.
                    float glide = Mathf.Clamp01(0.5f + 1.6f * Mathf.Sin(time * 0.6f + bird.Seed * 2f) + flock.Fright);
                    bird.Body.localScale = Vector3.one * Mathf.Lerp(1f, 1.7f, crow);
                    // La punta va detrás del hombro (el ala se dobla); planeando, las alas algo levantadas en uve.
                    float beat = time * Mathf.Lerp(17f, 11f, crow) + bird.Seed * 6f;
                    float strength = Mathf.Lerp(0.12f, 1f, glide);
                    float dihedral = (1f - glide) * 0.12f;
                    float wing = float.IsNaN(huntFlap) ? Mathf.Sin(beat) * strength + dihedral : huntFlap;
                    float wingTip = float.IsNaN(huntFlap) ? Mathf.Sin(beat - 0.9f) * strength * 1.15f + dihedral : huntFlap * 1.15f;
                    _block.SetFloat(FlapId, wing);
                    _block.SetFloat(FlapTipId, wingTip);
                    _block.SetFloat(DarkId, crow);
                    bird.Renderer.SetPropertyBlock(_block);
                }
            }
        }

        /// <summary>El sitio del ave en el corro de su bandada dentro de <paramref name="ahead"/> segundos (si el corro no se mueve).</summary>
        private Vector3 OrbitPoint(int index, float ahead)
        {
            Flock flock = _flocks[index / BirdsPerFlock];
            Bird bird = _birds[index];
            float time = Time.time + ahead;
            float phase = flock.Phase + ahead * flock.Speed * (1f + 1.1f * flock.Lift) / flock.Radius;
            float angle = phase + index % BirdsPerFlock * 0.055f + 0.1f * Mathf.Sin(time * 0.5f + bird.Seed);
            float radius = flock.Radius * (1f + 0.2f * Mathf.Sin(angle * 2f + flock.Center.x));
            Vector3 position = flock.Home + new Vector3(Mathf.Cos(angle) * radius * 1.35f, 0f, Mathf.Sin(angle) * radius * 0.85f) + bird.Offset;
            position.y += 2.5f * Mathf.Sin(angle * 1.3f + flock.Center.x) + 9f * flock.Lift + 0.4f * Mathf.Sin(time * 2f + bird.Seed * 3f);
            return position;
        }

        /// <summary>
        /// Una paloma de pocos triángulos con las caras planas y el color en los vértices (sRGB, de la paleta):
        /// cabeza con pico, cuello con un brillo turquesa, cuerpo en dos tramos, cola en abanico con la punta
        /// oscura y alas de dos piezas (cobertoras claras con la barra oscura, primarias oscuras). uv.x: cuánto
        /// sube al aletear; uv.y: 1 en la punta del ala, que va con retraso.
        /// </summary>
        private static Mesh BirdMesh()
        {
            Color head = Color.Lerp(InkFx.Asphalt, InkFx.Granite, 0.35f);
            Color neck = Color.Lerp(InkFx.Asphalt, InkFx.AuraCyan, 0.2f);
            Color back = Color.Lerp(InkFx.Granite, InkFx.Asphalt, 0.3f);
            Color belly = Color.Lerp(InkFx.Granite, InkFx.Cornice, 0.25f);
            Color beak = Color.Lerp(InkFx.InkBrown, InkFx.Granite, 0.25f);
            Color covert = Color.Lerp(InkFx.Granite, InkFx.Cornice, 0.3f);
            Color bar = Color.Lerp(InkFx.Asphalt, InkFx.Ink, 0.25f);
            Color primary = Color.Lerp(InkFx.Asphalt, InkFx.Granite, 0.2f);

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var uv = new List<Vector2>();

            // Caras del cuerpo: normal hacia fuera del eje del ave, para que el sombreado escalone el volumen.
            void Face(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                Vector3 centroid = (a + b + c) / 3f;
                if (Vector3.Dot(normal, centroid - new Vector3(0f, 0.025f, centroid.z)) < 0f)
                {
                    normal = -normal;
                }

                foreach (Vector3 p in new[] { a, b, c })
                {
                    vertices.Add(p);
                    normals.Add(normal);
                    colors.Add(color);
                    uv.Add(Vector2.zero);
                }
            }

            // Piezas planas (alas y cola): normal hacia arriba; las alas, con su peso de aleteo.
            void Flat(Vector3 a, Vector3 b, Vector3 c, Color color, bool wing)
            {
                foreach (Vector3 p in new[] { a, b, c })
                {
                    vertices.Add(p);
                    normals.Add(Vector3.up);
                    colors.Add(color);
                    float reach = Mathf.Abs(p.x) - 0.035f;
                    uv.Add(wing && reach > 0f ? new Vector2(reach, Mathf.Clamp01((Mathf.Abs(p.x) - 0.2f) / 0.24f)) : Vector2.zero);
                }
            }

            void Ring(Vector3[] front, Vector3[] rear, Color top, Color bottom)
            {
                for (int k = 0; k < 4; k++)
                {
                    int n = (k + 1) % 4;
                    Color color = k == 1 || k == 2 ? bottom : top; // las dos caras de abajo son la tripa
                    Face(front[k], front[n], rear[n], color);
                    Face(front[k], rear[n], rear[k], color);
                }
            }

            // Secciones del cuerpo (arriba, derecha, abajo, izquierda), de delante atrás.
            Vector3[] skull = { new(0f, 0.07f, 0.14f), new(0.032f, 0.04f, 0.14f), new(0f, 0.012f, 0.14f), new(-0.032f, 0.04f, 0.14f) };
            Vector3[] chest = { new(0f, 0.075f, 0.07f), new(0.058f, 0.02f, 0.07f), new(0f, -0.045f, 0.07f), new(-0.058f, 0.02f, 0.07f) };
            Vector3[] hips = { new(0f, 0.06f, -0.06f), new(0.05f, 0.012f, -0.06f), new(0f, -0.04f, -0.06f), new(-0.05f, 0.012f, -0.06f) };
            var nose = new Vector3(0f, 0.042f, 0.195f);
            var rump = new Vector3(0f, 0.025f, -0.15f);

            for (int k = 0; k < 4; k++)
            {
                Face(skull[k], skull[(k + 1) % 4], nose, head);
                Face(hips[k], hips[(k + 1) % 4], rump, k == 1 || k == 2 ? belly : back);
            }

            Ring(skull, chest, neck, neck);
            Ring(chest, hips, back, belly);

            // Pico: una pirámide fina.
            var tip = new Vector3(0f, 0.034f, 0.245f);
            Vector3[] beakBase = { new(0.009f, 0.046f, 0.188f), new(0f, 0.028f, 0.188f), new(-0.009f, 0.046f, 0.188f) };
            for (int k = 0; k < 3; k++)
            {
                Face(beakBase[k], beakBase[(k + 1) % 3], tip, beak);
            }

            // Cola en abanico, con la punta oscura.
            Vector3 tailL = new(-0.028f, 0.03f, -0.12f), tailR = new(0.028f, 0.03f, -0.12f);
            Vector3 midL = new(-0.058f, 0.024f, -0.23f), midR = new(0.058f, 0.024f, -0.23f);
            Vector3 endL = new(-0.075f, 0.02f, -0.29f), endR = new(0.075f, 0.02f, -0.29f);
            Flat(tailL, tailR, midR, back, false);
            Flat(tailL, midR, midL, back, false);
            Flat(midL, midR, endR, bar, false);
            Flat(midL, endR, endL, bar, false);

            // Alas: espejo de la derecha.
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 W(float x, float y, float z) => new(x * s, y, z);
                Vector3 rootFront = W(0.035f, 0.045f, 0.075f), rootBack = W(0.035f, 0.045f, -0.06f);
                Vector3 elbowFront = W(0.2f, 0.05f, 0.07f), elbowBack = W(0.2f, 0.05f, -0.085f);
                Vector3 rootBar = Vector3.Lerp(rootFront, rootBack, 0.62f), elbowBar = Vector3.Lerp(elbowFront, elbowBack, 0.62f);
                Vector3 lead = W(0.33f, 0.05f, 0.04f), wingTip = W(0.44f, 0.045f, -0.07f), trail = W(0.3f, 0.05f, -0.105f);

                Flat(rootFront, elbowFront, elbowBar, covert, true);
                Flat(rootFront, elbowBar, rootBar, covert, true);
                Flat(rootBar, elbowBar, elbowBack, bar, true);
                Flat(rootBar, elbowBack, rootBack, bar, true);
                Flat(elbowFront, lead, elbowBack, primary, true);
                Flat(lead, wingTip, trail, primary, true);
                Flat(lead, trail, elbowBack, primary, true);
            }

            var triangles = new int[vertices.Count];
            for (int i = 0; i < triangles.Length; i++)
            {
                triangles[i] = i;
            }

            var mesh = new Mesh { name = "Paloma" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.triangles = triangles;
            // El aleteo sube las alas fuera de la malla quieta.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.2f);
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

            // Brotan y se van encogiendo: opacas, no pueden desvanecerse.
            ParticleSystem.SizeOverLifetimeModule size = _leaves.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.05f, 1f), new Keyframe(0.86f, 1f), new Keyframe(1f, 0f)));

            var leafRenderer = _leaves.GetComponent<ParticleSystemRenderer>();
            leafRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            leafRenderer.mesh = LeafMesh();
            leafRenderer.enableGPUInstancing = false; // el shader de la ciudad no lleva la instanciación de partículas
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
            // Verdes de la paleta que se vuelven otoño según muere la ciudad (sRGB: el shader las pasa a lineal).
            float autumn = Mathf.Clamp01(gone * 2.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(LeafDark, LeafRust, autumn),
                Color.Lerp(LeafLight, LeafAmber, autumn));
        }

        /// <summary>
        /// Una hoja doblada por el nervio: cada mitad es una cara plana (una más oscura que la otra, el color de
        /// vértice multiplica el de la partícula) y lleva un rabillo.
        /// </summary>
        private static Mesh LeafMesh()
        {
            var tip = new Vector3(0f, 0f, 0.62f);
            var stalk = new Vector3(0f, 0f, -0.5f);
            var middle = new Vector3(0f, 0f, 0.05f);
            Vector3 Side(float s, float x, float y, float z) => new(x * s, y, z);

            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            void Face(Vector3 a, Vector3 b, Vector3 c, float shade)
            {
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                var color = new Color(shade, shade, shade, 1f);
                colors.Add(color);
                colors.Add(color);
                colors.Add(color);
            }

            for (int s = -1; s <= 1; s += 2)
            {
                float shade = s < 0 ? 1f : 0.8f;
                Vector3 near = Side(s, 0.22f, 0.1f, -0.24f), far = Side(s, 0.3f, 0.13f, 0.18f);
                Face(stalk, near, middle, shade);
                Face(near, far, middle, shade);
                Face(far, tip, middle, shade);
            }

            Face(new Vector3(0.014f, 0f, -0.48f), new Vector3(-0.014f, 0f, -0.48f), new Vector3(0f, 0.03f, -0.74f), 0.55f);

            var triangles = new int[vertices.Count];
            for (int i = 0; i < triangles.Length; i++)
            {
                triangles[i] = i;
            }

            var mesh = new Mesh { name = "Hoja" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, new Vector2[vertices.Count]);
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            return mesh;
        }

        // ------------------------------------------------------------ Agua y vapor

        private void CreateWater()
        {
            _water = NewSystem("Chorros", _waterMaterial, 2600);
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
            if (!_street.Dresser.HasFountain)
            {
                return;
            }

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
            // Agua de la paleta (#4FA3B8) aclarada hacia la crema: el material toma la luz de la escena, que la apaga de noche.
            Color water = InkFx.Hex(0x9FCFDA);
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
                    startColor = water,
                };
                _water.Emit(emit, 1);
            }
        }

        private void CreateSteam()
        {
            _steam = new ParticleSystem[_street.Dresser.Carts.Count];
            for (int i = 0; i < _steam.Length; i++)
            {
                ParticleSystem steam = NewSystem("Vapor", _steamMaterial, 30);
                steam.transform.position = _street.Dresser.Carts[i] + Vector3.up * 1.55f;
                ParticleSystem.MainModule main = steam.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
                main.startColor = InkFx.Cornice; // Bocanadas pintadas (no transparentes): pocas, que se comen desde el borde.
                InkFx.UsePuffSheet(steam);
                ParticleSystem.EmissionModule emission = steam.emission;
                emission.rateOverTime = 6f;
                ParticleSystem.VelocityOverLifetimeModule velocity = steam.velocityOverLifetime;
                velocity.enabled = true;
                velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
                velocity.y = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                velocity.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
                ParticleSystem.SizeOverLifetimeModule size = steam.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 2.4f));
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
    }
}
