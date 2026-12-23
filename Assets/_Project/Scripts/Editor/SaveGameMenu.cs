using System.IO;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Menú GranVia > Partida, para probar sin la partida guardada sin tener que estar en Play
    /// (el objeto SaveGame se crea al darle a Play). Las claves y la ruta son las de
    /// GranVia.Gameplay.SaveGame (EditorLoadKey y SavePath).
    /// </summary>
    public static class SaveGameMenu
    {
        private const string LoadKey = "GranVia.CargarPartidaEnPlay";
        private const string LoadMenu = "GranVia/Partida/Cargar partida al dar a Play";

        private static string SavePath => Path.Combine(Application.persistentDataPath, "partida.json");

        private const string MovedKey = "GranVia.PartidaTraida";

        /// <summary>
        /// Al pasar el proyecto de "My project" a "Gazillion Souls" cambió la carpeta de la partida: la primera vez que se
        /// abre el editor con el nombre nuevo se copia la que hubiera (la vieja no se toca).
        /// </summary>
        [InitializeOnLoadMethod]
        private static void BringOldSave()
        {
            if (EditorPrefs.GetBool(MovedKey, false) || PlayerSettings.productName == "My project")
            {
                return;
            }

            string old = Path.Combine(Application.persistentDataPath, "..", "..", "DefaultCompany", "My project", "partida.json");
            if (File.Exists(old) && !File.Exists(SavePath))
            {
                Directory.CreateDirectory(Application.persistentDataPath);
                File.Copy(old, SavePath);
                Debug.Log($"Partida guardada traída a {SavePath}.");
            }

            EditorPrefs.SetBool(MovedKey, true);
        }

        [MenuItem(LoadMenu, priority = 1)]
        private static void ToggleLoad()
        {
            bool load = !EditorPrefs.GetBool(LoadKey, true);
            EditorPrefs.SetBool(LoadKey, load);
            Debug.Log(load
                ? "Al dar a Play se cargará la partida guardada."
                : "Al dar a Play se empezará de cero (la partida guardada se sobrescribirá al guardar).");
        }

        [MenuItem(LoadMenu, true)]
        private static bool ToggleLoadValidate()
        {
            Menu.SetChecked(LoadMenu, EditorPrefs.GetBool(LoadKey, true));
            return true;
        }

        [MenuItem("GranVia/Partida/Borrar partida guardada", priority = 20)]
        private static void DeleteSave()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("Para borrar la partida, primero sal de Play (o usa Shift+F9 dentro del juego y luego Stop).");
                return;
            }

            if (!File.Exists(SavePath))
            {
                Debug.Log("No hay partida guardada.");
                return;
            }

            File.Delete(SavePath);
            Debug.Log("Partida guardada borrada. La próxima vez que des a Play empezarás de cero.");
        }

        [MenuItem("GranVia/Partida/Abrir carpeta de la partida", priority = 21)]
        private static void RevealSave()
        {
            EditorUtility.RevealInFinder(File.Exists(SavePath) ? SavePath : Application.persistentDataPath);
        }
    }
}
