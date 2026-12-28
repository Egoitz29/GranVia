using System.Collections.Generic;
using System.Runtime.InteropServices;
using GranVia.Crowd;
using Unity.Collections;
using Unity.Entities;
using Unity.Profiling;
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
    /// Se quita y se pone en los ajustes (<see cref="GameSettings.Blood"/>; tecla B en las versiones de prueba).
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

        /// <summary>
        /// Manchas pequeñas que se guardan. Los trozos sueltan gotas por frame, no por segundo: cuantos más FPS, más manchas y
        /// antes se borran las primeras.
        /// </summary>
        private const int DripCapacity = 16384;

        private const int DropCapacity = 4096;
        private const int DropVertices = 60; // Icosaedro: 20 caras sueltas.
        private const float DropGravity = 13f;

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

        private static readonly int DropsId = Shader.PropertyToID("_Drops");
        private static readonly int StainsId = Shader.PropertyToID("_Stains");
        private static readonly int BloodTimeId = Shader.PropertyToID("_BloodTime");
        private static readonly int HeadId = Shader.PropertyToID("_Head");
        private static readonly int CapacityId = Shader.PropertyToID("_Capacity");
        private static readonly int FullId = Shader.PropertyToID("_Full");
        private int _raycastsLeft;
        private int _dropRaycastsLeft = DropRaycasts;
        private uint _seed = 1;
        private CrowdBloodEventSystem _events;

        public static BloodStains Instance { get; private set; }

        /// <summary>Si hay sangre: lo que diga el ajuste del jugador (<see cref="GameSettings.Blood"/>).</summary>
        public bool BloodEnabled => GameSettings.Blood;

        public int StainCount => _stains != null ? _stains.Count : 0;

        internal static void CreateInstance()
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
            _falling.Clear();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (GameInput.DevKeys && keyboard != null && keyboard.bKey.wasPressedThisFrame && !GameInput.MenuOpen)
            {
                GameSettings.Blood = !GameSettings.Blood;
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

            _events.CollectStains = BloodEnabled;
            if (BloodEnabled)
            {
                ConsumeEvents();
                BleedGibs();
                Land();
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

            // Con miles de muertes en un frame no se hace un raycast por mancha: las de más allá de estas se quedan planas, a
            // la altura de la calle que trae el aviso (que suaviza el bordillo). Una parte se guarda para las de cerca.
            _raycastsLeft = 1500;

            for (int i = 0; i < events.Length; i++)
            {
                CrowdBloodEvent bloodEvent = events[i];
                Vector3 position = bloodEvent.Position;
                if (!bloodEvent.IsStain)
                {
                    if (!bloodEvent.Bloodless && !bloodEvent.OwnSplash && camera != null && splashes < maxSplashesPerFrame && (position - cameraPosition).sqrMagnitude < splashDistanceSq)
                    {
                        EmitSplash(position, bloodEvent.Scale);
                        splashes++;
                    }

                    continue;
                }

                bool near = (position - cameraPosition).sqrMagnitude < NearStain * NearStain;
                AddStain(position, bloodEvent.Scale, near ? 0 : RaycastsForNear);
            }
        }

        private readonly RaycastHit[] _hits = new RaycastHit[8];

        /// <summary>
        /// Rayos por fotograma para las gotas, aparte de los de los charcos: en una matanza los gastaban ellos y las gotas caían a la
        /// altura de quien las soltaba, a veces subido a otro muerto.
        /// </summary>
        private const int DropRaycasts = 600;

        /// <summary>Por debajo de esto (coseno con la vertical) la superficie es una pared o un tronco, no suelo.</summary>
        private const float MinGroundNormalY = 0.7f;

        /// <summary>
        /// Suelo bajo el punto, saltándose los cuerpos (los ragdolls tienen Rigidbody) y las caras empinadas: un rayo
        /// que roza un tronco o una farola chocaba con su lado y la mancha se quedaba pegada a media altura.
        /// </summary>
        /// <summary>Los muertos no son suelo: ni se miran (en un montón, además, llenaban <see cref="_hits"/> y la gota no lo encontraba).</summary>
        private const int GroundLayers = Physics.DefaultRaycastLayers & ~(1 << CrowdRagdoll.BodyLayer);

        /// <summary>La forma del mobiliario, los árboles y las estatuas para los disparos (StreetDresser).</summary>
        private static int FurnitureLayer => _furnitureLayer ??= LayerMask.NameToLayer("Impactos");

        private static int? _furnitureLayer;

        private bool TryFindGround(Vector3 position, out RaycastHit ground)
        {
            int count = Physics.RaycastNonAlloc(position + Vector3.up * GroundRayLift, Vector3.down, _hits, GroundRayLength, GroundLayers, QueryTriggerInteraction.Ignore);
            return NearestGround(_hits, count, false, out ground);
        }

        /// <summary>
        /// El más alto de los que valen. El jugador no es suelo: la gota que le caía encima se quedaba en el aire al irse él. Con
        /// <paramref name="street"/>, tampoco el mobiliario: un charco es más ancho que una papelera y asomaba como un disco flotando.
        /// </summary>
        private static bool NearestGround(System.ReadOnlySpan<RaycastHit> hits, int count, bool street, out RaycastHit ground)
        {
            ground = default;
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance < best && hits[i].normal.y >= MinGroundNormalY)
                {
                    Collider shape = hits[i].collider;
                    if (shape.attachedRigidbody != null || shape is CharacterController || (street && shape.gameObject.layer == FurnitureLayer))
                    {
                        continue;
                    }

                    best = hits[i].distance;
                    ground = hits[i];
                }
            }

            return best < float.MaxValue;
        }

        /// <summary>Los charcos a menos de estos metros de la cámara tienen reservados <see cref="RaycastsForNear"/> rayos.</summary>
        private const float NearStain = 40f;
        private const int RaycastsForNear = 1000;

        /// <summary>El charco de un cuerpo. Busca el suelo si quedan más rayos que los <paramref name="reserved"/> para otros.</summary>
        private void AddStain(Vector3 position, float scale, int reserved)
        {
            bool findsGround = _raycastsLeft > reserved;
            _raycastsLeft -= findsGround ? 1 : 0;
            _falling.Add(new Falling
            {
                HasStain = true,
                FindsGround = findsGround,
                Stain = new Stain
                {
                    Position = position,
                    Size = Random(stainSize.x, stainSize.y) * Mathf.Max(scale, 0.1f),
                    Normal = Vector3.up,
                    SpawnTime = Time.time,
                    Seed = Random(0f, 1f),
                },
            });
        }

        // ------------------------------------------------------------ Dónde cae cada una

        /// <summary>El rayo que busca el suelo sale de estos metros por encima del punto y mide esto.</summary>
        private const float GroundRayLift = 1.5f;
        private const float GroundRayLength = 4f;
        private const int GroundRayHits = 8;

        /// <summary>Un charco o una gota (con su mancha, o sin ella) de este fotograma: falta saber dónde está el suelo.</summary>
        private struct Falling
        {
            public bool HasDrop;
            public bool HasStain;
            public bool FindsGround;
            public Drop Drop;
            public Stain Stain;
        }

        private readonly List<Falling> _falling = new List<Falling>();
        private static readonly ProfilerMarker MarkerLand = new ProfilerMarker("BloodStains.Land");

        /// <summary>
        /// Busca el suelo de todo lo que ha caído desde el fotograma anterior y lo deja listo para dibujar. Los rayos van juntos y
        /// repartidos entre los núcleos: reventando gente son más de sesenta por fotograma, y de uno en uno pesaban.
        /// </summary>
        private void Land()
        {
            if (_falling.Count == 0)
            {
                return;
            }

            using var marker = MarkerLand.Auto();
            var rays = new NativeArray<RaycastCommand>(_falling.Count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var query = new QueryParameters(GroundLayers, false, QueryTriggerInteraction.Ignore, false);
            int count = 0;
            foreach (Falling item in _falling)
            {
                if (item.FindsGround)
                {
                    rays[count++] = new RaycastCommand(item.Stain.Position + Vector3.up * GroundRayLift, Vector3.down, query, GroundRayLength);
                }
            }

            var hits = new NativeArray<RaycastHit>(Mathf.Max(count, 1) * GroundRayHits, Allocator.TempJob);
            if (count > 0)
            {
                RaycastCommand.ScheduleBatch(rays.GetSubArray(0, count), hits, 4, GroundRayHits).Complete();
            }

            int ray = 0;
            foreach (Falling fallen in _falling)
            {
                Falling item = fallen;
                if (item.FindsGround)
                {
                    System.ReadOnlySpan<RaycastHit> found = hits.AsReadOnlySpan().Slice(ray++ * GroundRayHits, GroundRayHits);
                    int length = 0;
                    while (length < GroundRayHits && found[length].colliderEntityId != default)
                    {
                        length++; // El primero vacío cierra los de este rayo.
                    }

                    if (NearestGround(found, length, !item.HasDrop, out RaycastHit ground))
                    {
                        Settle(ref item, ground);
                    }
                }

                if (item.HasDrop)
                {
                    _drops.Add(item.Drop);
                    _lastLanding = Mathf.Max(_lastLanding, item.Drop.SpawnTime + item.Drop.FlightTime);
                }

                if (item.HasStain)
                {
                    (item.HasDrop ? _drips : _stains).Add(item.Stain);
                }
            }

            rays.Dispose();
            hits.Dispose();
            _falling.Clear();
            _dropRaycastsLeft = DropRaycasts;
        }

        /// <summary>El charco, en el suelo que tiene debajo; la gota, hasta el suelo que hay donde iba a caer.</summary>
        private static void Settle(ref Falling item, in RaycastHit ground)
        {
            item.Stain.Normal = ground.normal;
            item.Stain.Position = ground.point;
            if (item.HasDrop)
            {
                Vector3 start = item.Drop.Start;
                item.Drop.FlightTime = FlightTime(start.y, item.Drop.Velocity.y, ground.point.y);
                Vector3 landing = start + item.Drop.Velocity * item.Drop.FlightTime;
                landing.y = ground.point.y;
                item.Stain.Position = landing;
                item.Stain.SpawnTime = item.Drop.SpawnTime + item.Drop.FlightTime;
            }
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
                _properties.SetBuffer(DropsId, _drops.Buffer);
                _properties.SetFloat(BloodTimeId, Time.time);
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
            _properties.SetBuffer(StainsId, ring.Buffer);
            _properties.SetFloat(BloodTimeId, Time.time);
            _properties.SetInt(HeadId, ring.Head);
            _properties.SetInt(CapacityId, ring.Capacity);

            // Siempre: las viejas empiezan a irse al pasar del 90 % del anillo. Esperando a que estuviera lleno, ese
            // último 10 % (dos mil charcos) desaparecía de golpe en un fotograma.
            _properties.SetInt(FullId, 1);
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

        /// <summary>El surtidor de una muerte, pero saliendo de la herida: hacia <paramref name="normal"/> (fuera del cuerpo) y hacia arriba.</summary>
        public void SplashFrom(Vector3 wound, Vector3 normal)
        {
            if (!BloodEnabled || _drops == null)
            {
                return;
            }

            float feet = TryFindGround(wound, out RaycastHit ground) ? ground.point.y : wound.y - 1.2f;
            int drops = Mathf.RoundToInt(Random(dropsPerSplash.x, dropsPerSplash.y));
            for (int i = 0; i < drops; i++)
            {
                var spread = new Vector3(Random(-1f, 1f), Random(-0.3f, 0.6f), Random(-1f, 1f));
                Vector3 velocity = (normal + spread * 0.75f).normalized * Random(0.8f, 2.6f) + Vector3.up * Random(0.8f, 2.8f);
                AddDrop(wound, velocity, i < 1 ? Random(0.06f, 0.08f) : Random(0.022f, 0.05f), feet);
            }
        }

        /// <summary>Salpicadura dirigida: la bala saca la sangre por donde sale.</summary>
        public void Spray(Vector3 position, Vector3 direction, float amount)
        {
            if (!BloodEnabled || _drops == null)
            {
                return;
            }

            float feet = TryFindGround(position, out RaycastHit ground) ? ground.point.y : position.y - 1.2f;
            int drops = Mathf.Max(1, Mathf.RoundToInt(5f * amount));
            for (int i = 0; i < drops; i++)
            {
                var spread = new Vector3(Random(-1f, 1f), Random(-0.4f, 1f), Random(-1f, 1f));
                Vector3 velocity = (direction + spread * 0.35f).normalized * Random(2.5f, 7f);
                AddDrop(position, velocity, Random(0.02f, 0.055f), feet);
            }
        }

        /// <summary>
        /// Chorro estrecho (una herida que late): <paramref name="drops"/> gotas hacia <paramref name="direction"/>,
        /// abiertas según <paramref name="spread"/> (0 = todas juntas) y con su mancha al caer si <paramref name="stain"/>.
        /// </summary>
        public void Jet(Vector3 position, Vector3 direction, int drops, Vector2 speed, float spread, Vector2 size, bool stain = true)
        {
            if (!BloodEnabled || _drops == null)
            {
                return;
            }

            float feet = TryFindGround(position, out RaycastHit ground) ? ground.point.y : position.y - 1.2f;
            for (int i = 0; i < drops; i++)
            {
                var jitter = new Vector3(Random(-1f, 1f), Random(-1f, 1f), Random(-1f, 1f));
                Vector3 velocity = (direction + jitter * spread).normalized * Random(speed.x, speed.y);
                AddDrop(position, velocity, Random(size.x, size.y), feet, stain);
            }
        }

        /// <summary>
        /// Explosión con gente dentro: un surtidor de sangre en todas direcciones desde el centro; cada gota deja su
        /// mancha donde cae. <paramref name="amount"/> 1 = una granada.
        /// </summary>
        public void Burst(Vector3 center, float radius, float amount)
        {
            if (!BloodEnabled || _drops == null || amount <= 0f)
            {
                return;
            }

            float feet = TryFindGround(center, out RaycastHit floor) ? floor.point.y : center.y;
            int drops = Mathf.RoundToInt(110f * amount);

            // Las gotas salen de donde estaban los cuerpos (a la altura del tronco), hacia fuera y hacia arriba.
            float spread = Mathf.Max(radius * 0.5f, 0.5f);
            for (int i = 0; i < drops; i++)
            {
                float angle = Random(0f, 2f * Mathf.PI);
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 start = new Vector3(center.x, feet, center.z) + outward * Random(0f, spread) + Vector3.up * Random(0.5f, 1.6f);
                Vector3 velocity = outward * Random(2.5f, 10f) + Vector3.up * Random(2f, 9f);
                float size = i < drops / 8 ? Random(0.07f, 0.11f) : Random(0.025f, 0.06f); // Unos cuantos goterones.
                AddDrop(start, velocity, size, feet);
            }
        }

        // ------------------------------------------------------------ Trozos que vuelan

        private const float GibBleedTime = 1.4f;
        private const int GibDropsPerFrame = 70;
        private readonly List<(CrowdRagdoll Body, float Until, float Ground)> _gibs = new List<(CrowdRagdoll, float, float)>();

        private void OnEnable() => CrowdRagdoll.Shattered += OnShattered;

        private void OnDisable() => CrowdRagdoll.Shattered -= OnShattered;

        /// <summary>Un peatón reventado por una granada: sus trozos sangran mientras vuelan.</summary>
        private void OnShattered(CrowdRagdoll body)
        {
            float ground = TryFindGround(body.transform.position, out RaycastHit hit) ? hit.point.y : body.transform.position.y;
            _gibs.Add((body, Time.time + GibBleedTime, ground));
        }

        /// <summary>
        /// Cada trozo que va rápido suelta gotas por detrás, como un reguero en el aire, que manchan el suelo al caer.
        /// Con muchos reventados a la vez se reparte un máximo de gotas por frame.
        /// </summary>
        private void BleedGibs()
        {
            if (Time.deltaTime <= 0f)
            {
                return; // En pausa los trozos están quietos, pero conservan su velocidad: seguían soltando gotas en cada fotograma.
            }

            int budget = GibDropsPerFrame;
            for (int i = _gibs.Count - 1; i >= 0; i--)
            {
                (CrowdRagdoll body, float until, float ground) = _gibs[i];
                if (body == null || !body.isActiveAndEnabled || !body.IsBroken || Time.time > until)
                {
                    _gibs.RemoveAt(i);
                    continue;
                }

                float fade = Mathf.Clamp01((until - Time.time) / GibBleedTime); // Al principio chorrea más.
                foreach (Rigidbody piece in body.Bodies)
                {
                    if (budget <= 0)
                    {
                        return;
                    }

                    if (piece == null)
                    {
                        continue;
                    }

                    Vector3 velocity = piece.linearVelocity;
                    float speed = velocity.magnitude;
                    if (speed < 2f || Random(0f, 1f) > 0.35f + 0.5f * fade)
                    {
                        continue;
                    }

                    // Sale hacia atrás respecto al trozo, con algo de dispersión: queda como una estela de gotas.
                    var scatter = new Vector3(Random(-1f, 1f), Random(-0.5f, 1f), Random(-1f, 1f));
                    Vector3 dropVelocity = velocity * Random(0.55f, 0.85f) + scatter * 1.6f;
                    AddDrop(piece.worldCenterOfMass, dropVelocity, Random(0.02f, 0.05f) * (0.6f + 0.6f * fade), ground);
                    budget--;
                }
            }
        }

        /// <summary>
        /// Suelta una gota y, con <paramref name="stain"/>, deja apuntada su mancha para el instante y el sitio en que
        /// cae. Sin mancha la gota desaparece al llegar al suelo.
        /// </summary>
        private void AddDrop(Vector3 start, Vector3 velocity, float size, float groundHeight, bool stain = true)
        {
            // Hasta que se busque el suelo de verdad (ver Land), cae a la altura que dice quien la suelta.
            float flight = FlightTime(start.y, velocity.y, groundHeight);
            Vector3 landing = start + velocity * flight;
            landing.y = groundHeight;
            float now = Time.time;
            var item = new Falling
            {
                HasDrop = true,
                HasStain = stain,
                FindsGround = stain && _dropRaycastsLeft-- > 0,
                Drop = new Drop
                {
                    Start = start,
                    Size = size,
                    Velocity = velocity,
                    SpawnTime = now,
                    FlightTime = flight,
                    Seed = Random(0f, 1f),
                    Gravity = DropGravity,
                },
            };
            if (stain)
            {
                item.Stain = new Stain
                {
                    Position = landing,
                    Size = size * Random(1.8f, 3f),
                    Normal = Vector3.up,
                    SpawnTime = now + flight,
                    Seed = Random(0f, 1f),
                    Drip = 1f,
                    Direction = new Vector2(velocity.x, velocity.z),
                };
            }

            _falling.Add(item);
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
