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
        [Tooltip("Material del agente. Su shader tiene que admitir DOTS Instancing (p. ej. URP/Lit).")]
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

        [Header("Gente distinta (solo con un personaje por piezas, PeatonVario)")]
        [Tooltip("Cada peatón con su cara, su pelo, su sombrero y su ropa. Apagado, todos son el señor del bombín. Se aplica al darle a Play.")]
        [SerializeField] private bool variety = true;

        [Tooltip("Combinaciones de piezas distintas (cara, pelo, sombrero, ropa). Cada una es una malla más: subirla cuesta memoria y algunas llamadas de dibujo.")]
        [SerializeField, Range(1, 256)] private int silhouettes = 64;

        [Tooltip("Conjuntos de colores (piel, pelo, ropa). Salen gratis: es el alto de una textura pequeña. Se combinan con las siluetas.")]
        [SerializeField, Range(2, 1024)] private int outfits = 512;

        [Tooltip("Cambia el número para tener otra gente. El mismo número da siempre la misma.")]
        [SerializeField, Min(0)] private int lookSeed = 1;

        [Tooltip("Proporción de gente con sombrero, gorra, boina...")]
        [SerializeField, Range(0f, 1f)] private float hatChance = 0.5f;

        [Tooltip("Proporción con barba o bigote (entre quienes pueden llevarlos).")]
        [SerializeField, Range(0f, 1f)] private float beardChance = 0.45f;

        [SerializeField, Range(0f, 1f)] private float glassesChance = 0.2f;

        [Tooltip("Proporción con bufanda o mochila.")]
        [SerializeField, Range(0f, 1f)] private float accessoryChance = 0.3f;

        [Header("Ragdoll (muertes con física)")]
        [Tooltip("Prefab generado con Tools > Gran Vía > Crear ragdoll del peatón. Asignado = todas las muertes caen como ragdoll. Vacío = animación de muerte VAT.")]
        [SerializeField] private CrowdRagdoll ragdollPrefab;

        [Tooltip("Cuerpos con ragdoll a la vez, incluidos los que ya están quietos en el suelo. Al llegar al máximo desaparece el cuerpo en el suelo más lejano a la cámara.")]
        [SerializeField, Range(8, 512)] private int maxRagdolls = 128;

        [Tooltip("Empujón (m/s) en el pecho hacia el lado donde cae.")]
        [SerializeField, Range(0f, 10f)] private float ragdollPush = 1.5f;

        [Tooltip("Por debajo de esta velocidad (m/s) el cuerpo se da por parado y se congela.")]
        [SerializeField, Range(0.01f, 1f)] private float ragdollRestSpeed = 0.15f;

        [Tooltip("Segundos máximos de física por cuerpo antes de congelarlo aunque se siga moviendo.")]
        [SerializeField, Range(1f, 20f)] private float ragdollMaxSimulationTime = 6f;

        [Header("Nivel de detalle")]
        [Tooltip("Distancia (m) a la cámara por debajo de la cual un peatón usa la malla detallada (si el perfil la tiene).")]
        [SerializeField, Range(2f, 200f)] private float nearDetailDistance = 15f;

        [Tooltip("Margen (m) para no alternar de malla en el límite: se pasa a detallada a la distancia de arriba y se vuelve a la reducida a esa distancia más este margen.")]
        [SerializeField, Range(0f, 20f)] private float nearDetailHysteresis = 3f;

        [Tooltip("Hasta esta distancia (m) a la cámara se ve lo que hace la gente (el móvil, el café, los selfies...). Más lejos se la ve andar o parada.")]
        [SerializeField, Range(0f, 100f)] private float actionDistance = 30f;

        [Tooltip("A partir de esta distancia (m) a la cámara un peatón usa la malla mínima (si el perfil la tiene).")]
        [SerializeField, Range(10f, 400f)] private float lowDetailDistance = 45f;

        [Tooltip("Más allá de esta distancia (m) a la cámara los peatones no se dibujan (0 = siempre). A esa distancia ocupan uno o dos píxeles.")]
        [SerializeField, Range(0f, 2000f)] private float maxRenderDistance = 260f;

        [Tooltip("Lo mismo con la cámara libre (F): se ve la multitud desde más lejos (0 = siempre).")]
        [SerializeField, Range(0f, 2000f)] private float freeCameraRenderDistance = 1000f;

        [Header("Sombras")]
        [SerializeField] private ShadowCastingMode shadowCasting = ShadowCastingMode.On;
        [SerializeField] private bool receiveShadows = true;

        public Material AgentMaterial => agentMaterial;
        public CrowdAnimationProfile AnimationProfile => animationProfile;
        public bool UsesAnimatedModel => animationProfile != null && animationProfile.IsValid;
        public Mesh AgentMeshOverride => agentMeshOverride;
        public bool UsesWardrobe => UsesAnimatedModel && animationProfile.HasWardrobe;
        public bool Variety => variety;
        public int Silhouettes => silhouettes;
        public int Outfits => outfits;
        public uint LookSeed => (uint)lookSeed;
        public CrowdLookOdds LookOdds => new CrowdLookOdds { Hat = hatChance, Beard = beardChance, Glasses = glassesChance, Accessory = accessoryChance };
        public float CapsuleRadius => capsuleRadius;
        public float CapsuleHeight => Mathf.Max(capsuleHeight, 2f * capsuleRadius);
        public int CapsuleSegments => capsuleSegments;
        public int CapsuleHemisphereRings => capsuleHemisphereRings;
        public CrowdRagdoll RagdollPrefab => ragdollPrefab;
        public bool UsesRagdolls => ragdollPrefab != null;
        public int MaxRagdolls => maxRagdolls;
        public float RagdollPush => ragdollPush;
        public float RagdollRestSpeed => ragdollRestSpeed;
        public float RagdollMaxSimulationTime => ragdollMaxSimulationTime;
        public bool UsesNearDetail => UsesAnimatedModel && animationProfile.HasNearLevel;
        public float NearDetailDistance => nearDetailDistance;
        public float NearDetailHysteresis => nearDetailHysteresis;
        public float ActionDistance => actionDistance;
        public bool UsesLowDetail => UsesAnimatedModel && animationProfile.HasLowLevel;
        public float LowDetailDistance => Mathf.Max(lowDetailDistance, nearDetailDistance + nearDetailHysteresis);
        public float MaxRenderDistance => maxRenderDistance;
        public float FreeCameraRenderDistance => freeCameraRenderDistance;
        public ShadowCastingMode ShadowCasting => shadowCasting;
        public bool ReceiveShadows => receiveShadows;
    }
}
