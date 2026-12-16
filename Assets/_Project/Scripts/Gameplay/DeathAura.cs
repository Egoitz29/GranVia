using GranVia.Crowd;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Aura al caminar (T9): la gente que pasa cerca de la Muerte cae sola. Cada
    /// <see cref="Interval"/> segundos muere un peatón al azar (vivo y sin marcar) a menos de
    /// <see cref="Radius"/> del jugador. Empieza apagada (radio 0) y se desbloquea con las mejoras.
    /// Solo actúa en primera persona; las muertes dan almas y contagian como cualquier otra.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class DeathAura : MonoBehaviour
    {
        private const int RingSegments = 48;

        [Tooltip("Radio (m) del aura alrededor del jugador. 0 = sin aura.")]
        [SerializeField, Min(0f)] private float radius;

        [Tooltip("Segundos entre una muerte del aura y la siguiente.")]
        [SerializeField, Min(0.05f)] private float interval = 2.5f;

        [Tooltip("Víctimas que se cobra el aura en cada pulso (la mejora «Aura voraz» lo sube).")]
        [SerializeField, Min(1)] private int victimsPerPulse = 1;

        [Header("Pulso")]
        [SerializeField] private Color pulseColor = new Color(0.35f, 0.3f, 0.45f, 0.35f);
        [SerializeField, Min(0.005f)] private float pulseWidth = 0.05f;
        [SerializeField, Min(0.01f)] private float pulseExpandTime = 0.35f;
        [SerializeField, Min(0.01f)] private float pulseFadeTime = 0.5f;

        private FirstPersonPlayer _player;
        private Material _ringMaterial;
        private float _nextPulse;
        private uint _pulseCount;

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

            if (_ringMaterial != null)
            {
                Destroy(_ringMaterial);
            }
        }

        private void Update()
        {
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
                if (!CrowdCommands.TryFindRandomAgentInRadius(center, radius, seed, out Unity.Entities.Entity victim, out _)
                    || !CrowdCommands.Kill(victim))
                {
                    break;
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

        /// <summary>Anillo tenue que se abre desde los pies del jugador hasta el borde del aura.</summary>
        private void SpawnPulse(Vector3 center)
        {
            if (_ringMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null)
                {
                    return;
                }

                _ringMaterial = new Material(shader);
            }

            if (Physics.Raycast(center + Vector3.up, Vector3.down, out RaycastHit hit, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                center = hit.point;
            }

            var ringObject = new GameObject("Aura");
            ringObject.transform.position = center;
            var line = ringObject.AddComponent<LineRenderer>();
            line.sharedMaterial = _ringMaterial;
            line.loop = true;
            line.useWorldSpace = true;
            line.positionCount = RingSegments;
            line.widthMultiplier = pulseWidth;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 0;

            ringObject.AddComponent<ScytheRing>().Begin(line, center, radius, pulseColor, pulseExpandTime, pulseFadeTime);
        }
    }
}
