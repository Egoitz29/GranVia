using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Menú GranVia > Laboratorio: abre la escena de pruebas (ver GranVia.Gameplay.Laboratorio). Es una copia de la
    /// escena del juego; si no existe, se crea al abrirla.
    /// </summary>
    public static class LaboratorioMenu
    {
        private const string GameScenePath = "Assets/_Project/Scenes/GranViaCrowd.unity";
        private const string LabScenePath = "Assets/_Project/Scenes/Laboratorio.unity";

        [MenuItem("GranVia/Laboratorio/Abrir laboratorio", priority = 1)]
        private static void Open()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(LabScenePath) == null && !Copy())
            {
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(LabScenePath);
            }
        }

        [MenuItem("GranVia/Laboratorio/Volver a la escena del juego", priority = 2)]
        private static void Back()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(GameScenePath);
            }
        }

        [MenuItem("GranVia/Laboratorio/Rehacer como copia de la escena del juego", priority = 20)]
        private static void Recreate()
        {
            if (!EditorUtility.DisplayDialog("Laboratorio", "Se sustituye la escena del laboratorio por una copia nueva de la del juego. ¿Seguir?", "Rehacer", "Cancelar"))
            {
                return;
            }

            AssetDatabase.DeleteAsset(LabScenePath);
            Open();
        }

        private static bool Copy()
        {
            if (!AssetDatabase.CopyAsset(GameScenePath, LabScenePath))
            {
                Debug.LogError($"Laboratorio: no se pudo copiar {GameScenePath} a {LabScenePath}.");
                return false;
            }

            return true;
        }
    }
}
