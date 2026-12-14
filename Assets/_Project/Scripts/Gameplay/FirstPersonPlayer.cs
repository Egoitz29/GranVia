using GranVia.CameraControl;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La Muerte en primera persona: camina por la calle siguiendo el relieve (CharacterController
    /// sobre los colliders del suelo y los edificios) y mira con el ratón.
    ///
    /// Controles:
    ///  - WASD: andar · Shift: correr · ratón: mirar.
    ///  - Esc: soltar el ratón · clic: volver a capturarlo.
    ///  - F: cambiar a la cámara libre de depuración (<see cref="FreeFlyCamera"/>) y volver.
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
        [Tooltip("Grados por píxel de movimiento del ratón.")]
        [SerializeField, Min(0.001f)] private float lookSensitivity = 0.1f;

        [Header("Inicio")]
        [Tooltip("Metros desde el principio de la calle (oeste) donde aparece.")]
        [SerializeField, Min(0f)] private float startDistanceAlongStreet = 30f;

        private CharacterController _controller;
        private Camera _camera;
        private FreeFlyCamera _freeFly;
        private bool _firstPerson = true;
        private bool _placed;
        private Vector3 _velocity;
        private float _yaw;
        private float _pitch;
        private GUIStyle _hintStyle;

        public bool IsFirstPerson => _firstPerson;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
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
        }

        private void Start()
        {
            _camera = Camera.main;
            _freeFly = _camera != null ? _camera.GetComponent<FreeFlyCamera>() : null;
            SetFirstPerson(true);
        }

        private void OnDisable()
        {
            SetCursorLocked(false);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null)
            {
                return;
            }

            if (!_placed)
            {
                // Hasta saber dónde está la calle no se mueve (si no, caería al vacío).
                _placed = TryPlaceAtStreetStart();
                if (!_placed)
                {
                    return;
                }
            }

            if (keyboard.fKey.wasPressedThisFrame)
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

            HandleCursor(keyboard, mouse);
            HandleLook(mouse);
            HandleMovement(keyboard, Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (!_firstPerson || _camera == null)
            {
                return;
            }

            _camera.transform.SetPositionAndRotation(
                transform.position + Vector3.up * eyeHeight,
                Quaternion.Euler(_pitch, _yaw, 0f));
        }

        // ------------------------------------------------------------ Modos

        private void SetFirstPerson(bool firstPerson)
        {
            _firstPerson = firstPerson;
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
        private bool TryFindGround(Vector2 xz, out Vector3 ground)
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

        private void HandleCursor(Keyboard keyboard, Mouse mouse)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetCursorLocked(false);
            }
            else if (Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame)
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

            Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
            _yaw += delta.x;
            _pitch = Mathf.Clamp(_pitch - delta.y, -MaxPitch, MaxPitch);
        }

        private void HandleMovement(Keyboard keyboard, float deltaTime)
        {
            var input = new Vector2(
                (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
            input = Vector2.ClampMagnitude(input, 1f);

            // Solo cuenta la orientación horizontal: mirar arriba o abajo no cambia hacia dónde se anda.
            Quaternion facing = Quaternion.Euler(0f, _yaw, 0f);
            float speed = keyboard.shiftKey.isPressed ? runSpeed : walkSpeed;
            Vector3 desired = facing * new Vector3(input.x, 0f, input.y) * speed;

            float blend = 1f - Mathf.Exp(-acceleration * deltaTime);
            _velocity.x = Mathf.Lerp(_velocity.x, desired.x, blend);
            _velocity.z = Mathf.Lerp(_velocity.z, desired.z, blend);

            // Pegado al suelo al bajar cuestas; si no lo toca, cae.
            _velocity.y = _controller.isGrounded ? -2f : _velocity.y - gravity * deltaTime;

            _controller.Move(_velocity * deltaTime);

            if (transform.position.y < -FallResetDepth)
            {
                _placed = TryPlaceAtStreetStart();
            }
        }

        // ------------------------------------------------------------ Interfaz

        private void OnGUI()
        {
            if (!_firstPerson)
            {
                DrawHint("Cámara libre   [F] volver al jugador   [Shift+F] traer al jugador aquí");
                return;
            }

            // Punto de mira: el clic y la J apuntan al centro de la pantalla.
            const float size = 4f;
            var previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.85f);
            GUI.DrawTexture(new Rect(0.5f * (Screen.width - size), 0.5f * (Screen.height - size), size, size), Texture2D.whiteTexture);
            GUI.color = previous;

            DrawHint(Cursor.lockState == CursorLockMode.Locked
                ? "[WASD] andar   [Shift] correr   [Esc] soltar ratón   [F] cámara libre"
                : "Clic para mirar con el ratón");
        }

        private void DrawHint(string text)
        {
            _hintStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.LowerLeft };
            GUI.Label(new Rect(12f, Screen.height - 36f, 900f, 28f), text, _hintStyle);
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
