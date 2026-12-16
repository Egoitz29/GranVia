using System;
using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Recoger el alma (T13b). Al morir alguien se le arranca la vida: una salpicadura negra, como
    /// tinta, y un soplo de humo oscuro. De ahí sale un chorro de tinta negra que serpentea, goteando,
    /// hasta la mano de la Muerte, que se lo traga. Solo negro: sin luces ni colores. Al llegar:
    ///  - la tinta se mete en la mano (implosión),
    ///  - suena una absorción grave que sube de tono si llegan seguidas (racha),
    ///  - los bordes de la pantalla se oscurecen un instante,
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
        private struct Orb
        {
            public uint Id;
            public Vector3 Origin;
            public float Age;
            public float Delay;
            public float FlightTime;
            public float Side;
            public float Lift;
            public double Value;
            public bool Arrived;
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

        [SerializeField, Min(0.05f)] private float orbSize = 0.38f;

        [Tooltip("Cuánto serpentea la esencia al volar (m).")]
        [SerializeField, Min(0f)] private float wiggle = 0.3f;

        [Tooltip("Gotas negras que va soltando el chorro al volar (por segundo).")]
        [SerializeField, Min(0f)] private float dripsPerSecond = 22f;

        [Header("Salpicadura")]
        [SerializeField, Min(0)] private int splashDrops = 16;
        [SerializeField, Min(0)] private int splashPuffs = 3;

        [Header("Llegada")]
        [SerializeField, Range(0f, 1f)] private float pulseStrength = 0.35f;
        [SerializeField, Range(0f, 1f)] private float volume = 0.45f;

        [Tooltip("Segundos entre almas para que cuente como racha (el sonido sube).")]
        [SerializeField, Min(0.05f)] private float streakWindow = 0.8f;

        private readonly List<Orb> _orbs = new List<Orb>();
        private readonly Dictionary<uint, int> _orbIndexById = new Dictionary<uint, int>();
        private ParticleSystem.Particle[] _particles;
        private ParticleSystem _orbSystem;
        private ParticleSystem _inkSystem;
        private ParticleSystem _smokeSystem;
        private Material _inkMaterial;
        private Texture2D _inkTexture;
        private Texture2D _edgeTexture;
        private AudioSource _audio;
        private AudioClip[] _absorbClips;
        private AudioClip _ripClip;
        private uint _nextId = 1;
        private CrowdBloodEventSystem _events;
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
        private float _pulse;

        public static SoulCollectFx Instance { get; private set; }

        /// <summary>Almas que aún vuelan hacia la mano (ya están en el banco, pero no en el HUD).</summary>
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<SoulCollectFx>() == null)
            {
                new GameObject(nameof(SoulCollectFx)).AddComponent<SoulCollectFx>();
            }
        }

        private void Awake()
        {
            Instance = this;
            CreateTextures();
            _inkMaterial = CreateMaterial("Tinta de alma", _inkTexture, Color.white);
            _orbSystem = CreateOrbSystem();
            _inkSystem = CreateInkSystem();
            _smokeSystem = CreateSmokeSystem();
            _particles = new ParticleSystem.Particle[maxInFlight * 2 + 16];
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

            Destroy(_inkMaterial);
            Destroy(_inkTexture);
            Destroy(_edgeTexture);
            Destroy(_ripClip);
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
            }

            if (_events != null)
            {
                ConsumeDeaths();
            }

            UpdateOrbs(Time.deltaTime);
            UpdateShownSouls();
            Bump = Mathf.MoveTowards(Bump, 0f, 5f * Time.deltaTime);
            _pulse = Mathf.MoveTowards(_pulse, 0f, 2.5f * Time.deltaTime);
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

            for (int i = 0; i < events.Length; i++)
            {
                if (events[i].IsStain)
                {
                    continue;
                }

                Vector3 origin = events[i].Position;
                float distanceSq = (origin - eye).sqrMagnitude;
                if (!canFly || _orbs.Count >= maxInFlight || spawnedNow >= maxSpawnsPerFrame || distanceSq > maxDistanceSq)
                {
                    direct += perDeath;
                    continue;
                }

                SpawnOrb(origin, perDeath, spawned);
                nearest = Mathf.Min(nearest, distanceSq);
                spawned++;
                spawnedNow++;
            }

            if (spawned > 0)
            {
                PlayRip(Mathf.Sqrt(nearest));
            }

            if (direct > 0)
            {
                Collected?.Invoke(direct);
            }
        }

        private void SpawnOrb(Vector3 origin, double value, int indexInBatch)
        {
            uint id = _nextId++;
            float random = Hash01(id);
            float distance = Camera.main != null ? Vector3.Distance(origin, Camera.main.transform.position) : 10f;
            var orb = new Orb
            {
                Id = id,
                Origin = origin,
                // En una siega masiva salen escalonadas: un chorro, no un bloque.
                Delay = Mathf.Min(indexInBatch * 0.025f, 0.6f) + random * 0.06f,
                FlightTime = Mathf.Clamp(0.4f + distance * 0.022f, 0.45f, 1.3f),
                Side = Hash01(id * 7u + 3u) * 2f - 1f,
                Lift = 0.35f + 0.25f * Hash01(id * 13u + 5u),
                Value = value,
            };

            _orbIndexById[id] = _orbs.Count;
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

            // Se le arranca la vida: salpicadura negra y soplo de humo. Menos si mueren muchos a la vez.
            float share = indexInBatch < 8 ? 1f : 0.35f;
            Splash(origin, Mathf.CeilToInt(splashDrops * share), Mathf.CeilToInt(splashPuffs * share));
        }

        private void UpdateOrbs(float deltaTime)
        {
            if (_orbs.Count == 0 && _orbSystem.particleCount == 0)
            {
                return;
            }

            Camera camera = Camera.main;
            Vector3 target = GetTarget(camera);
            Vector3 cameraUp = camera != null ? camera.transform.up : Vector3.up;
            Vector3 cameraRight = camera != null ? camera.transform.right : Vector3.right;
            float time = Time.time;

            int count = _orbSystem.GetParticles(_particles);
            for (int p = 0; p < count; p++)
            {
                ref ParticleSystem.Particle particle = ref _particles[p];
                if (!_orbIndexById.TryGetValue(particle.randomSeed, out int index))
                {
                    particle.remainingLifetime = 0f; // Ya llegó: se apaga y su rastro se desvanece solo.
                    continue;
                }

                Orb orb = _orbs[index];
                orb.Age += deltaTime;
                float age = orb.Age - orb.Delay;

                Vector3 position;
                float size;
                if (age < 0f)
                {
                    position = orb.Origin;
                    size = 0f;
                }
                else if (age < riseTime)
                {
                    // Se arranca del cuerpo: brota de golpe, tiembla y se hincha, como si tirara de ella.
                    float k = Mathf.Clamp01(age / riseTime);
                    float ease = 1f - (1f - k) * (1f - k);
                    float shake = 0.05f * (1f - k);
                    position = orb.Origin
                        + Vector3.up * (orb.Lift * ease)
                        + new Vector3(Mathf.Sin(time * 61f + orb.Id), Mathf.Sin(time * 47f + orb.Id * 3f), Mathf.Cos(time * 53f + orb.Id)) * shake;
                    size = orbSize * Mathf.Clamp01(k * 4f) * (1f + 0.35f * Mathf.Sin(k * Mathf.PI));
                }
                else
                {
                    // Serpentea hacia la mano, cada vez más deprisa: la mano la aspira.
                    float k = Mathf.Clamp01((age - riseTime) / orb.FlightTime);
                    float u = k * k * (1.7f - 0.7f * k);
                    Vector3 start = orb.Origin + Vector3.up * orb.Lift;
                    float distance = Vector3.Distance(start, target);
                    Vector3 control1 = start + Vector3.up * (0.6f + distance * 0.08f) + cameraRight * (orb.Side * distance * 0.12f);
                    Vector3 control2 = target + cameraUp * (0.25f + distance * 0.04f) + cameraRight * (orb.Side * 0.5f);
                    position = Bezier(start, control1, control2, target, u);

                    float envelope = Mathf.Sin(u * Mathf.PI) * (wiggle + distance * 0.01f);
                    float phase = u * 14f + orb.Side * 5f;
                    position += (cameraRight * Mathf.Sin(phase) + cameraUp * Mathf.Cos(phase * 0.7f) * 0.6f) * envelope;
                    size = orbSize * Mathf.Lerp(1f, 0.25f, u * u);

                    if (k >= 1f)
                    {
                        orb.Arrived = true;
                    }
                }

                // Late como algo vivo.
                size *= 1f + 0.15f * Mathf.Sin(time * 19f + orb.Id);

                particle.position = position;
                particle.startSize = size;
                particle.startColor = Color.clear;

                // Va goteando tinta negra mientras vuela.
                if (age > 0f && size > 0.01f && Hash01(orb.Id * 31u + (uint)Time.frameCount) < dripsPerSecond * deltaTime)
                {
                    Drip(position, size);
                }
                particle.velocity = Vector3.zero;
                particle.rotation = (time * 90f + orb.Id * 37f) % 360f;
                _orbs[index] = orb;

                if (orb.Arrived)
                {
                    particle.remainingLifetime = 0f;
                }
            }

            _orbSystem.SetParticles(_particles, count);

            // Las que han llegado: efectos y fuera de la lista.
            for (int i = _orbs.Count - 1; i >= 0; i--)
            {
                if (_orbs[i].Arrived)
                {
                    Arrive(_orbs[i], target);
                    RemoveOrb(i);
                }
            }
        }

        private void RemoveOrb(int index)
        {
            int last = _orbs.Count - 1;
            _orbIndexById.Remove(_orbs[index].Id);
            if (index != last)
            {
                _orbs[index] = _orbs[last];
                _orbIndexById[_orbs[index].Id] = index;
            }

            _orbs.RemoveAt(last);
        }

        private Vector3 GetTarget(Camera camera)
        {
            DeathArmView arm = DeathArmView.Instance;
            if (arm != null && arm.IsVisible)
            {
                return arm.HandPosition;
            }

            return camera != null
                ? camera.transform.TransformPoint(new Vector3(0.12f, -0.15f, 0.6f))
                : Vector3.zero;
        }

        // ------------------------------------------------------------ Llegada

        private void Arrive(Orb orb, Vector3 target)
        {
            Pending = Math.Max(0, Pending - orb.Value);
            Implode(target, 9);
            _pulse = Mathf.Min(_pulse + 0.45f, 1f);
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

            // Con un chorro de almas no suena cada una: lo justo para que se oiga subir.
            if (_absorbClips == null || now - _lastNote < 0.05f)
            {
                return;
            }

            _lastNote = now;
            int step = Mathf.Min(_streak, _absorbClips.Length - 1);
            _audio.PlayOneShot(_absorbClips[step], volume * (step == 0 ? 1f : 0.85f));
        }

        private void PlayRip(float distance)
        {
            float now = Time.time;
            if (_ripClip == null || now - _lastRip < 0.07f)
            {
                return;
            }

            _lastRip = now;
            float loudness = Mathf.Clamp01(1f - distance / maxDistance);
            _audio.PlayOneShot(_ripClip, volume * 0.55f * loudness * loudness);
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

        // ------------------------------------------------------------ Bordes que se oscurecen

        private void OnGUI()
        {
            if (_pulse <= 0.001f || pulseStrength <= 0f || _player == null || !_player.IsFirstPerson || GameInput.MenuOpen)
            {
                return;
            }

            Color previous = GUI.color;
            Color tint = Color.black;
            tint.a = _pulse * pulseStrength;
            GUI.color = tint;
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _edgeTexture, ScaleMode.StretchToFill);
            GUI.color = previous;
        }

        // ------------------------------------------------------------ Partículas

        /// <summary>Gotas negras que saltan del cuerpo y caen, y humo oscuro que se abre.</summary>
        private void Splash(Vector3 position, int drops, int puffs)
        {
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < drops; i++)
            {
                Vector3 direction = UnityEngine.Random.onUnitSphere;
                direction.y = Mathf.Abs(direction.y) * 0.8f + 0.25f;
                emit.position = position + direction * 0.08f;
                emit.velocity = direction.normalized * UnityEngine.Random.Range(1.6f, 4.2f);
                emit.startSize = UnityEngine.Random.Range(0.05f, 0.15f);
                emit.startLifetime = UnityEngine.Random.Range(0.45f, 0.8f);
                emit.startColor = new Color(0f, 0f, 0f, 0.95f);
                emit.rotation = UnityEngine.Random.Range(0f, 360f);
                _inkSystem.Emit(emit, 1);
            }

            var puff = new ParticleSystem.EmitParams();
            for (int i = 0; i < puffs; i++)
            {
                Vector3 drift = UnityEngine.Random.insideUnitSphere * 0.5f;
                drift.y = Mathf.Abs(drift.y) + 0.3f;
                puff.position = position + drift * 0.2f;
                puff.velocity = drift;
                puff.startSize = UnityEngine.Random.Range(0.45f, 0.8f);
                puff.startLifetime = UnityEngine.Random.Range(0.8f, 1.2f);
                puff.startColor = new Color(0f, 0f, 0f, 0.65f);
                puff.rotation = UnityEngine.Random.Range(0f, 360f);
                _smokeSystem.Emit(puff, 1);
            }
        }

        /// <summary>Una gota que se desprende del chorro en vuelo y cae.</summary>
        private void Drip(Vector3 position, float size)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = position + UnityEngine.Random.insideUnitSphere * (size * 0.3f),
                velocity = UnityEngine.Random.insideUnitSphere * 0.6f,
                startSize = size * UnityEngine.Random.Range(0.15f, 0.3f),
                startLifetime = UnityEngine.Random.Range(0.35f, 0.6f),
                startColor = new Color(0f, 0f, 0f, 0.9f),
                rotation = UnityEngine.Random.Range(0f, 360f),
            };
            _inkSystem.Emit(emit, 1);
        }

        /// <summary>La tinta se mete en la mano: gotas que convergen hacia ella.</summary>
        private void Implode(Vector3 target, int count)
        {
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 offset = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(0.18f, 0.32f);
                float lifetime = UnityEngine.Random.Range(0.12f, 0.2f);
                emit.position = target + offset;
                emit.velocity = -offset / lifetime;
                emit.startSize = UnityEngine.Random.Range(0.025f, 0.05f);
                emit.startLifetime = lifetime;
                emit.startColor = new Color(0f, 0f, 0f, 0.9f);
                _inkSystem.Emit(emit, 1);
            }
        }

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

            // Rastro de humo negro: dura ~0,45 s (la vida del rastro va en fracción de la de la partícula).
            ParticleSystem.TrailModule trails = system.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.ratio = 1f;
            trails.lifetime = 0.55f / 30f;
            trails.minVertexDistance = 0.04f;
            trails.worldSpace = true;
            trails.dieWithParticles = false;
            trails.sizeAffectsWidth = true;
            trails.inheritParticleColor = false;
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(0.8f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var trailGradient = new Gradient();
            trailGradient.SetKeys(
                new[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.black, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            trails.colorOverTrail = trailGradient;

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _inkMaterial;
            renderer.trailMaterial = _inkMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortingFudge = -10f;
            system.Play();
            return system;
        }

        private ParticleSystem CreateInkSystem()
        {
            var inkObject = new GameObject("Salpicadura de alma");
            inkObject.transform.SetParent(transform, false);
            var system = inkObject.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 4000;
            main.gravityModifier = 1.1f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = gradient;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.35f));

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _inkMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.04f;
            renderer.lengthScale = 1.2f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            system.Play();
            return system;
        }

        private ParticleSystem CreateSmokeSystem()
        {
            var smokeObject = new GameObject("Humo de alma");
            smokeObject.transform.SetParent(transform, false);
            var system = smokeObject.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1500;
            main.gravityModifier = -0.04f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = gradient;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.8f));

            ParticleSystem.RotationOverLifetimeModule rotation = system.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _inkMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            system.Play();
            return system;
        }

        /// <summary>Material con mezcla alfa: lo negro tapa (oscurece) y lo rojo del rescoldo brilla.</summary>
        private static Material CreateMaterial(string name, Texture2D texture, Color baseColor)
        {
            Shader particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Material material;
            if (particles != null)
            {
                material = new Material(particles) { name = name };
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f); // Alfa.
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (material.HasProperty("_SrcBlendAlpha"))
                {
                    material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                    material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                }

                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
                material.SetTexture("_BaseMap", texture);
                material.SetColor("_BaseColor", baseColor);
                return material;
            }

            material = new Material(Shader.Find("Sprites/Default")) { name = name, mainTexture = texture, color = baseColor };
            return material;
        }

        private void CreateTextures()
        {
            // Tinta: mancha negra suave, algo irregular (gotas, humo y rastro).
            const int inkSize = 32;
            _inkTexture = new Texture2D(inkSize, inkSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var inkPixels = new Color32[inkSize * inkSize];
            for (int y = 0; y < inkSize; y++)
            {
                for (int x = 0; x < inkSize; x++)
                {
                    float dx = (x + 0.5f) / inkSize * 2f - 1f;
                    float dy = (y + 0.5f) / inkSize * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float angle = Mathf.Atan2(dy, dx);
                    float edge = 0.85f + 0.1f * Mathf.Sin(angle * 4f + 0.7f);
                    float alpha = Mathf.Clamp01((edge - r) / 0.35f);
                    inkPixels[y * inkSize + x] = new Color32(255, 255, 255, (byte)(255f * alpha * alpha));
                }
            }

            _inkTexture.SetPixels32(inkPixels);
            _inkTexture.Apply();

            // Bordes de pantalla para el pulso: transparente en el centro.
            const int edgeSize = 64;
            _edgeTexture = new Texture2D(edgeSize, edgeSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var edgePixels = new Color32[edgeSize * edgeSize];
            for (int y = 0; y < edgeSize; y++)
            {
                for (int x = 0; x < edgeSize; x++)
                {
                    float dx = (x + 0.5f) / edgeSize * 2f - 1f;
                    float dy = (y + 0.5f) / edgeSize * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                    float alpha = Mathf.SmoothStep(0.35f, 1f, r);
                    edgePixels[y * edgeSize + x] = new Color32(255, 255, 255, (byte)(255f * alpha));
                }
            }

            _edgeTexture.SetPixels32(edgePixels);
            _edgeTexture.Apply();
        }

        // ------------------------------------------------------------ Sonido

        /// <summary>
        /// Sonidos generados al empezar:
        ///  - «arrancar»: un desgarro corto y sordo al morir (ruido grave que se corta),
        ///  - «absorber»: una aspiración que sube y acaba en un golpe grave; cada paso de la racha sube
        ///    un tono, con una tercera menor encima para que suene oscuro.
        /// </summary>
        private void CreateAudio()
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            _audio.priority = 64;

            const int sampleRate = 44100;
            var random = new System.Random(1234);

            // Desgarro.
            {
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

                _ripClip = AudioClip.Create("Arrancar alma", length, 1, sampleRate, false);
                _ripClip.SetData(samples, 0);
            }

            // Absorción.
            const int steps = 11;
            const float swell = 0.09f; // El golpe llega justo después: casi a la vez que el alma.
            int absorbLength = Mathf.CeilToInt(sampleRate * 0.7f);
            _absorbClips = new AudioClip[steps];
            var absorb = new float[absorbLength];
            for (int n = 0; n < steps; n++)
            {
                float ratio = Mathf.Pow(2f, n * 2f / 12f);
                float thump = 58f * ratio;
                float cutoff = Mathf.Clamp01((900f * ratio) * 2f * Mathf.PI / sampleRate);
                float filtered = 0f;
                for (int i = 0; i < absorbLength; i++)
                {
                    float t = (float)i / sampleRate;
                    float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                    filtered += (noise - filtered) * cutoff;

                    // Aspiración: el ruido crece y se corta de golpe al tragar.
                    float inhale = t < swell ? Mathf.Pow(t / swell, 2.5f) : Mathf.Exp(-(t - swell) * 40f);
                    float sweep = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 420f, Mathf.Clamp01(t / swell)) * ratio * t) * (t < swell ? t / swell : 0f);

                    // Golpe grave con una tercera menor encima.
                    float tt = t - swell;
                    float hit = 0f;
                    if (tt > 0f)
                    {
                        float envelope = Mathf.Clamp01(tt / 0.004f) * Mathf.Exp(-tt * 7f);
                        hit = (Mathf.Sin(2f * Mathf.PI * thump * tt)
                            + 0.45f * Mathf.Sin(2f * Mathf.PI * thump * 1.189f * tt)
                            + 0.25f * Mathf.Sin(2f * Mathf.PI * thump * 2f * tt) * Mathf.Exp(-tt * 10f)) * envelope;
                    }

                    absorb[i] = 0.5f * (filtered * 2.4f * inhale + 0.18f * sweep + 0.75f * hit);
                }

                _absorbClips[n] = AudioClip.Create($"Absorber alma {n}", absorbLength, 1, sampleRate, false);
                _absorbClips[n].SetData(absorb, 0);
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
