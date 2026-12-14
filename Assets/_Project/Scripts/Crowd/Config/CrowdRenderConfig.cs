using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Crowd
{
    /// <summary>
    /// Representación visual de los peatones. Hoy una cápsula; mañana puede apuntar a un
    /// modelo animado (p. ej. con Vertex Animation Textures) sin tocar la simulación.
    /// </summary>
    [CreateAssetMenu(fileName = "CrowdRenderConfig", menuName = "Gran Vía/Crowd Render Config")]
    public sealed class CrowdRenderConfig : ScriptableObject
    {
        [Tooltip("Material del agente. Debe ser compatible con Entities Graphics (p. ej. URP/Lit).")]
        [SerializeField] private Material agentMaterial;

        [Tooltip("Personaje animado horneado (VAT). Si está asignado, sustituye a la cápsula y al material de arriba.")]
        [SerializeField] private CrowdAnimationProfile animationProfile;

        [Tooltip("Malla opcional. Si está vacía se genera una cápsula con las medidas de abajo. El pivote debe estar en los pies.")]
        [SerializeField] private Mesh agentMeshOverride;

        [Header("Cápsula generada")]
        [Tooltip("Radio visual de referencia (m). Se escala por agente según su radio simulado.")]
        [SerializeField, Range(0.05f, 1f)] private float capsuleRadius = 0.25f;

        [Tooltip("Altura total de la cápsula (m).")]
        [SerializeField, Range(0.2f, 3f)] private float capsuleHeight = 1.75f;

        [Tooltip("Segmentos alrededor del eje. Pocos polígonos: se dibujan decenas de miles.")]
        [SerializeField, Range(6, 32)] private int capsuleSegments = 12;

        [Tooltip("Anillos por cada semiesfera.")]
        [SerializeField, Range(1, 8)] private int capsuleHemisphereRings = 3;

        [Header("Sombras")]
        [SerializeField] private ShadowCastingMode shadowCasting = ShadowCastingMode.On;
        [SerializeField] private bool receiveShadows = true;

        public Material AgentMaterial => agentMaterial;
        public CrowdAnimationProfile AnimationProfile => animationProfile;
        public bool UsesAnimatedModel => animationProfile != null && animationProfile.IsValid;
        public Mesh AgentMeshOverride => agentMeshOverride;
        public float CapsuleRadius => capsuleRadius;
        public float CapsuleHeight => Mathf.Max(capsuleHeight, 2f * capsuleRadius);
        public int CapsuleSegments => capsuleSegments;
        public int CapsuleHemisphereRings => capsuleHemisphereRings;
        public ShadowCastingMode ShadowCasting => shadowCasting;
        public bool ReceiveShadows => receiveShadows;
    }
}
