using GranVia.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Menú GranVia > Menú de inicio: abre la escena del menú (ver <see cref="MainMenu"/>); si no existe, la crea: una
    /// cámara vacía y el menú, sin ciudad ni gente, para que abra al momento.
    /// </summary>
    internal static class MenuInicioMenu
    {
        private const string ScenePath = "Assets/_Project/Scenes/Menu.unity";

        [MenuItem("GranVia/Menú de inicio/Abrir", priority = 1)]
        private static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorSceneManager.OpenScene(ScenePath);
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Cámara", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            camera.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor;
            camera.GetComponent<Camera>().backgroundColor = Color.black;
            camera.GetComponent<Camera>().cullingMask = 0;
            new GameObject("Menú de inicio", typeof(MainMenu));
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
    }

    /// <summary>Las fotos del menú: sin conversión de color (la interfaz se pinta en gamma) y con mips, que en las fichas salen reducidas.</summary>
    internal sealed class MenuPhotoImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/_Project/Resources/Menu/", System.StringComparison.Ordinal))
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            importer.sRGBTexture = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
