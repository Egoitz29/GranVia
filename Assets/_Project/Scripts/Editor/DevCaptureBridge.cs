using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Puente para hacer capturas del juego sin tocarlo a mano: si aparece
    /// Temp/GranViaCapture/request.txt con un guion, entra en Play y deja el guion en SessionState
    /// para que lo ejecute <c>GranVia.Gameplay.DevCapture</c> (que hace las capturas y sale de Play).
    /// Si el editor ya está en Play, no hace nada. Mientras dura, la partida guardada no se toca.
    /// Una línea «resolucion ANCHO ALTO» en el guion pone la vista Game a ese tamaño durante la captura
    /// (y al acabar la deja como estaba).
    /// </summary>
    [InitializeOnLoad]
    internal static class DevCaptureBridge
    {
        // Duplicadas de GranVia.Gameplay.DevCapture (este ensamblado no ve Gameplay).
        private const string ScriptKey = "GranVia.Capture.Script";
        private const string StartKey = "GranVia.Capture.Start";
        private const string SizeKey = "GranVia.Capture.PreviousSize";
        private const string Folder = "Temp/GranViaCapture";
        private const double TimeoutSeconds = 180.0;

        private static double _nextPoll;

        static DevCaptureBridge()
        {
            EditorApplication.update += Poll;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static string RequestPath => Path.Combine(Folder, "request.txt");

        private static string StatusPath => Path.Combine(Folder, "status.txt");

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll)
            {
                return;
            }

            _nextPoll = EditorApplication.timeSinceStartup + 0.5;

            if (!string.IsNullOrEmpty(SessionState.GetString(ScriptKey, string.Empty)))
            {
                // Con "Error Pause" un error deja el juego en pausa y la captura no avanzaría: se quita.
                if (EditorApplication.isPlaying && EditorApplication.isPaused)
                {
                    EditorApplication.isPaused = false;
                    File.AppendAllText(Path.Combine(Folder, "pauses.txt"), $"Pausa quitada en el frame {UnityEngine.Time.frameCount}\n");
                }

                // En marcha: por si se queda colgada, se sale de Play pasado un rato.
                if (EditorApplication.timeSinceStartup - SessionState.GetFloat(StartKey, 0f) > TimeoutSeconds)
                {
                    WriteStatus("se ha pasado el tiempo: saliendo de Play");
                    EditorApplication.isPlaying = false;
                    SessionState.EraseString(ScriptKey);
                }

                return;
            }

            if (!File.Exists(RequestPath) || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            string script = File.ReadAllText(RequestPath);
            File.Delete(RequestPath);
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                WriteStatus("ocupado: el editor ya está en Play");
                return;
            }

            foreach (string old in Directory.GetFiles(Folder, "*.png"))
            {
                File.Delete(old);
            }

            string done = Path.Combine(Folder, "done.txt");
            if (File.Exists(done))
            {
                File.Delete(done);
            }

            SetCaptureResolution(script);
            SessionState.SetString(ScriptKey, script);
            SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
            WriteStatus("en marcha");
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                RestoreResolution();
                if (!string.IsNullOrEmpty(SessionState.GetString(ScriptKey, string.Empty)))
                {
                    SessionState.EraseString(ScriptKey);
                    WriteStatus("terminada");
                }
            }
        }

        /// <summary>Si el guion pide «resolucion ANCHO ALTO», la vista Game pasa a ese tamaño (recordando el de antes).</summary>
        private static void SetCaptureResolution(string script)
        {
            foreach (string raw in script.Split('\n'))
            {
                string[] parts = raw.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 3 || parts[0] != "resolucion"
                    || !uint.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint width)
                    || !uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint height))
                {
                    continue;
                }

                EditorWindow gameView = FindGameView();
                PropertyInfo index = SizeIndexProperty();
                if (gameView != null && index != null && SessionState.GetInt(SizeKey, -1) < 0)
                {
                    SessionState.SetInt(SizeKey, (int)index.GetValue(gameView));
                }

                PlayModeWindow.SetCustomRenderingResolution(width, height, "Captura GranVia");
                return;
            }
        }

        private static void RestoreResolution()
        {
            int previous = SessionState.GetInt(SizeKey, -1);
            if (previous < 0)
            {
                return;
            }

            SessionState.EraseInt(SizeKey);
            EditorWindow gameView = FindGameView();
            PropertyInfo index = SizeIndexProperty();
            if (gameView != null && index != null)
            {
                index.SetValue(gameView, previous);
                gameView.Repaint();
            }
        }

        private static Type GameViewType() => typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");

        private static EditorWindow FindGameView()
        {
            Type type = GameViewType();
            UnityEngine.Object[] views = type != null ? Resources.FindObjectsOfTypeAll(type) : Array.Empty<UnityEngine.Object>();
            return views.Length > 0 ? views[0] as EditorWindow : null;
        }

        private static PropertyInfo SizeIndexProperty() =>
            GameViewType()?.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static void WriteStatus(string status)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(StatusPath, status);
        }
    }
}
