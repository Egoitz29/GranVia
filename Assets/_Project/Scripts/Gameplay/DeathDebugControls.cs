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
    ///  - I: te planta delante del personaje especial (<see cref="AgentSpecial"/>), mirándole a la cara.
    /// Se crea sola al cargar la escena; no hace falta añadirla a mano.
    /// </summary>
    public sealed class DeathDebugControls : MonoBehaviour
    {
        private const int SmallBatch = 100;
        private const int LargeBatch = 1000;
        private const float MaxAimDistance = 2000f;

        /// <summary>A qué distancia de él te deja la tecla I: delante, por donde viene.</summary>
        private const float UntouchableDistance = 3.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<DeathDebugControls>() != null)
            {
                return; // Sigue vivo al cambiar de mapa.
            }

            var debugObject = new GameObject(nameof(DeathDebugControls));
            debugObject.AddComponent<DeathDebugControls>();
            DontDestroyOnLoad(debugObject);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || GameInput.AtMenu)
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

            if (keyboard.iKey.wasPressedThisFrame)
            {
                GoToUntouchable();
            }
        }

        private static void GoToUntouchable()
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            if (player == null || !CrowdCommands.TryGetSpecial(out _, out Unity.Mathematics.float3 feet, out Unity.Mathematics.float2 velocity))
            {
                Debug.Log("Personaje especial: no está en esta partida (o ya ha muerto).");
                return;
            }

            // Delante de él, en el sentido en que anda, y mirándole: así viene hacia ti.
            Vector2 heading = Unity.Mathematics.math.lengthsq(velocity) > 0.01f ? new Vector2(velocity.x, velocity.y).normalized : Vector2.up;
            Vector2 spot = new Vector2(feet.x, feet.z) + heading * UntouchableDistance;
            float yaw = Mathf.Atan2(-heading.x, -heading.y) * Mathf.Rad2Deg;
            if (!player.DebugPlace(spot.x, spot.y, yaw, 3f) && !player.DebugPlace(feet.x, feet.z, yaw, 3f))
            {
                Debug.Log("Personaje especial: no hay suelo donde ponerte.");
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
    }
}
#endif
