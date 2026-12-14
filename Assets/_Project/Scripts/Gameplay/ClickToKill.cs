using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Clic izquierdo sobre un peatón: muere solo él. Apunta con el cursor o, si está bloqueado
    /// (mirando con el botón derecho), con el centro de la pantalla.
    /// Los edificios y el suelo tapan: no se puede matar a través de ellos.
    ///
    /// Es la primera versión de la acción del jugador; en T3 la sustituirá la siega con radio
    /// y recarga. Mientras no haya un objeto Jugador en la escena, se crea sola al darle a Play.
    /// </summary>
    public sealed class ClickToKill : MonoBehaviour
    {
        private const float MaxReach = 2000f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<ClickToKill>() != null)
            {
                return;
            }

            var instance = new GameObject(nameof(ClickToKill));
            instance.AddComponent<ClickToKill>();
            DontDestroyOnLoad(instance);
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            Camera camera = Camera.main;
            if (mouse == null || camera == null || !mouse.leftButton.wasPressedThisFrame)
            {
                return;
            }

            Vector2 screenPoint = Cursor.lockState == CursorLockMode.Locked
                ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
                : mouse.position.ReadValue();
            Ray ray = camera.ScreenPointToRay(screenPoint);

            // Lo primero sólido que toca el rayo limita el alcance: no se mata a través de paredes.
            float reach = Physics.Raycast(ray, out RaycastHit hit, MaxReach, ~0, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : MaxReach;

            if (CrowdCommands.TryPickAgent(ray, reach, out Entity agent, out _))
            {
                CrowdCommands.Kill(agent);
            }
        }
    }
}
