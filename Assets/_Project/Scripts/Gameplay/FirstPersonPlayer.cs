using GranVia.CameraControl;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>Dónde estaba el jugador al guardar (la altura la da el suelo) y hacia dónde miraba.</summary>
    [System.Serializable]
    public struct PlayerPlace
    {
        public bool known;
        public float x;
        public float z;
        public float yaw;
        public float pitch;
    }

    /// <summary>
    /// La Muerte en primera persona: camina por la calle siguiendo el relieve (CharacterController
    /// sobre los colliders del suelo y los edificios) y mira con el ratón.
    ///
    /// Controles:
    ///  - WASD: andar · Shift: correr · ratón: mirar.
    ///  - Esc: soltar el ratón · clic: volver a capturarlo.
    ///  - F: cambiar a la cámara libre de depuración (no en el juego final) (<see cref="FreeFlyCamera"/>) y volver.
    ///  - Shift + F (en la cámara libre): traer al jugador bajo la cámara y volver a primera persona.
    ///
    /// Se crea solo al cargar la escena si no hay uno; no hace falta añadirlo a mano.
    /// Usa la cámara principal: en primera persona la coloca en sus ojos cada frame.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonPlayer : MonoBehaviour
    {
        private const float MaxPitch = 85f;
        private const float GroundProbeHeight = 500f;

        /// <summary>Si cae por debajo de esto (fuera del mapa), vuelve a la calle.</summary>
        private const float FallResetDepth = 50f;

        [Header("Cuerpo")]
        [SerializeField, Min(0.5f)] private float height = 1.8f;
        [SerializeField, Min(0.1f)] private float radius = 0.3f;
        [SerializeField, Min(0.5f)] private float eyeHeight = 1.7f;

        [Header("Movimiento")]
        [SerializeField, Min(0.1f)] private float walkSpeed = 2.2f;
        [SerializeField, Min(0.1f)] private float runSpeed = 5.5f;
        [Tooltip("Rapidez con la que alcanza la velocidad deseada: mayor = respuesta más inmediata.")]
        [SerializeField, Min(0.1f)] private float acceleration = 10f;
        [SerializeField, Min(0f)] private float gravity = 20f;

        [Header("Mirar")]
        [Tooltip("Grados por píxel de movimiento del ratón, con la sensibilidad de los ajustes al 100 %.")]
        [SerializeField, Min(0.001f)] private float lookSensitivity = 0.1f;

        [Header("Inicio")]
        [Tooltip("Metros desde el principio de la calle (oeste) donde aparece.")]
        [SerializeField, Min(0f)] private float startDistanceAlongStreet = 71f;

        private CharacterController _controller;
        private Camera _camera;
        private FreeFlyCamera _freeFly;
        private bool _firstPerson = true;
        private bool _placed;
        private Vector3 _velocity;
        private float _yaw;
        private float _pitch;

        private float _speedMultiplier = 1f;

        // Retroceso (grados; una parte se queda y el resto vuelve solo) y sacudida de las explosiones (0..1).
        private Vector2 _recoil;
        private float _shake;

        // Sensaciones de la cámara: solo mueven los ojos y abren el plano; nunca giran la vista, así que no tocan la puntería.
        private const float BobHeight = 0.022f; // Lo que baja en cada paso (m), andando o corriendo.
        private const float BobSide = 0.011f; // Lo que se mece a cada lado (m), una vez cada dos pasos.
        private const float WalkCadence = 1.8f; // Pasos por segundo. Fijos: con «Zancada» la zancada se alarga, no se acelera.
        private const float RunCadence = 2.4f;
        private const float LandingFreeSpeed = 2.5f; // Caer más despacio que esto no se nota (cuestas y baches).
        private const float LandingPush = 0.85f;
        private const float LandingMaxPush = 3f; // Hunde unos 8 cm como mucho; un bordillo, algo más de 1.
        private const float LandingStiffness = 14f;
        private const float RunViewWiden = 0.07f; // Cuánto se abre el plano corriendo (unos 3 grados en vertical).
        private const float KillPulseTime = 0.2f;

        private float _stepPhase;
        private float _bobWeight;
        private float _dip; // Metros por debajo de la altura normal de los ojos.
        private float _dipSpeed;
        private float _runView; // 0..1
        private const float DriveViewWiden = 0.16f; // Y cuando tira de él la motosierra (ver Drive).
        private float _driveView; // 0..1
        private float _killPulse; // 1 al matar, y se apaga: el punto de mira da un salto.
        private SoulBank _bank;

        // Lo que aún no se ha hecho en una partida nueva: manda en la línea de ayuda.
        private const float NewcomerCheck = 0.25f;
        private float _nextNewcomerCheck;
        private bool _noKills;
        private bool _firstUpgradeReady; // Sin ninguna mejora y con almas para comprar una.

        /// <summary>Por dónde va el paso (radianes): 2π por pisada, 4π por zancada (izquierda y derecha). Lo siguen los brazos (<see cref="StepSway"/>).</summary>
        internal float StepPhase => _stepPhase;

        /// <summary>0..1: cuánto anda (0 quieto o en el aire).</summary>
        internal float StepWeight => _bobWeight;

        /// <summary>0..1: cuánto corre, suavizado; no crece con las mejoras de velocidad.</summary>
        internal float RunWeight => _runView;

        /// <summary>El arma levanta la vista: <paramref name="up"/> y <paramref name="side"/> en grados.</summary>
        public void AddRecoil(float up, float side)
        {
            Rumble.Recoil(new Vector2(up, side).magnitude);
            _recoil += new Vector2(up, side) * 0.75f;
            _recoil.x = Mathf.Min(_recoil.x, 9f);
            _pitch = Mathf.Clamp(_pitch - up * 0.16f, -MaxPitch, MaxPitch);
            _yaw += side * 0.16f;
        }

        /// <summary>
        /// Sacude la vista (una explosión cerca = 1). Con <paramref name="ceiling"/>, las sacudidas seguidas no se
        /// acumulan por encima de ese nivel (ni bajan la que ya hubiera).
        /// </summary>
        public void AddShake(float amount, float ceiling = 1f)
        {
            Rumble.Shake(Mathf.Min(amount, ceiling));
            _shake = Mathf.Max(_shake, Mathf.Min(_shake + amount, Mathf.Clamp01(ceiling)));
        }

        /// <summary>Mantiene la sacudida como mínimo en este nivel (la motosierra en marcha).</summary>
        public void HoldShake(float level)
        {
            Rumble.Hold(level);
            _shake = Mathf.Max(_shake, level);
        }

        /// <summary>Gira al jugador esos grados (positivo, a la derecha).</summary>
        public void Turn(float degrees) => _yaw += degrees;

        /// <summary>0..1: lo que frena al andar (la motosierra mordiendo).</summary>
        public float Slowdown { get; set; }

        /// <summary>Lo que tira de él hacia donde mira (m/s); 0, anda como siempre. La motosierra con «Sin frenos».</summary>
        internal float Drive { get; set; }

        /// <summary>Lo que se mueve de verdad por el suelo (m/s): contra una pared, casi nada.</summary>
        internal float GroundSpeed => new Vector2(_controller.velocity.x, _controller.velocity.z).magnitude;

        private Vector3 _dashTo;
        private float _dashLeft;

        /// <summary>Se desliza hasta ahí en <paramref name="seconds"/>, sin atravesar paredes («La visita»).</summary>
        internal void Dash(Vector3 feet, float seconds)
        {
            _dashTo = feet;
            _dashLeft = Mathf.Max(0.02f, seconds);
        }

        public bool IsFirstPerson => _firstPerson;

        /// <summary>La cámara libre está activa: no se dibuja nada de interfaz.</summary>
        public static bool FreeCameraActive { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => FreeCameraActive = false;

        /// <summary>Factor sobre la velocidad al andar y al correr (la mejora «Zancada» lo sube).</summary>
        public float SpeedMultiplier
        {
            get => _speedMultiplier;
            set => _speedMultiplier = Mathf.Max(0.1f, value);
        }

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<FirstPersonPlayer>() != null)
            {
                return;
            }

            var player = new GameObject("Jugador")
            {
                // Que los rayos de apuntar (clic, J) no choquen con su propia cápsula.
                layer = LayerMask.NameToLayer("Ignore Raycast"),
            };
            player.AddComponent<CharacterController>();
            player.AddComponent<FirstPersonPlayer>();
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _controller.height = height;
            _controller.radius = radius;
            _controller.center = new Vector3(0f, 0.5f * height, 0f);
            _controller.stepOffset = 0.45f;
            _controller.slopeLimit = 50f;
            _controller.skinWidth = 0.04f;

            // Los muertos no le estorban: ni tropieza con ellos ni se sube encima. Solo a él: el mobiliario de la calle
            // (StreetDresser) va en su misma capa, y ahí los cuerpos sí se apoyan.
            _controller.excludeLayers = 1 << CrowdRagdoll.BodyLayer;
        }

        private void Start()
        {
            _camera = Camera.main;
            _freeFly = _camera != null ? _camera.GetComponent<FreeFlyCamera>() : null;
            SetFirstPerson(true);
            GameSettings.Changed += ApplyFieldOfView;
            ApplyFieldOfView();
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= ApplyFieldOfView;
            if (_bank != null)
            {
                _bank.SoulsGained -= OnSoulsGained;
            }
        }

        private void ApplyFieldOfView()
        {
            if (_camera != null)
            {
                // El de los ajustes y, corriendo, algo más. Los brazos se ven siempre igual: DeathArmView.Lens.
                float half = Mathf.Tan(0.5f * GameSettings.VerticalFieldOfView * Mathf.Deg2Rad) * (1f + RunViewWiden * _runView + DriveViewWiden * _driveView);
                _camera.fieldOfView = 2f * Mathf.Rad2Deg * Mathf.Atan(half);
            }
        }

        private void OnDisable()
        {
            SetCursorLocked(false);
            ResetFeel();
            CrowdCommands.SetPlayerObstacle(transform.position, Vector3.zero, radius, false);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (_bank == null && SoulBank.Instance != null)
            {
                _bank = SoulBank.Instance;
                _bank.SoulsGained += OnSoulsGained;
            }

            _killPulse = Mathf.MoveTowards(_killPulse, 0f, Time.deltaTime / KillPulseTime);
            CheckNewcomer();

            if (!_placed)
            {
                // Hasta saber dónde está la calle no se mueve (si no, caería al vacío).
                _placed = TryPlaceAtStreetStart();
                if (!_placed)
                {
                    return;
                }
            }

            if (GameInput.AtMenu)
            {
                return; // Espera donde está hasta que se entre en la partida.
            }

            if (GameInput.DevKeys && keyboard != null && keyboard.fKey.wasPressedThisFrame && !GameInput.MenuOpen)
            {
                if (!_firstPerson && keyboard.shiftKey.isPressed)
                {
                    TeleportBelowCamera();
                }

                SetFirstPerson(!_firstPerson);
            }

            if (!_firstPerson)
            {
                return;
            }

            // Con un menú abierto el ratón es para el menú: ni se mira ni se recaptura el cursor.
            if (!GameInput.MenuOpen)
            {
                HandleCursor(mouse);
                if (!GameInput.WheelOpen)
                {
                    HandleLook(mouse);
                }
            }

            if (!GameInput.Paused)
            {
                HandleMovement(SentenceSkill.Frozen ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : Time.deltaTime);
            }
        }

        private void LateUpdate()
        {
            // Los peatones esquivan al jugador y se apartan a su paso (también en cámara libre:
            // su cuerpo sigue en la calle).
            CrowdCommands.SetPlayerObstacle(transform.position, GameInput.AtMenu ? Vector3.zero : _controller.velocity, radius, _placed && isActiveAndEnabled);

            if (!_firstPerson || _camera == null || GameInput.AtMenu) // En el menú de inicio la cámara la lleva MenuBackdrop.
            {
                return;
            }

            Vector3 feel = UpdateFeel(Time.deltaTime);
            _camera.transform.SetPositionAndRotation(
                transform.position + Vector3.up * eyeHeight + feel,
                Quaternion.Euler(Mathf.Clamp(_pitch - _recoil.x, -89f, 89f), _yaw + _recoil.y, 0f) * ShakeRotation());
        }

        private Quaternion ShakeRotation()
        {
            _recoil *= Mathf.Exp(-9f * Time.deltaTime);
            _shake = Mathf.MoveTowards(_shake, 0f, Time.deltaTime * 1.6f);
            if (_shake <= 0f)
            {
                return Quaternion.identity;
            }

            float time = Time.time * 22f;
            float strength = _shake * _shake * 3.2f;
            return Quaternion.Euler(
                (Mathf.PerlinNoise(time, 0.3f) - 0.5f) * 2f * strength,
                (Mathf.PerlinNoise(time, 5.7f) - 0.5f) * 2f * strength,
                (Mathf.PerlinNoise(time, 9.1f) - 0.5f) * 2f * strength);
        }

        // ------------------------------------------------------------ Sensaciones

        /// <summary>Lo que se apartan los ojos de su sitio (m): el paso al andar y el hundimiento al caer. También abre el plano al correr.</summary>
        private Vector3 UpdateFeel(float deltaTime)
        {
            Vector3 velocity = GameInput.Paused ? Vector3.zero : _controller.velocity;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            float walk = walkSpeed * _speedMultiplier;
            float running = Mathf.Clamp01((speed - walk) / Mathf.Max(0.1f, (runSpeed - walkSpeed) * _speedMultiplier));

            _stepPhase = Mathf.Repeat(_stepPhase + Mathf.Lerp(WalkCadence, RunCadence, _runView) * 2f * Mathf.PI * deltaTime, 4f * Mathf.PI);
            float weight = _controller.isGrounded ? Mathf.Clamp01(speed / Mathf.Max(0.1f, walk)) : 0f;
            _bobWeight = Mathf.MoveTowards(_bobWeight, weight, deltaTime * 4f);

            // Muelle con el amortiguamiento justo (solución exacta: igual a cualquier FPS): baja, vuelve y no rebota.
            float push = _dipSpeed + LandingStiffness * _dip;
            float decay = Mathf.Exp(-LandingStiffness * deltaTime);
            _dip = (_dip + push * deltaTime) * decay;
            _dipSpeed = push * decay - LandingStiffness * _dip;

            float view = Mathf.Lerp(_runView, running, 1f - Mathf.Exp(-5f * deltaTime));
            view = Mathf.Abs(view - running) < 0.002f ? running : view;
            if (view != _runView)
            {
                _runView = view;
                ApplyFieldOfView();
            }

            float driving = Mathf.Clamp01((Drive - 7f) / 9f);
            float pulled = Mathf.Lerp(_driveView, driving, 1f - Mathf.Exp(-4f * deltaTime));
            pulled = Mathf.Abs(pulled - driving) < 0.002f ? driving : pulled;
            if (pulled != _driveView)
            {
                _driveView = pulled;
                ApplyFieldOfView();
            }

            Vector3 side = Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;
            return side * (Mathf.Sin(0.5f * _stepPhase) * BobSide * _bobWeight)
                   + Vector3.down * ((0.5f - 0.5f * Mathf.Cos(_stepPhase)) * BobHeight * _bobWeight + _dip);
        }

        /// <summary>Sin primera persona (cámara libre, final) la cámara queda con el campo de visión de los ajustes.</summary>
        private void ResetFeel()
        {
            _bobWeight = 0f;
            _dip = 0f;
            _dipSpeed = 0f;
            _runView = 0f;
            _driveView = 0f;
            ApplyFieldOfView();
        }

        /// <summary>Un salto por muerte; con muertes seguidas (el aura, la oleada) espera a que baje, para que no se quede fijo.</summary>
        private void OnSoulsGained(double amount)
        {
            if (amount > 0 && _killPulse < 0.3f)
            {
                _killPulse = 1f;
            }
        }

        // ------------------------------------------------------------ Modos

        private void SetFirstPerson(bool firstPerson)
        {
            _firstPerson = firstPerson;
            GranVia.Crowd.CrowdDetailLevelSystem.FreeCamera = !firstPerson;
            FreeCameraActive = !firstPerson;
            if (_freeFly != null)
            {
                _freeFly.enabled = !firstPerson;
            }

            if (firstPerson)
            {
                SetCursorLocked(true);
                _velocity = Vector3.zero;
            }
            else
            {
                // La cámara libre empieza donde estaban los ojos del jugador.
                SetCursorLocked(false);
                ResetFeel();
            }
        }

        private void TeleportBelowCamera()
        {
            if (_camera == null)
            {
                return;
            }

            Vector3 cameraPosition = _camera.transform.position;
            if (TryFindGround(new Vector2(cameraPosition.x, cameraPosition.z), out Vector3 ground))
            {
                Teleport(ground);
            }

            Vector3 forward = _camera.transform.forward;
            if (new Vector2(forward.x, forward.z).sqrMagnitude > 1e-4f)
            {
                _yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            }

            _pitch = 0f;
        }

        /// <summary>Coloca al jugador en un punto de la calle mirando hacia donde se diga (capturas).</summary>
        /// <summary>Mira hacia ese giro y cabeceo sin moverse (pruebas: apuntar a la gente).</summary>
        public void DebugAim(float yaw, float pitch)
        {
            _yaw = yaw;
            _pitch = Mathf.Clamp(pitch, -MaxPitch, MaxPitch);
        }

        public float DebugYaw => _yaw;

        public bool DebugPlace(float x, float z, float yaw, float pitch)
        {
            if (!TryFindGround(new Vector2(x, z), out Vector3 ground))
            {
                return false;
            }

            Teleport(ground);
            _placed = true;
            _yaw = yaw;
            _pitch = pitch;
            if (!_firstPerson)
            {
                SetFirstPerson(true);
            }

            return true;
        }

        /// <summary>Cámara suelta en un punto del aire, quieta (capturas).</summary>
        public void DebugCamera(Vector3 position, float yaw, float pitch)
        {
            SetFirstPerson(false);
            if (_freeFly != null)
            {
                _freeFly.enabled = false;
            }

            _camera.transform.SetPositionAndRotation(position, Quaternion.Euler(pitch, yaw, 0f));
        }

        // ------------------------------------------------------------ Colocación

        /// <summary>
        /// Al principio de la calle, en el centro, mirando a lo largo de ella. Espera a que la
        /// multitud (que conoce el área transitable) exista; hasta entonces no hace nada.
        /// </summary>
        private bool TryPlaceAtStreetStart()
        {
            if (!CrowdCommands.TryGetWalkableBounds(out Rect bounds))
            {
                return false;
            }

            float x = Mathf.Min(bounds.xMin + startDistanceAlongStreet, bounds.center.x);
            if (!TryFindGround(new Vector2(x, bounds.center.y), out Vector3 ground))
            {
                return false;
            }

            Teleport(ground);
            _yaw = 90f; // La calle va de oeste a este (+X).
            _pitch = 0f;
            return true;
        }

        /// <summary>Dónde está y hacia dónde mira, para la partida guardada.</summary>
        public PlayerPlace CurrentPlace => new PlayerPlace
        {
            known = _placed,
            x = transform.position.x,
            z = transform.position.z,
            yaw = Mathf.Repeat(_yaw, 360f),
            pitch = _pitch,
        };

        /// <summary>Dónde tiene los ojos y hacia dónde mira (sin pasos ni sacudidas). Falso si aún no está en la calle.</summary>
        internal bool TryGetEyes(out Vector3 position, out float yaw, out float pitch)
        {
            position = transform.position + Vector3.up * eyeHeight;
            yaw = _yaw;
            pitch = _pitch;
            return _placed;
        }

        /// <summary>Vuelve al punto en el que se dejó la partida. Si no se sabe, o ya no cae en la calle, se queda donde está.</summary>
        public void ReturnTo(PlayerPlace place)
        {
            var point = new Vector2(place.x, place.z);
            if (!place.known || !CrowdCommands.TryGetWalkableBounds(out Rect bounds) || !bounds.Contains(point)
                || !TryFindGround(point, out Vector3 ground))
            {
                return;
            }

            Teleport(ground);
            _placed = true;
            _yaw = place.yaw;
            _pitch = Mathf.Clamp(place.pitch, -MaxPitch, MaxPitch);
        }

        private void Teleport(Vector3 feet)
        {
            _controller.enabled = false;
            transform.position = feet + Vector3.up * 0.05f;
            _controller.enabled = true;
            _velocity = Vector3.zero;
        }

        /// <summary>
        /// Suelo bajo un punto: el primer impacto desde arriba que no sea un tejado (se ignoran los
        /// impactos en edificios buscando de nuevo justo por debajo).
        /// </summary>
        internal bool TryFindGround(Vector2 xz, out Vector3 ground)
        {
            var origin = new Vector3(xz.x, GroundProbeHeight, xz.y);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 2f * GroundProbeHeight, ~0, QueryTriggerInteraction.Ignore);
            float lowest = float.MaxValue;
            ground = default;
            foreach (RaycastHit hit in hits)
            {
                // El suelo es el impacto más bajo: los tejados quedan por encima.
                if (hit.collider.gameObject != gameObject && hit.point.y < lowest)
                {
                    lowest = hit.point.y;
                    ground = hit.point;
                }
            }

            return lowest < float.MaxValue;
        }

        // ------------------------------------------------------------ Control

        /// <summary>El ratón solo se suelta en los menús (Esc abre el de pausa, <see cref="PauseMenu"/>); si anda suelto, un clic lo captura.</summary>
        private void HandleCursor(Mouse mouse)
        {
            if (Cursor.lockState != CursorLockMode.Locked && Application.isFocused && ((mouse != null && mouse.leftButton.wasPressedThisFrame) || Controls.PadActive))
            {
                SetCursorLocked(true);
            }
        }

        private void HandleLook(Mouse mouse)
        {
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                return;
            }

            Vector2 delta = Controls.PadLook * AimAssist.Factor(_camera);
            if (mouse != null)
            {
                delta += mouse.delta.ReadValue() * (lookSensitivity * GameSettings.Sensitivity);
            }

            _yaw += delta.x;
            _pitch = Mathf.Clamp(_pitch - delta.y, -MaxPitch, MaxPitch);
        }

        private void HandleMovement(float deltaTime)
        {
            if (_dashLeft > 0f)
            {
                Vector3 rest = Vector3.ProjectOnPlane(_dashTo - transform.position, Vector3.up);
                Vector3 step = rest * Mathf.Clamp01(deltaTime / _dashLeft);
                _dashLeft -= deltaTime;
                _velocity = new Vector3(0f, -2f, 0f);
                _controller.Move(step + Vector3.down * (0.05f + 0.4f * step.magnitude)); // Pegado al suelo en las cuestas.
                return;
            }

            Vector2 input = Controls.Move;

            // Solo cuenta la orientación horizontal: mirar arriba o abajo no cambia hacia dónde se anda.
            Quaternion facing = Quaternion.Euler(0f, _yaw, 0f);
            float speed = (Controls.RunHeld ? runSpeed : walkSpeed) * _speedMultiplier * (1f - Mathf.Clamp01(Slowdown));
            Vector3 desired = facing * new Vector3(input.x, 0f, input.y) * speed;
            if (Drive > 0f)
            {
                desired = facing * new Vector3(input.x * 0.3f, 0f, 1f) * Drive;
            }

            float blend = 1f - Mathf.Exp(-acceleration * deltaTime);
            _velocity.x = Mathf.Lerp(_velocity.x, desired.x, blend);
            _velocity.z = Mathf.Lerp(_velocity.z, desired.z, blend);

            // Pegado al suelo al bajar cuestas; si no lo toca, cae.
            bool airborne = !_controller.isGrounded;
            _velocity.y = airborne ? _velocity.y - gravity * deltaTime : -2f;

            _controller.Move(_velocity * deltaTime);
            if (airborne && _controller.isGrounded && -_velocity.y > LandingFreeSpeed)
            {
                _dipSpeed = Mathf.Min(_dipSpeed + (-_velocity.y - LandingFreeSpeed) * LandingPush, LandingMaxPush);
            }

            if (transform.position.y < -FallResetDepth)
            {
                _placed = TryPlaceAtStreetStart();
            }
        }

        // ------------------------------------------------------------ Interfaz

        private void OnGUI()
        {
            if (GameInput.MenuOpen)
            {
                return; // El árbol de mejoras tapa la pantalla: ni punto de mira ni ayuda.
            }

            if (!_firstPerson)
            {
                return; // Cámara libre: pantalla limpia, sin interfaz.
            }

            // Punto de mira: el clic y la J apuntan al centro de la pantalla. Un punto de hueso con su borde de tinta.
            if (Event.current.type == EventType.Repaint && !GameInput.WheelOpen && HudPainter.Begin())
            {
                float u = HudPainter.Unit;
                bool gun = Arsenal.Instance != null && Arsenal.Instance.UsingGun;
                float kill = _killPulse * _killPulse;
                float size = (gun ? 4f : 5f) * (1f + 0.8f * kill) * u;
                var center = new Vector2(0.5f * Screen.width, 0.5f * Screen.height);
                HudPainter.Sprite(Upgrades.Tree.TreeSprite.Medallion, center, size + 3.5f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.6f));
                HudPainter.Sprite(Upgrades.Tree.TreeSprite.Medallion, center, size,
                    HudPainter.WithAlpha(Color.Lerp(HudPainter.Bone, gun ? HudPainter.Ember : HudPainter.Violet, kill), 0.95f));
                if (!gun)
                {
                    DrawReapRing(center, u);
                }

                HudPainter.End();
            }

            if (Event.current.type != EventType.Repaint)
            {
                return; // Una etiqueta solo pinta en Repaint: en los demás eventos (Layout, ratón...) era trabajo perdido.
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                DrawHint(null, Loc.T("Clic para mirar con el ratón", "Click to look around with the mouse"));
                return;
            }

            DrawHint(_firstUpgradeReady ? Controls.Hint(Loc.T("[Tab] elige tu primera mejora", "[Tab] pick your first upgrade")) : null,
                Controls.Hint(Hint(_noKills ? Loc.T("[Clic] segar a alguien de cerca   ", "[Click] reap someone up close   ") : PrimaryHint(), GeneralHint())));
        }

        /// <summary>Lo que vale con cualquier cosa en la mano. La rueda solo sale cuando ya hay algo que elegir en ella.</summary>
        private string GeneralHint()
        {
            Arsenal arsenal = Arsenal.Instance;
            if (arsenal != null && arsenal.HasAnyWeapon)
            {
                return _firstUpgradeReady ? Loc.T("[E] armas   [Esc] pausa", "[E] weapons   [Esc] pause")
                    : Loc.T("[E] armas   [Tab] mejoras   [Esc] pausa", "[E] weapons   [Tab] upgrades   [Esc] pause");
            }

            if (arsenal != null && (arsenal.ScytheOwned || Arsenal.FreeWeapons))
            {
                return Loc.T("[E] armas   [Tab] mejoras   [WASD] andar   [Shift] correr   [Esc] pausa", "[E] weapons   [Tab] upgrades   [WASD] walk   [Shift] run   [Esc] pause");
            }

            return _firstUpgradeReady ? Loc.T("[WASD] andar   [Shift] correr   [Esc] pausa", "[WASD] walk   [Shift] run   [Esc] pause")
                : Loc.T("[WASD] andar   [Shift] correr   [Tab] mejoras   [Esc] pausa", "[WASD] walk   [Shift] run   [Tab] upgrades   [Esc] pause");
        }

        /// <summary>
        /// Unas pocas veces por segundo: si aún no ha matado a nadie y si ya puede comprar su primera mejora. Eso último
        /// suena una vez. Con una mejora comprada, o mientras se carga la partida, nada de esto sale.
        /// </summary>
        private void CheckNewcomer()
        {
            if (Time.unscaledTime < _nextNewcomerCheck)
            {
                return;
            }

            _nextNewcomerCheck = Time.unscaledTime + NewcomerCheck;
            bool loaded = SaveGame.Instance != null && SaveGame.Instance.Loaded;
            bool ready = loaded && CanBuyFirstUpgrade();
            _noKills = loaded && !Arsenal.FreeWeapons && _bank != null && _bank.TotalEarned <= 0;
            if (ready && !_firstUpgradeReady && !GameInput.MenuOpen && Upgrades.UpgradeTreeMenu.Instance != null)
            {
                Upgrades.UpgradeTreeMenu.Instance.Audio?.Reveal();
            }

            _firstUpgradeReady = ready;
        }

        private static bool CanBuyFirstUpgrade()
        {
            Upgrades.UpgradeSystem upgrades = Upgrades.UpgradeSystem.Instance;
            if (upgrades == null || upgrades.Catalog == null)
            {
                return false;
            }

            bool any = false;
            foreach (Upgrades.UpgradeDefinition upgrade in upgrades.Catalog.Upgrades)
            {
                if (upgrades.GetLevel(upgrade) > 0)
                {
                    return false;
                }

                any |= upgrade != null && upgrades.GetAvailability(upgrade) == Upgrades.UpgradeAvailability.Available;
            }

            return any;
        }

        // La ayuda de abajo, unida solo cuando cambia alguno de sus trozos (son textos fijos): antes se concatenaba en
        // cada evento de OnGUI, varias veces por frame.
        private string _hintPrimary;
        private string _hintRest;
        private string _hint;

        private string Hint(string primary, string rest)
        {
            if (_hint == null || !ReferenceEquals(primary, _hintPrimary) || !ReferenceEquals(rest, _hintRest))
            {
                _hintPrimary = primary;
                _hintRest = rest;
                _hint = primary + rest;
            }

            return _hint;
        }

        private const float ReapRingRadius = 15f;

        /// <summary>Grosor (a 1080 de alto) del trazo donde la pluma va de canto ancho y donde va de filo.</summary>
        private const float ReapRingThick = 9f;
        private const float ReapRingThin = 3.5f;

        /// <summary>
        /// Inclinación de la pluma, en los grados del arco (0 arriba, sentido horario): el trazo adelgaza arriba a la
        /// izquierda y abajo a la derecha, como la «o» de la letra gótica del HUD.
        /// </summary>
        private const float ReapRingNib = 135f;

        /// <summary>Segundos del destello del anillo al completarse la recarga.</summary>
        private const float ReapRingFlash = 0.14f;

        private ScytheAttack _scythe;

        /// <summary>
        /// La recarga de la mano, la guadaña o el cuchillo: un anillo alrededor del punto que se llena en el sentido de las agujas
        /// del reloj desde arriba, trazado como la letra del HUD (pluma ancha: gruesos y finos, la cola afilada y un
        /// rombo de tinta en la punta, como en las barras). Aparece con un pequeño salto y, al cerrarse, se abre y se desvanece.
        /// </summary>
        private void DrawReapRing(Vector2 center, float u)
        {
            _scythe = _scythe != null ? _scythe : FindAnyObjectByType<ScytheAttack>();
            if (_scythe == null)
            {
                return;
            }

            // Con el cuchillo en la mano, lo que falta para la siguiente puñalada.
            Knife knife = Arsenal.Instance != null && Arsenal.Instance.UsingKnife ? Arsenal.Instance.Knife : null;
            float readiness = knife != null ? knife.Readiness : _scythe.Readiness;
            float radius = ReapRingRadius * u;
            float thick = ReapRingThick * u;
            float thin = ReapRingThin * u;
            float outline = 3f * u;
            if (readiness < 1f)
            {
                float pop = Mathf.Clamp01(readiness / 0.12f);
                float scale = Mathf.Lerp(0.6f, 1f, 1f - (1f - pop) * (1f - pop));
                float sweep = 360f * readiness;
                float r = radius * scale;
                HudPainter.PenArc(center, r, thick * scale + outline, thin * scale + outline, ReapRingNib, 30f, 18f, 0f, sweep,
                    HudPainter.WithAlpha(HudPainter.Ink, 0.55f));
                HudPainter.PenArc(center, r, thick * scale, thin * scale, ReapRingNib, 30f, 18f, 0f, sweep, HudPainter.WithAlpha(HudPainter.Bone, 0.95f));

                // La punta de la pluma: un rombo de hueso con su borde de tinta, girado a lo largo del trazo.
                float tip = sweep * Mathf.Deg2Rad;
                Vector2 head = center + new Vector2(Mathf.Sin(tip), -Mathf.Cos(tip)) * r;
                float diamond = (6f + 3f * pop) * u;
                var lozenge = new Vector2(1.35f, 1f); // Alargado a lo largo del trazo, como el rombo de la gótica.
                HudPainter.Sprite(Upgrades.Tree.TreeSprite.DiamondFace, head, lozenge * diamond + Vector2.one * outline, HudPainter.WithAlpha(HudPainter.Ink, 0.6f), sweep);
                HudPainter.Sprite(Upgrades.Tree.TreeSprite.DiamondFace, head, lozenge * diamond, HudPainter.WithAlpha(HudPainter.BoneWarm, 1f), sweep);
                return;
            }

            float flash = (Time.time - (knife != null ? knife.RecoveredAt : _scythe.RecoveredAt)) / ReapRingFlash;
            if (flash < 0f || flash >= 1f)
            {
                return;
            }

            // Cerrado: la «o» entera, sin afilar, que se abre y se apaga.
            float grow = 1f + 0.35f * flash;
            float alpha = 1f - flash;
            float shrink = 1f - 0.5f * flash;
            HudPainter.PenArc(center, radius * grow, thick * shrink + outline, thin * shrink + outline, ReapRingNib, 0f, 0f, 0f, 360f,
                HudPainter.WithAlpha(HudPainter.Ink, 0.55f * alpha));
            HudPainter.PenArc(center, radius * grow, thick * shrink, thin * shrink, ReapRingNib, 0f, 0f, 0f, 360f,
                HudPainter.WithAlpha(HudPainter.Bone, 0.95f * alpha));
        }

        private static string PrimaryHint()
        {
            bool hold = Arsenal.Instance != null && Arsenal.Instance.HoldToAttack;
            if (Arsenal.Instance != null && Arsenal.Instance.UsingChainsaw)
            {
                return hold ? Loc.T("[Clic] mantener para dar tajos   ", "[Click] hold to keep swinging   ") : Loc.T("[Clic] dar un tajo   ", "[Click] swing   ");
            }

            if (Arsenal.Instance != null && Arsenal.Instance.UsingMinigun)
            {
                return Loc.T("[Clic] mantener para disparar   [R] cambiar la caja   ", "[Click] hold to fire   [R] swap the box   ");
            }

            if (Arsenal.Instance != null && Arsenal.Instance.UsingLauncher)
            {
                return Loc.T("[Clic] disparar una granada   [R] recargar   ", "[Click] fire a grenade   [R] reload   ");
            }

            if (Arsenal.Instance != null && Arsenal.Instance.UsingKnife)
            {
                return hold ? Loc.T("[Clic] mantener para apuñalar   ", "[Click] hold to stab   ") : Loc.T("[Clic] apuñalar   ", "[Click] stab   ");
            }

            if (Arsenal.Instance != null && Arsenal.Instance.Current == WeaponId.Lab)
            {
                return Loc.T("[Clic] lanzar   ", "[Click] cast   "); // Imán de almas y báculo.
            }

            return Arsenal.Instance != null && Arsenal.Instance.UsingGun ? Loc.T("[Clic] disparar   [R] recargar   ", "[Click] shoot   [R] reload   ") : Loc.T("[Clic] segar   ", "[Click] reap   ");
        }

        /// <param name="lead">Lo que toca hacer ahora, delante y en violeta (null = nada).</param>
        private static void DrawHint(string lead, string text)
        {
            float u = HudPainter.Unit;
            float start = lead != null ? HudPainter.Measure(lead, 17f).x + 14f * u : 0f;
            float width = start + HudPainter.Measure(text, 17f).x;
            if (HudPainter.Begin())
            {
                // Sombra de tinta a lo largo de la línea, en dos mitades que se pisan: una sola se apagaría en las puntas.
                Color ink = HudPainter.WithAlpha(HudPainter.Ink, 0.62f);
                var size = new Vector2(0.8f * width + 90f * u, 84f * u);
                float y = Screen.height - 25f * u;
                HudPainter.Glow(new Vector2(18f * u + 0.2f * width, y), size, ink);
                HudPainter.Glow(new Vector2(18f * u + 0.8f * width, y), size, ink);
                HudPainter.End();
            }

            if (lead != null)
            {
                HudPainter.Text(new Rect(18f * u, Screen.height - 42f * u, 1400f * u, 28f * u), lead, 17f, TextAnchor.LowerLeft, GameHud.TextViolet, FontStyle.Normal, 2f);
            }

            HudPainter.Text(new Rect(18f * u + start, Screen.height - 42f * u, 1400f * u, 28f * u), text, 17f, TextAnchor.LowerLeft,
                HudPainter.WithAlpha(HudPainter.Bone, 0.95f), FontStyle.Normal, 2f);
        }

        private static void SetCursorLocked(bool locked)
        {
            locked &= !GameInput.AtMenu;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
