using GranVia.Crowd;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Poder lanzable (T10): la Sombra. Con el clic derecho se lanza hacia donde apuntas; cae como
    /// una nube oscura y, durante <see cref="Duration"/> segundos, siega a un peatón al azar dentro de
    /// <see cref="Radius"/> cada <see cref="KillInterval"/> segundos. Después se disipa y hay que esperar
    /// <see cref="Cooldown"/> para volver a lanzarla. Empieza bloqueada (duración 0) y se desbloquea con
    /// las mejoras. Sus muertes dan almas y contagian como las demás.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class ShadowPower : MonoBehaviour
    {
        private const int RingSegments = 64;

        [Tooltip("Segundos que siega la sombra tras caer. 0 = poder bloqueado.")]
        [SerializeField, Min(0f)] private float duration;

        [Tooltip("Radio (m) en el que siega.")]
        [SerializeField, Min(0.5f)] private float radius = 4f;

        [Tooltip("Segundos desde que se lanza hasta que se puede volver a lanzar.")]
        [SerializeField, Min(0.5f)] private float cooldown = 20f;

        [Tooltip("Segundos entre una muerte de la sombra y la siguiente.")]
        [SerializeField, Min(0.05f)] private float killInterval = 0.3f;

        [Tooltip("Distancia máxima (m) a la que se puede lanzar.")]
        [SerializeField, Min(5f)] private float maxRange = 70f;

        [Tooltip("Velocidad (m/s) de la sombra en el aire.")]
        [SerializeField, Min(1f)] private float flightSpeed = 45f;

        [Header("Aspecto")]
        [SerializeField] private Color smokeColor = new Color(0.04f, 0.03f, 0.06f, 0.75f);
        [SerializeField] private Color ringColor = new Color(0.25f, 0.18f, 0.35f, 0.55f);
        [SerializeField] private Color killColor = new Color(0.1f, 0.08f, 0.14f, 0.8f);

        private FirstPersonPlayer _player;
        private Material _smokeMaterial;
        private Material _lineMaterial;
        private Texture2D _smokeTexture;
        private float _readyTime;
        private ShadowCloud _active;
        private GUIStyle _style;

        public static ShadowPower Instance { get; private set; }

        public float Duration
        {
            get => duration;
            set => duration = Mathf.Max(0f, value);
        }

        public float Radius
        {
            get => radius;
            set => radius = Mathf.Max(0.5f, value);
        }

        public float Cooldown
        {
            get => cooldown;
            set => cooldown = Mathf.Max(0.5f, value);
        }

        /// <summary>Segundos entre las muertes de la sombra (la mejora «Sombra hambrienta» lo baja).</summary>
        public float KillInterval
        {
            get => killInterval;
            set => killInterval = Mathf.Max(0.05f, value);
        }

        public bool IsUnlocked => duration > 0f;

        /// <summary>0 justo después de lanzarla, 1 cuando se puede volver a lanzar.</summary>
        public float Readiness => Mathf.Clamp01(1f - (_readyTime - Time.time) / cooldown);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<ShadowPower>() == null)
            {
                new GameObject(nameof(ShadowPower)).AddComponent<ShadowPower>();
            }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            Destroy(_smokeMaterial);
            Destroy(_lineMaterial);
            Destroy(_smokeTexture);
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            Camera camera = Camera.main;
            if (!IsUnlocked || mouse == null || camera == null || GameInput.MenuOpen
                || !mouse.rightButton.wasPressedThisFrame || Time.time < _readyTime)
            {
                return;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            if (_player == null || !_player.isActiveAndEnabled || !_player.IsFirstPerson || Cursor.lockState != CursorLockMode.Locked)
            {
                return;
            }

            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 target = Physics.Raycast(ray, out RaycastHit hit, maxRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point
                : ray.GetPoint(maxRange);
            ProjectToGround(ref target);

            Transform eye = camera.transform;
            Vector3 start = eye.position + eye.forward * 0.8f + eye.right * 0.25f - eye.up * 0.25f;
            Launch(start, target);

            // El gesto de la mano (sin objetivo: no toca a nadie).
            DeathArmView.Instance?.TryStartTouch(null);
        }

        private void Launch(Vector3 start, Vector3 target)
        {
            EnsureMaterials();
            if (_active != null)
            {
                _active.Dissipate(); // Solo una sombra a la vez.
            }

            _readyTime = Time.time + cooldown;
            var cloudObject = new GameObject("Sombra");
            _active = cloudObject.AddComponent<ShadowCloud>();
            _active.Begin(this, start, target, Vector3.Distance(start, target) / flightSpeed);
        }

        // ------------------------------------------------------------ Lo que usa la nube

        internal Material SmokeMaterial => _smokeMaterial;
        internal Material LineMaterial => _lineMaterial;
        internal Color SmokeColor => smokeColor;
        internal Color RingColor => ringColor;

        /// <summary>Siega a un peatón al azar dentro del radio. Devuelve false si no hay nadie.</summary>
        internal bool TryReapAround(Vector3 center, uint seed)
        {
            if (!CrowdCommands.TryFindRandomAgentInRadius(center, radius, seed, out Unity.Entities.Entity victim, out float3 feet)
                || !CrowdCommands.Kill(victim))
            {
                return false;
            }

            SpawnLineRing((Vector3)feet, 0.6f, killColor, 0.04f, 0.15f, 0.35f);
            return true;
        }

        internal void SpawnLineRing(Vector3 center, float ringRadius, Color color, float width, float expandTime, float fadeTime)
        {
            EnsureMaterials();
            var ringObject = new GameObject("Sombra (muerte)");
            ringObject.transform.position = center;
            LineRenderer line = CreateLine(ringObject, width);
            ringObject.AddComponent<ScytheRing>().Begin(line, center, ringRadius, color, expandTime, fadeTime);
        }

        internal LineRenderer CreateLine(GameObject owner, float width)
        {
            var line = owner.AddComponent<LineRenderer>();
            line.sharedMaterial = _lineMaterial;
            line.loop = true;
            line.useWorldSpace = true;
            line.positionCount = RingSegments;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 0;
            return line;
        }

        internal void OnCloudGone(ShadowCloud cloud)
        {
            if (_active == cloud)
            {
                _active = null;
            }
        }

        internal static void ProjectToGround(ref Vector3 point)
        {
            if (Physics.Raycast(point + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
            }
        }

        private void EnsureMaterials()
        {
            if (_lineMaterial != null)
            {
                return;
            }

            Shader shader = Shader.Find("Sprites/Default");
            _lineMaterial = new Material(shader);

            // Humo: puntos suaves (degradado radial) con mezcla alfa.
            const int size = 64;
            _smokeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float alpha = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * alpha * alpha));
                }
            }

            _smokeTexture.SetPixels32(pixels);
            _smokeTexture.Apply();
            _smokeMaterial = new Material(shader) { mainTexture = _smokeTexture };
        }

        // ------------------------------------------------------------ Interfaz

        private void OnGUI()
        {
            if (!IsUnlocked || _player == null || !_player.IsFirstPerson || GameInput.MenuOpen)
            {
                return;
            }

            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperCenter };
            float remaining = _readyTime - Time.time;
            string text = remaining <= 0f ? "Sombra lista  [clic dcho]" : $"Sombra  {Mathf.CeilToInt(remaining)} s";
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, remaining <= 0f ? 0.8f : 0.45f);
            GUI.Label(new Rect(0.5f * Screen.width - 150f, 0.5f * Screen.height + 18f, 300f, 20f), text, _style);
            GUI.color = previous;
        }
    }

    /// <summary>Una sombra lanzada: vuela, cae, siega un rato y se disipa.</summary>
    internal sealed class ShadowCloud : MonoBehaviour
    {
        private const float DissipateTime = 1.2f;
        private const float ArcHeight = 4f;

        private ShadowPower _power;
        private ParticleSystem _smoke;
        private LineRenderer _ring;
        private Vector3 _start;
        private Vector3 _target;
        private Vector3[] _ringDirections;
        private float[] _ringOffsets;
        private float _flightTime;
        private float _age;
        private float _activeTime;
        private float _nextKill;
        private float _radius;
        private float _duration;
        private float _dissipateAge = -1f;
        private uint _kills;

        private enum Stage { Flying, Reaping, Dissipating }

        private Stage _stage;

        public void Begin(ShadowPower power, Vector3 start, Vector3 target, float flightTime)
        {
            _power = power;
            _start = start;
            _target = target;
            _flightTime = Mathf.Clamp(flightTime, 0.25f, 1.5f);
            _radius = power.Radius;
            _duration = power.Duration;
            transform.position = start;
            _smoke = CreateSmoke();
            _stage = Stage.Flying;
        }

        public void Dissipate()
        {
            if (_stage == Stage.Dissipating)
            {
                return;
            }

            _stage = Stage.Dissipating;
            _dissipateAge = 0f;
            ParticleSystem.EmissionModule emission = _smoke.emission;
            emission.enabled = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            switch (_stage)
            {
                case Stage.Flying:
                    float t = Mathf.Clamp01(_age / _flightTime);
                    transform.position = Vector3.Lerp(_start, _target + Vector3.up * 1f, t) + Vector3.up * (ArcHeight * 4f * t * (1f - t));
                    if (t >= 1f)
                    {
                        Land();
                    }

                    break;

                case Stage.Reaping:
                    _activeTime += dt;
                    UpdateRing(1f);
                    if (_activeTime >= _nextKill)
                    {
                        _kills++;
                        // Si no hay nadie dentro, vuelve a mirar enseguida.
                        bool killed = _power != null && _power.TryReapAround(_target, math.hash(new uint3(_kills, (uint)Time.frameCount, 77u)) | 1u);
                        _nextKill = _activeTime + (killed ? _power.KillInterval : 0.15f);
                    }

                    if (_activeTime >= _duration)
                    {
                        Dissipate();
                    }

                    break;

                case Stage.Dissipating:
                    _dissipateAge += dt;
                    UpdateRing(1f - _dissipateAge / DissipateTime);
                    if (_dissipateAge >= DissipateTime && _smoke.particleCount == 0)
                    {
                        Destroy(gameObject);
                    }

                    break;
            }
        }

        private void OnDestroy()
        {
            if (_power != null)
            {
                _power.OnCloudGone(this);
            }
        }

        private void Land()
        {
            transform.position = _target + Vector3.up * 0.6f;
            _stage = Stage.Reaping;
            _nextKill = 0.15f;

            // La nube se abre hasta cubrir el radio.
            ParticleSystem.ShapeModule shape = _smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = _radius;
            shape.rotation = new Vector3(90f, 0f, 0f);
            ParticleSystem.EmissionModule emission = _smoke.emission;
            emission.rateOverTime = Mathf.Clamp(14f * _radius * _radius, 40f, 400f);
            ParticleSystem.MainModule main = _smoke.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            main.maxParticles = 1500;

            // Anillo en el suelo que sigue el relieve.
            _ring = _power.CreateLine(gameObject, 0.08f);
            _ringDirections = new Vector3[_ring.positionCount];
            _ringOffsets = new float[_ring.positionCount];
            for (int i = 0; i < _ring.positionCount; i++)
            {
                float angle = 2f * Mathf.PI * i / _ring.positionCount;
                _ringDirections[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 edge = _target + _ringDirections[i] * _radius;
                ShadowPower.ProjectToGround(ref edge);
                _ringOffsets[i] = edge.y - _target.y;
            }

            _power.SpawnLineRing(_target, _radius, _power.RingColor, 0.12f, 0.25f, 0.5f);
        }

        private void UpdateRing(float alpha)
        {
            if (_ring == null)
            {
                return;
            }

            // Late despacio mientras siega.
            float pulse = 1f + 0.03f * Mathf.Sin(_age * 5f);
            for (int i = 0; i < _ringDirections.Length; i++)
            {
                _ring.SetPosition(i, _target + _ringDirections[i] * (_radius * pulse) + Vector3.up * (_ringOffsets[i] + 0.06f));
            }

            Color color = _power.RingColor;
            color.a *= Mathf.Clamp01(alpha);
            _ring.startColor = color;
            _ring.endColor = color;
        }

        private ParticleSystem CreateSmoke()
        {
            var smoke = gameObject.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = smoke.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 2f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startColor = _power.SmokeColor;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.05f;
            main.maxParticles = 400;

            ParticleSystem.EmissionModule emission = smoke.emission;
            emission.rateOverTime = 90f;

            ParticleSystem.ShapeModule shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.4f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = smoke.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = gradient;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = smoke.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));

            var renderer = smoke.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _power.SmokeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            smoke.Play();
            return smoke;
        }
    }
}
