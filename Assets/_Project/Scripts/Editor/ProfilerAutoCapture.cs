using System.IO;
using UnityEditor;
using UnityEditorInternal;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Graba el Profiler durante una partida de prueba, para comparar el rendimiento antes y después de un cambio
    /// en las mismas condiciones. Si existe Temp/GranViaEditor/record_request.txt (con el nombre de la captura) al
    /// entrar en Play, se graba desde ese momento y al salir de Play se guarda en
    /// Temp/GranViaEditor/captures/NOMBRE.data (y se escribe record_done.txt). Pensado para ir junto a una captura
    /// guionizada de <c>DevCaptureBridge</c>, que entra y sale de Play sola. La vuelca «Gran Vía/Perfil/...».
    /// </summary>
    [InitializeOnLoad]
    internal static class ProfilerAutoCapture
    {
        private const string Folder = "Temp/GranViaEditor";
        private const string NameKey = "GranVia.ProfilerAutoCapture.Name";
        private const string PreviousKey = "GranVia.ProfilerAutoCapture.Previous";

        static ProfilerAutoCapture()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static string RequestPath => Path.Combine(Folder, "record_request.txt");

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && File.Exists(RequestPath))
            {
                string name = File.ReadAllText(RequestPath).Trim();
                File.Delete(RequestPath);
                if (name.Length == 0)
                {
                    return;
                }

                SessionState.SetString(NameKey, name);
                SessionState.SetString(PreviousKey, $"{ProfilerDriver.enabled}|{ProfilerDriver.profileEditor}");
                ProfilerDriver.ClearAllFrames();
                ProfilerDriver.profileEditor = false;
                ProfilerDriver.enabled = true;
                return;
            }

            string recording = SessionState.GetString(NameKey, string.Empty);
            if (change != PlayModeStateChange.ExitingPlayMode || recording.Length == 0)
            {
                return;
            }

            SessionState.EraseString(NameKey);
            ProfilerDriver.enabled = false;
            string path = Path.GetFullPath(Path.Combine(Folder, "captures", recording + ".data"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            ProfilerDriver.SaveProfile(path);

            string[] previous = SessionState.GetString(PreviousKey, "False|False").Split('|');
            SessionState.EraseString(PreviousKey);
            ProfilerDriver.profileEditor = previous.Length > 1 && previous[1] == "True";
            ProfilerDriver.enabled = previous[0] == "True";
            File.WriteAllText(Path.Combine(Folder, "record_done.txt"), path);
        }
    }
}
