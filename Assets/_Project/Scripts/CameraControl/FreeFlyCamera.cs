using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.CameraControl
{
    /// <summary>
    /// Cámara de vuelo libre para observar la multitud, desde ras de suelo hasta vista aérea.
    ///
    /// Controles:
    ///  - Botón derecho + ratón: mirar.
    ///  - WASD: moverse · Q/E: bajar/subir · Shift: rápido · Ctrl: lento.
    ///  - Rueda: ajustar velocidad base.
    ///  - 1..9: saltar a los puntos de vista predefinidos (hijos asignados en <see cref="viewpoints"/>).
    ///
    /// Nunca baja de <see cref="minHeightAboveGround"/> sobre el suelo, así puede rasar la multitud.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class FreeFlyCamera : MonoBehaviour
    {
        private const float MaxPitch = 89f;

        [Header("Movimiento")]
        [SerializeField, Min(0.1f)] private float baseSpeed = 15f;
        [SerializeField, Min(1f)] private float fastMultiplier = 4f;
        [SerializeField, Range(0.01f, 1f)] private float slowMultiplier = 0.2f;
        [SerializeField] private Vector2 baseSpeedLimits = new Vector2(1f, 200f);
        [Tooltip("Factor multiplicativo de velocidad por cada paso de la rueda.")]
        [SerializeField, Range(1.01f, 2f)] private float scrollSpeedStep = 1.2f;
        [Tooltip("Suavizado del movimiento: mayor = respuesta más inmediata.")]
        [SerializeField, Min(0.1f)] private float movementSharpness = 8f;

        [Header("Rotación")]
        [Tooltip("Grados por píxel de movimiento del ratón.")]
        [SerializeField, Min(0.001f)] private float lookSensitivity = 0.12f;
        [SerializeField, Min(0.1f)] private float rotationSharpness = 25f;

        [Header("Suelo")]
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField, Min(0f)] private float minHeightAboveGround = 1.2f;
        [SerializeField, Min(1f)] private float groundProbeHeight = 1000f;

        [Header("Puntos de vista (teclas 1..9)")]
        [SerializeField] private Transform[] viewpoints = new Transform[0];
        [SerializeField, Min(0.1f)] private float viewpointTransitionSharpness = 3f;

        private Vector3 _velocity;
        private float _targetYaw;
        private float _targetPitch;
        private float _yaw;
        private float _pitch;
        private Vector3? _transitionTarget;

        private void OnEnable()
        {
            Vector3 euler = transform.eulerAngles;
            _targetYaw = _yaw = euler.y;
            _targetPitch = _pitch = NormalizePitch(euler.x);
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

            float deltaTime = Time.unscaledDeltaTime;
            HandleViewpointKeys(keyboard);
            HandleLook(mouse, deltaTime);
            HandleSpeedScroll(mouse);
            HandleMovement(keyboard, deltaTime);
            KeepAboveGround();
        }

        private void HandleLook(Mouse mouse, float deltaTime)
        {
            bool isLooking = mouse.rightButton.isPressed;
            SetCursorLocked(isLooking);

            if (isLooking)
            {
                Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
                _targetYaw += delta.x;
                _targetPitch = Mathf.Clamp(_targetPitch - delta.y, -MaxPitch, MaxPitch);
                _transitionTarget = null;
            }

            float blend = 1f - Mathf.Exp(-rotationSharpness * deltaTime);
            _yaw = Mathf.LerpAngle(_yaw, _targetYaw, blend);
            _pitch = Mathf.Lerp(_pitch, _targetPitch, blend);
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        private void HandleSpeedScroll(Mouse mouse)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Approximately(scroll, 0f))
            {
                return;
            }

            float factor = scroll > 0f ? scrollSpeedStep : 1f / scrollSpeedStep;
            baseSpeed = Mathf.Clamp(baseSpeed * factor, baseSpeedLimits.x, baseSpeedLimits.y);
        }

        private void HandleMovement(Keyboard keyboard, float deltaTime)
        {
            Vector3 input = new Vector3(
                Axis(keyboard.dKey, keyboard.aKey),
                Axis(keyboard.eKey, keyboard.qKey),
                Axis(keyboard.wKey, keyboard.sKey));

            if (input.sqrMagnitude > 0f)
            {
                _transitionTarget = null;
            }

            if (_transitionTarget.HasValue)
            {
                float transitionBlend = 1f - Mathf.Exp(-viewpointTransitionSharpness * deltaTime);
                transform.position = Vector3.Lerp(transform.position, _transitionTarget.Value, transitionBlend);
                _velocity = Vector3.zero;
                return;
            }

            float speed = baseSpeed;
            if (keyboard.leftShiftKey.isPressed)
            {
                speed *= fastMultiplier;
            }
            else if (keyboard.leftCtrlKey.isPressed)
            {
                speed *= slowMultiplier;
            }

            // Horizontal relativo a la vista; vertical siempre en el eje del mundo (más intuitivo).
            Vector3 planarMove = transform.right * input.x + transform.forward * input.z;
            Vector3 desiredVelocity = (planarMove + Vector3.up * input.y) * speed;

            float blend = 1f - Mathf.Exp(-movementSharpness * deltaTime);
            _velocity = Vector3.Lerp(_velocity, desiredVelocity, blend);
            transform.position += _velocity * deltaTime;
        }

        private void HandleViewpointKeys(Keyboard keyboard)
        {
            int count = Mathf.Min(viewpoints.Length, 9);
            for (int i = 0; i < count; i++)
            {
                if (viewpoints[i] == null || !keyboard[Key.Digit1 + i].wasPressedThisFrame)
                {
                    continue;
                }

                _transitionTarget = viewpoints[i].position;
                Vector3 euler = viewpoints[i].eulerAngles;
                _targetYaw = euler.y;
                _targetPitch = NormalizePitch(euler.x);
            }
        }

        private void KeepAboveGround()
        {
            Vector3 position = transform.position;
            var probeOrigin = new Vector3(position.x, position.y + groundProbeHeight, position.z);
            if (Physics.Raycast(probeOrigin, Vector3.down, out RaycastHit hit, 2f * groundProbeHeight, groundLayers, QueryTriggerInteraction.Ignore))
            {
                float minimumY = hit.point.y + minHeightAboveGround;
                if (position.y < minimumY)
                {
                    position.y = minimumY;
                    transform.position = position;
                    _velocity.y = Mathf.Max(0f, _velocity.y);
                }
            }
        }

        private static float Axis(UnityEngine.InputSystem.Controls.KeyControl positive, UnityEngine.InputSystem.Controls.KeyControl negative)
        {
            return (positive.isPressed ? 1f : 0f) - (negative.isPressed ? 1f : 0f);
        }

        private static float NormalizePitch(float pitch) => pitch > 180f ? pitch - 360f : pitch;

        private static void SetCursorLocked(bool locked)
        {
            CursorLockMode mode = locked ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != mode)
            {
                Cursor.lockState = mode;
                Cursor.visible = !locked;
            }
        }
    }
}
