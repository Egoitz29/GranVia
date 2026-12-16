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

        [Header("Andares (ritmos y huida)")]
        [Tooltip("Metros por ciclo de cada clip de andar horneado (el 0 es el principal). Vacío = solo el principal.")]
        [SerializeField] private float[] walkCycleDistances = new float[0];

        [Tooltip("Duración (s) de cada clip de andar horneado.")]
        [SerializeField] private float[] walkClipLengths = new float[0];

        [Tooltip("Clip de andar que usan los asustados al huir, o -1.")]
        [SerializeField] private int fleeClip = -1;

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

        /// <summary>Clips de andar horneados (al menos 1, el principal).</summary>
        public int WalkClipCount => Mathf.Max(1, walkCycleDistances?.Length ?? 0);

        /// <summary>Metros que avanza el clip de andar <paramref name="clip"/> en un ciclo.</summary>
        public float WalkCycleDistance(int clip) =>
            walkCycleDistances != null && clip < walkCycleDistances.Length ? walkCycleDistances[clip] : cycleDistance;

        /// <summary>Velocidad (m/s, escala 1) a la que el clip <paramref name="clip"/> no patina.</summary>
        public float WalkNaturalSpeed(int clip) =>
            walkClipLengths != null && clip < walkClipLengths.Length && walkClipLengths[clip] > 0f
                ? WalkCycleDistance(clip) / walkClipLengths[clip]
                : WalkCycleDistance(clip) / Mathf.Max(clipLength, 0.01f);

        public int FleeClip => fleeClip >= 0 && fleeClip < WalkClipCount ? fleeClip : -1;

        public bool IsValid => mesh != null && material != null;

#if UNITY_EDITOR
        /// <summary>Usado por el horneador del editor: los clips de andar (el 0 es el principal) y cuál es la huida.</summary>
        public void EditorAssignWalks(float[] cycleDistances, float[] clipLengths, int flee)
        {
            walkCycleDistances = cycleDistances;
            walkClipLengths = clipLengths;
            fleeClip = flee;
        }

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
