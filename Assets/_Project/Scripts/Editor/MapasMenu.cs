using System.Collections.Generic;
using System.Linq;
using GranVia.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Menú GranVia > Mapas: los otros mapas (Campos Elíseos y Times Square). Cada uno es una copia de la escena del
    /// juego con su propia <see cref="StreetEnvironmentConfig"/> (la de la Gran Vía copiada, con su ciudad, sin los
    /// desniveles y también sin calles laterales). La ciudad la levantan CityBlocks/TimesBlocks y StreetDresser según
    /// <see cref="StreetTheme"/>.
    /// </summary>
    public static class MapasMenu
    {
        private const string GameScenePath = "Assets/_Project/Scenes/GranViaCrowd.unity";
        private const string GameConfigPath = "Assets/_Project/ScriptableObjects/StreetEnvironmentConfig.asset";

        private sealed class Map
        {
            public string Name;
            public StreetTheme Theme;
            public float Rise;
            public float[] SideStreets; // Vacío: la avenida es una recta cerrada, como la Gran Vía.
            public float SideStreetWidth;
            public int Seed;
            public string Signs; // Atlas de rótulos en el idioma de la ciudad (Tools/Blender/City/rotulos.ps1 -Lang).

            public string ScenePath => $"Assets/_Project/Scenes/{Name}.unity";
            public string ConfigPath => $"Assets/_Project/ScriptableObjects/StreetEnvironmentConfig_{Name}.asset";
        }

        private static readonly Map[] Maps =
        {
            new Map
            {
                Name = "CamposEliseos", Theme = StreetTheme.CamposEliseos, Rise = 4f,
                SideStreets = new float[0], SideStreetWidth = 16f, Seed = 1789, Signs = "Signs_Color_FR",
            },
            new Map
            {
                Name = "TimesSquare", Theme = StreetTheme.TimesSquare, Rise = 0.5f,
                SideStreets = new float[0], SideStreetWidth = 18f, Seed = 1904, Signs = "Signs_Color_EN",
            },
        };

        [MenuItem("GranVia/Mapas/Abrir Campos Elíseos", priority = 1)]
        private static void OpenParis() => Open(Maps[0]);

        [MenuItem("GranVia/Mapas/Abrir Times Square", priority = 2)]
        private static void OpenTimesSquare() => Open(Maps[1]);

        [MenuItem("GranVia/Mapas/Volver a la Gran Vía", priority = 3)]
        private static void Back()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(GameScenePath);
            }
        }

        /// <summary>Crea lo que falte (configuración y escena) y pone al día las medidas de cada mapa. No toca la escena abierta.</summary>
        [MenuItem("GranVia/Mapas/Crear o poner al día los mapas", priority = 20)]
        public static void CreateAll()
        {
            foreach (Map map in Maps)
            {
                Create(map, false);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("Mapas: Campos Elíseos y Times Square listos (GranVia > Mapas para abrirlos).");
        }

        /// <summary>Vuelve a copiar las escenas de los mapas desde la del juego (lo que se haya cambiado en ellas se pierde).</summary>
        [MenuItem("GranVia/Mapas/Rehacer las escenas como copia de la del juego", priority = 21)]
        public static void RecreateAll()
        {
            foreach (Map map in Maps)
            {
                Create(map, true);
            }

            AssetDatabase.SaveAssets();
        }

        private static void Open(Map map)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null)
            {
                Create(map, false);
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(map.ScenePath);
            }
        }

        private static void Create(Map map, bool recopyScene)
        {
            StreetEnvironmentConfig config = Configure(map);
            if (config == null)
            {
                return;
            }

            if (recopyScene && AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) != null)
            {
                if (SceneIsOpen(map.ScenePath))
                {
                    Debug.LogError($"Mapas: {map.ScenePath} está abierta; ábrase otra escena para rehacerla.");
                    return;
                }

                AssetDatabase.DeleteAsset(map.ScenePath);
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(map.ScenePath) == null && !AssetDatabase.CopyAsset(GameScenePath, map.ScenePath))
            {
                Debug.LogError($"Mapas: no se pudo copiar {GameScenePath} a {map.ScenePath}.");
                return;
            }

            AssignConfig(map.ScenePath, config);
            AddToBuild(map.ScenePath);
        }

        /// <summary>La configuración del mapa: copia de la de la Gran Vía con lo propio de esta ciudad.</summary>
        private static StreetEnvironmentConfig Configure(Map map)
        {
            if (AssetDatabase.LoadAssetAtPath<StreetEnvironmentConfig>(map.ConfigPath) == null
                && !AssetDatabase.CopyAsset(GameConfigPath, map.ConfigPath))
            {
                Debug.LogError($"Mapas: no se pudo copiar {GameConfigPath} a {map.ConfigPath}.");
                return null;
            }

            var config = AssetDatabase.LoadAssetAtPath<StreetEnvironmentConfig>(map.ConfigPath);
            var serialized = new SerializedObject(config);
            serialized.FindProperty("theme").enumValueIndex = (int)map.Theme;
            serialized.FindProperty("longitudinalRise").floatValue = map.Rise;
            serialized.FindProperty("elevationFeatures").ClearArray(); // Calles llanas: los desniveles son de la Gran Vía.
            serialized.FindProperty("groundMeshResolution").floatValue = 2f; // Más suelo (jardines, explanadas): rejilla de 2 m.
            serialized.FindProperty("buildingRandomSeed").intValue = map.Seed;
            serialized.FindProperty("sideStreetWidth").floatValue = map.SideStreetWidth;
            serialized.FindProperty("signs").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Project/Art/City/Textures/{map.Signs}.png");
            SerializedProperty streets = serialized.FindProperty("sideStreetPositions");
            streets.ClearArray();
            for (int i = 0; i < map.SideStreets.Length; i++)
            {
                streets.InsertArrayElementAtIndex(i);
                streets.GetArrayElementAtIndex(i).floatValue = map.SideStreets[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
            return config;
        }

        /// <summary>Abre la escena aparte (sin cerrar la que hay abierta), le pone la configuración y la guarda.</summary>
        private static void AssignConfig(string scenePath, StreetEnvironmentConfig config)
        {
            bool wasOpen = SceneIsOpen(scenePath);
            UnityEngine.SceneManagement.Scene scene = wasOpen
                ? UnityEngine.SceneManagement.SceneManager.GetSceneByPath(scenePath)
                : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            bool changed = false;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (StreetEnvironment street in root.GetComponentsInChildren<StreetEnvironment>(true))
                {
                    var serialized = new SerializedObject(street);
                    SerializedProperty property = serialized.FindProperty("config");
                    if (property.objectReferenceValue != config)
                    {
                        property.objectReferenceValue = config;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            if (!wasOpen)
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static bool SceneIsOpen(string scenePath)
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).path == scenePath)
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddToBuild(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == scenePath))
            {
                return;
            }

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
