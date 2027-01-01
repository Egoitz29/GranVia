using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Órdenes al editor sin tocarlo, para los chats que trabajan desde fuera (como DevCaptureBridge con Play).
    /// Se escribe Temp/GranViaEditor/task.txt con una orden por línea (# comenta) y aquí se ejecutan en cuanto el
    /// editor está libre (fuera de Play, sin compilar). El resultado queda en Temp/GranViaEditor/done.txt.
    ///   refresh                     AssetDatabase.Refresh (coge los archivos nuevos o cambiados)
    ///   reimport RUTA               reimporta un asset (p. ej. un FBX tras exportarlo de Blender)
    ///   menu Gran Vía/Arte/…        ejecuta una opción de menú
    ///   info RUTA                   mallas, materiales, LOD y texturas de un asset
    ///   play SEGUNDOS               da a Play como el jugador (no es una captura), apunta en play.txt en qué escena está y sale
    ///   escena RUTA                 abre una escena (p. ej. Assets/_Project/Scenes/GranViaCrowd.unity)
    /// </summary>
    [InitializeOnLoad]
    internal static class EditorTaskBridge
    {
        private const string Folder = "Temp/GranViaEditor";
        private const string PlayKey = "GranVia.Tarea.Play"; // Segundos de Play que quedan por pedir; sobrevive a la recarga del dominio.
        private static double _nextPoll;

        static EditorTaskBridge()
        {
            EditorApplication.update += Poll;
        }

        private static string TaskPath => Path.Combine(Folder, "task.txt");

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll)
            {
                return;
            }

            _nextPoll = EditorApplication.timeSinceStartup + 0.5;
            float left = SessionState.GetFloat(PlayKey, 0f);
            if (left > 0f && EditorApplication.isPlaying && UnityEngine.Time.realtimeSinceStartup > 0f && UnityEngine.Time.timeSinceLevelLoad > 0f)
            {
                left -= 0.5f;
                SessionState.SetFloat(PlayKey, left);
                File.WriteAllText(Path.Combine(Folder, "play.txt"), $"escena {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, menú {GranVia.Gameplay.MainMenu.Instance != null}, quedan {left} s");
                EditorApplication.isPlaying = left > 0f;
            }

            if (!File.Exists(TaskPath) || EditorApplication.isPlayingOrWillChangePlaymode
                || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            string[] lines = File.ReadAllLines(TaskPath);
            File.Delete(TaskPath);
            var log = new StringBuilder();
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    log.AppendLine($"{line}: {Run(line)}");
                }
                catch (Exception e)
                {
                    log.AppendLine($"{line}: ERROR {e.Message}");
                    Debug.LogException(e);
                }
            }

            File.WriteAllText(Path.Combine(Folder, "done.txt"), log.ToString());
        }

        private static string Run(string line)
        {
            int space = line.IndexOf(' ');
            string command = space < 0 ? line : line.Substring(0, space);
            string argument = space < 0 ? string.Empty : line.Substring(space + 1).Trim();
            switch (command)
            {
                case "refresh":
                    AssetDatabase.Refresh();
                    return "ok";
                case "reimport":
                    AssetDatabase.ImportAsset(argument, ImportAssetOptions.ForceUpdate);
                    return "ok";
                case "menu":
                    return EditorApplication.ExecuteMenuItem(argument) ? "ok" : "no existe esa opción";
                case "info":
                    return Describe(argument);
                case "play":
                    SessionState.SetFloat(PlayKey, float.Parse(argument, System.Globalization.CultureInfo.InvariantCulture));
                    EditorApplication.isPlaying = true;
                    return "ok";
                case "escena":
                    // Un worktree recién abierto empieza con una escena vacía: así se abre la del juego sin tocar el editor.
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(argument);
                    return "ok";
                default:
                    return "orden desconocida";
            }
        }

        /// <summary>Lo básico de un asset: mallas (triángulos, UV) y, en modelos y prefabs, qué material lleva cada pieza.</summary>
        private static string Describe(string path)
        {
            var text = new StringBuilder();
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                switch (asset)
                {
                    case Mesh mesh:
                        var uv = new System.Collections.Generic.List<Vector2>();
                        mesh.GetUVs(0, uv);
                        var colors = mesh.colors;
                        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
                        foreach (Vector2 p in uv)
                        {
                            min = Vector2.Min(min, p);
                            max = Vector2.Max(max, p);
                        }

                        text.Append($"\n  malla {mesh.name}: {mesh.triangles.Length / 3} triángulos, uv {uv.Count} ({min} a {max}), colores {colors.Length}, {mesh.bounds.size}");
                        break;
                    case Renderer renderer:
                        foreach (Material material in renderer.sharedMaterials)
                        {
                            text.Append($"\n  {renderer.name}: {(material == null ? "SIN MATERIAL" : $"{material.name} ({material.shader.name}, {material.mainTexture?.name ?? "sin textura"})")}");
                        }

                        break;
                    case LODGroup group:
                        foreach (LOD lod in group.GetLODs())
                        {
                            text.Append($"\n  LOD hasta {lod.screenRelativeTransitionHeight:0.###}: {lod.renderers.Length} piezas");
                        }

                        break;
                    case Texture2D texture:
                        text.Append($"\n  textura {texture.name}: {texture.width}x{texture.height} {texture.format}, mips {texture.mipmapCount}, {texture.filterMode}");
                        break;
                }
            }

            return text.Length == 0 ? "nada" : text.ToString();
        }
    }
}
