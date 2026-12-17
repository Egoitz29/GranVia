using System.Collections;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Muestrario de estilo (tarea A0 de Docs/TareasArte.md): una fila de modelos delante de donde aparece el
    /// jugador, para verlos con la luz de la partida mientras se rehace el arte. Al empezar coloca a sus hijos en
    /// fila sobre el suelo (la calle se genera en Play, así que no se pueden dejar colocados en la escena).
    /// Lo crea el menú «Gran Vía › Arte › Colocar muestrario de estilo»; DevCapture lo encuadra con «muestrario».
    /// Se quita en la pasada final (C9).
    /// </summary>
    public sealed class StyleShowcase : MonoBehaviour
    {
        [Tooltip("Metros por delante del punto de salida del jugador.")]
        [SerializeField, Min(1f)] private float distanceAhead = 6f;

        [Tooltip("Metros a la derecha del centro de la calle (mirando hacia la torre).")]
        [SerializeField] private float sideOffset = -1.2f;

        [SerializeField, Min(0.2f)] private float spacing = 0.85f;

        public static StyleShowcase Instance { get; private set; }

        /// <summary>Centro de la fila, ya sobre el suelo (vale tras colocarse).</summary>
        public Vector3 Center { get; private set; }

        public bool Placed { get; private set; }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private IEnumerator Start()
        {
            Rect bounds;
            while (!CrowdCommands.TryGetWalkableBounds(out bounds))
            {
                yield return null;
            }

            yield return new WaitForFixedUpdate(); // Que el suelo tenga ya sus colisiones.

            // El jugador sale a 71 m de la fachada del principio (FirstPersonPlayer), en el centro, mirando hacia +X.
            float x = Mathf.Min(bounds.xMin + 71f, bounds.center.x) + distanceAhead;
            float z = bounds.center.y - sideOffset;
            int count = transform.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform child = transform.GetChild(i);
                float childZ = z + (0.5f * (count - 1) - i) * spacing; // De izquierda a derecha, vistos de frente.
                child.position = new Vector3(x, Ground(x, childZ), childZ);
                child.rotation = Quaternion.Euler(0f, -90f, 0f); // El frente del modelo (-Y en Blender) hacia el jugador.
            }

            Center = new Vector3(x, Ground(x, z), z);
            Placed = true;
        }

        private static float Ground(float x, float z)
        {
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(x, 200f, z), Vector3.down, 400f, ~0, QueryTriggerInteraction.Ignore);
            float lowest = float.MaxValue;
            foreach (RaycastHit hit in hits)
            {
                lowest = Mathf.Min(lowest, hit.point.y);
            }

            return lowest < float.MaxValue ? lowest : 0f;
        }
    }
}
