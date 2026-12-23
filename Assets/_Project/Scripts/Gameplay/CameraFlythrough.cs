using GranVia.CameraControl;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Travelling recto de la cámara libre por la calle, de una torre a la otra, sin girar la cámara.
    ///
    /// Controles (solo con la cámara libre activa, tecla F):
    ///  - T: empezar el travelling desde donde está la cámara / pararlo.
    ///  - Ctrl + T: guardar la pose actual como inicio de la toma (se recuerda entre partidas).
    ///  - Shift + T: saltar a la pose guardada y empezar el travelling desde ahí.
    ///
    /// La cámara avanza en la dirección horizontal hacia la que mira, a la misma altura, hasta el
    /// primer edificio que encuentre de frente (la torre del fondo), parándose <see cref="StopMargin"/>
    /// metros antes. Si no encuentra nada, recorre <see cref="FallbackDistance"/> metros.
    /// Se crea sola al cargar la escena; no hace falta añadirla a mano.
    /// </summary>
    public sealed class CameraFlythrough : MonoBehaviour
    {
        private const float Speed = 25f;              // m/s de crucero
        private const float EaseTime = 2f;            // s de aceleración y de frenada
        private const float MaxProbeDistance = 5000f;
        private const float StopMargin = 60f;         // m antes del edificio del fondo
        private const float FallbackDistance = 1200f;
        private const string SavedPoseKey = "GranVia.Flythrough.StartPose";

        private Transform _camera;
        private FreeFlyCamera _freeFly;
        private bool _isFlying;
        private Vector3 _from;
        private Vector3 _to;
        private Quaternion _rotation;
        private float _ramp;
        private float _duration;
        private float _elapsed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<CameraFlythrough>() != null)
            {
                return;
            }

            var flythroughObject = new GameObject(nameof(CameraFlythrough));
            flythroughObject.AddComponent<CameraFlythrough>();
            DontDestroyOnLoad(flythroughObject);
        }

        private void Update()
        {
            // Si se vuelve a primera persona (F) en mitad del travelling, se corta sin tocar nada más.
            if (_isFlying && !FirstPersonPlayer.FreeCameraActive)
            {
                _isFlying = false;
            }

            Keyboard keyboard = Keyboard.current;
            if (GameInput.DevKeys && keyboard != null && keyboard.tKey.wasPressedThisFrame && !GameInput.MenuOpen)
            {
                HandleKey(keyboard);
            }

            if (_isFlying)
            {
                Advance(Time.unscaledDeltaTime);
            }
        }

        private void HandleKey(Keyboard keyboard)
        {
            if (_isFlying)
            {
                Stop();
                return;
            }

            if (!FirstPersonPlayer.FreeCameraActive)
            {
                Debug.Log("[Travelling] Pasa antes a la cámara libre (F) y colócala en el punto de salida.");
                return;
            }

            Camera mainCamera = Camera.main;
            if (mainCamera == null)
            {
                return;
            }

            _camera = mainCamera.transform;
            _freeFly = mainCamera.GetComponent<FreeFlyCamera>();

            if (keyboard.ctrlKey.isPressed)
            {
                SavePose(_camera.position, _camera.rotation);
                return;
            }

            if (keyboard.shiftKey.isPressed)
            {
                if (!TryLoadPose(out Vector3 position, out Quaternion rotation))
                {
                    Debug.Log("[Travelling] No hay pose guardada: colócate y pulsa Ctrl + T.");
                    return;
                }

                _camera.SetPositionAndRotation(position, rotation);
            }

            Begin();
        }

        private void Begin()
        {
            _from = _camera.position;
            _rotation = _camera.rotation;

            Vector3 direction = Vector3.ProjectOnPlane(_camera.forward, Vector3.up);
            if (direction.sqrMagnitude < 1e-6f)
            {
                direction = Vector3.ProjectOnPlane(_camera.up, Vector3.up); // cámara mirando en vertical
            }

            direction.Normalize();

            float length = FallbackDistance;
            if (Physics.Raycast(_from, direction, out RaycastHit hit, MaxProbeDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                length = Mathf.Max(0f, hit.distance - StopMargin);
                Debug.Log($"[Travelling] Destino: «{hit.collider.name}» a {hit.distance:0} m; recorrido de {length:0} m.");
            }
            else
            {
                Debug.Log($"[Travelling] Nada de frente: recorrido de {length:0} m.");
            }

            if (length < 1f)
            {
                return;
            }

            _to = _from + direction * length;

            // Perfil trapezoidal: _ramp s acelerando, crucero y _ramp s frenando.
            float cruiseTime = length / Speed;
            _ramp = Mathf.Min(EaseTime, cruiseTime);
            _duration = cruiseTime + _ramp;
            _elapsed = 0f;
            _isFlying = true;

            if (_freeFly != null)
            {
                _freeFly.enabled = false;
            }
        }

        private void Advance(float deltaTime)
        {
            if (_camera == null)
            {
                _isFlying = false;
                return;
            }

            _elapsed = Mathf.Min(_elapsed + deltaTime, _duration);
            _camera.SetPositionAndRotation(Vector3.LerpUnclamped(_from, _to, Progress(_elapsed)), _rotation);

            if (_elapsed >= _duration)
            {
                Stop();
            }
        }

        /// <summary>Fracción recorrida (0..1) con rampas lineales de velocidad al principio y al final.</summary>
        private float Progress(float t)
        {
            float total = _duration - _ramp; // distancia total medida en segundos de crucero
            if (_ramp <= 0f)
            {
                return t / _duration;
            }

            float covered;
            if (t < _ramp)
            {
                covered = 0.5f * t * t / _ramp;
            }
            else if (t < _duration - _ramp)
            {
                covered = t - 0.5f * _ramp;
            }
            else
            {
                float remaining = _duration - t;
                covered = total - 0.5f * remaining * remaining / _ramp;
            }

            return Mathf.Clamp01(covered / total);
        }

        private void Stop()
        {
            _isFlying = false;
            if (_freeFly != null && FirstPersonPlayer.FreeCameraActive)
            {
                // FreeFlyCamera recoge la pose actual en OnEnable: retoma desde aquí sin saltos.
                _freeFly.enabled = true;
            }
        }

        private static void SavePose(Vector3 position, Quaternion rotation)
        {
            Vector3 euler = rotation.eulerAngles;
            PlayerPrefs.SetString(SavedPoseKey, string.Join(";",
                position.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                position.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                position.z.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                euler.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                euler.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
            PlayerPrefs.Save();
            Debug.Log("[Travelling] Pose de salida guardada. Shift + T para lanzar la toma desde aquí.");
        }

        private static bool TryLoadPose(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;

            string[] parts = PlayerPrefs.GetString(SavedPoseKey, string.Empty).Split(';');
            if (parts.Length != 5)
            {
                return false;
            }

            var values = new float[5];
            for (int i = 0; i < 5; i++)
            {
                if (!float.TryParse(parts[i], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out values[i]))
                {
                    return false;
                }
            }

            position = new Vector3(values[0], values[1], values[2]);
            rotation = Quaternion.Euler(values[3], values[4], 0f);
            return true;
        }
    }
}
