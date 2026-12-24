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

        private static readonly Color LeafDark = InkFx.Hex(0x4E7A3C);
        private static readonly Color LeafLight = InkFx.Hex(0x8DB359);
        private static readonly Color LeafRust = InkFx.Hex(0xC9773E);
        private static readonly Color LeafAmber = InkFx.Hex(0xE0A04F);

        private StreetEnvironment _street;
        private Mesh _birdMesh;
        private Material _waterMaterial;
        private Material _steamMaterial;
        private Material _leafMaterial;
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
            DestroyBirds();
            Destroy(_waterMaterial);
            Destroy(_steamMaterial);
            Destroy(_leafMaterial);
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

        // ------------------------------------------------------------ Hojas

        private void CreateLeaves(Material material)
        {
            // Copia propia: sin apenas borde de tinta y con algo de su color de noche, para que no parezcan cuervos.
            _leafMaterial = new Material(material) { name = "Hojas" };
            _leafMaterial.SetFloat("_InkRim", 0.08f);
            _leafMaterial.SetFloat("_Warm", 0.3f);
            _leaves = NewSystem("Hojas", _leafMaterial, 420);
            ParticleSystem.MainModule main = _leaves.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.2f);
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
            // Siempre dando vueltas, nunca planeando quietas como un ave.
            rotation.x = new ParticleSystem.MinMaxCurve(2.5f, 5f);
            rotation.y = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
            rotation.z = new ParticleSystem.MinMaxCurve(-3f, 3f);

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

            // Unas pocas siempre; muchas cuando los árboles se secan; casi ninguna con las copas ya peladas.
            float gone = 1f - CityState.Alive;
            float left = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.95f, gone)); // Lo que les queda a las copas.
            float fall = (2f + 46f * Mathf.Clamp01(gone * 2.2f)) * left;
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
        /// Una hoja ancha, algo doblada por el nervio (con más pliegue parecería un ave): cada mitad es una cara plana (una más oscura que la otra, el color de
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
                Vector3 near = Side(s, 0.34f, 0.07f, -0.24f), far = Side(s, 0.42f, 0.09f, 0.16f);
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
