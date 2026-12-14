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

        [Header("Detalle cercano (opcional)")]
        [Tooltip("Malla con más triángulos para los peatones cerca de la cámara. Misma animación que la de arriba.")]
        [SerializeField] private Mesh nearMesh;

        [Tooltip("Material VAT de la malla cercana (sus propias texturas).")]
        [SerializeField] private Material nearMaterial;

        /// <summary>Malla reducida: la que usan los peatones lejanos.</summary>
        public Mesh Mesh => mesh;
        public Material Material => material;
        public Mesh NearMesh => nearMesh;
        public Material NearMaterial => nearMaterial;
        public bool HasNearLevel => nearMesh != null && nearMaterial != null;
        public float CycleDistance => cycleDistance;
        public int DeathClipCount => deathDurations?.Length ?? 0;
        public float DeathDuration(int clip) => deathDurations[clip];

        public bool IsValid => mesh != null && material != null;

#if UNITY_EDITOR
        /// <summary>Usado por el horneador del editor.</summary>
        public void EditorAssign(
            Mesh bakedMesh, Material bakedMaterial, Mesh bakedNearMesh, Material bakedNearMaterial,
            float bakedCycleDistance, float bakedClipLength, int bakedFrameCount, float[] bakedDeathDurations)
        {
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
