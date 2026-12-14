using GranVia.Crowd;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools.Animation
{
    /// <summary>
    /// Coloca en la escena una fila de personajes del perfil VAT seleccionado, con fases distintas,
    /// para revisar el horneado sin entrar en Play (renderizado clásico, sin ECS).
    /// </summary>
    public static class CrowdVatPreview
    {
        private const int PreviewCount = 6;
        private const float Spacing = 1.2f;

        [MenuItem("Tools/Gran Vía/Previsualizar perfil VAT seleccionado")]
        private static void CreatePreview()
        {
            if (!(Selection.activeObject is CrowdAnimationProfile profile) || !profile.IsValid)
            {
                EditorUtility.DisplayDialog("Previsualizar VAT", "Selecciona un CrowdAnimationProfile válido en el Project.", "OK");
                return;
            }

            var root = new GameObject($"VAT Preview ({profile.name})");
            Undo.RegisterCreatedObjectUndo(root, "Previsualizar VAT");
            for (int i = 0; i < PreviewCount; i++)
            {
                var character = new GameObject($"Phase {i}/{PreviewCount}");
                character.transform.SetParent(root.transform, false);
                character.transform.localPosition = new Vector3(i * Spacing, 0f, 0f);
                character.AddComponent<MeshFilter>().sharedMesh = profile.Mesh;
                var meshRenderer = character.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = profile.Material;

                var properties = new MaterialPropertyBlock();
                properties.SetFloat("_AnimPhase", (float)i / PreviewCount);
                meshRenderer.SetPropertyBlock(properties);
            }

            Selection.activeGameObject = root;
            SceneView.FrameLastActiveSceneView();
        }
    }
}
