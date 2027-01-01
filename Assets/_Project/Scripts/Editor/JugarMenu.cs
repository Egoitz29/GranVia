using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Menú GranVia > Jugar: al dar a Play se empieza por el menú de inicio, esté abierta la escena que esté (se puede quitar), y
    /// la build del juego completo para probar.
    /// </summary>
    [InitializeOnLoad]
    internal static class JugarMenu
    {
        private const string MenuScenePath = "Assets/_Project/Scenes/Menu.unity";
        private const string StartMenu = "GranVia/Jugar/Al dar a Play, empezar por el menú";
        private const string StartKey = "GranVia.EmpezarPorElMenu";

        private static bool StartsAtMenu => EditorPrefs.GetBool(StartKey, true);

        static JugarMenu()
        {
            EditorApplication.delayCall += Apply; // Al cargar el dominio aún no se pueden pedir assets.
        }

        /// <summary>También al acabar una captura.</summary>
        internal static void Apply() =>
            EditorSceneManager.playModeStartScene = StartsAtMenu ? AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuScenePath) : null;

        /// <summary>Las capturas y el bot juegan en la escena que esté abierta.</summary>
        internal static void StartHere() => EditorSceneManager.playModeStartScene = null;

        [MenuItem(StartMenu, priority = 1)]
        private static void Toggle()
        {
            EditorPrefs.SetBool(StartKey, !StartsAtMenu);
            Apply();
        }

        [MenuItem(StartMenu, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(StartMenu, StartsAtMenu);
            return !EditorApplication.isPlaying;
        }

        /// <summary>El juego completo, con el laboratorio (se abre escribiendo LABORATORIO en el menú).</summary>
        [MenuItem("GranVia/Jugar/Compilar el juego", priority = 20)]
        private static void Build() =>
            DemoMenu.Build("Juego", EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(), "Build/Juego/GazillionSouls.exe");
    }
}
