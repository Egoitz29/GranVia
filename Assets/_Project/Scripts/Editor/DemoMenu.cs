using GranVia.Gameplay;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>Menú GranVia > Demo: jugarla en el editor y compilarla. Sus reglas están en <see cref="Demo"/>.</summary>
    public static class DemoMenu
    {
        private const string PlayMenu = "GranVia/Demo/Jugar en modo demo";
        private const string OutputPath = "Build/Demo/GazillionSoulsDemo.exe";

        [MenuItem(PlayMenu, priority = 1)]
        private static void Toggle()
        {
            bool demo = !EditorPrefs.GetBool(Demo.EditorKey, false);
            EditorPrefs.SetBool(Demo.EditorKey, demo);
            Debug.Log(demo ? "Al dar a Play se juega a la demo, con su propia partida." : "Al dar a Play se juega al juego completo.");
        }

        [MenuItem(PlayMenu, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(PlayMenu, EditorPrefs.GetBool(Demo.EditorKey, false));
            return !EditorApplication.isPlaying;
        }

        /// <summary>Solo el menú y la Gran Vía, con GRANVIA_DEMO. No cambia los ajustes del proyecto.</summary>
        [MenuItem("GranVia/Demo/Compilar la demo", priority = 20)]
        public static void Build()
        {
            if (Demo.StorePage.Length == 0)
            {
                Debug.LogWarning("Demo: sin página de Steam (Demo.StorePage), el cierre sale sin el botón de la lista de deseados.");
            }

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/_Project/Scenes/Menu.unity", "Assets/_Project/Scenes/GranViaCrowd.unity" },
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                extraScriptingDefines = new[] { "GRANVIA_DEMO" },
            });
            Debug.Log($"Demo: {report.summary.result}, {report.summary.totalErrors} errores, en {OutputPath}.");
        }
    }
}
