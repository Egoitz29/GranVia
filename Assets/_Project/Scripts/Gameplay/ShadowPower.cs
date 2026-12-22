using GranVia.Crowd;
using GranVia.Environment;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Poder lanzable (T10): la Sombra. Con el clic derecho se lanza hacia donde apuntas; cae como
    /// una nube oscura y, durante <see cref="Duration"/> segundos, siega a un peatón al azar dentro de
    /// <see cref="Radius"/> cada <see cref="KillInterval"/> segundos. Después se disipa y hay que esperar
    /// <see cref="Cooldown"/> para volver a lanzarla. Empieza bloqueada (duración 0) y se desbloquea con
    /// las mejoras. Sus muertes dan almas y contagian como las demás.
    ///
    /// Aspecto (B7, familia de <see cref="InkFx"/>): vuela como un goterón de tinta que deja humo y gotas; al
    /// caer revienta, abre un charco de tinta con el filo violeta de la rama de la sombra y lo rodea un ensō de
    /// pincel; del charco suben pocas bocanadas de humo pintado; cada muerte salpica tinta a los pies. Al
    /// disiparse, el charco y el anillo se secan desde el borde.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class ShadowPower : MonoBehaviour
    {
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

        [Header("Aspecto (sRGB)")]
        [Tooltip("Filo del humo (el cuerpo es tinta): violeta.")]
        [SerializeField] private Color smokeColor = new Color(0.62f, 0.49f, 0.94f, 1f); // #9E7DF0

        [Tooltip("Filo del charco y del anillo: el violeta de la rama de la sombra.")]
        [SerializeField] private Color glowColor = new Color(0.678f, 0.541f, 1f, 1f); // #AD8AFF

        [Tooltip("Bocanadas por segundo y por metro de radio mientras siega.")]
        [SerializeField, Min(0f)] private float puffsPerMeter = 1.6f;

        private FirstPersonPlayer _player;
        private float _readyTime;
        private ShadowCloud _active;
        private GUIStyle _style;
        private string _countdownText;
        private int _countdownSeconds = -1;
        private bool _countdownEnglish;

        private string CountdownText(int seconds)
        {
            if (_countdownText == null || seconds != _countdownSeconds || _countdownEnglish != Loc.English)
            {
                _countdownSeconds = seconds;
                _countdownEnglish = Loc.English;
                _countdownText = $"{Loc.T("Sombra", "Shadow")}  {seconds} s";
            }

            return _countdownText;
        }
        private static StreetEnvironment _street;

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

            LaunchFromView(camera);

            // El gesto de la mano (sin objetivo: no toca a nadie).
            DeathArmView.Instance?.TryStartTouch(null);
        }

        private void LaunchFromView(Camera camera)
        {
            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 target = Physics.Raycast(ray, out RaycastHit hit, maxRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point
                : ray.GetPoint(maxRange);
            ProjectToGround(ref target);

            Transform eye = camera.transform;
            Vector3 start = eye.position + eye.forward * 0.8f + eye.right * 0.25f - eye.up * 0.25f;
            Launch(start, target);
        }

        /// <summary>Pruebas (DevCapture): lanza la sombra hacia el centro de la pantalla aunque esté bloqueada o recargando.</summary>
        public void DebugLaunch(float seconds)
        {
            if (Camera.main == null)
            {
                return;
            }

            float previous = duration;
            duration = seconds > 0f ? seconds : Mathf.Max(duration, 6f);
            LaunchFromView(Camera.main);
            duration = previous > 0f ? previous : duration;
        }

        private void Launch(Vector3 start, Vector3 target)
        {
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

        internal Color SmokeColor => smokeColor;
        internal Color GlowColor => glowColor;
        internal float PuffsPerMeter => puffsPerMeter;

        /// <summary>Siega a un peatón al azar dentro del radio. Devuelve false si no hay nadie.</summary>
        internal bool TryReapAround(Vector3 center, uint seed)
        {
            if (!CrowdCommands.TryFindRandomAgentInRadius(center, radius, seed, out Unity.Entities.Entity victim, out float3 feet)
                || !CrowdCommands.Kill(victim, bloodless: true))
            {
                return false;
            }

            // A los pies: la tinta salta y se cierra un ensō pequeño.
            Vector3 at = feet;
            InkFx ink = InkFx.Instance;
            ink.Splash(at + Vector3.up * 0.15f, Vector3.up, 9, new Vector2(1.6f, 3.4f), new Vector2(0.05f, 0.11f), InkFx.Ink, 0.7f);
            ink.Smoke(at + Vector3.up * 0.3f, 2, 0.2f, new Vector2(0.45f, 0.7f), new Vector2(0.6f, 0.9f), Vector3.up * 0.6f, smokeColor);
            ink.Enso(at, 0.15f, 0.7f, 0.15f, glowColor, 0.14f, 0.06f, 0.4f);
            return true;
        }

        internal void OnCloudGone(ShadowCloud cloud)
        {
            if (_active == cloud)
            {
                _active = null;
            }
        }

        /// <summary>
        /// Baja el punto al suelo de la calle. Dentro de la avenida manda el trazado (un rayo desde arriba se quedaba
        /// en copas de árbol, toldos o sombrillas y el charco flotaba sobre la gente); fuera, un rayo hacia abajo.
        /// </summary>
        internal static void ProjectToGround(ref Vector3 point)
        {
            if (_street == null)
            {
                _street = FindAnyObjectByType<StreetEnvironment>();
            }

            if (_street != null && _street.Layout != null && _street.WalkableBounds.Contains(new Vector2(point.x, point.z)))
            {
                point.y = _street.Layout.GroundHeight(point.x, point.z);
                return;
            }

            if (Physics.Raycast(point + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
            }
        }

        // ------------------------------------------------------------ Interfaz

        private void OnGUI()
        {
            // Solo en Repaint (la etiqueta no pinta en los demás eventos) y el texto de la cuenta atrás solo se rehace al
            // cambiar de segundo: antes se formateaba en cada evento de OnGUI.
            if (Event.current.type != EventType.Repaint || !IsUnlocked || _player == null || !_player.IsFirstPerson || GameInput.MenuOpen)
            {
                return;
            }

            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperCenter };
            float remaining = _readyTime - Time.time;
            string text = remaining <= 0f ? Loc.T("Sombra lista  [clic dcho]", "Shadow ready  [right click]") : CountdownText(Mathf.CeilToInt(remaining));
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, remaining <= 0f ? 0.8f : 0.45f);
            GUI.Label(new Rect(0.5f * Screen.width - 150f, 0.5f * Screen.height + 18f, 300f, 20f), text, _style);
            GUI.color = previous;
        }
    }

    /// <summary>Una sombra lanzada: vuela, cae, siega un rato y se disipa.</summary>
    internal sealed class ShadowCloud : MonoBehaviour
    {
        private const float DissipateTime = 1.1f;
        private const float ArcHeight = 4f;
        private const float OpenTime = 0.32f;
        private const float StepInterval = 0.1f;

        private static readonly System.Collections.Generic.List<Vector4> Walkers = new System.Collections.Generic.List<Vector4>(64);

        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");

        private ShadowPower _power;
        private InkFx _ink;
        private Vector3 _start;
        private Vector3 _target;
        private Vector3 _previous;
        private float _flightTime;
        private float _age;
        private float _activeTime;
        private float _nextKill;
        private float _radius;
        private float _duration;
        private float _dissipateAge = -1f;
        private float _puffDebt;
        private float _trailDebt;
        private uint _kills;
        private Transform _pool;
        private MeshRenderer _poolRenderer;
        private MaterialPropertyBlock _poolBlock;
        private float _poolSpin;
        private float _stepClock;
        private InkRing _ring;

        private enum Stage { Flying, Reaping, Dissipating }

        private Stage _stage;

        public void Begin(ShadowPower power, Vector3 start, Vector3 target, float flightTime)
        {
            _power = power;
            _ink = InkFx.Instance;
            _start = start;
            _target = target;
            _previous = start;
            _flightTime = Mathf.Clamp(flightTime, 0.25f, 1.5f);
            _radius = power.Radius;
            _duration = power.Duration;
            transform.position = start;
            _stage = Stage.Flying;
        }

        public void Dissipate()
        {
            if (_stage == Stage.Dissipating)
            {
                return;
            }

            if (_stage == Stage.Flying)
            {
                Destroy(gameObject); // Aún no había caído: no deja charco.
                return;
            }

            _stage = Stage.Dissipating;
            _dissipateAge = 0f;
            if (_ring != null)
            {
                _ring.Release();
            }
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
                    Fly(dt);
                    if (t >= 1f)
                    {
                        Land();
                    }

                    break;

                case Stage.Reaping:
                    _activeTime += dt;
                    UpdatePool(1f);
                    Breathe(dt, 1f);
                    Footsteps(dt, 1f);
                    if (_activeTime >= _nextKill)
                    {
                        _kills++;
                        // Si no hay nadie dentro, vuelve a mirar enseguida.
                        bool killed = _power != null && _power.TryReapAround(_target, math.hash(new uint3(_kills, (uint)Time.frameCount, 77u)) | 1u);
                        _nextKill = _activeTime + (killed && _power != null ? _power.KillInterval : 0.15f);
                    }

                    if (_activeTime >= _duration)
                    {
                        Dissipate();
                    }

                    break;

                case Stage.Dissipating:
                    _dissipateAge += dt;
                    float left = 1f - _dissipateAge / DissipateTime;
                    UpdatePool(left);
                    Breathe(dt, Mathf.Clamp01(left * 2f - 1f));
                    Footsteps(dt, Mathf.Clamp01(left * 2f - 1f));
                    if (_dissipateAge >= DissipateTime)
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

            if (_ring != null)
            {
                _ring.Release();
            }
        }

        /// <summary>En el aire: un goterón de tinta que deja humo y gotas por el camino.</summary>
        private void Fly(float dt)
        {
            Vector3 position = transform.position;
            Vector3 velocity = (position - _previous) / Mathf.Max(dt, 1e-4f);
            _previous = position;
            Color color = _power != null ? _power.SmokeColor : InkFx.Ink;

            // La cabeza: bocanadas apretadas que duran poco (se ve como una bola que hierve).
            _ink.Smoke(position, 1, 0.08f, new Vector2(0.5f, 0.75f), new Vector2(0.16f, 0.24f), velocity * 0.4f, color);

            // El rastro: según la distancia, no según los frames.
            _trailDebt += velocity.magnitude * dt * 2.2f;
            while (_trailDebt >= 1f)
            {
                _trailDebt -= 1f;
                _ink.Smoke(position - velocity * (Random.value * dt), 1, 0.1f, new Vector2(0.28f, 0.48f), new Vector2(0.35f, 0.6f), velocity * 0.05f, color);
                if (Random.value < 0.35f)
                {
                    _ink.Splash(position, Vector3.down, 1, new Vector2(0.3f, 1.2f), new Vector2(0.04f, 0.08f), InkFx.Ink, 0.6f);
                }
            }
        }

        private void Land()
        {
            transform.position = _target + Vector3.up * 0.6f;
            _stage = Stage.Reaping;
            _nextKill = 0.15f;
            Color glow = _power != null ? _power.GlowColor : InkFx.ShadowViolet;
            Color smoke = _power != null ? _power.SmokeColor : InkFx.Ink;

            // Revienta: la tinta salta en corona y sale una bocanada gorda.
            _ink.Splash(_target + Vector3.up * 0.2f, Vector3.up, 22, new Vector2(2.5f, 5.5f), new Vector2(0.07f, 0.16f), InkFx.Ink, 0.95f);
            _ink.Smoke(_target + Vector3.up * 0.5f, 6, 0.5f, new Vector2(0.9f, 1.5f), new Vector2(0.7f, 1.1f), Vector3.up * 0.9f, smoke);

            // El charco: un cuadrado tumbado con la forma de salpicadura; el alfa del tinte lo come desde el borde.
            var poolObject = new GameObject("Charco de la sombra");
            poolObject.transform.SetParent(transform, false);
            poolObject.transform.SetPositionAndRotation(_target + Vector3.up * 0.035f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            poolObject.AddComponent<MeshFilter>().sharedMesh = InkFx.FloorQuad;
            _poolRenderer = poolObject.AddComponent<MeshRenderer>();
            _poolRenderer.sharedMaterial = _ink.PoolMaterial;
            _poolRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _poolRenderer.receiveShadows = false;
            _poolBlock = new MaterialPropertyBlock();
            _poolBlock.SetColor(EdgeColorId, glow);
            _pool = poolObject.transform;
            _poolSpin = Random.Range(-6f, 6f);
            UpdatePool(1f);

            // El ensō marca hasta dónde llega; aguanta mientras siega.
            _ring = _ink.Enso(_target, _radius * 0.35f, _radius * 1.04f, Mathf.Clamp(0.2f + _radius * 0.035f, 0.24f, 0.42f), glow, 0.34f, float.PositiveInfinity, 0.6f);
        }

        private void UpdatePool(float strength)
        {
            if (_pool == null)
            {
                return;
            }

            // Se abre deprisa con un rebote y luego respira despacio.
            float open = Mathf.Clamp01(_activeTime / OpenTime);
            float eased = 1f - Mathf.Pow(1f - open, 3f);
            float overshoot = 1f + 0.08f * Mathf.Sin(open * Mathf.PI);
            float breathe = 1f + 0.025f * Mathf.Sin(_age * 2.4f);
            // Lleno hasta el ensō: el borde más metido del charco queda fuera del anillo (radio, temblor y medio grosor).
            float fill = 2f * (_radius * 1.1f + 0.25f) / (InkFx.PoolInnerEdge * 0.97f);
            float size = fill * Mathf.Lerp(0.2f, 1f, eased) * overshoot * breathe;
            _pool.localScale = new Vector3(size, 1f, size);
            _pool.Rotate(0f, _poolSpin * Time.deltaTime, 0f, Space.World);

            Color tint = InkFx.Ink;
            tint.a = Mathf.Clamp01(strength) * Mathf.Lerp(0.55f, 1f, eased);
            _poolBlock.SetColor(TintId, tint);
            _poolRenderer.SetPropertyBlock(_poolBlock);
        }

        /// <summary>
        /// Todo el que pisa el charco chapotea: en cada vistazo (unas pocas veces por segundo) se busca a los vivos
        /// que están dentro y cada uno da sus pasos con una probabilidad según lo deprisa que va.
        /// </summary>
        private void Footsteps(float dt, float strength)
        {
            _stepClock -= dt;
            if (_stepClock > 0f || strength <= 0f || _pool == null)
            {
                return;
            }

            _stepClock += StepInterval;
            if (_stepClock < 0f)
            {
                _stepClock = StepInterval; // Tras un tirón no se ponen al día todos los vistazos de golpe.
            }

            // El charco a medio abrir: solo pisa el que está dentro de lo ya abierto.
            float reach = Mathf.Min(_radius * 1.1f, 0.5f * InkFx.PoolInnerEdge * _pool.localScale.x);
            if (CrowdCommands.CollectLivingInRadius(_target, reach, Walkers) == 0)
            {
                return;
            }

            Color glow = _power != null ? _power.GlowColor : InkFx.ShadowViolet;
            for (int i = 0; i < Walkers.Count; i++)
            {
                Vector4 walker = Walkers[i];
                // Unos dos pasos por segundo andando (1,4 m/s), más corriendo; parado, casi ninguno.
                float stepsPerSecond = Mathf.Clamp(walker.w * 1.4f, 0.15f, 3.5f);
                if (Random.value >= stepsPerSecond * StepInterval * strength)
                {
                    continue;
                }

                Vector2 side = Random.insideUnitCircle * 0.15f;
                _ink.Footstep(new Vector3(walker.x + side.x, walker.y, walker.z + side.y), glow);
            }
        }

        /// <summary>Mientras siega: del charco suben unas pocas bocanadas que se abren y se secan.</summary>
        private void Breathe(float dt, float strength)
        {
            float rate = (_power != null ? _power.PuffsPerMeter : 1.6f) * (2f + _radius) * strength;
            _puffDebt += rate * dt;
            Color color = _power != null ? _power.SmokeColor : InkFx.Ink;
            while (_puffDebt >= 1f)
            {
                _puffDebt -= 1f;
                Vector2 disc = Random.insideUnitCircle * (_radius * 0.85f);
                Vector3 at = _target + new Vector3(disc.x, 0.25f, disc.y);
                _ink.Smoke(at, 1, 0.15f, new Vector2(0.7f, 1.3f), new Vector2(1.3f, 2.1f), Vector3.up * Random.Range(0.35f, 0.7f) - new Vector3(disc.x, 0f, disc.y) * 0.04f, color);
                if (Random.value < 0.1f)
                {
                    _ink.Splash(at, Vector3.up, 2, new Vector2(1f, 2.2f), new Vector2(0.03f, 0.06f), InkFx.Ink, 0.5f);
                }
            }
        }
    }
}
