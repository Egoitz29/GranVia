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
    /// Muestra arriba a la izquierda el recuento de vivos y muertos.
    /// Se crea sola al cargar la escena; no hace falta añadirla a mano.
    /// </summary>
    public sealed class DeathDebugControls : MonoBehaviour
    {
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
            if (!CrowdCommands.TryGetPopulation(out CrowdPopulation population))
            {
                return;
            }

            _labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 18 };
            float alivePercent = population.Spawned > 0 ? 100f * population.Alive / population.Spawned : 0f;
            string text = $"Vivos: {population.Alive:N0} / {population.Spawned:N0} ({alivePercent:0.0} %)   Muertos: {population.Dead:N0}\n" +
                          "[Clic] matar a uno   [K] 100 al azar   [Shift+K] 1.000   [J] al del centro de la pantalla";
            GUI.Label(new Rect(12f, 10f, 900f, 60f), text, _labelStyle);
        }
    }
}
#endif
