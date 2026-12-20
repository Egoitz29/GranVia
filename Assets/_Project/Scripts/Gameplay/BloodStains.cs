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
    /// Sangre (T12): al morir saltan gotas facetadas y cada una deja su manchita donde cae; después, un charco bajo el
    /// cuerpo. Charcos, manchitas y gotas van cada uno en un anillo en la GPU (<see cref="GpuRing{T}"/>) y se dibujan
    /// en una llamada por anillo; al llenarse, lo nuevo sustituye a lo más viejo. Las gotas solo salen cerca de la
    /// cámara y nadie las mueve: su vuelo es una parábola que calcula el shader (BloodDrop.shader). Rojo vivo un par de
    /// minutos y luego tinta (BloodStain.shader).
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
            public float Drip;
            public Vector2 Direction;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Drop
        {
            public Vector3 Start;
            public float Size;
            public Vector3 Velocity;
            public float SpawnTime;
            public float FlightTime;
            public float Seed;
            public float Gravity;
            public float Padding;
        }

        private const int Stride = 48; // Stain y Drop ocupan lo mismo.
        private const int DripCapacity = 8192;
        private const int DropCapacity = 4096;
        private const int DropVertices = 60; // Icosaedro: 20 caras sueltas.
        private const float DropGravity = 13f;

        [Tooltip("Interruptor de la sangre: manchas y salpicaduras.")]
        [SerializeField] private bool bloodEnabled = true;

        [Tooltip("Manchas como máximo. Al llenarse, las nuevas sustituyen a las más viejas.")]
        [SerializeField, Min(64)] private int capacity = 20000;

        [Tooltip("Radio (m) de la mancha (mínimo y máximo) para un peatón de escala 1.")]
        [SerializeField] private Vector2 stainSize = new Vector2(0.6f, 0.95f);

        [Header("Salpicadura")]
        [Tooltip("Solo salpica si muere a menos de esta distancia de la cámara.")]
        [SerializeField, Min(1f)] private float splashDistance = 35f;

        [Tooltip("Salpicaduras como máximo por frame (en una siega masiva no se llena la pantalla).")]
        [SerializeField, Min(0)] private int maxSplashesPerFrame = 10;

        [Tooltip("Gotas por muerte (mínimo y máximo).")]
        [SerializeField] private Vector2Int dropsPerSplash = new Vector2Int(5, 8);

        private GpuRing<Stain> _stains;
        private GpuRing<Stain> _drips;
        private GpuRing<Drop> _drops;
        private float _lastLanding;
        private Material _material;
        private Material _dropMaterial;
        private MaterialPropertyBlock _properties;
        private int _raycastsLeft;
        private uint _seed = 1;
        private CrowdBloodEventSystem _events;

        public static BloodStains Instance { get; private set; }

        public bool BloodEnabled
        {
            get => bloodEnabled;
            set => bloodEnabled = value;
        }

        public int StainCount => _stains != null ? _stains.Count : 0;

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
            var dropShader = Resources.Load<Shader>("Blood/BloodDrop");
            if (shader == null || !shader.isSupported || dropShader == null || !dropShader.isSupported)
            {
                Debug.LogWarning("BloodStains: no se encuentran o no se pueden usar los shaders Blood/BloodStain y Blood/BloodDrop. Sin sangre.");
                enabled = false;
                return;
            }

            _material = new Material(shader) { name = "Sangre" };
            _dropMaterial = new Material(dropShader) { name = "Gotas de sangre" };
            _properties = new MaterialPropertyBlock();
            _stains = new GpuRing<Stain>(capacity, Stride);
            _drips = new GpuRing<Stain>(DripCapacity, Stride);
            _drops = new GpuRing<Drop>(DropCapacity, Stride);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            _stains?.Release();
            _drips?.Release();
            _drops?.Release();
            Destroy(_material);
            Destroy(_dropMaterial);
        }

        /// <summary>Quita todas las manchas (p. ej. al empezar otra partida).</summary>
        public void Clear()
        {
            _stains?.Clear();
            _drips?.Clear();
            _drops?.Clear();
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
            _raycastsLeft = 1500;

            for (int i = 0; i < events.Length; i++)
            {
                CrowdBloodEvent bloodEvent = events[i];
                Vector3 position = bloodEvent.Position;
                if (!bloodEvent.IsStain)
                {
                    if (!bloodEvent.Bloodless && camera != null && splashes < maxSplashesPerFrame && (position - cameraPosition).sqrMagnitude < splashDistanceSq)
                    {
                        EmitSplash(position, bloodEvent.Scale);
                        splashes++;
                    }

                    continue;
                }

                Vector3 normal = Vector3.up;
                if (_raycastsLeft-- > 0 && TryFindGround(position, out RaycastHit ground))
                {
                    position = ground.point;
                    normal = ground.normal;
                }

                AddStain(position, normal, bloodEvent.Scale);
            }
        }

        private readonly RaycastHit[] _hits = new RaycastHit[8];

        /// <summary>Por debajo de esto (coseno con la vertical) la superficie es una pared o un tronco, no suelo.</summary>
        private const float MinGroundNormalY = 0.7f;

        /// <summary>
        /// Suelo bajo el punto, saltándose los cuerpos (los ragdolls tienen Rigidbody) y las caras empinadas: un rayo
        /// que roza un tronco o una farola chocaba con su lado y la mancha se quedaba pegada a media altura.
        /// </summary>
        private bool TryFindGround(Vector3 position, out RaycastHit ground)
        {
            ground = default;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 1.5f, Vector3.down, _hits, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].collider.attachedRigidbody == null && _hits[i].normal.y >= MinGroundNormalY && _hits[i].distance < best)
                {
                    best = _hits[i].distance;
                    ground = _hits[i];
                }
            }

            return best < float.MaxValue;
        }

        private void AddStain(Vector3 position, Vector3 normal, float scale)
        {
            _stains.Add(new Stain
            {
                Position = position,
                Size = Random(stainSize.x, stainSize.y) * Mathf.Max(scale, 0.1f),
                Normal = normal,
                SpawnTime = Time.time,
                Seed = Random(0f, 1f),
            });
        }

        private float Random(float min, float max)
        {
            _seed = _seed * 1664525u + 1013904223u;
            return min + (max - min) * ((_seed >> 8) * (1f / 16777216f));
        }

        private void Draw()
        {
            DrawStains(_stains);
            DrawStains(_drips);
            if (_drops.Count > 0 && Time.time < _lastLanding)
            {
                _drops.Upload();
                _properties.Clear();
                _properties.SetBuffer("_Drops", _drops.Buffer);
                _properties.SetFloat("_BloodTime", Time.time);
                Graphics.RenderPrimitives(Params(_dropMaterial), MeshTopology.Triangles, DropVertices, _drops.Count);
            }
        }

        private void DrawStains(GpuRing<Stain> ring)
        {
            if (ring.Count == 0)
            {
                return;
            }

            ring.Upload();
            _properties.Clear();
            _properties.SetBuffer("_Stains", ring.Buffer);
            _properties.SetFloat("_BloodTime", Time.time);
            _properties.SetInt("_Head", ring.Head);
            _properties.SetInt("_Capacity", ring.Capacity);
            _properties.SetInt("_Full", ring.Count >= ring.Capacity ? 1 : 0);
            Graphics.RenderPrimitives(Params(_material), MeshTopology.Triangles, 6, ring.Count);
        }

        private RenderParams Params(Material material) => new RenderParams(material)
        {
            worldBounds = new Bounds(Vector3.zero, Vector3.one * 5000f),
            matProps = _properties,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            layer = 0,
        };

        // ------------------------------------------------------------ Gotas

        /// <summary>Al morir: un surtidor de gotas gordas, con un goterón grande.</summary>
        private void EmitSplash(Vector3 position, float scale)
        {
            float size = Mathf.Max(scale, 0.3f);
            float feet = position.y - 1.2f * scale; // El aviso sale a la altura del pecho.
            int drops = Mathf.RoundToInt(Random(dropsPerSplash.x, dropsPerSplash.y));
            for (int i = 0; i < drops; i++)
            {
                float angle = Random(0f, 2f * Mathf.PI);
                float outward = Random(0.4f, 2.4f);
                var velocity = new Vector3(Mathf.Cos(angle) * outward, Random(2f, 5f), Mathf.Sin(angle) * outward);
                AddDrop(position, velocity, (i < 1 ? Random(0.07f, 0.095f) : Random(0.025f, 0.055f)) * size, feet);
            }
        }

        /// <summary>Salpicadura dirigida: la bala saca la sangre por donde sale.</summary>
        public void Spray(Vector3 position, Vector3 direction, float amount)
        {
            if (!bloodEnabled || _drops == null)
            {
                return;
            }

            _raycastsLeft = Mathf.Max(_raycastsLeft, 32);
            float feet = TryFindGround(position, out RaycastHit ground) ? ground.point.y : position.y - 1.2f;
            int drops = Mathf.Max(1, Mathf.RoundToInt(5f * amount));
            for (int i = 0; i < drops; i++)
            {
                var spread = new Vector3(Random(-1f, 1f), Random(-0.4f, 1f), Random(-1f, 1f));
                Vector3 velocity = (direction + spread * 0.35f).normalized * Random(2.5f, 7f);
                AddDrop(position, velocity, Random(0.02f, 0.055f), feet);
            }
        }

        /// <summary>Suelta una gota y deja apuntada su mancha para el instante y el sitio en que cae.</summary>
        private void AddDrop(Vector3 start, Vector3 velocity, float size, float groundHeight)
        {
            float flight = FlightTime(start.y, velocity.y, groundHeight);
            Vector3 landing = start + velocity * flight;
            landing.y = groundHeight;
            Vector3 normal = Vector3.up;
            if (_raycastsLeft-- > 0 && TryFindGround(landing, out RaycastHit ground))
            {
                flight = FlightTime(start.y, velocity.y, ground.point.y);
                landing = start + velocity * flight;
                landing.y = ground.point.y;
                normal = ground.normal;
            }

            _drops.Add(new Drop
            {
                Start = start,
                Size = size,
                Velocity = velocity,
                SpawnTime = Time.time,
                FlightTime = flight,
                Seed = Random(0f, 1f),
                Gravity = DropGravity,
            });
            _lastLanding = Mathf.Max(_lastLanding, Time.time + flight);

            _drips.Add(new Stain
            {
                Position = landing,
                Size = size * Random(1.8f, 3f),
                Normal = normal,
                SpawnTime = Time.time + flight,
                Seed = Random(0f, 1f),
                Drip = 1f,
                Direction = new Vector2(velocity.x, velocity.z),
            });
        }

        /// <summary>Segundos hasta que algo lanzado desde <paramref name="height"/> baja a <paramref name="ground"/>.</summary>
        private static float FlightTime(float height, float speedUp, float ground)
        {
            float discriminant = speedUp * speedUp + 2f * DropGravity * (height - ground);
            return Mathf.Max(0.05f, (speedUp + Mathf.Sqrt(Mathf.Max(discriminant, 0f))) / DropGravity);
        }

        /// <summary>Lista circular de datos en la GPU: solo sube lo que ha cambiado desde la última vez.</summary>
        private sealed class GpuRing<T> where T : struct
        {
            private readonly T[] _items;
            private int _dirtyStart = -1;
            private int _dirtyEnd;

            public GpuRing(int capacity, int stride)
            {
                _items = new T[capacity];
                Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, stride);
            }

            public GraphicsBuffer Buffer { get; }
            public int Capacity => _items.Length;
            public int Head { get; private set; }
            public int Count { get; private set; }

            public void Add(T item)
            {
                _items[Head] = item;
                if (_dirtyStart < 0)
                {
                    _dirtyStart = Head;
                    _dirtyEnd = Head + 1;
                }
                else if (Head < _dirtyStart)
                {
                    _dirtyStart = 0; // Al dar la vuelta se sube todo (pasa poco).
                    _dirtyEnd = Capacity;
                }
                else
                {
                    _dirtyEnd = Mathf.Max(_dirtyEnd, Head + 1);
                }

                Head = (Head + 1) % Capacity;
                Count = Mathf.Min(Count + 1, Capacity);
            }

            public void Upload()
            {
                if (_dirtyStart >= 0)
                {
                    Buffer.SetData(_items, _dirtyStart, _dirtyStart, _dirtyEnd - _dirtyStart);
                    _dirtyStart = -1;
                }
            }

            public void Clear()
            {
                Head = 0;
                Count = 0;
                _dirtyStart = -1;
            }

            public void Release() => Buffer.Release();
        }
    }
}
