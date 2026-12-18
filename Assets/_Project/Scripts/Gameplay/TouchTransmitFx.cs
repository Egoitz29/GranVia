using System.Collections;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La Muerte pasa del dedo al tocado (B7). La carga es un pulso de tinta que recorre el brazo hasta el dedo
    /// (<see cref="DeathArmView"/> y WeaponSurface.shader); aquí va la descarga: al llegar el dedo el hueso da un
    /// fogonazo violeta y el tiempo se para un instante (hit-stop). Después la mancha de tinta se abre en el cuerpo
    /// (shader de la gente, <c>AgentGrey</c>).
    /// Se crea solo; escucha a <see cref="DeathArmView"/>.
    /// </summary>
    [DefaultExecutionOrder(30)] // Después de DeathArmView (20).
    public sealed class TouchTransmitFx : MonoBehaviour
    {
        /// <summary>El violeta del filo, en HDR para el hueso (InkFx.ShadowViolet en lineal, brillando).</summary>
        private static readonly Color BoneFlash = new Color(0.36f, 0.16f, 1f) * 1.3f;

        [Header("Descarga")]
        [Tooltip("Fogonazo violeta del hueso al tocar.")]
        [SerializeField, Min(0f)] private float contactGlow = 0.6f;

        [Tooltip("Segundos (reales) que se para el tiempo al tocar. 0 = sin parón.")]
        [SerializeField, Min(0f)] private float hitStop = 0.07f;

        private DeathArmView _arm;
        private bool _stopping;

        public static TouchTransmitFx Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<TouchTransmitFx>() == null)
            {
                new GameObject(nameof(TouchTransmitFx)).AddComponent<TouchTransmitFx>();
            }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (_arm != null)
            {
                _arm.Contact -= OnContact;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (_arm == null && DeathArmView.Instance != null)
            {
                _arm = DeathArmView.Instance;
                _arm.Contact += OnContact;
            }
        }

        private void OnContact(bool reached)
        {
            if (!reached)
            {
                return;
            }

            _arm.Flash(BoneFlash, contactGlow);
            if (hitStop > 0f && !_stopping && Mathf.Approximately(Time.timeScale, 1f))
            {
                StartCoroutine(HitStop());
            }
        }

        private IEnumerator HitStop()
        {
            _stopping = true;
            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(hitStop);
            if (Mathf.Approximately(Time.timeScale, 0.05f))
            {
                Time.timeScale = 1f;
            }

            _stopping = false;
        }
    }
}
