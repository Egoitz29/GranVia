using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Capturas del juego para la página de Steam, a resolución fija (16:9) y con supermuestreo opcional.
    /// Menú: Tools > Gran Vía > Capturas para Steam. En Play se dispara también con una tecla (F12 por defecto),
    /// aunque la ventana esté cerrada (<see cref="PlayHotkeys"/>), con los últimos ajustes guardados en la ventana.
    ///   Sin HUD: se renderiza la cámara principal (con su pila, p. ej. los brazos) a una textura del tamaño
    ///            pedido. Funciona con el juego en pausa y también fuera de Play. El HUD (OnGUI) no sale.
    ///   Con HUD: la vista Game pasa un momento a la resolución pedida, se captura con ScreenCapture y se
    ///            deja como estaba. Solo en Play.
    /// Las imágenes van a Capturas/Steam (fuera de Assets, ignorada por git).
    /// </summary>
    public sealed class SteamScreenshotWindow : EditorWindow
    {
        private const string PrefPrefix = "GranVia.SteamShots.";
        private const string GameViewSizeName = "Captura Steam";
        private const int SteamMinimumCount = 5;
        private const double HudTimeoutSeconds = 10.0;

        private static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(1920, 1080),
            new Vector2Int(2560, 1440),
            new Vector2Int(3840, 2160),
        };

        private static readonly string[] ResolutionLabels =
        {
            "1920 × 1080 (recomendada por Steam)",
            "2560 × 1440",
            "3840 × 2160 (4K)",
        };

        private static readonly int[] SuperSamples = { 1, 2, 4 };
        private static readonly string[] SuperSampleLabels = { "No", "2× (bordes más limpios)", "4× (lento)" };

        private int _resolutionIndex;
        private int _superSampleIndex = 1;
        private bool _includeHud;
        private Key _hotkey = Key.F12;
        private string _folder;

        // La captura no depende de la ventana: la tecla funciona con la ventana cerrada, con los ajustes
        // guardados (la ventana los guarda en EditorPrefs al cambiarlos). La ventana solo los edita y enseña el estado.
        private static HudCapture s_pending;
        private static string s_lastPath;
        private static string s_status;
        private static MessageType s_statusType = MessageType.None;

        private Texture2D _preview;
        private string _previewPath;
        private Vector2 _scroll;

        [MenuItem("Tools/Gran Vía/Capturas para Steam")]
        public static void Open()
        {
            var window = GetWindow<SteamScreenshotWindow>("Capturas Steam");
            window.minSize = new Vector2(360f, 420f);
        }

        [InitializeOnLoadMethod]
        private static void Init()
        {
            EditorApplication.update += StaticTick;
            PlayHotkeys.Register(() => (Key)EditorPrefs.GetInt(PrefPrefix + "Hotkey", (int)Key.F12), OnHotkey);
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                // Que la vista Game no se quede a la resolución de la captura.
                s_pending?.Finish();
                s_pending = null;
            };
        }

        private static string DefaultFolder =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Capturas", "Steam"));

        private static Vector2Int Size =>
            Resolutions[Mathf.Clamp(EditorPrefs.GetInt(PrefPrefix + "Resolution", 0), 0, Resolutions.Length - 1)];

        private static int Factor =>
            SuperSamples[Mathf.Clamp(EditorPrefs.GetInt(PrefPrefix + "SuperSample", 1), 0, SuperSamples.Length - 1)];

        private static bool IncludeHud => EditorPrefs.GetBool(PrefPrefix + "IncludeHud", false);

        private static string Folder => EditorPrefs.GetString(PrefPrefix + "Folder", DefaultFolder);

        private void OnEnable()
        {
            _resolutionIndex = EditorPrefs.GetInt(PrefPrefix + "Resolution", 0);
            _superSampleIndex = EditorPrefs.GetInt(PrefPrefix + "SuperSample", 1);
            _includeHud = EditorPrefs.GetBool(PrefPrefix + "IncludeHud", false);
            _hotkey = (Key)EditorPrefs.GetInt(PrefPrefix + "Hotkey", (int)Key.F12);
            _folder = EditorPrefs.GetString(PrefPrefix + "Folder", DefaultFolder);
        }

        private void OnDisable()
        {
            if (_preview != null)
            {
                DestroyImmediate(_preview);
            }
        }

        private static void RepaintWindows()
        {
            foreach (SteamScreenshotWindow window in Resources.FindObjectsOfTypeAll<SteamScreenshotWindow>())
            {
                window.Repaint();
            }
        }

        private void SavePrefs()
        {
            EditorPrefs.SetInt(PrefPrefix + "Resolution", _resolutionIndex);
            EditorPrefs.SetInt(PrefPrefix + "SuperSample", _superSampleIndex);
            EditorPrefs.SetBool(PrefPrefix + "IncludeHud", _includeHud);
            EditorPrefs.SetInt(PrefPrefix + "Hotkey", (int)_hotkey);
            EditorPrefs.SetString(PrefPrefix + "Folder", _folder);
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.HelpBox(
                "Steam pide al menos 5 capturas del juego, panorámicas (16:9) y de 1280 × 720 como mínimo; " +
                "1920 × 1080 o más es lo recomendado. Mejor sin HUD ni menús, salvo alguna que enseñe la interfaz.",
                MessageType.Info);

            EditorGUI.BeginChangeCheck();
            _resolutionIndex = EditorGUILayout.Popup("Resolución", _resolutionIndex, ResolutionLabels);
            _superSampleIndex = EditorGUILayout.Popup("Supermuestreo", _superSampleIndex, SuperSampleLabels);
            _includeHud = EditorGUILayout.Toggle(new GUIContent("Incluir HUD", "Con HUD solo se puede en Play."), _includeHud);
            _hotkey = (Key)EditorGUILayout.EnumPopup(new GUIContent("Tecla en Play", "Dispara la captura desde el juego."), _hotkey);

            using (new EditorGUILayout.HorizontalScope())
            {
                _folder = EditorGUILayout.TextField("Carpeta", _folder);
                if (GUILayout.Button("…", GUILayout.Width(24f)))
                {
                    string chosen = EditorUtility.OpenFolderPanel("Carpeta de capturas", _folder, string.Empty);
                    if (!string.IsNullOrEmpty(chosen))
                    {
                        _folder = chosen;
                    }
                }
            }

            if (EditorGUI.EndChangeCheck())
            {
                SavePrefs();
            }

            Vector2Int size = Size;
            EditorGUILayout.LabelField("Se renderiza a",
                $"{size.x * Factor} × {size.y * Factor} → se guarda a {size.x} × {size.y}", EditorStyles.miniLabel);

            Camera camera = FindCaptureCamera();
            if (!_includeHud)
            {
                EditorGUILayout.LabelField("Cámara", camera != null ? camera.name : "(ninguna)", EditorStyles.miniLabel);
            }

            EditorGUILayout.Space();
            bool canCapture = CanCapture(out string reason);
            using (new EditorGUI.DisabledScope(!canCapture))
            {
                if (GUILayout.Button(s_pending != null ? "Capturando…" : "Sacar captura", GUILayout.Height(32f)))
                {
                    Capture();
                }
            }

            if (!string.IsNullOrEmpty(reason))
            {
                EditorGUILayout.HelpBox(reason, MessageType.Warning);
            }

            int count = CountShots();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(
                    $"{count} captura{(count == 1 ? string.Empty : "s")} en la carpeta" +
                    (count < SteamMinimumCount ? $" (faltan {SteamMinimumCount - count} para las 5 de Steam)" : string.Empty));
                if (GUILayout.Button("Abrir carpeta", GUILayout.Width(100f)))
                {
                    Directory.CreateDirectory(_folder);
                    EditorUtility.RevealInFinder(_folder + Path.DirectorySeparatorChar);
                }
            }

            if (!string.IsNullOrEmpty(s_status))
            {
                EditorGUILayout.HelpBox(s_status, s_statusType);
            }

            if (s_lastPath != _previewPath)
            {
                _previewPath = s_lastPath;
                if (_preview != null)
                {
                    DestroyImmediate(_preview);
                    _preview = null;
                }

                if (_previewPath != null && File.Exists(_previewPath))
                {
                    _preview = new Texture2D(2, 2, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
                    _preview.LoadImage(File.ReadAllBytes(_previewPath));
                }
            }

            if (_preview != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Última captura", Path.GetFileName(_previewPath), EditorStyles.miniLabel);
                float width = EditorGUIUtility.currentViewWidth - 24f;
                Rect rect = GUILayoutUtility.GetRect(width, width * _preview.height / _preview.width);
                GUI.DrawTexture(rect, _preview, ScaleMode.ScaleToFit);
                if (GUILayout.Button("Mostrar en el explorador"))
                {
                    EditorUtility.RevealInFinder(_previewPath);
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private static bool CanCapture(out string reason)
        {
            reason = null;
            if (s_pending != null)
            {
                reason = "Ya se está capturando.";
                return false;
            }

            if (IncludeHud && !EditorApplication.isPlaying)
            {
                reason = "Con HUD hay que estar en Play.";
                return false;
            }

            if (!IncludeHud && FindCaptureCamera() == null)
            {
                reason = "No hay cámara principal (etiqueta MainCamera) en la escena.";
                return false;
            }

            return true;
        }

        private static void StaticTick()
        {
            if (s_pending == null || !s_pending.Advance(out string error))
            {
                return;
            }

            HudCapture done = s_pending;
            s_pending = null;
            if (error != null)
            {
                SetStatus(error, MessageType.Error);
                Debug.LogWarning($"[Capturas Steam] {error}");
                GameViewNotice.Show("Ha fallado la captura: " + error, 4.0);
            }
            else
            {
                OnSaved(done.FinalPath);
            }
        }

        /// <summary>La tecla en Play (ver <see cref="PlayHotkeys"/>), con la ventana abierta o no.</summary>
        private static void OnHotkey()
        {
            if (CanCapture(out string reason))
            {
                Capture();
            }
            else
            {
                GameViewNotice.Show("No se puede capturar: " + reason, 3.0);
            }
        }

        private static void Capture()
        {
            string folder = Folder;
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception e)
            {
                SetStatus($"No se puede crear la carpeta: {e.Message}", MessageType.Error);
                GameViewNotice.Show("No se puede crear la carpeta de capturas", 4.0);
                return;
            }

            Vector2Int size = Size;
            string path = NextPath(folder, size);

            if (IncludeHud)
            {
                s_pending = new HudCapture(size, Factor, path);
                SetStatus("Capturando con HUD…", MessageType.None);
                return;
            }

            try
            {
                CaptureCamera(FindCaptureCamera(), size, Factor, path);
                OnSaved(path);
            }
            catch (Exception e)
            {
                SetStatus($"Ha fallado la captura: {e.Message}", MessageType.Error);
                GameViewNotice.Show("Ha fallado la captura (mira la consola)", 4.0);
                Debug.LogException(e);
            }
        }

        private static string NextPath(string folder, Vector2Int size)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string suffix = IncludeHud ? "_hud" : string.Empty;
            string baseName = $"GranVia_{stamp}_{size.x}x{size.y}{suffix}";
            string path = Path.Combine(folder, baseName + ".png");
            for (int i = 2; File.Exists(path); i++)
            {
                path = Path.Combine(folder, $"{baseName}_{i}.png");
            }

            return path;
        }

        private static void OnSaved(string path)
        {
            s_lastPath = path;
            SetStatus($"Guardada: {Path.GetFileName(path)}", MessageType.Info);
            Debug.Log($"[Capturas Steam] {path}");
            GameViewNotice.Show($"✔ Captura guardada: {Path.GetFileName(path)}", 2.0);
        }

        private static void SetStatus(string text, MessageType type)
        {
            s_status = text;
            s_statusType = type;
            RepaintWindows();
        }

        private int CountShots()
        {
            try
            {
                return Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*.png").Length : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static Camera FindCaptureCamera()
        {
            Camera main = Camera.main;
            if (main != null)
            {
                return main;
            }

            Camera best = null;
            foreach (Camera camera in Camera.allCameras)
            {
                if (camera.targetTexture == null && (best == null || camera.depth > best.depth))
                {
                    best = camera;
                }
            }

            return best;
        }

        // ---------------------------------------------------------------- sin HUD

        private static void CaptureCamera(Camera camera, Vector2Int size, int factor, string path)
        {
            var descriptor = new RenderTextureDescriptor(size.x * factor, size.y * factor, RenderTextureFormat.ARGB32, 24)
            {
                sRGB = true,
                msaaSamples = 1,
            };
            RenderTexture target = RenderTexture.GetTemporary(descriptor);
            try
            {
                // StandardRequest pinta la cámara como en el juego, con su pila de cámaras y el posprocesado.
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (RenderPipeline.SupportsRenderRequest(camera, request))
                {
                    RenderPipeline.SubmitRenderRequest(camera, request);
                }
                else
                {
                    RenderTexture previous = camera.targetTexture;
                    camera.targetTexture = target;
                    camera.Render();
                    camera.targetTexture = previous;
                }

                WritePng(target, size, path);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
            }
        }

        // ---------------------------------------------------------------- común

        /// <summary>Reduce a <paramref name="size"/> a mitades sucesivas (cada paso promedia 2×2) y guarda en PNG.</summary>
        private static void WritePng(Texture source, Vector2Int size, string path)
        {
            var temporaries = new List<RenderTexture>();
            Texture current = source;
            int width = source.width;
            int height = source.height;
            try
            {
                while (width > size.x || height > size.y || !(current is RenderTexture))
                {
                    width = Mathf.Max(size.x, width / 2);
                    height = Mathf.Max(size.y, height / 2);
                    RenderTexture step = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    step.filterMode = FilterMode.Bilinear;
                    Graphics.Blit(current, step);
                    temporaries.Add(step);
                    current = step;
                }

                RenderTexture active = RenderTexture.active;
                RenderTexture.active = (RenderTexture)current;
                var pixels = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                pixels.Apply();
                RenderTexture.active = active;

                File.WriteAllBytes(path, pixels.EncodeToPNG());
                DestroyImmediate(pixels);
            }
            finally
            {
                foreach (RenderTexture temporary in temporaries)
                {
                    RenderTexture.ReleaseTemporary(temporary);
                }
            }
        }

        // ---------------------------------------------------------------- con HUD

        /// <summary>
        /// Captura de la vista Game, que tarda varios frames: se cambia la resolución, se esperan un par de
        /// frames, se pide la captura, se espera al archivo y se reduce. Si el juego está en pausa se avanza
        /// frame a frame.
        /// </summary>
        private sealed class HudCapture
        {
            private readonly Vector2Int _size;
            private readonly int _factor;
            private readonly string _tempPath;
            private readonly double _deadline;
            private int _previousSizeIndex = -1;
            private int _stage;
            private int _waitUntilFrame;

            public HudCapture(Vector2Int size, int factor, string finalPath)
            {
                _size = size;
                _factor = factor;
                FinalPath = finalPath;
                _tempPath = Path.Combine(Path.GetDirectoryName(finalPath) ?? ".", "~captura_tmp.png");
                _deadline = EditorApplication.timeSinceStartup + HudTimeoutSeconds;
            }

            public string FinalPath { get; }

            /// <summary>Un paso; devuelve true al terminar (con <paramref name="error"/> si ha ido mal).</summary>
            public bool Advance(out string error)
            {
                error = null;
                if (!EditorApplication.isPlaying)
                {
                    error = "Se ha salido de Play antes de acabar la captura.";
                    Finish();
                    return true;
                }

                if (EditorApplication.timeSinceStartup > _deadline)
                {
                    error = "La captura con HUD no ha llegado a tiempo.";
                    Finish();
                    return true;
                }

                switch (_stage)
                {
                    case 0:
                        EditorWindow gameView = FindGameView();
                        PropertyInfo index = SizeIndexProperty();
                        if (gameView != null && index != null)
                        {
                            _previousSizeIndex = (int)index.GetValue(gameView);
                        }

                        PlayModeWindow.SetCustomRenderingResolution(
                            (uint)(_size.x * _factor), (uint)(_size.y * _factor), GameViewSizeName);
                        _waitUntilFrame = Time.frameCount + 3;
                        _stage = 1;
                        break;

                    case 1:
                        if (Time.frameCount >= _waitUntilFrame)
                        {
                            if (File.Exists(_tempPath))
                            {
                                File.Delete(_tempPath);
                            }

                            ScreenCapture.CaptureScreenshot(_tempPath);
                            _stage = 2;
                        }

                        break;

                    case 2:
                        if (IsReadable(_tempPath))
                        {
                            try
                            {
                                var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                                texture.LoadImage(File.ReadAllBytes(_tempPath));
                                if (texture.width != _size.x * _factor || texture.height != _size.y * _factor)
                                {
                                    Debug.LogWarning(
                                        $"[Capturas Steam] La vista Game ha dado {texture.width} × {texture.height}; se escala a {_size.x} × {_size.y}.");
                                }

                                WritePng(texture, _size, FinalPath);
                                DestroyImmediate(texture);
                            }
                            catch (Exception e)
                            {
                                error = $"Ha fallado la captura: {e.Message}";
                            }

                            Finish();
                            return true;
                        }

                        break;
                }

                // En pausa no corren frames: se avanza uno.
                if (EditorApplication.isPaused)
                {
                    EditorApplication.Step();
                }

                return false;
            }

            /// <summary>Deja la vista Game como estaba y borra el temporal.</summary>
            public void Finish()
            {
                if (_previousSizeIndex >= 0)
                {
                    EditorWindow gameView = FindGameView();
                    PropertyInfo index = SizeIndexProperty();
                    // Como si se eligiera en el desplegable: así la vista recoloca también el zoom (si solo se
                    // cambia el índice, se queda con el zoom pequeño de la captura grande).
                    MethodInfo select = gameView?.GetType().GetMethod("SizeSelectionCallback",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                        new[] { typeof(int), typeof(object) }, null);
                    if (select != null)
                    {
                        select.Invoke(gameView, new object[] { _previousSizeIndex, null });
                        gameView.Repaint();
                    }
                    else if (gameView != null && index != null)
                    {
                        index.SetValue(gameView, _previousSizeIndex);
                        gameView.Repaint();
                    }

                    _previousSizeIndex = -1;
                }

                try
                {
                    if (File.Exists(_tempPath))
                    {
                        File.Delete(_tempPath);
                    }
                }
                catch (IOException)
                {
                }
            }

            private static bool IsReadable(string path)
            {
                if (!File.Exists(path))
                {
                    return false;
                }

                try
                {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        return stream.Length > 0;
                    }
                }
                catch (IOException)
                {
                    return false;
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
        }
    }
}
