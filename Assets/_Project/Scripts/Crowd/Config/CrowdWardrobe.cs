using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// El ropero de un personaje por piezas (Tools/Blender/PeatonVario): caras, pelo, sombreros y prendas sueltas con el
    /// mismo esqueleto. Las mallas del <see cref="CrowdAnimationProfile"/> llevan todas las piezas, una por submalla, en el
    /// orden de <see cref="PieceName"/>; <see cref="CrowdLookBook"/> combina las de cada peatón al empezar.
    /// Lo genera Tools > Gran Vía > Preparar los peatones variados.
    /// </summary>
    public sealed class CrowdWardrobe : ScriptableObject
    {
        [Tooltip("Nombre de cada submalla: Hueco_Pieza (por ejemplo, Sombrero_Gorra).")]
        [SerializeField] private string[] pieces = new string[0];

        [Tooltip("Todas las piezas con huesos, para los cuerpos con física. Mismas submallas.")]
        [SerializeField] private Mesh skinnedMesh;

        [Tooltip("Los sombreros sueltos, para cuando se caen. Uno por pieza; vacío en las que no son sombreros.")]
        [SerializeField] private Mesh[] looseHats = new Mesh[0];

        [Tooltip("Nombres de los huesos de la malla con huesos, en su orden.")]
        [SerializeField] private string[] bones = new string[0];

        [Tooltip("Material de los cameos: se animan con los huesos y no vértice a vértice. Vacío = no salen cameos.")]
        [SerializeField] private Material boneMaterial;

        [Tooltip("Los objetos de las acciones de la gente. Vacío = la gente solo anda y usa la ciudad.")]
        [SerializeField] private CrowdPropSet props;

        /// <summary>Los objetos que lleva la gente, o null si no están preparadas las acciones.</summary>
        public CrowdPropSet Props => boneMaterial != null && props != null && props.IsValid ? props : null;

        /// <summary>Con él se dibujan los cameos vivos y, de cerca, quien hace alguna acción. La UV2 de <see cref="SkinnedMesh"/> dice qué matriz de su textura usa cada vértice.</summary>
        public Material BoneMaterial => boneMaterial;

        public int PieceCount => pieces?.Length ?? 0;
        public string PieceName(int piece) => pieces[piece];
        public int FindPiece(string pieceName) => System.Array.IndexOf(pieces, pieceName);
        public Mesh SkinnedMesh => skinnedMesh;
        public Mesh LooseHat(int piece) => piece >= 0 && piece < looseHats.Length ? looseHats[piece] : null;

#if UNITY_EDITOR
        /// <summary>Usado por el horneador del editor.</summary>
        public void EditorAssignPieces(string[] names) => pieces = names;

        public string[] EditorBones => bones;
        public void EditorAssignBones(string[] names) => bones = names;
        public void EditorAssignBoneMaterial(Material material) => boneMaterial = material;
        public void EditorAssignProps(CrowdPropSet set) => props = set;

        /// <summary>Usado por el generador del ragdoll.</summary>
        public void EditorAssignBody(Mesh body, Mesh[] hats)
        {
            skinnedMesh = body;
            looseHats = hats;
        }
#endif
    }
}
