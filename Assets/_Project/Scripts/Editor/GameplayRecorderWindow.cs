using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Ventana de <see cref="GameplayRecorder"/>: Tools > Gran Vía > Grabar vídeo.
    /// </summary>
    public sealed class GameplayRecorderWindow : EditorWindow
    {
        private static readonly string[] FrameRateLabels = { "30 fps", "60 fps" };

        private bool _advanced;
        private double _nextRepaint;

        [MenuItem("Tools/Gran Vía/Grabar vídeo")]
        public static void Open()
        {
            var window = GetWindow<GameplayRecorderWindow>("Grabar vídeo");
            window.minSize = new Vector2(340f, 380f);
        }

        private void OnEnable()
        {
            EditorApplication.update += Tick;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
        }

        private void Tick()
        {
            // El contador de tiempo, mientras graba o termina.
            if (GameplayRecorder.IsBusy && EditorApplication.timeSinceStartup > _nextRepaint)
            {
                _nextRepaint = EditorApplication.timeSinceStartup + 0.25;
                Repaint();
            }
        }

        private void OnGUI()
        {
            bool busy = GameplayRecorder.IsBusy;

            using (new EditorGUI.DisabledScope(busy))
            {
                EditorGUILayout.LabelField("Vídeo", EditorStyles.boldLabel);
                int fpsIndex = Mathf.Max(0, Array.IndexOf(GameplayRecorder.FrameRates, GameplayRecorder.FrameRate));
                fpsIndex = EditorGUILayout.Popup("Fotogramas", fpsIndex, FrameRateLabels);
                GameplayRecorder.FrameRate = GameplayRecorder.FrameRates[fpsIndex];

                int heightIndex = Mathf.Max(0, Array.IndexOf(GameplayRecorder.MaxHeights, GameplayRecorder.MaxHeight));
                heightIndex = EditorGUILayout.Popup(new GUIContent("Altura máxima", "Si la vista Game es más alta, el vídeo se reduce."),
                    heightIndex, GameplayRecorder.MaxHeightLabels);
                GameplayRecorder.MaxHeight = GameplayRecorder.MaxHeights[heightIndex];

                GameplayRecorder.Quality = EditorGUILayout.Popup("Calidad", GameplayRecorder.Quality, GameplayRecorder.QualityLabels);
                GameplayRecorder.Encoder = EditorGUILayout.Popup("Codificador", GameplayRecorder.Encoder, GameplayRecorder.EncoderLabels);

                GameplayRecorder.FixedRate = EditorGUILayout.ToggleLeft(
                    new GUIContent("Ritmo fijo (vídeo fluido aunque el juego vaya lento; sin sonido)",
                        "Time.captureFramerate: el juego avanza 1/fps por fotograma. Para tráilers."),
                    GameplayRecorder.FixedRate);

                if (GameplayRecorder.FixedRate)
                {
                    using (new EditorGUI.DisabledScope(true))
                    {
                        EditorGUILayout.ToggleLeft("Grabar el sonido del juego", false);
                    }
                }
                else
                {
                    GameplayRecorder.RecordAudio = EditorGUILayout.ToggleLeft("Grabar el sonido del juego", GameplayRecorder.RecordAudio);
                }

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Atajos", EditorStyles.boldLabel);
                GameplayRecorder.Hotkey = (Key)EditorGUILayout.EnumPopup(
                    new GUIContent("Tecla en Play", "Empieza y para la grabación con la vista Game enfocada."), GameplayRecorder.Hotkey);
                GameplayRecorder.AutoOnPlay = EditorGUILayout.ToggleLeft("Grabar en cuanto se entra en Play", GameplayRecorder.AutoOnPlay);

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Archivos", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Carpeta", GameplayRecorder.Folder, EditorStyles.miniLabel);
                    if (GUILayout.Button("…", GUILayout.Width(26f)))
                    {
                        string chosen = EditorUtility.OpenFolderPanel("Carpeta de los vídeos", GameplayRecorder.Folder, string.Empty);
                        if (!string.IsNullOrEmpty(chosen))
                        {
                            GameplayRecorder.Folder = chosen;
                        }
                    }

                    if (GUILayout.Button("Por defecto", GUILayout.Width(80f)))
                    {
                        GameplayRecorder.Folder = GameplayRecorder.DefaultFolder;
                    }
                }

                string ffmpeg = GameplayRecorder.ResolveFfmpeg();
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("ffmpeg", ffmpeg ?? "no encontrado", EditorStyles.miniLabel);
                    if (GUILayout.Button("…", GUILayout.Width(26f)))
                    {
                        string chosen = EditorUtility.OpenFilePanel("ffmpeg.exe", string.Empty, "exe");
                        if (!string.IsNullOrEmpty(chosen))
                        {
                            GameplayRecorder.FfmpegSetting = chosen;
                        }
                    }

                    if (GUILayout.Button("Buscar", GUILayout.Width(80f)))
                    {
                        GameplayRecorder.FfmpegSetting = string.Empty;
                    }
                }

                if (ffmpeg == null)
                {
                    EditorGUILayout.HelpBox("Hace falta ffmpeg (https://ffmpeg.org). Indica dónde está ffmpeg.exe con «…».",
                        MessageType.Warning);
                }

                _advanced = EditorGUILayout.Foldout(_advanced, "Avanzado", true);
                if (_advanced)
                {
                    GameplayRecorder.InvertFlip = EditorGUILayout.ToggleLeft("Voltear al revés (si el vídeo sale boca abajo)",
                        GameplayRecorder.InvertFlip);
                }
            }

            EditorGUILayout.Space();
            DrawRecordButton();

            if (!string.IsNullOrEmpty(GameplayRecorder.Status))
            {
                EditorGUILayout.HelpBox(GameplayRecorder.Status,
                    GameplayRecorder.StatusIsError ? MessageType.Error : MessageType.Info);
            }

            string last = GameplayRecorder.LastFile;
            if (!busy && !string.IsNullOrEmpty(last) && File.Exists(last))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Ver el último vídeo"))
                    {
                        Process.Start(new ProcessStartInfo(last) { UseShellExecute = true });
                    }

                    if (GUILayout.Button("Mostrar en la carpeta"))
                    {
                        EditorUtility.RevealInFinder(last);
                    }
                }
            }
        }

        private static void DrawRecordButton()
        {
            Color previous = GUI.backgroundColor;
            if (GameplayRecorder.IsRecording)
            {
                TimeSpan length = GameplayRecorder.RecordedLength;
                GUI.backgroundColor = new Color(1f, 0.45f, 0.45f);
                string label = $"● Parar  ({(int)length.TotalMinutes:00}:{length.Seconds:00})";
                if (GUILayout.Button(label, GUILayout.Height(36f)))
                {
                    GameplayRecorder.Stop();
                }

                if (GameplayRecorder.SkippedCaptures > 0)
                {
                    EditorGUILayout.HelpBox(
                        $"ffmpeg no da abasto: {GameplayRecorder.SkippedCaptures} fotogramas repetidos. Prueba el codificador por GPU, menos altura o 30 fps.",
                        MessageType.Warning);
                }
            }
            else if (GameplayRecorder.IsBusy)
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    GUILayout.Button("Guardando el vídeo…", GUILayout.Height(36f));
                }
            }
            else
            {
                bool can = GameplayRecorder.CanStart(out string reason);
                using (new EditorGUI.DisabledScope(!can))
                {
                    string hotkey = GameplayRecorder.Hotkey != Key.None ? $"  ({GameplayRecorder.Hotkey})" : string.Empty;
                    if (GUILayout.Button("● Grabar" + hotkey, GUILayout.Height(36f)))
                    {
                        GameplayRecorder.Start();
                    }
                }

                if (!can && reason != null)
                {
                    EditorGUILayout.LabelField(reason, EditorStyles.centeredGreyMiniLabel);
                }
            }

            GUI.backgroundColor = previous;
        }
    }
}
