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

        /// <summary>El arma levanta la vista: <paramref name="up"/> y <paramref name="side"/> en grados.</summary>
        public void AddRecoil(float up, float side)
        {
            _recoil += new Vector2(up, side) * 0.75f;
            _recoil.x = Mathf.Min(_recoil.x, 9f);
            _pitch = Mathf.Clamp(_pitch - up * 0.16f, -MaxPitch, MaxPitch);
            _yaw += side * 0.16f;
        }

        /// <summary>Sacude la vista (una explosión cerca = 1).</summary>
        public void AddShake(float amount)
        {
            _shake = Mathf.Clamp01(_shake + amount);
        }

        /// <summary>Mantiene la sacudida como mínimo en este nivel (la motosierra en marcha).</summary>
        public void HoldShake(float level)
        {
            _shake = Mathf.Max(_shake, level);
        }

        /// <summary>0..1: lo que frena al andar (la motosierra mordiendo).</summary>
        public float Slowdown { get; set; }

        public bool IsFirstPerson => _firstPerson;

        /// <summary>Factor sobre la velocidad al andar y al correr (la mejora «Zancada» lo sube).</summary>
        public float SpeedMultiplier
        {
            get => _speedMultiplier;
            set => _speedMultiplier = Mathf.Max(0.1f, value);
        }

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

            // Los muertos no le estorban: ni tropieza con ellos ni se sube encima.
            Physics.IgnoreLayerCollision(gameObject.layer, CrowdRagdoll.BodyLayer, true);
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
            CrowdCommands.SetPlayerObstacle(transform.position, Vector3.zero, radius, false);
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

            if (keyboard.fKey.wasPressedThisFrame && !GameInput.MenuOpen)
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
                HandleCursor(keyboard, mouse);
                HandleLook(mouse);
            }

            HandleMovement(keyboard, Time.deltaTime);
        }

        private void LateUpdate()
        {
            // Los peatones esquivan al jugador y se apartan a su paso (también en cámara libre:
            // su cuerpo sigue en la calle).
            CrowdCommands.SetPlayerObstacle(transform.position, _controller.velocity, radius, _placed && isActiveAndEnabled);

            if (!_firstPerson || _camera == null)
            {
                return;
            }

            _camera.transform.SetPositionAndRotation(
                transform.position + Vector3.up * eyeHeight,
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

        /// <summary>Coloca al jugador en un punto de la calle mirando hacia donde se diga (capturas).</summary>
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
            float speed = (keyboard.shiftKey.isPressed ? runSpeed : walkSpeed) * _speedMultiplier * (1f - Mathf.Clamp01(Slowdown));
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
            if (GameInput.MenuOpen)
            {
                return; // El árbol de mejoras tapa la pantalla: ni punto de mira ni ayuda.
            }

            if (!_firstPerson)
            {
                DrawHint("Cámara libre   [F] volver al jugador   [Shift+F] traer al jugador aquí");
                return;
            }

            // Punto de mira: el clic y la J apuntan al centro de la pantalla. Un punto de hueso con su borde de tinta.
            if (Event.current.type == EventType.Repaint && HudPainter.Begin())
            {
                float u = HudPainter.Unit;
                float size = (Arsenal.Instance != null && Arsenal.Instance.UsingGun ? 4f : 6f) * u;
                var center = new Vector2(0.5f * Screen.width, 0.5f * Screen.height);
                HudPainter.Sprite(Upgrades.Tree.TreeSprite.Medallion, center, size + 3.5f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.6f));
                HudPainter.Sprite(Upgrades.Tree.TreeSprite.Medallion, center, size, HudPainter.WithAlpha(HudPainter.Bone, 0.95f));
                HudPainter.End();
            }

            DrawHint(Cursor.lockState == CursorLockMode.Locked
                ? (ShadowPower.Instance != null && ShadowPower.Instance.IsUnlocked ? PrimaryHint() + "[Clic dcho] sombra   " : PrimaryHint())
                  + (Arsenal.Instance != null && Arsenal.Instance.HasAnyWeapon
                      ? "[Tab] mejoras   [Esc] soltar ratón"
                      : "[Tab] mejoras   [WASD] andar   [Shift] correr   [Esc] soltar ratón   [F] cámara libre")
                : "Clic para mirar con el ratón");
        }

        private static string PrimaryHint()
        {
            if (Arsenal.Instance != null && Arsenal.Instance.UsingChainsaw)
            {
                return "[Clic] mantener para cortar   ";
            }

            return Arsenal.Instance != null && Arsenal.Instance.UsingGun ? "[Clic] disparar   [R] recargar   " : "[Clic] segar   ";
        }

        private string _hintText;
        private float _hintSince;

        /// <summary>
        /// La ayuda de abajo: cada «[Tecla] acción» es una tecla de hueso con su acción al lado. Se ve entera al
        /// cambiar y a los pocos segundos se queda tenue, para no estorbar.
        /// </summary>
        private void DrawHint(string text)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (text != _hintText)
            {
                _hintText = text;
                _hintSince = Time.unscaledTime;
            }

            float u = HudPainter.Unit;
            float since = Time.unscaledTime - _hintSince;
            float alpha = Mathf.Lerp(1f, 0.6f, Mathf.Clamp01((since - 7f) / 1.5f));
            float baseline = Screen.height - 30f * u;
            const float labelSize = 15f, keySize = 12f;

            // Primero se miden las piezas: tecla (puede no haberla) y acción.
            int count = 0;
            int at = 0;
            while (at < text.Length && count < _hintKeys.Length)
            {
                string key = null;
                while (at < text.Length && text[at] == ' ')
                {
                    at++;
                }

                if (at < text.Length && text[at] == '[')
                {
                    int close = text.IndexOf(']', at);
                    if (close < 0)
                    {
                        break;
                    }

                    key = text.Substring(at + 1, close - at - 1).ToUpperInvariant();
                    at = close + 1;
                }

                int next = text.IndexOf('[', at);
                int end = next < 0 ? text.Length : next;
                string label = text.Substring(at, end - at).Trim();
                at = end;
                if (key == null && label.Length == 0)
                {
                    continue;
                }

                _hintKeys[count] = key;
                _hintLabels[count] = label;
                count++;
            }

            float x = 26f * u;
            float capHeight = 22f * u;
            for (int i = 0; i < count; i++)
            {
                float keyWidth = _hintKeys[i] != null ? HudPainter.Measure(_hintKeys[i], keySize, FontStyle.Bold).x + 16f * u : 0f;
                _hintCaps[i] = new Rect(x, baseline - 0.5f * capHeight, Mathf.Max(keyWidth, capHeight), capHeight);
                float labelX = _hintKeys[i] != null ? _hintCaps[i].xMax + 7f * u : x;
                _hintLabelX[i] = labelX;
                x = labelX + HudPainter.Measure(_hintLabels[i], labelSize).x + 22f * u;
            }

            if (count > 0 && HudPainter.Begin())
            {
                HudPainter.Glow(new Vector2(0.5f * x, baseline + 4f * u), new Vector2(x * 1.6f + 160f * u, 110f * u), HudPainter.WithAlpha(HudPainter.Ink, 0.62f * alpha));
                for (int i = 0; i < count; i++)
                {
                    if (_hintKeys[i] == null)
                    {
                        continue;
                    }

                    Rect cap = _hintCaps[i];
                    DrawKeycap(new Rect(cap.x - 1.5f * u, cap.y + 1f * u, cap.width + 3f * u, cap.height + 3f * u), HudPainter.WithAlpha(HudPainter.Ink, 0.75f * alpha));
                    DrawKeycap(cap, HudPainter.WithAlpha(HudPainter.Bone, 0.95f * alpha));
                }

                HudPainter.End();
            }

            for (int i = 0; i < count; i++)
            {
                if (_hintKeys[i] != null)
                {
                    HudPainter.Text(_hintCaps[i], _hintKeys[i], keySize, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.PenInk, alpha), FontStyle.Bold, 0f);
                }

                HudPainter.Text(new Rect(_hintLabelX[i], baseline - 12f * u, 600f * u, 24f * u), _hintLabels[i], labelSize, TextAnchor.MiddleLeft,
                    HudPainter.WithAlpha(HudPainter.Bone, 0.9f * alpha), FontStyle.Normal, 1.1f);
            }
        }

        /// <summary>
        /// Tecla achaflanada, low poly como la calle, hecha de rectángulos que no se pisan (así el alfa es parejo).
        /// No usa piezas del atlas: tan pequeñas, el muestreo coge el borde de la celda vecina y salen rayas.
        /// </summary>
        private static void DrawKeycap(Rect rect, Color color)
        {
            float c = Mathf.Max(2f, Mathf.Round(0.16f * rect.height)); // Chaflán.
            float c2 = Mathf.Max(1f, Mathf.Round(0.5f * c));
            HudPainter.Fill(new Rect(rect.x + c, rect.y, rect.width - 2f * c, rect.height), color);
            HudPainter.Fill(new Rect(rect.x + c2, rect.y + c2, c - c2, rect.height - 2f * c2), color);
            HudPainter.Fill(new Rect(rect.xMax - c, rect.y + c2, c - c2, rect.height - 2f * c2), color);
            HudPainter.Fill(new Rect(rect.x, rect.y + c, c2, rect.height - 2f * c), color);
            HudPainter.Fill(new Rect(rect.xMax - c2, rect.y + c, c2, rect.height - 2f * c), color);
        }

        private readonly string[] _hintKeys = new string[12];
        private readonly string[] _hintLabels = new string[12];
        private readonly Rect[] _hintCaps = new Rect[12];
        private readonly float[] _hintLabelX = new float[12];

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
