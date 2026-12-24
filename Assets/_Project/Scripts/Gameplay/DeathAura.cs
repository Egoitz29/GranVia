using GranVia.Crowd;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Aura al caminar (T9): la gente que pasa cerca de la Muerte cae sola. Cada
    /// <see cref="Interval"/> segundos muere un peatón al azar (vivo y sin marcar) a menos de
    /// <see cref="Radius"/> del jugador. Empieza apagada (radio 0) y se desbloquea con las mejoras.
    /// Solo actúa en primera persona; las muertes dan almas, pero no contagian (eso es de la magia).
    /// Cada pulso se ve como un ensō de tinta con filo turquesa (<see cref="InkFx"/>).
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class DeathAura : MonoBehaviour
    {
        [Tooltip("Radio (m) del aura alrededor del jugador. 0 = sin aura.")]
        [SerializeField, Min(0f)] private float radius;

        [Tooltip("Segundos entre una muerte del aura y la siguiente.")]
        [SerializeField, Min(0.05f)] private float interval = 2.5f;

        [Tooltip("Víctimas que se cobra el aura en cada pulso (la mejora «Aura voraz» lo sube).")]
        [SerializeField, Min(1)] private int victimsPerPulse = 1;

        [Header("Pulso (sRGB)")]
        [Tooltip("Filo del anillo de tinta: el turquesa de la rama del aura.")]
        [SerializeField] private Color pulseColor = new Color(0.439f, 0.859f, 0.902f, 1f); // #70DBE6

        [Tooltip("Filo del humo que levanta (el cuerpo es tinta): turquesa.")]
        [SerializeField] private Color smokeColor = new Color(0.439f, 0.859f, 0.902f, 1f); // #70DBE6

        [SerializeField, Min(0.005f)] private float pulseWidth = 0.28f;
        [SerializeField, Min(0.01f)] private float pulseExpandTime = 0.38f;
        [SerializeField, Min(0.01f)] private float pulseFadeTime = 0.55f;

        private FirstPersonPlayer _player;
        private float _nextPulse;
        private uint _pulseCount;

        /// <summary>Con el aura muy subida, el humo de los pies solo sale en estas víctimas de cada pulso.</summary>
        private const int MaxMarks = 10;

        /// <summary>En qué parte de la apertura llega el anillo al borde (se abre rápido al principio): ahí brota el humo.</summary>
        private const float RimShare = 0.6f;

        private bool _wispsPending;
        private float _wispsAt;
        private Vector3 _wispsCenter;
        private float _wispsRadius;

        public static DeathAura Instance { get; private set; }

        public float Radius
        {
            get => radius;
            set => radius = Mathf.Max(0f, value);
        }

        public float Interval
        {
            get => interval;
            set => interval = Mathf.Max(0.05f, value);
        }

        public int VictimsPerPulse
        {
            get => victimsPerPulse;
            set => victimsPerPulse = Mathf.Max(1, value);
        }

        public bool IsActive => radius > 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<DeathAura>() == null)
            {
                new GameObject(nameof(DeathAura)).AddComponent<DeathAura>();
            }
        }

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

        private void Update()
        {
            if (_wispsPending && Time.time >= _wispsAt)
            {
                RaiseWisps();
            }

            if (!IsActive)
            {
                _nextPulse = Time.time + interval; // Al desbloquearla no mata nada en el primer frame.
                return;
            }

            if (Time.time < _nextPulse)
            {
                return;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            if (_player == null || !_player.isActiveAndEnabled || !_player.IsFirstPerson || GameInput.MenuOpen)
            {
                return;
            }

            _nextPulse = Time.time + interval;
            Vector3 center = _player.transform.position;
            _pulseCount++;
            int killed = 0;
            for (int i = 0; i < victimsPerPulse; i++)
            {
                // Cada muerte se aplica en el acto: la siguiente búsqueda ya no la encuentra.
                uint seed = math.hash(new uint3(_pulseCount, (uint)Time.frameCount, (uint)i)) | 1u;
                if (!CrowdCommands.TryFindRandomAgentInRadius(center, radius, seed, out Unity.Entities.Entity victim, out float3 feet)
                    || !CrowdCommands.Kill(victim, bloodless: true))
                {
                    break;
                }

                if (i < MaxMarks)
                {
                    MarkVictim(feet);
                }

                killed++;
            }

            if (killed > 0)
            {
                SpawnPulse(center);
            }
            else
            {
                // Nadie cerca: se vuelve a mirar pronto en vez de esperar un intervalo entero.
                _nextPulse = Time.time + Mathf.Min(interval, 0.25f);
            }
        }

        /// <summary>
        /// Un ensō de tinta con el filo turquesa del aura que se abre desde los pies del jugador hasta el borde, con
        /// unas bocanadas que se levantan por donde pasa.
        /// </summary>
        private void SpawnPulse(Vector3 center)
        {
            if (Physics.Raycast(center + Vector3.up, Vector3.down, out RaycastHit hit, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                center = hit.point;
            }

            InkFx.Instance.Enso(center, Mathf.Min(0.4f, radius * 0.2f), radius, pulseWidth, pulseColor, pulseExpandTime, 0.06f, pulseFadeTime);
            if (_wispsPending)
            {
                RaiseWisps(); // Pulsos muy seguidos: el humo del anterior no se pierde.
            }

            _wispsPending = true;
            _wispsAt = Time.time + pulseExpandTime * RimShare;
            _wispsCenter = center;
            _wispsRadius = radius;
        }

        /// <summary>El humo que levanta el anillo al llegar al borde.</summary>
        private void RaiseWisps()
        {
            _wispsPending = false;
            InkFx ink = InkFx.Instance;
            Vector3 center = _wispsCenter;
            float radius = _wispsRadius;
            int wisps = Mathf.Clamp(Mathf.RoundToInt(radius * 0.8f), 3, 8);
            for (int i = 0; i < wisps; i++)
            {
                float angle = (i + Random.value * 0.6f) / wisps * Mathf.PI * 2f;
                Vector3 at = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (radius * Random.Range(0.85f, 1f)) + Vector3.up * 0.2f;
                ink.Smoke(at, 1, 0.1f, new Vector2(0.35f, 0.6f), new Vector2(0.7f, 1.1f), Vector3.up * 0.5f, smokeColor);
            }
        }

        /// <summary>A los pies de cada víctima: una bocanada de humo.</summary>
        private void MarkVictim(Vector3 feet)
        {
            InkFx ink = InkFx.Instance;
            ink.Smoke(feet + Vector3.up * 0.35f, 1, 0.1f, new Vector2(0.4f, 0.6f), new Vector2(0.6f, 0.9f), Vector3.up * 0.5f, smokeColor);
        }
    }
}
