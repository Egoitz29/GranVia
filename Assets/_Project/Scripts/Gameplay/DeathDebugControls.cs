#if UNITY_EDITOR || DEVELOPMENT_BUILD
using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Herramienta de depuración (solo en el editor y en builds de desarrollo) para probar las
    /// muertes sin el jugador:
    ///  - K: mata unos 100 peatones al azar.  Shift + K: unos 1.000.
    ///  - J: mata solo al peatón que está en el centro de la pantalla.
    /// Con <see cref="ShowText"/>, muestra arriba a la derecha el recuento de muertos.
    /// Se crea sola al cargar la escena; no hace falta añadirla a mano.
    /// </summary>
    public sealed class DeathDebugControls : MonoBehaviour
    {
        /// <summary>
        /// Muestra los textos de depuración (este y el de las mejoras).
        /// Apagado por ahora; las teclas funcionan igual.
        /// </summary>
        public static readonly bool ShowText = false;

        private const int SmallBatch = 100;
        private const int LargeBatch = 1000;
        private const float MaxAimDistance = 2000f;

        private GUIStyle _labelStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            var debugObject = new GameObject(nameof(DeathDebugControls));
            debugObject.AddComponent<DeathDebugControls>();
            DontDestroyOnLoad(debugObject);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.kKey.wasPressedThisFrame)
            {
                CrowdCommands.KillRandom(keyboard.shiftKey.isPressed ? LargeBatch : SmallBatch);
            }

            if (keyboard.jKey.wasPressedThisFrame)
            {
                KillAtScreenCenter();
            }
        }

        private static void KillAtScreenCenter()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return;
            }

            // Lo primero sólido que toca el rayo limita el alcance: no se mata a través de paredes.
            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float reach = Physics.Raycast(ray, out RaycastHit hit, MaxAimDistance, ~0, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : MaxAimDistance;

            if (CrowdCommands.TryPickAgent(ray, reach, out Entity agent, out _))
            {
                CrowdCommands.Kill(agent);
            }
        }

        private void OnGUI()
        {
            if (!ShowText || GameInput.MenuOpen || DevCapture.Active)
            {
                return;
            }

            if (!CrowdCommands.TryGetPopulation(out CrowdPopulation population))
            {
                return;
            }

            // Arriba a la derecha y en pequeño: arriba a la izquierda va el HUD del juego.
            _labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperRight };
            string text = $"Depuración — muertos: {population.Dead:N0}\n" +
                          "[K] 100 al azar   [Shift+K] 1.000   [J] al del centro   " +
                          (BloodStains.Instance != null && BloodStains.Instance.BloodEnabled ? "[B] sangre: sí" : "[B] sangre: no");
            GUI.Label(new Rect(Screen.width - 612f, 10f, 600f, 40f), text, _labelStyle);
        }
    }
}
#endif
