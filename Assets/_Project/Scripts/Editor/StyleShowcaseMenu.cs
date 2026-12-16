using GranVia.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Pone en la escena de la calle el muestrario de estilo (<see cref="StyleShowcase"/>): el bolardo viejo y el de
    /// muestra hecho con estilo.py, para compararlos con la luz de la partida. Las tareas de arte añaden aquí sus
    /// piezas mientras las hacen. Se puede lanzar sin tocar el editor con EditorTaskBridge («menu Gran Vía/…»).
    /// </summary>
    internal static class StyleShowcaseMenu
    {
        private const string ScenePath = "Assets/_Project/Scenes/GranViaCrowd.unity";

        private static readonly string[] Models =
        {
            "Assets/_Project/Art/City/Prefabs/Bollard.prefab", // El de antes, para comparar.
            "Assets/_Project/Art/Estilo/Muestra/Bolardo.fbx",
            "Assets/_Project/Art/Estilo/Muestra/Bolardo.fbx",
            "Assets/_Project/Art/Estilo/Muestra/Bolardo.fbx",
        };

        [MenuItem("Gran Vía/Arte/Colocar muestrario de estilo")]
        private static void Place()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    return;
                }

                scene = EditorSceneManager.OpenScene(ScenePath);
            }

            foreach (StyleShowcase old in Object.FindObjectsByType<StyleShowcase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Undo.DestroyObjectImmediate(old.gameObject);
            }

            var root = new GameObject("Muestrario de estilo");
            Undo.RegisterCreatedObjectUndo(root, "Muestrario de estilo");
            root.AddComponent<StyleShowcase>();
            foreach (string path in Models)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null)
                {
                    Debug.LogWarning($"Muestrario: no está {path}");
                    continue;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                instance.transform.SetParent(root.transform, false);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"Muestrario de estilo colocado en {scene.path} con {root.transform.childCount} piezas.");
        }
    }
}
