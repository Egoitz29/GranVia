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
    /// barrido que mata a los que hay delante, hasta un tope (<see cref="MaxVictims"/>), y arrastra los cuerpos hacia el lado del tajo.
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

        [Tooltip("Velocidad (m/s) a la que salen los cuerpos hacia el lado del tajo. Poca: la hoja corta y los deja caer casi en el sitio.")]
        [SerializeField, Min(0f)] private float sweepImpulse = 1.4f;

        [Tooltip("Tope de muertos por tajo sin contar el radio de la siega, que suma los suyos. Caen los más cercanos y centrados; los demás se libran. 0 = sin tope.")]
        [SerializeField, Min(0)] private int sweepVictims = 2;

        [Tooltip("Muertos que suma al tope cada metro de radio de la siega: con 2 y el radio de 1,5 m de la guadaña, 5 por tajo.")]
        [SerializeField, Min(0f)] private float sweepVictimsPerMeter = 2f;

        [Header("Mejoras (las fija UpgradeSystem)")]
        [Tooltip("Mantener pulsado para segar sin parar.")]
        [SerializeField] private bool holdToReap;

        [Tooltip("Eco de la guadaña: cada siega se repite un momento después en el mismo sitio, con su propio tope de muertos (el mismo que el tajo).")]
        [SerializeField] private bool reapEcho;

        [Tooltip("Segundos entre una siega y su eco.")]
        [SerializeField, Min(0.05f)] private float echoDelay = 0.45f;

        [Tooltip("Radio mínimo (m) del eco, para que también sirva cuando solo matas a uno.")]
        [SerializeField, Min(0f)] private float echoMinRadius = 1.5f;

        [Header("Efecto")]
        [SerializeField] private Color ringColor = new Color(0.85f, 0.9f, 1f, 0.9f);
        [SerializeField] private Color echoRingColor = new Color(0.45f, 0.36f, 0.62f, 0.85f);
        [SerializeField, Min(0.01f)] private float ringWidth = 0.12f;
        [Tooltip("Segundos que tarda el anillo en expandirse hasta el radio.")]
        [SerializeField, Min(0.01f)] private float ringExpandTime = 0.15f;
        [Tooltip("Segundos que tarda el anillo en apagarse después.")]
        [SerializeField, Min(0.01f)] private float ringFadeTime = 0.6f;

        /// <summary>Hasta dónde (m) busca la mano a los demás alrededor del tocado: base y lo que suma cada víctima.</summary>
        private const float HandRadius = 1.6f;
        private const float HandRadiusPerVictim = 0.2f;

        private FirstPersonPlayer _player;
        private DeathArmView _arm;
        private Entity _touchTarget;
        private float _readyTime;
        private float _recoverStart;
        private float _recoverEnd;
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

        /// <summary>La única que hay en la escena (null fuera del juego).</summary>
        public static ScytheAttack Instance { get; private set; }

        /// <summary>
        /// Tope de muertos de un tajo (y de su eco) con <paramref name="scytheRadius"/> metros de radio: crece con él, para
        /// que comprar radio siga mereciendo la pena entre la gente. 0 = sin tope.
        /// </summary>
        public int MaxVictims(float scytheRadius)
        {
            return sweepVictims <= 0 ? 0 : sweepVictims + Mathf.RoundToInt(sweepVictimsPerMeter * Mathf.Max(0f, scytheRadius));
        }

        /// <summary>Pruebas (DevCapture): cambia el tope en marcha.</summary>
        internal void SetVictimCap(int victims, float perMeter)
        {
            sweepVictims = victims;
            sweepVictimsPerMeter = perMeter;
        }

        /// <summary>
        /// Gente que muere con cada toque de la mano (el tocado y los más cercanos a él). 0 = la mano comparte radio y
        /// recarga con la guadaña (ver <see cref="GranVia.Gameplay.Upgrades.UpgradeStat.HandVictims"/>).
        /// </summary>
        public int HandVictims { get; set; }

        /// <summary>Recarga (s) de la mano cuando va por su cuenta (<see cref="HandVictims"/> &gt; 0).</summary>
        public float HandCooldown { get; set; }

        /// <summary>Metros de más del barrido de la guadaña (mejora compartida de cuerpo a cuerpo).</summary>
        public float ExtraReach { get; set; }

        private bool HandApart => HandVictims > 0;

        public bool KillsSingleTarget => HandApart || radius <= 0f;

        /// <summary>La siega ya tiene radio: la Muerte empuña la guadaña.</summary>
        public bool HasScythe => radius > 0f;

        /// <summary>Mantener pulsado siega cada vez que se recarga, sin hacer clic.</summary>
        public bool HoldToReap
        {
            get => holdToReap;
            set => holdToReap = value;
        }

        /// <summary>Cada siega se repite <c>echoDelay</c> segundos después en el mismo sitio.</summary>
        public bool ReapEcho
        {
            get => reapEcho;
            set => reapEcho = value;
        }

        /// <summary>
        /// 0 justo después de segar, 1 cuando se puede volver a segar. Solo cuenta la recarga de un golpe de verdad,
        /// no la pausa entre intentos de la siega continua.
        /// </summary>
        public float Readiness => _recoverEnd <= _recoverStart ? 1f : Mathf.Clamp01((Time.time - _recoverStart) / (_recoverEnd - _recoverStart));

        /// <summary>Momento (<c>Time.time</c>) en que terminó, o terminará, la última recarga.</summary>
        public float RecoveredAt => _recoverEnd;

        private void BeginRecovery(float duration)
        {
            _readyTime = Time.time + duration;
            _recoverStart = Time.time;
            _recoverEnd = _readyTime;
        }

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
            HearScythe();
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
            if (firstPerson && view != null && Arsenal.Instance.WieldsScythe)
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

        /// <summary>Que suene al sacarla: entra barriendo y la izquierda agarra el mástil.</summary>
        private static void HearScythe()
        {
            Arsenal arsenal = Arsenal.Instance;
            ScytheRig scythe = arsenal != null && arsenal.View != null ? arsenal.View.Scythe : null;
            if (scythe != null)
            {
                scythe.Swept ??= arsenal.Sounds.ScytheDraw;
                scythe.Grabbed ??= arsenal.Sounds.ScytheGrab;
            }
        }

        private int _swings;

        /// <summary>Lanza el barrido. Con recargas muy cortas la animación se acelera, pero no baja de un tercio de segundo.</summary>
        internal void StartSwing(WeaponView view)
        {
            float duration = Mathf.Clamp(cooldown * 1.15f, 0.34f, 0.8f);
            BeginRecovery(Mathf.Max(cooldown, 0.05f));
            float tilt = (_swings++ % 3) switch { 0 => -6f, 1 => 16f, _ => -20f };
            _lastTilt = tilt;
            Arsenal.Instance.Sounds.SwingBlade();
            view.Swing(duration, tilt, OnSwingHit);
        }

        private float _lastTilt;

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
            float length = sweepReach + radius + ExtraReach;
            float halfAngle = sweepHalfAngle;
            bool someone = CrowdCommands.TryFindAgentInCone(feet, forward, length, halfAngle, out _, out _, centered: true);

            // El plano del tajo: el del barrido, inclinado como la hoja (y algo más, para que la raya se lea en diagonal).
            Vector3 sweep = -eye.right;
            Vector3 cutNormal = Quaternion.AngleAxis(_lastTilt * CutTiltGain, forward) * Vector3.up;

            // Por dónde pasa la hoja: por el punto de mira, inclinada como la hoja. A cada uno se le corta donde ese plano
            // cruza su cuerpo: apuntando al cuello salta la cabeza, al pecho se parte y a las rodillas pierde las piernas.
            Vector3 bladeNormal = Quaternion.AngleAxis(_lastTilt, eye.forward) * eye.up;
            CrowdCommands.KillInArc(feet, forward, length, halfAngle, sweep, sweepImpulse, feet.y + 1.1f, cutNormal,
                eye.position, bladeNormal, maxVictims: MaxVictims(radius));
            if (someone)
            {
                Arsenal.Instance.Sounds.CutBody();
                Arsenal.Instance.View.Scythe.Stain(CountInArc(feet, forward, length, halfAngle, MaxVictims(radius))); // Una mancha más por cada muerto.
                _player.AddRecoil(0.25f, -0.8f);
            }

            if (reapEcho)
            {
                _echoes.Add((Time.time + echoDelay, feet + forward * (length * 0.55f), Mathf.Max(radius, echoMinRadius)));
            }
        }

        private readonly List<Vector4> _near = new List<Vector4>();

        /// <summary>Cuántos siega el tajo: los vivos del sector, hasta su tope (la orden de matar no lo dice, va a la cola de la multitud).</summary>
        private int CountInArc(Vector3 feet, Vector3 forward, float length, float halfAngle, int maxVictims)
        {
            int count = 0;
            CrowdCommands.CollectLivingInRadius(feet, length, _near);
            foreach (Vector4 agent in _near)
            {
                var offset = new Vector3(agent.x - feet.x, 0f, agent.z - feet.z);
                if (offset.magnitude < 0.7f || Vector3.Angle(forward, offset) <= halfAngle)
                {
                    count++;
                }
            }

            return maxVictims > 0 ? Mathf.Min(count, maxVictims) : count;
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

        /// <summary>Pruebas (DevCapture): un toque de verdad con la mano, como un clic (con sus víctimas y su recarga).</summary>
        internal bool DebugTouch()
        {
            return Time.time >= _readyTime && Camera.main != null && EnsureArm() && TryStartTouch(Camera.main, true);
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
        /// Aplica el golpe en <paramref name="center"/>: mata a <paramref name="agent"/> y, con radio,
        /// a los que le rodean. Devuelve false si no ha matado (fallo sin radio).
        /// Con <paramref name="touch"/>, a <paramref name="agent"/> se le vuelve gris desde ese punto.
        /// </summary>
        private bool Strike(Entity agent, Vector3 center, Vector3? touch = null)
        {
            bool touched = touch.HasValue && agent != Entity.Null && CrowdCommands.KillWithTouch(agent, touch.Value);

            // Sin la mejora de radio solo cuenta acertar a alguien (y solo cae él).
            if (KillsSingleTarget && !touched && (agent == Entity.Null || !CrowdCommands.Kill(agent, bloodless: true)))
            {
                return false;
            }

            if (HandApart)
            {
                StrikeByHand(center);
                return true;
            }

            float killRadius = radius;
            if (killRadius > 0f)
            {
                CrowdCommands.KillInRadius(center, killRadius, bloodless: true);
            }

            // Matar a uno solo no deja aro en el suelo (ya se ve la tinta en el cuerpo); con radio, el aro marca hasta dónde llega.
            if (killRadius > 0f)
            {
                SpawnRing(center, killRadius, ringColor);
            }
            BeginRecovery(cooldown);
            if (reapEcho)
            {
                _echoes.Add((Time.time + echoDelay, center, Mathf.Max(killRadius, echoMinRadius)));
            }

            return true;
        }

        /// <summary>La mano por su cuenta: además del tocado caen los más cercanos a él, hasta <see cref="HandVictims"/>. Sin eco, que es de la guadaña.</summary>
        private void StrikeByHand(Vector3 center)
        {
            if (HandVictims > 1)
            {
                float reachAround = HandRadius + HandRadiusPerVictim * HandVictims;
                CrowdCommands.KillInRadius(center, reachAround, bloodless: true, maxVictims: HandVictims - 1);
                SpawnRing(center, reachAround, echoRingColor);
            }

            BeginRecovery(HandCooldown);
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
                CrowdCommands.KillInRadius(center, echoRadius, bloodless: true, maxVictims: MaxVictims(radius));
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

        // La recarga se pinta en el punto de mira (FirstPersonPlayer): un anillo que se llena alrededor del punto.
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
