using System.Linq;
using UnityEditor;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Menú GranVia > Pruebas: compila la versión para probadores, la que apunta las partidas en un archivo
    /// (<see cref="GranVia.Gameplay.PlaytestLog"/>). Las demás no llevan nada de eso.
    /// </summary>
    public static class PlaytestMenu
    {
        private const string Define = "GRANVIA_PRUEBAS";

        [MenuItem("GranVia/Pruebas/Compilar la demo para probadores", priority = 1)]
        private static void BuildDemo() =>
            DemoMenu.Build("Demo para probadores", DemoMenu.Scenes, "Build/Probadores/Demo/GazillionSoulsDemo.exe", DemoMenu.Define, Define);

        [MenuItem("GranVia/Pruebas/Compilar el juego para probadores", priority = 2)]
        private static void BuildGame() =>
            DemoMenu.Build("Juego para probadores", EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                "Build/Probadores/Juego/GazillionSouls.exe", Define);
    }
}
