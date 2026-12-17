using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Resultado del horneado VAT de un personaje (Tools > Gran Vía > Hornear animación VAT):
    /// malla reducida, material con las texturas de animación y datos de la zancada.
    /// Se asigna en <see cref="CrowdRenderConfig"/> para sustituir la cápsula.
    /// </summary>
    [CreateAssetMenu(fileName = "CrowdAnimationProfile", menuName = "Gran Vía/Crowd Animation Profile")]
    public sealed class CrowdAnimationProfile : ScriptableObject
    {
        [Tooltip("Malla en pose de reposo con el índice de vértice VAT en la UV0. Pivote en los pies.")]
        [SerializeField] private Mesh mesh;

        [Tooltip("Material con el shader 'GranVia/Crowd Vertex Animation' y las texturas VAT.")]
        [SerializeField] private Material material;

        [Tooltip("Metros que avanza el personaje en un ciclo completo de la animación. Sincroniza los pasos con la velocidad para que no patinen.")]
        [SerializeField, Min(0.05f)] private float cycleDistance = 1.4f;

        [Tooltip("Duración original del clip (s). Solo informativo.")]
        [SerializeField] private float clipLength;

        [Tooltip("Fotogramas horneados. Solo informativo.")]
        [SerializeField] private int frameCount;

        [Tooltip("Duración (s) de cada clip de muerte horneado. Vacío = sin animación de muerte (el cuerpo cae rígido).")]
        [SerializeField] private float[] deathDurations = new float[0];

        [Tooltip("Duración (s) de cada gesto horneado, en el orden de CrowdGesture. Vacío = la gente no se sienta ni charla.")]
        [SerializeField] private float[] gestureDurations = new float[0];

        [Header("Detalle cercano (opcional)")]
        [Tooltip("Malla con más triángulos para los peatones cerca de la cámara. Misma animación que la de arriba.")]
        [SerializeField] private Mesh nearMesh;

        [Tooltip("Material VAT de la malla cercana (sus propias texturas).")]
        [SerializeField] private Material nearMaterial;

        [Header("Detalle mínimo (opcional)")]
        [Tooltip("Malla con muy pocos triángulos para los peatones muy alejados de la cámara. Misma animación.")]
        [SerializeField] private Mesh lowMesh;

        [Tooltip("Material VAT de la malla mínima (sus propias texturas).")]
        [SerializeField] private Material lowMaterial;

        [Header("Encaje con el modelo original (lo usa el ragdoll)")]
        [Tooltip("Punto del modelo que quedó como pivote (entre los pies), en sus unidades.")]
        [SerializeField] private Vector3 modelOrigin;

        [Tooltip("Avance del clip original por ciclo, en unidades del modelo: la malla horneada anda en el sitio.")]
        [SerializeField] private Vector3 modelDrift;

        [Tooltip("Escala del modelo a la malla horneada.")]
        [SerializeField] private float modelScale = 1f;

        [Header("Gente distinta (opcional)")]
        [Tooltip("Piezas del personaje. Si lo tiene, las mallas de arriba llevan todas las piezas (una submalla cada una) y el juego combina las de cada peatón.")]
        [SerializeField] private CrowdWardrobe wardrobe;

        public CrowdWardrobe Wardrobe => wardrobe;
        public bool HasWardrobe => wardrobe != null && wardrobe.PieceCount > 0;
        public Vector3 ModelOrigin => modelOrigin;
        public Vector3 ModelDrift => modelDrift;
        public float ModelScale => modelScale;

        /// <summary>Malla reducida: la que usan los peatones a media distancia.</summary>
        public Mesh Mesh => mesh;
        public Material Material => material;
        public Mesh NearMesh => nearMesh;
        public Material NearMaterial => nearMaterial;
        public bool HasNearLevel => nearMesh != null && nearMaterial != null;
        public Mesh LowMesh => lowMesh;
        public Material LowMaterial => lowMaterial;
        public bool HasLowLevel => lowMesh != null && lowMaterial != null;
        public float CycleDistance => cycleDistance;
        public int DeathClipCount => deathDurations?.Length ?? 0;
        public float DeathDuration(int clip) => deathDurations[clip];

        /// <summary>¿Trae todos los gestos? Sin ellos nadie usa los bancos.</summary>
        public bool HasGestures => gestureDurations != null && gestureDurations.Length >= CrowdGestures.Count;
        public float GestureDuration(CrowdGesture gesture) => gestureDurations[(int)gesture];

        public bool IsValid => mesh != null && material != null;

#if UNITY_EDITOR
        public void EditorAssignWardrobe(CrowdWardrobe bakedWardrobe) => wardrobe = bakedWardrobe;

        public void EditorAssignGestures(float[] durations) => gestureDurations = durations;

        public void EditorAssignModelFit(Vector3 origin, Vector3 driftPerCycle, float scale)
        {
            modelOrigin = origin;
            modelDrift = driftPerCycle;
            modelScale = scale;
        }

        /// <summary>Usado por el horneador del editor.</summary>
        public void EditorAssign(
            Mesh bakedMesh, Material bakedMaterial, Mesh bakedNearMesh, Material bakedNearMaterial,
            Mesh bakedLowMesh, Material bakedLowMaterial,
            float bakedCycleDistance, float bakedClipLength, int bakedFrameCount, float[] bakedDeathDurations)
        {
            lowMesh = bakedLowMesh;
            lowMaterial = bakedLowMaterial;
            deathDurations = bakedDeathDurations;
            mesh = bakedMesh;
            material = bakedMaterial;
            nearMesh = bakedNearMesh;
            nearMaterial = bakedNearMaterial;
            cycleDistance = bakedCycleDistance;
            clipLength = bakedClipLength;
            frameCount = bakedFrameCount;
        }
#endif
    }
}
