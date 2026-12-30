using System;
using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Recoger el alma (T13b). Al morir alguien se le arranca la vida: del cuerpo sale una bocanada de vapor
    /// de tinta que se abre y se arremolina. De ahí brota una estela de gas que sube en arco, se dobla y
    /// cae al centro de la cadera de la Muerte, que se la traga fuera de la vista. Es el hilo de tinta de siempre,
    /// pero de humo: bordes difuminados y hebras con ruido, y va soltando volutas suaves y poco opacas que se
    /// hinchan, se deshilachan con turbulencia y pasan de tinta negra a un velo violeta (el del contagio y la
    /// UI) al disiparse: sin luces.
    /// Nada pasa por delante de la cara ni oscurece la pantalla: el gas se encoge y se apaga cerca de la cámara.
    /// Al llegar:
    ///  - suena una absorción grave que sube de tono si llegan seguidas (racha), con pocas voces a la vez,
    ///  - el contador de almas del HUD da un salto (<see cref="ShownSouls"/>, <see cref="Bump"/>).
    ///
    /// Las almas se cuentan en <see cref="SoulBank"/> al morir, como siempre; aquí solo se retrasa lo
    /// que se ve en el HUD hasta que llegan. Con muchas muertes a la vez se limitan las que vuelan
    /// (<see cref="maxInFlight"/>, <see cref="maxSpawnsPerFrame"/>); las demás y las lejanas se suman
    /// directamente. Todo va en sistemas de partículas: sin un objeto por alma.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class SoulCollectFx : MonoBehaviour
    {
        /// <summary>El violeta del contagio, oscurecido: la tinta del alma lo deja ver sin brillar.</summary>
        private static readonly Color SoulViolet = Color.Lerp(InkFx.Ink, InkFx.ShadowViolet, 0.75f);

        /// <summary>Tinta con un toque violeta al azar (0..<paramref name="most"/>), para que no todo sea igual.</summary>
        private static Color InkTint(float most, float alpha)
        {
            Color color = Color.Lerp(InkFx.Ink, SoulViolet, UnityEngine.Random.Range(0f, most));
            color.a = alpha;
            return color;
        }

        private struct Orb
        {
            public uint Id;
            /// <summary>El muerto: mientras no sale volando, el alma sigue a su cuerpo (si lo empujan, va con él).</summary>
            public Entity Agent;
            public Vector3 Origin;
            public float Age;
            public float Delay;
            public float FlightTime;
            public float Height;
            public float Lift;
            /// <summary>Cuánto más gorda o fina es que las demás, y hacia qué lado se comba su camino (-1..1).</summary>
            public float Scale;
            public float Bend;
            public double Value;
            public bool Arrived;
            /// <summary>Ya ha dejado el cuerpo (el muerto se ha quedado quieto): empieza a brotar.</summary>
            public bool Released;
            /// <summary>Segundos esperando a que el cuerpo se pare, y los que lleva ya quieto.</summary>
            public float Waited;
            public float StillTime;
            /// <summary>Segundos desde la última vez que miró a su cuerpo (ver <see cref="WaitCheckFrames"/>).</summary>
            public float Unchecked;
            /// <summary>Bocanada que soltará al salir (menos si mueren muchos a la vez).</summary>
            public float SplashShare;
            /// <summary>Dónde estaba el frame anterior y lo recorrido desde la última voluta.</summary>
            public Vector3 Last;
            public float Travel;
            public bool HasLast;
            /// <summary>Ya ha soltado el remolino del trago al entrar en la vista.</summary>
            public bool Gulped;
        }

        [Header("Vuelo")]
        [Tooltip("Almas volando como máximo a la vez; el resto se suma directamente.")]
        [SerializeField, Min(1)] private int maxInFlight = 150;

        [Tooltip("Almas nuevas como máximo por frame.")]
        [SerializeField, Min(1)] private int maxSpawnsPerFrame = 40;

        [Tooltip("Más lejos de esto (m), el alma se suma directamente.")]
        [SerializeField, Min(5f)] private float maxDistance = 60f;

        [Tooltip("Segundos que la esencia tarda en arrancarse del cuerpo antes de salir volando.")]
        [SerializeField, Min(0.05f)] private float riseTime = 0.28f;

        [Tooltip("El alma no sale hasta que el cuerpo va más lento que esto (m/s): si lo empujan o sale despedido, espera a que caiga.")]
        [SerializeField, Min(0.01f)] private float settleSpeed = 0.6f;

        [Tooltip("Segundos que el cuerpo debe seguir quieto antes de que salga el alma.")]
        [SerializeField, Min(0f)] private float settleTime = 0.15f;

        [Tooltip("Espera máxima (s) a que el cuerpo se pare; pasado esto el alma sale igualmente.")]
        [SerializeField, Min(0.1f)] private float maxSettleWait = 3f;

        [Tooltip("Grosor (m) del hilo de humo; de lejos engorda un poco para que se siga viendo.")]
        [SerializeField, Min(0.005f)] private float threadWidth = 0.1f;

        [Tooltip("Segundos que tarda en disiparse la cola del hilo.")]
        [SerializeField, Min(0.05f)] private float threadTail = 0.6f;

        [Tooltip("Cuánto sube la estela en su arco (m); de lejos sube algo más para que se siga viendo.")]
        [SerializeField, Min(0f)] private float arc = 1.5f;

        [Tooltip("Metros por encima de los ojos desde los que cae la estela hacia la cadera.")]
        [SerializeField, Min(0f)] private float dropHeight = 0.5f;

        [Tooltip("Metros por delante de la cadera por los que cae (más = se ve más rato al bajar).")]
        [SerializeField, Min(0f)] private float dropForward = 0.45f;

        [Tooltip("Metros a un lado del centro por los que cae (más = más lejos del centro de la vista).")]
        [SerializeField, Min(0f)] private float dropSide = 0.4f;

        [Tooltip("Metros por debajo de los ojos a los que está la cadera, donde entran las almas.")]
        [SerializeField, Min(0.3f)] private float hipDrop = 0.8f;

        [Header("Gas")]
        [Tooltip("Metros de recorrido entre voluta y voluta (más = estela más rala). Se abre sola de lejos y con muchas almas a la vez.")]
        [SerializeField, Min(0.02f)] private float wispSpacing = 0.14f;

        [Tooltip("Tamaño (m) de cada voluta al soltarse; luego se hincha (ver gasGrowth).")]
        [SerializeField, Min(0.02f)] private float wispSize = 0.15f;

        [Tooltip("Cuánto crece una voluta a lo largo de su vida (veces su tamaño inicial).")]
        [SerializeField, Min(1f)] private float gasGrowth = 3f;

        [Tooltip("Segundos que tarda en disiparse una voluta.")]
        [SerializeField, Min(0.1f)] private float wispLife = 0.6f;

        [Tooltip("Opacidad máxima de cada voluta (se suman al solaparse).")]
        [SerializeField, Range(0.02f, 1f)] private float wispAlpha = 0.34f;

        [Tooltip("Fuerza del remolino (turbulencia) que deshilacha el gas.")]
        [SerializeField, Min(0f)] private float turbulence = 0.5f;

        [Tooltip("Cuánto de la velocidad del alma se lleva cada voluta al soltarse (0 = se queda donde nace).")]
        [SerializeField, Range(0f, 1f)] private float inheritVelocity = 0.1f;

        [Tooltip("Volutas por segundo que exhala el cuerpo mientras se le arranca el alma.")]
        [SerializeField, Min(0f)] private float riseWispsPerSecond = 10f;

        [Tooltip("Volutas de gas como máximo a la vez (todas las almas juntas).")]
        [SerializeField, Min(100)] private int maxGasParticles = 3500;

        [Header("Trago")]
        [Tooltip("Volutas del remolino cuando el alma entra en la Muerte (0 = sin remolino).")]
        [SerializeField, Min(0)] private int gulpWisps = 6;

        [Tooltip("Tamaño (m) de esas volutas.")]
        [SerializeField, Min(0.01f)] private float gulpSize = 0.07f;

        [Header("Bocanada al morir")]
        [Tooltip("Bocanadas grandes que suelta el cuerpo al salir el alma.")]
        [SerializeField, Min(0)] private int releasePuffs = 2;

        [Tooltip("Tamaño (m) de esas bocanadas.")]
        [SerializeField, Min(0.05f)] private float releaseSize = 0.42f;

        [Header("Llegada")]
        [SerializeField, Range(0f, 1f)] private float volume = 0.45f;

        [Tooltip("Volumen del alma al llegar, respecto al general (el desgarro al morir no cambia).")]
        [SerializeField, Range(0f, 1f)] private float arrivalVolume = 0.7f;

        [Tooltip("Segundos entre almas para que cuente como racha (el sonido sube).")]
        [SerializeField, Min(0.05f)] private float streakWindow = 0.8f;

        private NativeList<Orb> _orbs;
        private NativeHashMap<uint, int> _orbIndexById;
        private NativeArray<ParticleSystem.Particle> _particles;

        /// <summary>Lo que sueltan las almas en este fotograma (ver <see cref="FlyJob"/>).</summary>
        private NativeList<Puff> _puffs;
        private ParticleSystem _orbSystem;
        private ParticleSystem _gasSystem;
        private Material _gasMaterial;
        private Texture2D _gasTexture;
        private Material _threadMaterial;
        private Texture2D _threadTexture;
        private AudioSource _audio;
        private AudioClip[] _absorbClips;
        private AudioClip[] _ripClips;
        private int _lastRipClip;
        private uint _nextId = 1;
        private CrowdBloodEventSystem _events;
        private CrowdRagdollSystem _ragdolls;
        private FirstPersonPlayer _player;
        private SoulBank _bank;
        private double _lastBankSouls;
        private bool _spent;
        private double _shown;
        private int _streak;
        private int _maxStreak;
        private float _lastArrival = -10f;
        private float _lastNote = -10f;
        private float _lastRip = -10f;
        private float _lastMagicTouch = -10f;

        /// <summary>El desgarro de los que mueren por un arma que no es mágica: a la mitad, que ya suena el arma.</summary>
        private const float WeaponDeathVolume = 0.5f;

        /// <summary>Como el de la mano al tocar (<see cref="WeaponSounds.HandTouch"/>).</summary>
        private const float MagicTouchVolume = 0.42f;

        /// <summary>Absorciones que suenan a la vez como mucho, y segundos entre una y otra (y con la racha ya larga).</summary>
        private const int MaxVoices = 6;
        private const float NoteGap = 0.07f;
        private const float TopNoteGap = 0.12f;

        /// <summary>Lo que ocupa una voz: después, la cola ya casi no se oye. Seis a su paso caben de sobra, sin cortes.</summary>
        private const float VoiceTime = 0.2f;

        private readonly float[] _voiceEnds = new float[MaxVoices];
        private int _note; // Notas que ya han sonado en esta racha.

        public static SoulCollectFx Instance { get; private set; }

        /// <summary>Almas que aún vuelan hacia la Muerte (ya están en el banco, pero no en el HUD).</summary>
        public double Pending { get; private set; }

        /// <summary>Almas que debe enseñar el HUD: las del banco menos las que aún vuelan.</summary>
        public double ShownSouls => _shown;

        /// <summary>0..1: salto del contador al llegar almas (baja solo).</summary>
        public float Bump { get; private set; }

        /// <summary>Racha más larga de almas recogidas seguidas.</summary>
        public int MaxStreak => _maxStreak + 1;

        /// <summary>Restaura la racha más larga de una partida guardada.</summary>
        public void SetMaxStreak(int streak)
        {
            _maxStreak = Mathf.Max(0, streak - 1);
        }

        /// <summary>Otra partida: sin almas volando ni racha.</summary>
        public void ResetFx()
        {
            _orbs.Clear();
            _orbIndexById.Clear();
            Pending = 0;
            _streak = 0;
            _maxStreak = 0;
            _shown = _bank != null ? _bank.Souls : 0;
        }

        /// <summary>Almas que acaban de llegar (o que se suman directamente).</summary>
        public event Action<double> Collected;

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<SoulCollectFx>() == null)
            {
                new GameObject(nameof(SoulCollectFx)).AddComponent<SoulCollectFx>();
            }
        }

        private void Awake()
        {
            Instance = this;
            _gasTexture = CreateGasTexture(64);
            _gasMaterial = CreateMaterial("Gas de alma", _gasTexture, Color.white);
            _threadTexture = CreateThreadTexture(128, 32);
            _threadMaterial = CreateMaterial("Hilo de alma", _threadTexture, Color.white);
            _orbSystem = CreateOrbSystem();
            _gasSystem = CreateGasSystem();
            _orbs = new NativeList<Orb>(maxInFlight, Allocator.Persistent);
            _orbIndexById = new NativeHashMap<uint, int>(maxInFlight, Allocator.Persistent);
            _particles = new NativeArray<ParticleSystem.Particle>(maxInFlight * 2 + 16, Allocator.Persistent);
            _puffs = new NativeList<Puff>(64, Allocator.Persistent);
            CreateAudio();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (_bank != null)
            {
                _bank.SoulsChanged -= OnBankChanged;
            }

            _orbs.Dispose();
            _orbIndexById.Dispose();
            _particles.Dispose();
            _puffs.Dispose();
            Destroy(_gasMaterial);
            Destroy(_gasTexture);
            Destroy(_threadMaterial);
            Destroy(_threadTexture);
            if (_absorbClips != null)
            {
                foreach (AudioClip clip in _absorbClips)
                {
                    Destroy(clip);
                }
            }
        }

        private void OnBankChanged(double souls)
        {
            if (souls < _lastBankSouls)
            {
                _spent = true; // Una compra: el HUD baja enseguida.
            }

            _lastBankSouls = souls;
        }

        private void LateUpdate()
        {
            if (_bank == null && SoulBank.Instance != null)
            {
                _bank = SoulBank.Instance;
                _bank.SoulsChanged += OnBankChanged;
                _lastBankSouls = _bank.Souls;
                _shown = _bank.Souls;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            if (_events == null)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                _events = world != null && world.IsCreated ? world.GetExistingSystemManaged<CrowdBloodEventSystem>() : null;
                _ragdolls = world != null && world.IsCreated ? world.GetExistingSystemManaged<CrowdRagdollSystem>() : null;
            }

            if (_events != null)
            {
                ConsumeDeaths();
            }

            UpdateOrbs(Time.deltaTime);
            UpdateShownSouls();
            Bump = Mathf.MoveTowards(Bump, 0f, 5f * Time.deltaTime);
        }

        // ------------------------------------------------------------ Muertes → almas

        private void ConsumeDeaths()
        {
            NativeArray<CrowdBloodEvent> events = _events.GetEvents();
            if (events.Length == 0)
            {
                return;
            }

            double perDeath = _bank != null ? _bank.EffectiveSoulsPerDeath : 1;
            Camera camera = Camera.main;
            bool canFly = camera != null && _player != null && _player.IsFirstPerson && _player.isActiveAndEnabled;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            float maxDistanceSq = maxDistance * maxDistance;
            int spawned = 0;
            int spawnedNow = 0;
            double direct = 0;
            float nearest = float.MaxValue;
            float nearestStaff = float.MaxValue;
            float nearestMagic = float.MaxValue;

            for (int i = 0; i < events.Length; i++)
            {
                if (events[i].IsStain)
                {
                    continue;
                }

                // Antes de descartarlo por lejano: el báculo olvida así a sus muertos.
                bool staff = events[i].Magic && Lab.PlagueChain.KilledByStaff(events[i].Agent, events[i].Generation > 0);
                bool magic = events[i].Magic && !staff;
                Vector3 origin = events[i].Position;
                float distanceSq = (origin - eye).sqrMagnitude;
                if (!canFly || _orbs.Length >= maxInFlight || spawnedNow >= maxSpawnsPerFrame || distanceSq > maxDistanceSq)
                {
                    direct += perDeath;
                    continue;
                }

                SpawnOrb(events[i].Agent, origin, perDeath, spawned);
                if (magic)
                {
                    if (!CityLife.QuietDeath(origin))
                    {
                        nearestMagic = Mathf.Min(nearestMagic, distanceSq);
                    }
                }
                else if (staff)
                {
                    nearestStaff = Mathf.Min(nearestStaff, distanceSq);
                }
                else
                {
                    nearest = Mathf.Min(nearest, distanceSq);
                }

                spawned++;
                spawnedNow++;
            }

            // El báculo, primero: si coincide con un arma, manda el suyo.
            if (nearestStaff < float.MaxValue)
            {
                PlayRip(Mathf.Sqrt(nearestStaff), 1f);
            }

            if (nearest < float.MaxValue)
            {
                PlayRip(Mathf.Sqrt(nearest), WeaponDeathVolume);
            }

            if (nearestMagic < float.MaxValue)
            {
                PlayMagicTouch(Mathf.Sqrt(nearestMagic));
            }

            if (direct > 0)
            {
                Collected?.Invoke(direct);
            }
        }

        private void SpawnOrb(Entity agent, Vector3 origin, double value, int indexInBatch)
        {
            uint id = _nextId++;
            float random = Hash01(id);
            float distance = Camera.main != null ? Vector3.Distance(origin, Camera.main.transform.position) : 10f;
            var orb = new Orb
            {
                Id = id,
                Agent = agent,
                Origin = origin,
                // En una siega masiva salen escalonadas: un chorro, no un bloque.
                Delay = Mathf.Min(indexInBatch * 0.025f, 0.6f) + random * 0.06f,
                FlightTime = Mathf.Clamp(0.7f + distance * 0.022f, 0.75f, 1.5f),
                Height = 0.7f + 0.6f * Hash01(id * 7u + 3u),
                Lift = 0.2f + 0.2f * Hash01(id * 13u + 5u),
                Scale = 0.8f + 0.45f * Hash01(id * 17u + 11u),
                Bend = 2f * Hash01(id * 23u + 7u) - 1f,
                Value = value,
                SplashShare = indexInBatch < 8 ? 1f : 0.35f,
            };

            _orbIndexById[id] = _orbs.Length;
            _orbs.Add(orb);
            Pending += value;

            var emit = new ParticleSystem.EmitParams
            {
                position = origin,
                velocity = Vector3.zero,
                startSize = 0f,
                startLifetime = 30f,
                startColor = Color.clear, // La cabeza no se ve: solo el chorro (el rastro) y sus gotas.
                randomSeed = id,
                applyShapeToPosition = false,
            };
            _orbSystem.Emit(emit, 1);
        }

        /// <summary>Oculta dentro del cuerpo no se ve: mira dónde está y si ya se ha parado en uno de cada tantos frames.</summary>
        private const int WaitCheckFrames = 3;

        /// <summary>
        /// Mientras el muerto aún vuela o rueda (empujado, despedido), el alma se queda dentro, oculta, y le
        /// sigue. Sale cuando el cuerpo lleva un momento quieto: entonces se le arranca la vida (salpicadura).
        /// </summary>
        private void WaitForBody(ref Orb orb, float deltaTime)
        {
            orb.Unchecked += deltaTime;
            if (orb.Waited > 0f && (Time.frameCount + orb.Id) % WaitCheckFrames != 0)
            {
                orb.Age = 0f;
                return;
            }

            deltaTime = orb.Unchecked;
            orb.Unchecked = 0f;
            orb.Waited += deltaTime;
            Vector3 hips = default;
            float speed = 0f;
            bool found = _ragdolls != null && _ragdolls.TryGetBodyMotion(orb.Agent, out hips, out speed);
            if (found)
            {
                orb.Origin = hips + Vector3.up * 0.15f;
                orb.StillTime = speed < settleSpeed ? orb.StillTime + deltaTime : 0f;
            }

            // Sin ragdoll (muerte sin física, o el cuerpo ya no está) sale enseguida; dejamos un frame o
            // dos de margen por si el ragdoll aún no se ha creado.
            bool settled = found ? orb.StillTime >= settleTime : orb.Waited > 0.1f;
            if (!settled && orb.Waited < maxSettleWait)
            {
                orb.Age = 0f;
                return;
            }

            orb.Released = true;
            ReleaseBurst(orb.Origin, Mathf.CeilToInt(releasePuffs * orb.SplashShare));
        }

        private void UpdateOrbs(float deltaTime)
        {
            if (_orbs.Length == 0 && _orbSystem.particleCount == 0)
            {
                return;
            }

            // Con muchas almas a la vez (o el gas ya lleno) cada estela se hace más rala: el total no se dispara.
            float crowd = 1f + _orbs.Length / 30f;
            if (_gasSystem.particleCount > maxGasParticles * 0.8f)
            {
                crowd *= 2.5f;
            }

            for (int i = 0; i < _orbs.Length; i++)
            {
                FollowBody(ref _orbs.ElementAt(i), deltaTime);
            }

            var sight = new Sight(Camera.main, hipDrop);
            int count = _orbSystem.GetParticles(_particles);
            _puffs.Clear();
            new FlyJob
            {
                Particles = _particles,
                Count = count,
                Orbs = _orbs.AsArray(),
                IndexById = _orbIndexById,
                Puffs = _puffs,
                View = sight,
                Time = Time.time,
                DeltaTime = deltaTime,
                Frame = (uint)Time.frameCount,
                Crowd = crowd,
                RiseTime = riseTime,
                ThreadWidth = threadWidth,
                RiseWispsPerSecond = riseWispsPerSecond,
                Arc = arc,
                HipDrop = hipDrop,
                DropHeight = dropHeight,
                DropForward = dropForward,
                DropSide = dropSide,
                WispSpacing = wispSpacing,
                InheritVelocity = inheritVelocity,
            }.Run();
            _orbSystem.SetParticles(_particles, count);
            foreach (Puff puff in _puffs)
            {
                Release(puff, sight);
            }

            // Las que han llegado: efectos y fuera de la lista.
            for (int i = _orbs.Length - 1; i >= 0; i--)
            {
                if (_orbs[i].Arrived)
                {
                    Arrive(_orbs[i]);
                    RemoveOrb(i);
                }
            }
        }

        /// <summary>El alma y su cuerpo: espera a que se pare y, hasta que sale volando, brota de él por si aún se mueve un poco.</summary>
        private void FollowBody(ref Orb orb, float deltaTime)
        {
            if (!orb.Released)
            {
                WaitForBody(ref orb, deltaTime);
            }
            else
            {
                orb.Age += deltaTime;
            }

            if (orb.Released && orb.Age - orb.Delay < riseTime && _ragdolls != null && _ragdolls.TryGetBodyPosition(orb.Agent, out Vector3 hips))
            {
                Vector3 body = hips + Vector3.up * 0.15f;
                orb.Origin = Vector3.Lerp(orb.Origin, body, 1f - Mathf.Exp(-25f * deltaTime));
            }
        }

        /// <summary>Suelta lo que ha pedido un alma.</summary>
        private void Release(in Puff puff, in Sight sight)
        {
            switch (puff.Kind)
            {
                case PuffKind.Rise:
                    Vector3 rise = Vector3.up * UnityEngine.Random.Range(0.35f, 0.8f) + UnityEngine.Random.insideUnitSphere * 0.25f;
                    EmitWisp(puff.At + UnityEngine.Random.insideUnitSphere * 0.12f, rise, puff.Size, puff.Strength, sight.Eye, sight.Look);
                    break;
                case PuffKind.Wisp:
                    EmitWisp(puff.At, puff.Toward, puff.Size, puff.Strength, sight.Eye, sight.Look);
                    break;
                case PuffKind.Gulp:
                    Gulp(puff.At, puff.Toward, puff.Strength);
                    break;
            }
        }

        /// <summary>Lo que se pregunta a la cámara: una vez por fotograma, no por cada alma.</summary>
        private readonly struct Sight
        {
            public readonly bool Known;
            public readonly Vector3 Eye;
            public readonly Vector3 Look;

            /// <summary>El centro de la cadera de la Muerte, fuera de la vista mirando al frente.</summary>
            public readonly Vector3 Hip;
            public readonly Vector3 Ahead;
            public readonly Vector3 Right;

            public Sight(Camera camera, float hipDrop)
            {
                Known = camera != null;
                Transform view = Known ? camera.transform : null;
                Eye = Known ? view.position : Vector3.zero;
                Look = Known ? view.forward : Vector3.forward;
                Ahead = Vector3.ProjectOnPlane(Look, Vector3.up).normalized;
                Right = Vector3.Cross(Vector3.up, Ahead);
                Hip = Eye + Ahead * 0.45f + Vector3.down * hipDrop;
            }
        }

        private enum PuffKind : byte
        {
            /// <summary>El cuerpo exhala una voluta que sube.</summary>
            Rise,

            /// <summary>Una voluta de la estela.</summary>
            Wisp,

            /// <summary>El trago, al llegar (<see cref="SoulCollectFx.Gulp"/>).</summary>
            Gulp,
        }

        private struct Puff
        {
            public PuffKind Kind;
            public Vector3 At;

            /// <summary>La velocidad de la voluta, o hacia dónde va el trago.</summary>
            public Vector3 Toward;
            public float Size;
            public float Strength;
        }

        /// <summary>
        /// Mueve todas las almas (la partícula de cada una es la cabeza de su hilo) y apunta el humo que sueltan. En Burst:
        /// en plena matanza vuelan 150 a la vez.
        /// </summary>
        [BurstCompile]
        private struct FlyJob : IJob
        {
            public NativeArray<ParticleSystem.Particle> Particles;
            public int Count;
            public NativeArray<Orb> Orbs;
            [ReadOnly] public NativeHashMap<uint, int> IndexById;
            public NativeList<Puff> Puffs;
            public Sight View;
            public float Time;
            public float DeltaTime;
            public uint Frame;

            /// <summary>Veces que se abre la separación entre volutas.</summary>
            public float Crowd;
            public float RiseTime;
            public float ThreadWidth;
            public float RiseWispsPerSecond;
            public float Arc;
            public float HipDrop;
            public float DropHeight;
            public float DropForward;
            public float DropSide;
            public float WispSpacing;
            public float InheritVelocity;

            public void Execute()
            {
                for (int p = 0; p < Count; p++)
                {
                    ParticleSystem.Particle particle = Particles[p];
                    if (IndexById.TryGetValue(particle.randomSeed, out int index))
                    {
                        Orb orb = Orbs[index];
                        Fly(ref orb, ref particle);
                        Orbs[index] = orb;
                    }
                    else
                    {
                        particle.remainingLifetime = 0f; // Ya llegó: se apaga y su rastro se desvanece solo.
                    }

                    Particles[p] = particle;
                }
            }

            /// <summary>Grosor del hilo: engorda de lejos para que se vea, y se afina junto a la cámara para no tapar la vista.</summary>
            private float ThreadSize(float distance)
            {
                return (ThreadWidth + 0.016f * distance) * Mathf.Clamp(distance / 3f, 0.4f, 1f);
            }

            private void Fly(ref Orb orb, ref ParticleSystem.Particle particle)
            {
                Vector3 eye = View.Eye;
                float age = orb.Released ? orb.Age - orb.Delay : -1f;
                Vector3 position;
                float size = 0f; // Grosor del hilo (la partícula no se ve: solo su rastro).
                if (age < 0f)
                {
                    position = orb.Origin;
                }
                else if (age < RiseTime)
                {
                    // Se arranca del cuerpo: el vapor brota, se hincha y sube, como si tirara de él.
                    float k = Mathf.Clamp01(age / RiseTime);
                    float ease = 1f - (1f - k) * (1f - k);
                    float shake = 0.02f * (1f - k);
                    position = orb.Origin
                        + Vector3.up * (orb.Lift * ease)
                        + new Vector3(Mathf.Sin(Time * 61f + orb.Id), Mathf.Sin(Time * 47f + orb.Id * 3f), Mathf.Cos(Time * 53f + orb.Id)) * shake;
                    size = ThreadSize(Vector3.Distance(position, eye)) * k * orb.Scale;

                    // El cuerpo exhala volutas que suben (por tiempo: aún casi no se mueve).
                    if (Hash01(orb.Id * 31u + Frame) < RiseWispsPerSecond * orb.SplashShare * DeltaTime / Crowd)
                    {
                        Puffs.Add(new Puff { Kind = PuffKind.Rise, At = position, Size = 0.6f + 0.5f * k, Strength = 1f });
                    }
                }
                else
                {
                    // Sube alto en arco y cae casi en vertical, de arriba abajo, hasta la cadera de la Muerte:
                    // entra por un lado de la vista y se hunde por el borde de abajo. Arranca casi parada, como si le costara
                    // soltarse, y acelera hasta el final; tarda lo mismo que si fuera a paso igual.
                    float k = Mathf.Clamp01((age - RiseTime) / orb.FlightTime);
                    float u = k * (0.25f + k * (0.35f + 0.4f * k));
                    Vector3 start = orb.Origin + Vector3.up * orb.Lift;
                    Vector3 target = GetTarget(orb.Origin, out Vector3 drop);
                    float height = Arc * orb.Height * (1f + 0.02f * Vector3.Distance(orb.Origin, eye));
                    Vector3 control1 = start + Vector3.up * height + (drop - start) * 0.2f;
                    Vector3 control2 = drop + Vector3.up * (HipDrop + DropHeight + 0.35f * height);

                    // Cada una se comba un poco a su lado al subir; al caer, todas entran por el mismo sitio.
                    Vector3 flat = drop - start;
                    control1 += new Vector3(-flat.z, 0f, flat.x) * (orb.Bend * Mathf.Min(0.18f, 2f / (1f + flat.magnitude)));
                    position = Bezier(start, control1, control2, target, u);
                    float distance = Vector3.Distance(position, eye);
                    size = ThreadSize(distance) * orb.Scale;

                    // El trago: al entrar en la vista por abajo, un remolino de humo que se mete hacia la Muerte.
                    if (!orb.Gulped && u >= 0.73f)
                    {
                        orb.Gulped = true;
                        Puffs.Add(new Puff { Kind = PuffKind.Gulp, At = position, Toward = target, Strength = orb.SplashShare });
                    }

                    // El hilo humea: va soltando volutas finas por el camino, repartidas por distancia (a saltos grandes no se abren huecos).
                    if (orb.HasLast && DeltaTime > 0f)
                    {
                        Vector3 step = position - orb.Last;
                        float length = step.magnitude;
                        Vector3 velocity = step / DeltaTime;
                        float spacing = WispSpacing * (1f + 0.035f * distance) * Crowd;
                        // La cabeza es más densa y la cola, al acercarse a la cadera, se adelgaza.
                        float body = Mathf.Lerp(1.15f, 0.55f, u * u) * orb.Scale;
                        orb.Travel += length;
                        while (orb.Travel >= spacing && length > 0.0001f)
                        {
                            orb.Travel -= spacing;
                            Vector3 at = position - step * (orb.Travel / length);
                            Puffs.Add(new Puff { Kind = PuffKind.Wisp, At = at, Toward = velocity * InheritVelocity, Size = body, Strength = 1f - 0.5f * u });
                        }
                    }

                    if (k >= 1f)
                    {
                        orb.Arrived = true;
                    }
                }

                orb.Last = position;
                orb.HasLast = age >= RiseTime;

                particle.position = position;
                particle.startSize = size;
                particle.startColor = new Color32(0, 0, 0, 0);
                particle.velocity = Vector3.zero;
                particle.rotation = (Time * 90f + orb.Id * 37f) % 360f;
                if (orb.Arrived)
                {
                    particle.remainingLifetime = 0f;
                }
            }

            /// <summary>
            /// La cadera de la Muerte y la base de la columna por la que cae la estela desde arriba: un poco por delante y a un lado.
            /// </summary>
            private Vector3 GetTarget(Vector3 origin, out Vector3 drop)
            {
                if (!View.Known)
                {
                    drop = Vector3.zero;
                    return Vector3.zero;
                }

                // Cae siempre por delante, por el lado del que viene el alma (aunque venga de detrás, pasa por
                // encima y baja por delante): se ve caer sin cruzar el centro de la vista.
                float side = Vector3.Dot(origin - View.Eye, View.Right) >= 0f ? 1f : -1f;
                drop = View.Hip + View.Ahead * DropForward + View.Right * (side * DropSide);
                return View.Hip;
            }
        }

        private void RemoveOrb(int index)
        {
            int last = _orbs.Length - 1;
            _orbIndexById.Remove(_orbs[index].Id);
            if (index != last)
            {
                _orbs[index] = _orbs[last];
                _orbIndexById[_orbs[index].Id] = index;
            }

            _orbs.RemoveAt(last);
        }

        // ------------------------------------------------------------ Llegada

        private void Arrive(Orb orb)
        {
            Pending = Math.Max(0, Pending - orb.Value);
            Bump = 1f;
            PlayAbsorb();
            Collected?.Invoke(orb.Value);
        }

        private void PlayAbsorb()
        {
            float now = Time.time;
            _streak = now - _lastArrival <= streakWindow ? _streak + 1 : 0;
            _maxStreak = Mathf.Max(_maxStreak, _streak);
            _lastArrival = now;
            if (_streak == 0)
            {
                _note = 0;
            }

            // Con un chorro de almas no suena cada una: lo justo para que se oiga subir. La escala avanza con lo que suena, no
            // con las almas (en una matanza se la comería en un instante), y pasada la primera octava se espacia.
            // En tiempo real: a cámara lenta los sonidos duran lo mismo.
            float real = Time.unscaledTime;
            if (_absorbClips == null || real - _lastNote < (_note < _absorbClips.Length ? NoteGap : TopNoteGap))
            {
                return;
            }

            int voice = -1;
            int busy = 0;
            for (int i = 0; i < _voiceEnds.Length; i++)
            {
                if (_voiceEnds[i] > real)
                {
                    busy++;
                }
                else
                {
                    voice = i;
                }
            }

            if (voice < 0)
            {
                return; // Todas las voces ocupadas: esta alma llega callada.
            }

            // Escalera infinita: al acabar la octava vuelve al primer sonido, que se oye como el siguiente paso hacia arriba.
            int step = _note % _absorbClips.Length;
            float loudness = (_note == 0 ? 1f : _note < _absorbClips.Length ? 0.85f : 0.7f) * Mathf.Lerp(1f, 0.6f, (float)busy / _voiceEnds.Length);
            _lastNote = real;
            _voiceEnds[voice] = real + VoiceTime;
            _note++;
            _audio.PlayOneShot(_absorbClips[step], volume * arrivalVolume * loudness * UnityEngine.Random.Range(0.9f, 1f));
        }

        /// <summary>Muertos por la magia: el jadeo de la mano. En una matanza no suenan todos, y más bajos.</summary>
        private void PlayMagicTouch(float distance)
        {
            float now = Time.time;
            WeaponSounds sounds = WeaponSounds.Current;
            if (sounds == null || now - _lastMagicTouch < 0.1f || now - sounds.HandTouchTime < 0.15f)
            {
                return; // A los que acaba de tocar la mano ya les suena el suyo.
            }

            float crowded = now - _lastMagicTouch < 0.3f ? 0.65f : 1f;
            _lastMagicTouch = now;
            float loudness = Mathf.Clamp01(1f - distance / maxDistance);
            _audio.PlayOneShot(sounds.HandTouchClip(), MagicTouchVolume * crowded * loudness * loudness * UnityEngine.Random.Range(0.88f, 1.08f));
        }

        /// <param name="gain">1 con el báculo; con las armas que no son mágicas, <see cref="WeaponDeathVolume"/>.</param>
        private void PlayRip(float distance, float gain)
        {
            float now = Time.time;
            if (_ripClips == null || now - _lastRip < 0.07f)
            {
                return;
            }

            _lastRip = now;
            float loudness = Mathf.Clamp01(1f - distance / maxDistance);
            _audio.PlayOneShot(WeaponSounds.Another(_ripClips, ref _lastRipClip), volume * 0.5f * gain * loudness * loudness * UnityEngine.Random.Range(0.88f, 1.05f));
        }

        private void UpdateShownSouls()
        {
            if (_bank == null)
            {
                return;
            }

            // El HUD sube cuando llegan las almas, y baja enseguida si se gastan. Si el banco aún no ha
            // abonado un alma que ya vuela (pasa un frame), se espera en vez de bajar.
            double target = Math.Max(0, _bank.Souls - Pending);
            if (target > _shown || _spent)
            {
                _shown = target;
            }

            _spent = false;
        }

        // ------------------------------------------------------------ Partículas (gas)

        /// <summary>
        /// Al salir el alma el cuerpo suelta unas bocanadas grandes de vapor de tinta que se abren hacia arriba y
        /// hacia fuera, despacio, y se deshacen en remolinos.
        /// </summary>
        private void ReleaseBurst(Vector3 position, int puffs)
        {
            Camera camera = Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : position + Vector3.back * 10f;
            for (int i = 0; i < puffs; i++)
            {
                Vector3 direction = UnityEngine.Random.onUnitSphere;
                direction.y = Mathf.Abs(direction.y) * 0.6f + 0.35f;
                direction.Normalize();
                Vector3 at = position + Vector3.up * 0.2f + direction * 0.12f;
                float distance = Vector3.Distance(at, eye);
                EmitGas(at, direction * UnityEngine.Random.Range(0.45f, 1.1f),
                    releaseSize * UnityEngine.Random.Range(0.7f, 1.3f) * (1f + 0.02f * distance),
                    wispLife * UnityEngine.Random.Range(1.3f, 1.9f), wispAlpha * 0.85f, eye);
            }
        }

        /// <summary>
        /// El trago: cuando el alma cae por el borde de la vista, unas volutas pequeñas giran en remolino y se
        /// meten hacia la cadera, como si la Muerte la aspirara. Pequeñas y a un lado: no tapan nada.
        /// </summary>
        private void Gulp(Vector3 at, Vector3 target, float share)
        {
            Vector3 inward = target - at;
            float distance = inward.magnitude;
            inward = distance > 0.001f ? inward / distance : Vector3.down;
            Vector3 swirlAxis = Vector3.Cross(inward, Vector3.up);
            if (swirlAxis.sqrMagnitude < 0.001f)
            {
                swirlAxis = Vector3.right;
            }

            swirlAxis.Normalize();
            int count = Mathf.Max(2, Mathf.RoundToInt(gulpWisps * share));
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                // Repartidas en corona alrededor del hilo, girando hacia dentro mientras caen a la cadera.
                float angle = (i + UnityEngine.Random.value * 0.5f) / count * Mathf.PI * 2f;
                Vector3 ring = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, inward) * swirlAxis;
                emit.position = at + ring * 0.07f;
                emit.velocity = inward * UnityEngine.Random.Range(1.2f, 2f) + Vector3.Cross(inward, ring) * 0.8f - ring * 0.25f;
                emit.startSize = gulpSize * UnityEngine.Random.Range(0.7f, 1.2f);
                emit.startLifetime = UnityEngine.Random.Range(0.3f, 0.45f);
                Color tint = Color.Lerp(InkFx.Ink, SoulViolet, UnityEngine.Random.Range(0.5f, 1f));
                tint.a = Mathf.Clamp01(wispAlpha * 1.8f);
                emit.startColor = tint;
                emit.rotation = UnityEngine.Random.Range(0f, 360f);
                emit.angularVelocity = UnityEngine.Random.Range(180f, 320f) * (i % 2 == 0 ? 1f : -1f);
                _gasSystem.Emit(emit, 1);
            }
        }

        /// <summary>Una voluta de la estela: <paramref name="body"/> escala su tamaño y <paramref name="strength"/> su opacidad.</summary>
        private void EmitWisp(Vector3 at, Vector3 velocity, float body, float strength, Vector3 eye, Vector3 look)
        {
            float distance = Vector3.Distance(at, eye);

            // Lo que nacería pegado a la cara, delante de la vista, no se suelta (al final cae a la cadera, por debajo).
            if (distance < 1.1f && Vector3.Dot(at - eye, look) > 0.35f * distance)
            {
                return;
            }

            EmitGas(at, velocity + UnityEngine.Random.insideUnitSphere * 0.3f + Vector3.up * 0.1f,
                wispSize * body * UnityEngine.Random.Range(0.7f, 1.3f) * (1f + 0.025f * distance),
                wispLife * UnityEngine.Random.Range(0.75f, 1.25f), wispAlpha * strength, eye);
        }

        private void EmitGas(Vector3 at, Vector3 velocity, float size, float life, float alpha, Vector3 eye)
        {
            float near = Nearby(eye, at);
            var emit = new ParticleSystem.EmitParams
            {
                position = at,
                velocity = velocity,
                startSize = size * near,
                startLifetime = life,
                // Velo violeta, más o menos fuerte: el color sobre la vida lo lleva de casi negro (tinta) a este tono.
                startColor = InkTint(1f, alpha * near) * new Color(0.55f, 0.55f, 0.55f, 1f) + new Color(SoulViolet.r, SoulViolet.g, SoulViolet.b, 0f) * 0.45f,
                rotation = UnityEngine.Random.Range(0f, 360f),
                angularVelocity = UnityEngine.Random.Range(-80f, 80f), // Se arremolina.
                applyShapeToPosition = false,
            };
            _gasSystem.Emit(emit, 1);
        }

        /// <summary>El hilo de humo de las almas, para otras estelas de la Muerte.</summary>
        internal Material ThreadMaterial => _threadMaterial;

        /// <summary>Una voluta suelta del mismo gas, para otros efectos. Con el sistema muy lleno no sale: las almas mandan.</summary>
        internal void Wisp(Vector3 at, Vector3 velocity, float size, float life, float alpha)
        {
            if (_gasSystem.particleCount < maxGasParticles * 0.6f && Camera.main != null)
            {
                EmitGas(at, velocity, size, life, alpha, Camera.main.transform.position);
            }
        }

        /// <summary>0..1: lo que se encoge el gas cerca de la cámara, para no tapar la vista.</summary>
        private static float Nearby(Vector3 eye, Vector3 position)
        {
            return Mathf.Clamp((Vector3.Distance(position, eye) - 0.6f) / 2f, 0.2f, 1f);
        }

        /// <summary>Las cabezas de las almas: invisibles, solo llevan la posición (el gas sale de ellas).</summary>
        private ParticleSystem CreateOrbSystem()
        {
            var orbObject = new GameObject("Almas");
            orbObject.transform.SetParent(transform, false);
            var system = orbObject.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxInFlight * 2 + 16;
            main.startLifetime = 30f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;

            // El hilo, como antes (negro en la cabeza que se vuelve violeta hacia la cola), pero de humo: bordes
            // difuminados, hebras con ruido, la cola se hincha un poco y se aclara al deshacerse.
            // La vida del rastro va en fracción de la de la partícula.
            ParticleSystem.TrailModule trails = system.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.ratio = 1f;
            trails.lifetime = threadTail / 30f;
            trails.minVertexDistance = 0.03f;
            trails.worldSpace = true;
            trails.dieWithParticles = false;
            trails.sizeAffectsWidth = true;
            trails.inheritParticleColor = false;
            trails.textureMode = ParticleSystemTrailTextureMode.Stretch;
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.6f), new Keyframe(0.2f, 1f), new Keyframe(0.65f, 1.35f), new Keyframe(1f, 0.9f)));
            var trailGradient = new Gradient();
            trailGradient.SetKeys(
                new[] { new GradientColorKey(InkFx.Ink, 0f), new GradientColorKey(Color.Lerp(InkFx.Ink, SoulViolet, 0.5f), 0.3f), new GradientColorKey(SoulViolet, 0.75f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.92f, 0.35f), new GradientAlphaKey(0.6f, 0.7f), new GradientAlphaKey(0f, 1f) });
            trails.colorOverTrail = trailGradient;

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _gasMaterial;
            renderer.trailMaterial = _threadMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortingFudge = -10f;
            system.Play();
            return system;
        }

        /// <summary>
        /// El gas de todas las almas: volutas suaves que nacen pequeñas y oscuras, se hinchan, frenan (arrastre), se
        /// arremolinan con turbulencia y se disipan hacia el violeta. Sin luces ni sombras.
        /// </summary>
        private ParticleSystem CreateGasSystem()
        {
            var gasObject = new GameObject("Gas de alma");
            gasObject.transform.SetParent(transform, false);
            var system = gasObject.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxGasParticles;
            main.gravityModifier = -0.025f; // Sube un poco al disiparse, como el vapor.
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;

            // Casi negro al nacer (tinta) y velo violeta al apagarse; entra suave y se va despacio.
            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(0.18f, 0.18f, 0.18f), 0f), new GradientColorKey(new Color(0.55f, 0.55f, 0.55f), 0.4f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.7f, 0.45f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = gradient;

            // Se hincha deprisa al principio y luego se abre despacio.
            float grow = 1f / gasGrowth;
            float slope = 2.2f * (1f - grow);
            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(gasGrowth,
                new AnimationCurve(new Keyframe(0f, grow, slope, slope), new Keyframe(1f, 1f, 0f, 0f)));

            // Arrastre: lo que hereda del alma se frena pronto y el gas se queda flotando.
            ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 100f;
            drag.dampen = 0f;
            drag.drag = 2.2f;
            drag.multiplyDragByParticleSize = false;
            drag.multiplyDragByParticleVelocity = false;

            // Turbulencia: lo que deshilacha y retuerce las volutas.
            ParticleSystem.NoiseModule noise = system.noise;
            noise.enabled = true;
            noise.strength = turbulence;
            noise.frequency = 0.9f;
            noise.scrollSpeed = 0.5f;
            noise.octaveCount = 2;
            noise.damping = true;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            // Cuatro formas de jirón (2 × 2), una al azar por voluta.
            ParticleSystem.TextureSheetAnimationModule sheet = system.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 2;
            sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.999f);
            sheet.cycleCount = 1;

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _gasMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.maxParticleSize = 0.3f; // Ninguna voluta ocupa más de un 30 % de la pantalla.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            system.Play();
            return system;
        }

        /// <summary>
        /// Material con mezcla alfa (lo negro oscurece, nada brilla) que además se apaga al acercarse a la cámara,
        /// para que el gas nunca tape la vista: de 0,8 m a 0,3 m (el hilo entra por abajo y debe verse llegar).
        /// Todo eso va en el material de Resources, que mete su shader en el juego compilado; buscándolo por su
        /// nombre, solo estaba en el editor.
        /// </summary>
        private static Material CreateMaterial(string name, Texture2D texture, Color baseColor)
        {
            var material = new Material(Resources.Load<Material>("Souls/SoulParticles")) { name = name };
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", baseColor);
            return material;
        }

        /// <summary>
        /// Cuatro jirones de gas (2 × 2): una mancha muy suave torcida con ruido para que salgan hebras y huecos en
        /// vez de un círculo. Solo alfa (el color va en la partícula).
        /// </summary>
        private static Texture2D CreateGasTexture(int tile)
        {
            int size = tile * 2;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Gas de alma", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int t = 0; t < 4; t++)
            {
                int ox = (t % 2) * tile;
                int oy = (t / 2) * tile;
                float seed = 17.3f * t + 3.1f;
                for (int y = 0; y < tile; y++)
                {
                    for (int x = 0; x < tile; x++)
                    {
                        float u = (x + 0.5f) / tile * 2f - 1f;
                        float v = (y + 0.5f) / tile * 2f - 1f;

                        // El ruido tuerce las coordenadas: jirones y no un disco.
                        float wu = u + 0.6f * (Fbm(u * 1.5f + seed, v * 1.5f + seed * 0.7f) - 0.5f);
                        float wv = v + 0.6f * (Fbm(u * 1.5f + seed * 1.9f + 5.2f, v * 1.5f + seed) - 0.5f);
                        float r2 = wu * wu + wv * wv;
                        float falloff = Mathf.Exp(-r2 * 3.4f);
                        float detail = Fbm(wu * 3.3f + seed * 2.3f, wv * 3.3f - seed);
                        float alpha = Mathf.Clamp01(falloff * (0.2f + 1.15f * detail) - 0.07f);
                        float border = Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) * 6f);
                        alpha *= border;
                        pixels[(oy + y) * size + ox + x] = new Color32(255, 255, 255, (byte)(255f * alpha));
                    }
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>
        /// Textura del hilo de humo: a lo largo (u) se repite sin costura; de lado (v) es una franja con los bordes
        /// muy difuminados cuyo ancho ondula con el ruido, con hebras más densas y huecos dentro. Solo alfa.
        /// </summary>
        private static Texture2D CreateThreadTexture(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = "Hilo de alma",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height * 2f - 1f;
                for (int x = 0; x < width; x++)
                {
                    // El ruido se muestrea en un círculo para que u se repita sin costura.
                    float angle = (x + 0.5f) / width * Mathf.PI * 2f;
                    float cx = Mathf.Cos(angle) * 1.6f;
                    float cy = Mathf.Sin(angle) * 1.6f;
                    float wobble = Fbm(cx + 3.7f, cy + 9.1f) - 0.5f;
                    float halfWidth = 0.55f + 0.35f * (Fbm(cx * 0.7f + 21f, cy * 0.7f + 4f) - 0.3f);
                    float across = (v - wobble * 0.6f) / Mathf.Max(0.2f, halfWidth);
                    float core = Mathf.Exp(-across * across * 2.2f);
                    float strands = Fbm(cx * 2.2f + v * 2.5f + 40f, cy * 2.2f - v * 1.5f + 13f);
                    float alpha = Mathf.Clamp01(core * (0.6f + 0.95f * strands) - 0.04f);
                    alpha *= Mathf.Clamp01((1f - Mathf.Abs(v)) * 5f);
                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)(255f * alpha));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>Ruido de Perlin en tres octavas, más o menos de 0 a 1.</summary>
        private static float Fbm(float x, float y)
        {
            return 0.5f * Mathf.PerlinNoise(x, y)
                + 0.3f * Mathf.PerlinNoise(x * 2.03f + 11.7f, y * 2.03f + 7.1f)
                + 0.2f * Mathf.PerlinNoise(x * 4.1f + 23.3f, y * 4.1f + 5.9f);
        }

        // ------------------------------------------------------------ Sonido

        /// <summary>
        /// Sonidos del alma:
        ///  - «arrancar»: al morir, un golpe mullido y el aliento que se escapa (grabado en Resources, varios para no repetirse),
        ///  - «absorber»: una aspiración sin nota ninguna; con la racha es ella misma la que suena cada vez más aguda, sin fin
        ///    (<see cref="AbsorbSamples"/>).
        /// </summary>
        private void CreateAudio()
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            _audio.priority = 64;

            const int sampleRate = 44100;
            var random = new System.Random(1234);

            // Desgarro: el golpe mullido y el aliento que se escapa (Tools/Sonido/toque.js).
            _ripClips = WeaponSounds.RecordedSet("Arsenal/Touch/SoulTouch", 5, RipClip);

            // Absorción.
            const int steps = 8; // Una octava entera: tras el último, el primero suena otra vez un paso más arriba.
            var hiss = new float[Mathf.CeilToInt(sampleRate * 0.25f)]; // El mismo soplido en todos: solo cambia lo agudo que es.
            for (int i = 0; i < hiss.Length; i++)
            {
                hiss[i] = (float)(random.NextDouble() * 2.0 - 1.0);
            }

            _absorbClips = new AudioClip[steps];
            for (int n = 0; n < steps; n++)
            {
                float[] absorb = AbsorbSamples(hiss, (float)n / steps, sampleRate);
                _absorbClips[n] = AudioClip.Create($"Absorber alma {n}", absorb.Length, 1, sampleRate, false);
                _absorbClips[n].SetData(absorb, 0);
            }
        }

        /// <summary>El desgarro sintético, por si faltan los archivos: ruido grave que se corta.</summary>
        private static AudioClip RipClip()
        {
            const int sampleRate = 44100;
            var random = new System.Random(1234);
            int length = Mathf.CeilToInt(sampleRate * 0.35f);
            var samples = new float[length];
            float low = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / sampleRate;
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                low += (noise - low) * 0.08f; // Ruido grave.
                float envelope = Mathf.Clamp01(t / 0.006f) * Mathf.Exp(-t * 11f);
                float crack = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(95f, 45f, t / 0.35f) * t) * Mathf.Exp(-t * 16f);
                samples[i] = 0.9f * (low * 2.2f * envelope + 0.55f * crack);
            }

            AudioClip clip = AudioClip.Create("Arrancar alma", length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// La aspiración, <paramref name="octave"/> octavas (0 a 1) más aguda y con el mismo ritmo. En la segunda mitad de la
        /// octava entra por debajo la misma aspiración una octava más grave, hasta quedarse sola: así el paso siguiente al
        /// último es otra vez el primero y no se nota la vuelta.
        /// </summary>
        private static float[] AbsorbSamples(float[] noise, float octave, int sampleRate)
        {
            var samples = new float[noise.Length];
            float pitch = Mathf.Pow(2f, octave);
            float high = Mathf.Clamp01((1f - octave) * 2f);
            AddInhale(samples, noise, pitch, high, sampleRate);
            AddInhale(samples, noise, pitch * 0.5f, 1f - high, sampleRate);

            // Más aguda sería también más fuerte: todas con la fuerza de la primera.
            var first = new float[noise.Length];
            AddInhale(first, noise, 1f, 1f, sampleRate);
            float energy = 0f;
            float target = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                energy += samples[i] * samples[i];
                target += first[i] * first[i];
            }

            float gain = Mathf.Sqrt(target / energy);
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= gain;
            }

            return samples;
        }

        /// <summary>Aspiración: el ruido crece y se corta de golpe al tragar, con un silbido grave que sube por dentro.</summary>
        private static void AddInhale(float[] samples, float[] noise, float pitch, float gain, int sampleRate)
        {
            const float swell = 0.09f; // El golpe llega justo después: casi a la vez que el alma.
            float cutoff = Mathf.Clamp01(1300f * pitch * 2f * Mathf.PI / sampleRate);
            float filtered = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / sampleRate;
                filtered += (noise[i] - filtered) * cutoff;
                float inhale = t < swell ? Mathf.Pow(t / swell, 2.5f) : Mathf.Exp(-(t - swell) * 40f);
                float sweep = Mathf.Sin(2f * Mathf.PI * pitch * Mathf.Lerp(160f, 420f, Mathf.Clamp01(t / swell)) * t) * (t < swell ? t / swell : 0f);
                samples[i] += gain * 0.5f * (filtered * 1.9f * inhale + 0.15f * sweep);
            }
        }

        // ------------------------------------------------------------ Utilidades

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        private static float Hash01(uint value)
        {
            value ^= value >> 16;
            value *= 0x7feb352d;
            value ^= value >> 15;
            value *= 0x846ca68b;
            value ^= value >> 16;
            return (value & 0xFFFFFF) / 16777216f;
        }
    }
}
