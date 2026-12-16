using System.Runtime.InteropServices;
using GranVia.Crowd;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Sangre (T12, en prueba): una mancha en el suelo bajo cada cuerpo y una salpicadura breve al
    /// morir. Las manchas van en un anillo de <see cref="capacity"/> en la GPU y se dibujan todas en
    /// una sola llamada; las más viejas se desvanecen cuando el anillo se llena. Las salpicaduras
    /// son partículas de un único sistema y solo cerca de la cámara.
    /// Se quita y se pone con <see cref="BloodEnabled"/> (tecla B en depuración) para decidir si encaja.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class BloodStains : MonoBehaviour
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Stain
        {
            public Vector3 Position;
            public float Size;
            public Vector3 Normal;
            public float SpawnTime;
            public float Seed;
            public Vector3 Padding;
        }

        private const int StainStride = 48;

        [Tooltip("Interruptor de la sangre: manchas y salpicaduras.")]
        [SerializeField] private bool bloodEnabled = true;

        [Tooltip("Manchas como máximo. Al llenarse, las nuevas sustituyen a las más viejas.")]
        [SerializeField, Min(64)] private int capacity = 20000;

        [Tooltip("Radio (m) de la mancha (mínimo y máximo) para un peatón de escala 1.")]
        [SerializeField] private Vector2 stainSize = new Vector2(0.55f, 0.95f);

        [Header("Salpicadura")]
        [Tooltip("Solo salpica si muere a menos de esta distancia de la cámara.")]
        [SerializeField, Min(1f)] private float splashDistance = 35f;

        [Tooltip("Salpicaduras como máximo por frame (en una siega masiva no se llena la pantalla).")]
        [SerializeField, Min(0)] private int maxSplashesPerFrame = 25;

        [SerializeField, Min(1)] private int dropsPerSplash = 14;
        [SerializeField] private Color splashColor = new Color(0.35f, 0.02f, 0.02f, 0.95f);

        private Stain[] _cpuStains;
        private GraphicsBuffer _buffer;
        private Material _material;
        private MaterialPropertyBlock _properties;
        private int _head;
        private int _count;
        private int _dirtyStart = -1;
        private int _dirtyEnd;
        private uint _seed = 1;
        private ParticleSystem _splash;
        private Material _splashMaterial;
        private Texture2D _dropTexture;
        private CrowdBloodEventSystem _events;

        public static BloodStains Instance { get; private set; }

        public bool BloodEnabled
        {
            get => bloodEnabled;
            set => bloodEnabled = value;
        }

        public int StainCount => _count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<BloodStains>() == null)
            {
                new GameObject(nameof(BloodStains)).AddComponent<BloodStains>();
            }
        }

        private void Awake()
        {
            Instance = this;
            var shader = Resources.Load<Shader>("Blood/BloodStain");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("BloodStains: no se encuentra o no se puede usar el shader Blood/BloodStain. Sin sangre.");
                enabled = false;
                return;
            }

            _material = new Material(shader) { name = "Sangre" };
            _properties = new MaterialPropertyBlock();
            _cpuStains = new Stain[capacity];
            _buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, StainStride);
            CreateSplashSystem();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            _buffer?.Release();
            Destroy(_material);
            Destroy(_splashMaterial);
            Destroy(_dropTexture);
        }

        /// <summary>Quita todas las manchas (p. ej. al empezar otra partida).</summary>
        public void Clear()
        {
            _head = 0;
            _count = 0;
            _dirtyStart = -1;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.bKey.wasPressedThisFrame && !GameInput.MenuOpen)
            {
                bloodEnabled = !bloodEnabled;
            }
        }

        private void LateUpdate()
        {
            if (_events == null)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                _events = world != null && world.IsCreated ? world.GetExistingSystemManaged<CrowdBloodEventSystem>() : null;
                if (_events == null)
                {
                    return;
                }
            }

            _events.CollectStains = bloodEnabled;
            if (bloodEnabled)
            {
                ConsumeEvents();
                Upload();
                Draw();
            }
        }

        private void ConsumeEvents()
        {
            NativeArray<CrowdBloodEvent> events = _events.GetEvents();
            if (events.Length == 0)
            {
                return;
            }

            Camera camera = Camera.main;
            Vector3 cameraPosition = camera != null ? camera.transform.position : Vector3.zero;
            float splashDistanceSq = splashDistance * splashDistance;
            int splashes = 0;

            // Con miles de muertes en un frame no se hace un raycast por mancha: las de más allá
            // de estas se quedan planas a la altura de los pies.
            int raycastsLeft = 1500;

            for (int i = 0; i < events.Length; i++)
            {
                CrowdBloodEvent bloodEvent = events[i];
                Vector3 position = bloodEvent.Position;
                if (!bloodEvent.IsStain)
                {
                    if (camera != null && splashes < maxSplashesPerFrame && (position - cameraPosition).sqrMagnitude < splashDistanceSq)
                    {
                        EmitSplash(position, bloodEvent.Scale);
                        splashes++;
                    }

                    continue;
                }

                Vector3 normal = Vector3.up;
                if (raycastsLeft-- > 0 && TryFindGround(position, out RaycastHit ground))
                {
                    position = ground.point;
                    normal = ground.normal;
                }

                AddStain(position, normal, bloodEvent.Scale);
            }
        }

        private readonly RaycastHit[] _hits = new RaycastHit[8];

        /// <summary>Suelo bajo el punto, saltándose los cuerpos (los ragdolls tienen Rigidbody).</summary>
        private bool TryFindGround(Vector3 position, out RaycastHit ground)
        {
            ground = default;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 1.5f, Vector3.down, _hits, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].collider.attachedRigidbody == null && _hits[i].distance < best)
                {
                    best = _hits[i].distance;
                    ground = _hits[i];
                }
            }

            return best < float.MaxValue;
        }

        private void AddStain(Vector3 position, Vector3 normal, float scale)
        {
            _seed = _seed * 1664525u + 1013904223u;
            float random01 = (_seed >> 8) * (1f / 16777216f);
            _cpuStains[_head] = new Stain
            {
                Position = position,
                Size = Mathf.Lerp(stainSize.x, stainSize.y, random01) * Mathf.Max(scale, 0.1f),
                Normal = normal,
                SpawnTime = Time.time,
                Seed = Mathf.Repeat(random01 * 7.31f, 1f),
            };

            MarkDirty(_head);
            _head = (_head + 1) % capacity;
            _count = Mathf.Min(_count + 1, capacity);
        }

        private void MarkDirty(int index)
        {
            if (_dirtyStart < 0)
            {
                _dirtyStart = index;
                _dirtyEnd = index + 1;
                return;
            }

            // Al dar la vuelta al anillo se sube todo (pasa poco).
            if (index < _dirtyStart)
            {
                _dirtyStart = 0;
                _dirtyEnd = capacity;
                return;
            }

            _dirtyEnd = Mathf.Max(_dirtyEnd, index + 1);
        }

        private void Upload()
        {
            if (_dirtyStart < 0)
            {
                return;
            }

            _buffer.SetData(_cpuStains, _dirtyStart, _dirtyStart, _dirtyEnd - _dirtyStart);
            _dirtyStart = -1;
        }

        private void Draw()
        {
            if (_count == 0)
            {
                return;
            }

            _properties.SetBuffer("_Stains", _buffer);
            _properties.SetFloat("_BloodTime", Time.time);
            _properties.SetInt("_Head", _head);
            _properties.SetInt("_Capacity", capacity);
            _properties.SetInt("_Full", _count >= capacity ? 1 : 0);

            var renderParams = new RenderParams(_material)
            {
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 5000f),
                matProps = _properties,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = 0,
            };
            Graphics.RenderPrimitives(renderParams, MeshTopology.Triangles, 6, _count);
        }

        // ------------------------------------------------------------ Salpicaduras

        private void EmitSplash(Vector3 position, float scale)
        {
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < dropsPerSplash; i++)
            {
                Vector3 direction = Random.insideUnitSphere;
                direction.y = Mathf.Abs(direction.y) * 0.8f + 0.2f;
                emit.position = position + Random.insideUnitSphere * (0.12f * scale);
                emit.velocity = direction.normalized * Random.Range(1.2f, 3.2f);
                emit.startSize = Random.Range(0.03f, 0.09f) * scale;
                emit.startLifetime = Random.Range(0.4f, 0.8f);
                emit.startColor = splashColor;
                _splash.Emit(emit, 1);
            }
        }

        /// <summary>Salpicadura dirigida: la bala saca la sangre por donde sale.</summary>
        public void Spray(Vector3 position, Vector3 direction, float amount)
        {
            if (!bloodEnabled || _splash == null)
            {
                return;
            }

            var emit = new ParticleSystem.EmitParams();
            int drops = Mathf.RoundToInt(16f * amount);
            for (int i = 0; i < drops; i++)
            {
                emit.position = position + Random.insideUnitSphere * 0.06f;
                emit.velocity = (direction + Random.insideUnitSphere * 0.42f + Vector3.up * 0.15f) * Random.Range(1.5f, 6f);
                emit.startSize = Random.Range(0.018f, 0.06f);
                emit.startLifetime = Random.Range(0.3f, 0.7f);
                emit.startColor = splashColor;
                _splash.Emit(emit, 1);
            }
        }

        private void CreateSplashSystem()
        {
            const int size = 32;
            _dropTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float alpha = Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 3f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * alpha));
                }
            }

            _dropTexture.SetPixels32(pixels);
            _dropTexture.Apply();
            _splashMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = _dropTexture };

            var splashObject = new GameObject("Salpicaduras");
            splashObject.transform.SetParent(transform, false);
            _splash = splashObject.AddComponent<ParticleSystem>();
            _splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _splash.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.6f;
            main.maxParticles = 2000;
            ParticleSystem.EmissionModule emission = _splash.emission;
            emission.enabled = false;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = _splash.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = gradient;

            var renderer = _splash.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _splashMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _splash.Play();
        }
    }
}
