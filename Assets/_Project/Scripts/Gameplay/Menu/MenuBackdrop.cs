using System.Collections;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La calle de verdad detrás del menú de inicio: carga el mapa de la última partida tal y como está (con sus muertos y su
    /// hora) y lo enseña desde lo alto, detrás del jugador. Al entrar, la cámara vuela de ahí a sus ojos; al volver desde la
    /// pausa, al revés, sin cargar nada. Mientras tanto manda <see cref="GameInput.AtMenu"/>.
    /// </summary>
    internal sealed class MenuBackdrop : MonoBehaviour
    {
        private const float Height = 8.5f; // La de las fotos del menú.
        private const float Pitch = -2f;
        private const float EndMargin = 8f; // Lo que se aparta de las puntas de la calle.
        private const float ClearRadius = 1.6f;
        private const float ClearAhead = 22f;
        private const float FlightSpeed = 15f;
        private static readonly float[] Distances = { 34f, 28f, 42f, 22f, 52f, 15f }; // Detrás del jugador; la primera es la que se busca.

        private FirstPersonPlayer _player;
        private Camera _camera;
        private Vector3 _position;
        private float _yaw;
        private float _amount; // 0 en los ojos del jugador, 1 en la vista del menú.
        private Vector3 _eyes;
        private float _eyesYaw;
        private float _eyesPitch;
        private bool _placed;

        /// <summary>El mapa que se enseña (o se está cargando), o null.</summary>
        public GameMap Map { get; private set; }

        /// <summary>La partida está puesta y la cámara en su sitio: ya se puede ver.</summary>
        public bool Ready { get; private set; }

        public bool Loading => Map != null && !Ready;

        /// <summary>Carga el mapa por detrás. El menú tiene que sobrevivir al cambio de escena.</summary>
        public void Load(GameMap map)
        {
            Map = map;
            GameInput.AtMenu = true;
            StartCoroutine(LoadMap());
        }

        private IEnumerator LoadMap()
        {
            yield return SceneManager.LoadSceneAsync(Map.Scene);
            while (SaveGame.Instance == null || !SaveGame.Instance.Loaded || !FindView())
            {
                yield return null;
            }

            _amount = 1f;
            yield return new WaitForSecondsRealtime(0.4f); // Los primeros fotogramas con toda la gente van a tirones.
            Ready = true;
        }

        /// <summary>El mapa ya está puesto, porque se estaba jugando: se empieza en los ojos del jugador.</summary>
        public void TakeOver(GameMap map)
        {
            Map = map;
            _amount = FindView() ? 0f : 1f;
            Ready = true;
        }

        /// <summary>Lleva la cámara a la vista del menú (1) o a los ojos del jugador (0).</summary>
        public IEnumerator Fly(float target)
        {
            if (!_placed)
            {
                yield break;
            }

            float seconds = Mathf.Clamp(Vector3.Distance(_position, _eyes) / FlightSpeed, 1.8f, 3f);
            while (!Mathf.Approximately(_amount, target))
            {
                yield return null;
                _amount = Mathf.MoveTowards(_amount, target, Mathf.Min(Time.unscaledDeltaTime, 0.05f) / seconds);
            }
        }

        private void LateUpdate()
        {
            if (!_placed || _camera == null || !GameInput.AtMenu)
            {
                return;
            }

            // Quieta del todo parecería una foto: se mece muy despacio.
            float time = Time.unscaledTime;
            Vector3 across = Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;
            Vector3 position = _position + across * (0.7f * Mathf.Sin(time * 0.11f)) + Vector3.up * (0.25f * Mathf.Sin(time * 0.17f));
            float yaw = _yaw + 1.2f * Mathf.Sin(time * 0.07f);

            // La altura se deja para el final (y se gana lo primero al subir), para no cruzar entre las cabezas.
            float way = _amount * _amount * _amount * (_amount * (6f * _amount - 15f) + 10f);
            float height = 1f - (1f - way) * (1f - way);
            Vector3 place = Vector3.Lerp(_eyes, position, way);
            place.y = Mathf.Lerp(_eyes.y, position.y, height);
            _camera.transform.SetPositionAndRotation(place,
                Quaternion.Euler(Mathf.Lerp(_eyesPitch, Pitch, way), Mathf.LerpAngle(_eyesYaw, yaw, way), 0f));
        }

        private void OnDestroy()
        {
            if (_placed)
            {
                CrowdDetailLevelSystem.FreeCamera = false; // Otra vez la distancia de jugar.
            }
        }

        // ------------------------------------------------------------ La vista

        /// <summary>
        /// Busca desde dónde mirar: en el centro de la calle, en alto y a unos metros por detrás del jugador, hacia donde mira
        /// él. Entre varios sitios se queda con el primero que no tenga nada encima ni justo delante. Falso si aún no se puede.
        /// </summary>
        private bool FindView()
        {
            _player = FindAnyObjectByType<FirstPersonPlayer>();
            _camera = Camera.main;
            if (_player == null || _camera == null || !CrowdCommands.TryGetWalkableBounds(out Rect bounds) || !_player.TryGetEyes(out _eyes, out _eyesYaw, out _eyesPitch))
            {
                return false;
            }

            float facing = Mathf.Sin(_eyesYaw * Mathf.Deg2Rad) >= -0.2f ? 1f : -1f; // La calle va de oeste a este (+X).
            float best = float.MaxValue;
            for (int i = 0; i < 2 * Distances.Length; i++)
            {
                float along = i < Distances.Length ? facing : -facing;
                float x = Mathf.Clamp(_eyes.x - along * Distances[i % Distances.Length], bounds.xMin + EndMargin, bounds.xMax - EndMargin);
                if (!_player.TryFindGround(new Vector2(x, bounds.center.y), out Vector3 ground))
                {
                    continue;
                }

                Vector3 position = ground + Vector3.up * Height;
                Vector3 forward = Vector3.right * along;
                float cost = i;
                cost += Physics.CheckSphere(position, ClearRadius, ~0, QueryTriggerInteraction.Ignore) ? 1000f : 0f;
                cost += Physics.SphereCast(position, ClearRadius, forward, out _, ClearAhead, ~0, QueryTriggerInteraction.Ignore) ? 100f : 0f;
                cost += (_eyes.x - x) * along < 5f ? 50f : 0f; // Contra la punta de la calle, el jugador quedaría detrás.
                if (cost < best)
                {
                    best = cost;
                    _position = position;
                    _yaw = 90f * along;
                }
            }

            _placed = best < float.MaxValue;
            CrowdDetailLevelSystem.FreeCamera |= _placed; // Desde arriba se ve la calle entera.
            return _placed;
        }
    }
}
