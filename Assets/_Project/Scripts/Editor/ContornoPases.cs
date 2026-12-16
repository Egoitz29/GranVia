using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// El contorno de tinta de <c>GranVia/City/Prop</c> es un pase aparte («Outline», LightMode SRPDefaultUnlit) que
    /// URP dibuja en todos los objetos con el shader, aunque <c>_OutlineWidth</c> sea 0: con todo el mobiliario de la
    /// calle en Paleta.mat eso duplicaba las llamadas de dibujo (C9, Docs/Estilo/final/RESUMEN.md). Aquí el pase se
    /// apaga en los materiales sin contorno y se enciende en los que lo tienen, cada vez que se guarda un material.
    /// </summary>
    internal sealed class ContornoPases : AssetPostprocessor
    {
        private const string ShaderName = "GranVia/City/Prop";
        private const string OutlinePass = "SRPDefaultUnlit";

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (string path in imported)
            {
                if (path.EndsWith(".mat"))
                {
                    Ajustar(AssetDatabase.LoadAssetAtPath<Material>(path));
                }
            }
        }

        [MenuItem("Gran Vía/Arte/Ajustar pases de contorno")]
        private static void AjustarTodos()
        {
            int changed = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Project" }))
            {
                changed += Ajustar(AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid))) ? 1 : 0;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"Pases de contorno ajustados en {changed} materiales.");
        }

        /// <summary>Deja el pase de contorno encendido solo si el material tiene contorno. Devuelve si ha cambiado.</summary>
        public static bool Ajustar(Material material)
        {
            if (material == null || material.shader == null || material.shader.name != ShaderName || !material.HasProperty("_OutlineWidth"))
            {
                return false;
            }

            bool wanted = material.GetFloat("_OutlineWidth") > 0f;
            if (material.GetShaderPassEnabled(OutlinePass) == wanted)
            {
                return false;
            }

            material.SetShaderPassEnabled(OutlinePass, wanted);
            EditorUtility.SetDirty(material);
            return true;
        }
    }
}
