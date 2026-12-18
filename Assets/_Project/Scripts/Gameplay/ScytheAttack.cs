using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Segar (T3): clic izquierdo sobre un peatón y muere. Al principio solo cae aquel al que apuntas;
    /// con la mejora de radio (<see cref="Radius"/> &gt; 0) mueren todos los que hay a esa distancia del
    /// punto apuntado, y entonces también se puede golpear el suelo. Tiene alcance máximo y recarga
    /// entre golpes; deja en el suelo un anillo que se expande y se apaga. Fallar no gasta la recarga.
    ///
    /// En primera persona se mata TOCANDO (T6b): hay que acercarse a <c>reach</c> metros, la mano de
    /// la Muerte (<see cref="DeathArmView"/>) se estira y el peatón cae cuando llega el dedo. Se toca
    /// a quien esté en el punto de mira o, si no, al más cercano delante.
    /// Con la primera mejora de radio la mano empuña la guadaña (<see cref="WeaponView"/>): cada clic es un
    /// barrido que mata a los que hay delante y arrastra los cuerpos hacia el lado del tajo.
    /// Con un arma de fuego en la mano (<see cref="Arsenal"/>) el clic es para disparar y aquí no se hace nada.
    /// En la cámara libre (depuración) se sigue golpeando a distancia con el cursor; los edificios tapan.
    /// Se crea sola al cargar la escena; no hace falta añadirla a mano.
    ///
    /// Se ejecuta antes que <see cref="FirstPersonPlayer"/>: así el clic que vuelve a capturar el
    /// ratón no siega a la vez.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class ScytheAttack : MonoBehaviour
    {
        private const float GroundProbeHeight = 3f;
        private const int RingSegments = 64;

        /// <summary>Un crítico deja como mínimo este radio (m), aunque solo se matara a uno.</summary>
        private const float CritMinRadius = 2f;

        /// <summary>Con la siega continua, segundos entre intentos cuando no se acierta a nadie.</summary>
        private const float HoldRetryInterval = 0.1f;

        /// <summary>Grados alrededor del punto de mira en los que se busca a quién tocar si el rayo no acierta.</summary>
        private const float TouchAssistAngle = 25f;

        /// <summary>Margen (m) sobre el alcance para el que se aparta mientras la mano se estira.</summary>
        private const float TouchReachMargin = 0.6f;

        /// <summary>Altura (m) sobre los pies del peatón a la que va el dedo: más o menos el pecho.</summary>
        private const float TouchHeight = 1.25f;

        /// <summary>Metros del centro del pecho a la ropa, por delante: ahí empieza el gris del toque.</summary>
        private const float TouchSurface = 0.14f;

        /// <summary>La raya del corte se inclina esto por cada grado que se inclina la hoja al barrer: en diagonal se lee mejor.</summary>
        private const float CutTiltGain = 1.8f;

        [Header("Golpe")]
        [Tooltip("Radio (m) alrededor del punto apuntado en el que mueren los peatones. 0 = solo muere aquel al que apuntas (el comienzo; el radio llega como mejora).")]
        [SerializeField, Min(0f)] private float radius = 0f;

        [Tooltip("Segundos de recarga entre golpes.")]
        [SerializeField, Min(0f)] private float cooldown = 0.8f;

        [Tooltip("Distancia máxima (m) a la que alcanza la mano en primera persona: hay que acercarse y tocar.")]
        [SerializeField, Min(0.5f)] private float reach = 2.5f;

        [Header("Guadaña")]
        [Tooltip("Alcance (m) del barrido sin contar el radio de la siega, que se suma.")]
        [SerializeField, Min(0.5f)] private float sweepReach = 1.9f;

        [Tooltip("Semiángulo (grados) del barrido a cada lado de donde se mira.")]
        [SerializeField, Range(10f, 180f)] private float sweepHalfAngle = 72f;

        [Tooltip("Velocidad (m/s) a la que salen los cuerpos hacia el lado del tajo.")]
        [SerializeField, Min(0f)] private float sweepImpulse = 6.5f;

        [Tooltip("Segundos (reales) que se para el tiempo cuando el tajo corta a alguien. 0 = sin parón.")]
        [SerializeField, Min(0f)] private float cutHitStop = 0.055f;

        [Header("Mejoras (las fija UpgradeSystem)")]
        [Tooltip("Probabilidad de golpe crítico: el golpe abarca critRadiusMultiplier veces el radio (y CritMinRadius × multiplicador / 2 como mínimo).")]
        [SerializeField, Range(0f, 1f)] private float critChance;

        [Tooltip("Mantener pulsado para segar sin parar.")]
        [SerializeField] private bool holdToReap;

        [Tooltip("Un crítico multiplica el radio por esto (la mejora «Tajo devastador» lo sube).")]
        [SerializeField, Min(1f)] private float critRadiusMultiplier = 2f;

        [Tooltip("Eco de la guadaña: cada siega se repite un momento después en el mismo sitio.")]
        [SerializeField] private bool reapEcho;

        [Tooltip("Segundos entre una siega y su eco.")]
        [SerializeField, Min(0.05f)] private float echoDelay = 0.45f;

        [Tooltip("Radio mínimo (m) del eco, para que también sirva cuando solo matas a uno.")]
        [SerializeField, Min(0f)] private float echoMinRadius = 1.5f;

        [Header("Efecto")]
        [SerializeField] private Color ringColor = new Color(0.85f, 0.9f, 1f, 0.9f);
        [SerializeField] private Color critRingColor = new Color(1f, 0.35f, 0.3f, 0.95f);
        [SerializeField] private Color echoRingColor = new Color(0.45f, 0.36f, 0.62f, 0.85f);
        [SerializeField, Min(0.01f)] private float ringWidth = 0.12f;
        [Tooltip("Segundos que tarda el anillo en expandirse hasta el radio.")]
        [SerializeField, Min(0.01f)] private float ringExpandTime = 0.15f;
        [Tooltip("Segundos que tarda el anillo en apagarse después.")]
        [SerializeField, Min(0.01f)] private float ringFadeTime = 0.6f;

        private FirstPersonPlayer _player;
        private DeathArmView _arm;
        private Entity _touchTarget;
        private float _readyTime;
        private Material _ringMaterial;
        private readonly List<(float time, Vector3 center, float radius)> _echoes = new List<(float, Vector3, float)>();

        /// <summary>Radio de la siega (m); 0 = un solo peatón. Lo cambiarán las mejoras.</summary>
        public float Radius
        {
            get => radius;
            set => radius = Mathf.Max(0f, value);
        }

        public float Cooldown
        {
            get => cooldown;
            set => cooldown = Mathf.Max(0f, value);
        }

        public bool KillsSingleTarget => radius <= 0f;

        /// <summary>La siega ya tiene radio: la Muerte empuña la guadaña.</summary>
        public bool HasScythe => radius > 0f;

        /// <summary>Probabilidad (0..1) de golpe crítico: la siega abarca el doble de radio.</summary>
        public float CritChance
        {
            get => critChance;
            set => critChance = Mathf.Clamp01(value);
        }

        /// <summary>Mantener pulsado siega cada vez que se recarga, sin hacer clic.</summary>
        public bool HoldToReap
        {
            get => holdToReap;
            set => holdToReap = value;
        }

        /// <summary>Multiplicador del radio en un crítico (2 = el doble).</summary>
        public float CritRadiusMultiplier
        {
            get => critRadiusMultiplier;
            set => critRadiusMultiplier = Mathf.Max(1f, value);
        }

        /// <summary>Cada siega se repite <c>echoDelay</c> segundos después en el mismo sitio.</summary>
        public bool ReapEcho
        {
            get => reapEcho;
            set => reapEcho = value;
        }

        /// <summary>0 justo después de segar, 1 cuando se puede volver a segar.</summary>
        public float Readiness => cooldown <= 0f ? 1f : Mathf.Clamp01(1f - (_readyTime - Time.time) / cooldown);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<ScytheAttack>() != null)
            {
                return;
            }

            var instance = new GameObject(nameof(ScytheAttack));
            instance.AddComponent<ScytheAttack>();
        }

        private void OnDestroy()
        {
            if (_arm != null)
            {
                _arm.Contact -= OnTouchContact;
            }

            if (_ringMaterial != null)
            {
                Destroy(_ringMaterial);
            }
        }

        private void Update()
        {
            UpdateEchoes();
            Mouse mouse = Mouse.current;
            Camera camera = Camera.main;

            // Mientras la mano se estira, el dedo sigue al peatón (que no deja de andar).
            if (_arm != null && _arm.IsTouching && _touchTarget != Entity.Null
                && CrowdCommands.TryGetLivingAgentPosition(_touchTarget, out Unity.Mathematics.float3 targetFeet))
            {
                _arm.UpdateTouchTarget((Vector3)targetFeet + Vector3.up * TouchHeight);
            }

            if (mouse == null || camera == null || GameInput.MenuOpen || Time.time < _readyTime)
            {
                return;
            }

            if (Arsenal.Instance != null && !Arsenal.Instance.HandFree)
            {
                return; // El clic es del arma.
            }

            bool held = holdToReap && mouse.leftButton.isPressed;
            if (!mouse.leftButton.wasPressedThisFrame && !held)
            {
                return;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            bool firstPerson = _player != null && _player.isActiveAndEnabled && _player.IsFirstPerson;
            if (firstPerson && Cursor.lockState != CursorLockMode.Locked)
            {
                return; // Este clic es para capturar el ratón, no para segar.
            }

            WeaponView view = Arsenal.Instance != null ? Arsenal.Instance.View : null;
            if (firstPerson && HasScythe && view != null)
            {
                if (view.CanAct)
                {
                    StartSwing(view);
                }

                return;
            }

            bool started = firstPerson && EnsureArm()
                ? TryStartTouch(camera, held)
                : TryReap(camera, mouse, firstPerson);
            if (!started && held)
            {
                // Manteniendo pulsado sin acertar: no se busca objetivo cada frame (recorre a todos los vivos).
                _readyTime = Time.time + HoldRetryInterval;
            }
        }

        // ------------------------------------------------------------ Barrido de la guadaña

        private int _swings;

        /// <summary>Lanza el barrido. Con recargas muy cortas la animación se acelera, pero no baja de un tercio de segundo.</summary>
        internal void StartSwing(WeaponView view)
        {
            float duration = Mathf.Clamp(cooldown * 1.15f, 0.34f, 0.8f);
            _readyTime = Time.time + Mathf.Max(cooldown, 0.05f);
            float tilt = (_swings++ % 3) switch { 0 => -6f, 1 => 16f, _ => -20f };
            _lastTilt = tilt;
            Arsenal.Instance.Sounds.SwingBlade();
            view.Swing(duration, tilt, OnSwingHit);
        }

        private float _lastTilt;
        private bool _hitStopping;

        /// <summary>El parón del tajo: el corte recién hecho (la raya que brilla) se queda un instante a la vista.</summary>
        private System.Collections.IEnumerator CutHitStop()
        {
            _hitStopping = true;
            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(cutHitStop);
            if (Mathf.Approximately(Time.timeScale, 0.05f))
            {
                Time.timeScale = 1f;
            }

            _hitStopping = false;
        }

        private void OnSwingHit()
        {
            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            Transform eye = Camera.main != null ? Camera.main.transform : null;
            if (eye == null || _player == null)
            {
                return;
            }

            Vector3 feet = _player.transform.position;
            Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            bool critical = critChance > 0f && Random.value < critChance;
            float length = sweepReach + (critical ? radius * critRadiusMultiplier : radius);
            float halfAngle = critical ? 180f : sweepHalfAngle; // Un crítico da la vuelta entera.
            bool someone = CrowdCommands.TryFindAgentInCone(feet, forward, length, halfAngle, out _, out Unity.Mathematics.float3 nearest);

            // El plano del tajo: el del barrido, inclinado como la hoja (y algo más, para que la raya se lea en diagonal).
            Vector3 sweep = -eye.right;
            Vector3 cutNormal = Quaternion.AngleAxis(_lastTilt * CutTiltGain, forward) * Vector3.up;
            CrowdCommands.KillInArc(feet, forward, length, halfAngle, sweep, sweepImpulse, feet.y + 1.1f, cutNormal);
            if (someone)
            {
                Arsenal.Instance.Sounds.CutBody();
                _player.AddRecoil(0.25f, -0.8f);

                // Del corte del más cercano salta tinta hacia donde va la hoja; y el tiempo se para un instante.
                if (InkFx.Instance != null)
                {
                    Vector3 cutPoint = (Vector3)nearest + Vector3.up * 1.1f;
                    InkFx.Instance.Splash(cutPoint, (sweep + Vector3.up * 0.35f).normalized, 9, new Vector2(2.2f, 4.2f), new Vector2(0.035f, 0.08f), InkFx.Ink, 0.45f);
                    InkFx.Instance.Splash(cutPoint, (-sweep + Vector3.up * 0.6f).normalized, 3, new Vector2(1f, 2f), new Vector2(0.03f, 0.05f), InkFx.Ink, 0.5f);
                }

                if (cutHitStop > 0f && !_hitStopping && Mathf.Approximately(Time.timeScale, 1f))
                {
                    StartCoroutine(CutHitStop());
                }
            }

            if (critical)
            {
                SpawnRing(feet, length, critRingColor);
            }

            if (reapEcho)
            {
                _echoes.Add((Time.time + echoDelay, feet + forward * (length * 0.55f), Mathf.Max(radius, echoMinRadius)));
            }
        }

        // ------------------------------------------------------------ Tocar (primera persona con la mano)

        private bool EnsureArm()
        {
            if (_arm == null && DeathArmView.Instance != null)
            {
                _arm = DeathArmView.Instance;
                _arm.Contact += OnTouchContact;
            }

            return _arm != null && _arm.IsReady;
        }

        /// <summary>
        /// Busca a quién tocar (lo que hay en el punto de mira o, si no, el más cercano delante dentro
        /// del alcance) y lanza la animación. Muere al llegar el dedo (<see cref="OnTouchContact"/>).
        /// </summary>
        private bool TryStartTouch(Camera camera, bool held)
        {
            if (_arm.IsTouching)
            {
                return true; // Ya está en marcha: no es un fallo.
            }

            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float solidDistance = Physics.Raycast(ray, out RaycastHit hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : reach;
            if (!CrowdCommands.TryPickAgent(ray, solidDistance, out _touchTarget, out _)
                && !CrowdCommands.TryFindAgentInCone(ray.origin, ray.direction, reach, TouchAssistAngle, out _touchTarget, out _))
            {
                _touchTarget = Entity.Null;
            }

            // Manteniendo pulsado no se agita la mano al aire; con un clic sí, aunque no haya nadie.
            if (_touchTarget == Entity.Null && held)
            {
                return false;
            }

            // La mano va al pecho del peatón: se estira hasta él y el dedo le toca de verdad.
            Vector3? touchPoint = null;
            if (_touchTarget != Entity.Null && CrowdCommands.TryGetLivingAgentPosition(_touchTarget, out Unity.Mathematics.float3 feet))
            {
                touchPoint = (Vector3)feet + Vector3.up * TouchHeight;
            }

            return _arm.TryStartTouch(touchPoint);
        }

        /// <param name="reached">Si la punta del dedo ha llegado al objetivo (la mano no se estira infinito).</param>
        private void OnTouchContact(bool reached)
        {
            Entity target = _touchTarget;
            _touchTarget = Entity.Null;
            if (!reached || target == Entity.Null || Camera.main == null
                || !CrowdCommands.TryGetLivingAgentPosition(target, out Unity.Mathematics.float3 feet))
            {
                return; // Al aire o ya muerto: no gasta la recarga.
            }

            // Se ha podido apartar mientras la mano se estiraba: hay un poco de margen.
            Vector3 eye = Camera.main.transform.position;
            if (new Vector2(feet.x - eye.x, feet.z - eye.z).magnitude > reach + TouchReachMargin)
            {
                return;
            }

            // El gris del toque sale de donde llega el dedo: el pecho, por el lado que mira a la Muerte.
            Vector3 chest = (Vector3)feet + Vector3.up * TouchHeight;
            Vector3 toEye = Vector3.ProjectOnPlane(eye - chest, Vector3.up).normalized;
            Vector3 center = feet;
            TryProjectToGround(center, out center);
            Strike(target, center, chest + toEye * TouchSurface);
        }

        // ------------------------------------------------------------ Golpe a distancia (cámara libre)

        /// <summary>Un golpe. Devuelve false si no ha matado (fallo sin radio): entonces no gasta la recarga.</summary>
        private bool TryReap(Camera camera, Mouse mouse, bool firstPerson)
        {

            Vector2 screenPoint = Cursor.lockState == CursorLockMode.Locked
                ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
                : mouse.position.ReadValue();
            Ray ray = camera.ScreenPointToRay(screenPoint);

            // En la cámara libre se puede estar muy lejos: el alcance cuenta solo para el jugador.
            float maxDistance = firstPerson ? reach : 2000f;
            if (!TryFindTarget(ray, maxDistance, out Vector3 center, out Entity agent))
            {
                return false;
            }

            // También a distancia el gris sale del pecho, por el lado desde el que se mira.
            Vector3? touch = null;
            if (agent != Entity.Null && CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
            {
                Vector3 chest = (Vector3)feet + Vector3.up * TouchHeight;
                touch = chest + Vector3.ProjectOnPlane(ray.origin - chest, Vector3.up).normalized * TouchSurface;
            }

            return Strike(agent, center, touch);
        }

        /// <summary>
        /// Aplica el golpe en <paramref name="center"/>: mata a <paramref name="agent"/> y, con radio o
        /// crítico, a los que le rodean. Devuelve false si no ha matado (fallo sin radio).
        /// Con <paramref name="touch"/>, a <paramref name="agent"/> se le vuelve gris desde ese punto.
        /// </summary>
        private bool Strike(Entity agent, Vector3 center, Vector3? touch = null)
        {
            bool touched = touch.HasValue && agent != Entity.Null && CrowdCommands.KillWithTouch(agent, touch.Value);

            // Sin la mejora de radio solo cuenta acertar a alguien (y, salvo crítico, solo cae él).
            if (KillsSingleTarget && !touched && (agent == Entity.Null || !CrowdCommands.Kill(agent, bloodless: true)))
            {
                return false;
            }

            bool critical = critChance > 0f && Random.value < critChance;
            float killRadius = critical ? Mathf.Max(radius * critRadiusMultiplier, CritMinRadius * 0.5f * critRadiusMultiplier) : radius;
            if (killRadius > 0f)
            {
                CrowdCommands.KillInRadius(center, killRadius, bloodless: true);
            }

            // Matar a uno solo no deja aro en el suelo (ya se ve la tinta en el cuerpo); con radio, el aro marca hasta dónde llega.
            if (killRadius > 0f)
            {
                SpawnRing(center, killRadius, critical ? critRingColor : ringColor);
            }
            _readyTime = Time.time + cooldown;
            if (reapEcho)
            {
                _echoes.Add((Time.time + echoDelay, center, Mathf.Max(killRadius, echoMinRadius)));
            }

            return true;
        }

        /// <summary>El eco de la guadaña: la siega se repite en el mismo sitio, con un anillo violeta.</summary>
        private void UpdateEchoes()
        {
            for (int i = _echoes.Count - 1; i >= 0; i--)
            {
                if (Time.time < _echoes[i].time)
                {
                    continue;
                }

                (float _, Vector3 center, float echoRadius) = _echoes[i];
                _echoes.RemoveAt(i);
                CrowdCommands.KillInRadius(center, echoRadius, bloodless: true);
                SpawnRing(center, echoRadius, echoRingColor);
            }
        }

        /// <summary>
        /// Punto apuntado: lo primero que toca el rayo, sea un peatón (sus pies, y entonces
        /// <paramref name="agent"/> es él) o un collider (suelo, edificio). Si no toca nada dentro
        /// del alcance, el suelo bajo el final del rayo.
        /// </summary>
        private static bool TryFindTarget(Ray ray, float maxDistance, out Vector3 center, out Entity agent)
        {
            bool hitSolid = Physics.Raycast(ray, out RaycastHit hit, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float solidDistance = hitSolid ? hit.distance : maxDistance;

            if (CrowdCommands.TryPickAgent(ray, solidDistance, out agent, out Unity.Mathematics.float3 agentPoint))
            {
                Vector3 point = agentPoint;
                TryProjectToGround(point, out center);
                return true;
            }

            if (hitSolid)
            {
                // Una pared: el golpe cae al pie de la pared, en la calle.
                center = hit.point;
                if (hit.normal.y < 0.5f)
                {
                    return TryProjectToGround(hit.point + hit.normal * 0.5f, out center);
                }

                return true;
            }

            return TryProjectToGround(ray.GetPoint(maxDistance), out center);
        }

        private static bool TryProjectToGround(Vector3 point, out Vector3 ground)
        {
            var origin = new Vector3(point.x, point.y + GroundProbeHeight, point.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                ground = hit.point;
                return true;
            }

            ground = point;
            return false;
        }

        // ------------------------------------------------------------ Efecto

        private void SpawnRing(Vector3 center, float ringRadius, Color color)
        {
            if (_ringMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    return;
                }

                _ringMaterial = new Material(shader);
            }

            var ringObject = new GameObject("Siega");
            ringObject.transform.position = center;
            var line = ringObject.AddComponent<LineRenderer>();
            line.sharedMaterial = _ringMaterial;
            line.loop = true;
            line.useWorldSpace = true;
            line.positionCount = RingSegments;
            line.widthMultiplier = ringWidth;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 0;

            var ring = ringObject.AddComponent<ScytheRing>();
            ring.Begin(line, center, ringRadius, color, ringExpandTime, ringFadeTime);
        }

        // ------------------------------------------------------------ Interfaz

        private void OnGUI()
        {
            if (_player == null || !_player.IsFirstPerson || Readiness >= 1f || GameInput.MenuOpen)
            {
                return;
            }

            // Barra de recarga bajo el punto de mira.
            const float width = 36f;
            const float height = 3f;
            float x = 0.5f * (Screen.width - width);
            float y = 0.5f * Screen.height + 10f;
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, 0.85f);
            GUI.DrawTexture(new Rect(x, y, width * Readiness, height), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }

    /// <summary>Anillo en el suelo que marca una siega: se expande hasta el radio y se apaga.</summary>
    internal sealed class ScytheRing : MonoBehaviour
    {
        private const float LiftAboveGround = 0.06f;
        private const float StartRadiusFraction = 0.2f;

        private LineRenderer _line;
        private Vector3[] _directions;
        private float[] _groundOffsets;
        private Vector3 _center;
        private float _radius;
        private Color _color;
        private float _expandTime;
        private float _fadeTime;
        private float _age;

        public void Begin(LineRenderer line, Vector3 center, float radius, Color color, float expandTime, float fadeTime)
        {
            _line = line;
            _center = center;
            _radius = radius;
            _color = color;
            _expandTime = expandTime;
            _fadeTime = fadeTime;

            // El anillo sigue el relieve: altura del suelo bajo cada punto del borde, una sola vez.
            int count = line.positionCount;
            _directions = new Vector3[count];
            _groundOffsets = new float[count];
            for (int i = 0; i < count; i++)
            {
                float angle = 2f * Mathf.PI * i / count;
                _directions[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 edge = center + _directions[i] * radius;
                _groundOffsets[i] = Physics.Raycast(edge + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    ? hit.point.y - center.y
                    : 0f;
            }

            Apply();
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= _expandTime + _fadeTime)
            {
                Destroy(gameObject);
                return;
            }

            Apply();
        }

        private void Apply()
        {
            float expand = Mathf.Clamp01(_age / _expandTime);
            float eased = 1f - (1f - expand) * (1f - expand);
            float currentRadius = _radius * Mathf.Lerp(StartRadiusFraction, 1f, eased);
            float fade = Mathf.Clamp01((_age - _expandTime) / _fadeTime);

            for (int i = 0; i < _directions.Length; i++)
            {
                // Mientras crece, la altura se interpola entre el centro y la medida en el borde.
                float lift = _groundOffsets[i] * (currentRadius / _radius) + LiftAboveGround;
                _line.SetPosition(i, _center + _directions[i] * currentRadius + Vector3.up * lift);
            }

            Color color = _color;
            color.a *= 1f - fade;
            _line.startColor = color;
            _line.endColor = color;
        }
    }
}
