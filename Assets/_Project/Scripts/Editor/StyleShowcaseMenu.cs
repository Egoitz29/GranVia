using GranVia.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Pone en la escena de la calle el muestrario de estilo (<see cref="StyleShowcase"/>): las piezas hechas con
    /// estilo.py, para verlas con la luz de la partida. Las tareas de arte añaden aquí sus piezas mientras las
    /// hacen. Se puede lanzar sin tocar el editor con EditorTaskBridge («menu Gran Vía/…»).
    /// </summary>
    internal static class StyleShowcaseMenu
    {
        private const string ScenePath = "Assets/_Project/Scenes/GranViaCrowd.unity";

        private static readonly string[] Models =
        {
            // B4 · mobiliario pequeño (Tools/Blender/City/props.py).
            "Assets/_Project/Art/City/Prefabs/Bolardo.prefab",
            "Assets/_Project/Art/City/Prefabs/Papelera.prefab",
            "Assets/_Project/Art/City/Prefabs/Banco.prefab",
            "Assets/_Project/Art/City/Prefabs/Farola.prefab",
            "Assets/_Project/Art/City/Prefabs/Jardinera.prefab",
            "Assets/_Project/Art/City/Prefabs/CajaServicios.prefab",
            "Assets/_Project/Art/City/Prefabs/Terraza.prefab",
            "+Assets/_Project/Art/City/Prefabs/Sombrilla.prefab", // «+»: encima de la anterior (la terraza).
            "Assets/_Project/Art/City/Prefabs/CarritoCafe.prefab",
        };

        /// <summary>Metros entre piezas de la fila: caben la terraza con su sombrilla y el carrito.</summary>
        private const float Spacing = 2.6f;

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
            var showcase = new SerializedObject(root.AddComponent<StyleShowcase>());
            showcase.FindProperty("spacing").floatValue = Spacing;
            showcase.ApplyModifiedPropertiesWithoutUndo();
            Transform previous = null;
            foreach (string entry in Models)
            {
                bool onPrevious = entry.StartsWith("+");
                string path = onPrevious ? entry.Substring(1) : entry;
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null)
                {
                    Debug.LogWarning($"Muestrario: no está {path}");
                    continue;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                instance.transform.SetParent(onPrevious && previous != null ? previous : root.transform, false);
                if (!onPrevious)
                {
                    previous = instance.transform;
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"Muestrario de estilo colocado en {scene.path} con {root.transform.childCount} piezas.");
        }
    }
}
