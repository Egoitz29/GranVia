using System.IO;
using GranVia.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Menú GranVia > Partida, para probar sin la partida guardada sin tener que estar en Play
    /// (el objeto SaveGame se crea al darle a Play). Cada mapa tiene su partida:
    /// se borra la de la escena abierta.
    /// </summary>
    public static class SaveGameMenu
    {
        private const string LoadKey = SaveGame.EditorLoadKey;
        private const string LoadMenu = "GranVia/Partida/Cargar partida al dar a Play";

        /// <summary>La partida del mapa que está abierto en el editor.</summary>
        private static string SavePath => SaveFiles.PathFor(SceneManager.GetActiveScene().name);

        private const string MovedKey = "GranVia.PartidaTraida";

        /// <summary>
        /// Al pasar el proyecto de "My project" a "Gazillion Souls" cambió la carpeta de la partida: la primera vez que se
        /// abre el editor con el nombre nuevo se copia la que hubiera (la vieja no se toca). Era de cuando había una sola
        /// partida: al dar a Play se convierte en la de la Gran Vía (<see cref="SaveFiles.ConvertOldSave"/>).
        /// </summary>
        [InitializeOnLoadMethod]
        private static void BringOldSave()
        {
            if (EditorPrefs.GetBool(MovedKey, false) || PlayerSettings.productName == "My project")
            {
                return;
            }

            string old = Path.Combine(Application.persistentDataPath, "..", "..", "DefaultCompany", "My project", "partida.json");
            if (File.Exists(old) && !File.Exists(SaveFiles.OldPath) && !File.Exists(SaveFiles.PathFor(SaveFiles.OriginalMap)))
            {
                Directory.CreateDirectory(SaveFiles.Folder);
                File.Copy(old, SaveFiles.OldPath);
                Debug.Log($"Partida guardada traída a {SaveFiles.OldPath}.");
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

        [MenuItem("GranVia/Partida/Borrar la partida de este mapa", priority = 20)]
        private static void DeleteSave()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("Para borrar la partida, primero sal de Play (o usa Shift+F9 dentro del juego y luego Stop).");
                return;
            }

            string map = SceneManager.GetActiveScene().name;
            SaveFiles.ConvertOldSave(); // Si no, la antigua volvería como partida de la Gran Vía al dar a Play.
            if (!SaveFiles.Exists(SavePath))
            {
                Debug.Log($"No hay partida guardada de {map}.");
                return;
            }

            SaveFiles.Delete(SavePath); // También su copia: si no, volvería al dar a Play.
            Debug.Log($"Partida de {map} borrada. La próxima vez que des a Play en este mapa empezarás de cero.");
        }

        [MenuItem("GranVia/Partida/Abrir carpeta de la partida", priority = 21)]
        private static void RevealSave()
        {
            EditorUtility.RevealInFinder(File.Exists(SavePath) ? SavePath : SaveFiles.Folder);
        }
    }
}
