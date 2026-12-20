using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using GranVia.Core.DevTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Graba en vídeo lo que se ve en la vista Game (con HUD) y, si se quiere, el sonido del juego.
    /// Ventana: Tools > Gran Vía > Grabar vídeo. En Play se arranca y se para con una tecla (F11 por defecto; F9 no, que Shift+F9
    /// borra la partida). Avisa en la vista Game al empezar y al guardar, y su pestaña pone «● REC» mientras graba.
    ///
    /// Cada fotograma se copia de la vista Game al acabar el frame (ScreenCapture + AsyncGPUReadback, sin parar
    /// la GPU) y se le pasa en crudo a ffmpeg, que lo codifica a MP4 (H.264) en otro proceso. El sonido se recoge
    /// del AudioListener y al terminar se mezcla con el vídeo.
    ///   Tiempo real: el juego va a su ritmo; si un fotograma tarda, se repite el anterior para que el vídeo
    ///                dure lo mismo que la partida y el sonido cuadre.
    ///   Ritmo fijo:  Time.captureFramerate: el juego avanza exactamente 1/fps por fotograma aunque vaya lento.
    ///                Vídeo perfectamente fluido (para tráilers), pero sin sonido (no cuadraría).
    /// Los vídeos van a Capturas/Video (fuera de Assets, ignorada por git). Hace falta ffmpeg (en el PATH o
    /// indicado en la ventana).
    /// </summary>
    [InitializeOnLoad]
    public static class GameplayRecorder
    {
        private const string PrefPrefix = "GranVia.VideoRecorder.";
        private const string LogTag = "[Grabar vídeo]";

        /// <summary>Fotogramas que pueden esperar a ffmpeg antes de saltarse (tiempo real) o de esperar (ritmo fijo).</summary>
        private const int MaxBacklog = 12;

        public static readonly int[] FrameRates = { 30, 60 };
        public static readonly int[] MaxHeights = { 0, 2160, 1440, 1080, 720 };
        public static readonly string[] MaxHeightLabels = { "Como la vista Game", "2160 (4K)", "1440", "1080", "720" };
        public static readonly string[] QualityLabels = { "Alta", "Media", "Ligera" };
        public static readonly string[] EncoderLabels = { "GPU NVIDIA (NVENC)", "GPU AMD (AMF)", "CPU (x264)" };

        private static readonly ConcurrentQueue<Action> MainThread = new ConcurrentQueue<Action>();

        private static Session _session;
        private static double _nextTabUpdate;

        static GameplayRecorder()
        {
            EditorApplication.update += Update;
            PlayHotkeys.Register(() => Hotkey, OnHotkey);
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeReload;
            RecorderFrameDriver.EndOfFrame = OnEndOfFrame;
            RecorderAudioTap.Audio = OnAudio;
        }

        // ---------- Ajustes (EditorPrefs) ----------

        public static int FrameRate
        {
            get => EditorPrefs.GetInt(PrefPrefix + "Fps", 60);
            set => EditorPrefs.SetInt(PrefPrefix + "Fps", value);
        }

        public static bool FixedRate
        {
            get => EditorPrefs.GetBool(PrefPrefix + "FixedRate", false);
            set => EditorPrefs.SetBool(PrefPrefix + "FixedRate", value);
        }

        public static bool RecordAudio
        {
            get => EditorPrefs.GetBool(PrefPrefix + "Audio", true);
            set => EditorPrefs.SetBool(PrefPrefix + "Audio", value);
        }

        public static int Quality
        {
            get => EditorPrefs.GetInt(PrefPrefix + "Quality", 0);
            set => EditorPrefs.SetInt(PrefPrefix + "Quality", value);
        }

        public static int MaxHeight
        {
            get => EditorPrefs.GetInt(PrefPrefix + "MaxHeight", 0);
            set => EditorPrefs.SetInt(PrefPrefix + "MaxHeight", value);
        }

        public static int Encoder
        {
            get => EditorPrefs.GetInt(PrefPrefix + "Encoder", 0);
            set => EditorPrefs.SetInt(PrefPrefix + "Encoder", value);
        }

        public static Key Hotkey
        {
            // «HotkeyV3»: antes F9 (choca con Shift+F9, borrar la partida) y F10 (en Windows abre la barra de menús del
            // editor y la vista Game pierde el teclado).
            get => (Key)EditorPrefs.GetInt(PrefPrefix + "HotkeyV3", (int)Key.F11);
            set => EditorPrefs.SetInt(PrefPrefix + "HotkeyV3", (int)value);
        }

        public static bool AutoOnPlay
        {
            get => EditorPrefs.GetBool(PrefPrefix + "AutoOnPlay", false);
            set => EditorPrefs.SetBool(PrefPrefix + "AutoOnPlay", value);
        }

        /// <summary>Por si el vídeo sale boca abajo con otra API gráfica.</summary>
        public static bool InvertFlip
        {
            get => EditorPrefs.GetBool(PrefPrefix + "InvertFlip", false);
            set => EditorPrefs.SetBool(PrefPrefix + "InvertFlip", value);
        }

        public static string FfmpegSetting
        {
            get => EditorPrefs.GetString(PrefPrefix + "Ffmpeg", string.Empty);
            set => EditorPrefs.SetString(PrefPrefix + "Ffmpeg", value ?? string.Empty);
        }

        public static string DefaultFolder =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Capturas", "Video"));

        public static string Folder
        {
            get => EditorPrefs.GetString(PrefPrefix + "Folder", DefaultFolder);
            set => EditorPrefs.SetString(PrefPrefix + "Folder", value);
        }

        // ---------- Estado ----------

        /// <summary>Grabando (no terminando).</summary>
        public static bool IsRecording => _session != null && !_session.Stopping;

        /// <summary>Grabando o aún escribiendo el archivo de la grabación anterior.</summary>
        public static bool IsBusy => _session != null;

        public static string Status { get; private set; }

        public static bool StatusIsError { get; private set; }

        public static string LastFile { get; private set; }

        /// <summary>Duración del vídeo grabado hasta ahora.</summary>
        public static TimeSpan RecordedLength =>
            _session == null ? TimeSpan.Zero : TimeSpan.FromSeconds(_session.FramesRequested / (double)_session.Fps);

        public static int SkippedCaptures => _session?.SkippedCaptures ?? 0;

        /// <summary>ffmpeg configurado, del PATH o de un sitio habitual; null si no aparece.</summary>
        public static string ResolveFfmpeg()
        {
            string setting = FfmpegSetting;
            if (!string.IsNullOrWhiteSpace(setting))
            {
                return File.Exists(setting) ? setting : null;
            }

            string path = System.Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string dir in path.Split(Path.PathSeparator))
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim().Trim('"'), "ffmpeg.exe");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch (ArgumentException)
                {
                    // Entrada rara en el PATH.
                }
            }

            // El PATH de Unity es el de cuando se abrió: si ffmpeg se instaló después, no sale ahí.
            string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
            string[] usual =
            {
                Path.Combine(home, "Tools", "ffmpeg", "bin", "ffmpeg.exe"),
                Path.Combine(home, "ffmpeg", "bin", "ffmpeg.exe"),
                @"C:\ffmpeg\bin\ffmpeg.exe",
                @"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
                Path.Combine(home, "scoop", "shims", "ffmpeg.exe"),
                @"C:\ProgramData\chocolatey\bin\ffmpeg.exe",
            };
            foreach (string candidate in usual)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        // ---------- Menú ----------

        [MenuItem("Tools/Gran Vía/Vídeo/Grabar o parar")]
        public static void Toggle()
        {
            if (IsRecording)
            {
                Stop();
            }
            else
            {
                Start();
            }
        }

        [MenuItem("Tools/Gran Vía/Vídeo/Grabar al entrar en Play")]
        private static void ToggleAutoOnPlay()
        {
            AutoOnPlay = !AutoOnPlay;
        }

        [MenuItem("Tools/Gran Vía/Vídeo/Grabar al entrar en Play", true)]
        private static bool ToggleAutoOnPlayValidate()
        {
            Menu.SetChecked("Tools/Gran Vía/Vídeo/Grabar al entrar en Play", AutoOnPlay);
            return true;
        }

        // ---------- Arrancar y parar ----------

        public static bool CanStart(out string reason)
        {
            reason = null;
            if (!EditorApplication.isPlaying)
            {
                reason = "Solo se graba en Play.";
            }
            else if (IsBusy)
            {
                reason = IsRecording ? "Ya se está grabando." : "Aún se está guardando la grabación anterior.";
            }
            else if (ResolveFfmpeg() == null)
            {
                reason = "No encuentro ffmpeg. Indica dónde está (ffmpeg.exe) en la ventana Tools > Gran Vía > Grabar vídeo.";
            }

            return reason == null;
        }

        public static void Start()
        {
            if (!CanStart(out string reason))
            {
                SetStatus(reason, true);
                Debug.LogWarning($"{LogTag} {reason}");
                GameViewNotice.Show("No se puede grabar: " + reason, 4.0);
                return;
            }

            try
            {
                Directory.CreateDirectory(Folder);
                _session = new Session(ResolveFfmpeg(), Folder);
                SetStatus("Grabando…", false);
                GameViewNotice.Show($"● Grabando vídeo{(Hotkey != Key.None ? $"  ({Hotkey} para parar)" : string.Empty)}", 1.5);
                GameViewNotice.SetTabLabel("● REC 0:00");
                Debug.Log($"{LogTag} Grabando ({(Hotkey != Key.None ? Hotkey + " para parar" : "para con la ventana")}).");
            }
            catch (Exception e)
            {
                _session = null;
                SetStatus($"No se pudo empezar: {e.Message}", true);
                Debug.LogException(e);
            }
        }

        public static void Stop()
        {
            Stop(null);
        }

        private static void Stop(string reason)
        {
            if (_session == null || _session.Stopping)
            {
                return;
            }

            _session.RequestStop();
            GameViewNotice.SetTabLabel(null);
            if (reason != null)
            {
                SetStatus(reason, true);
                Debug.LogWarning($"{LogTag} {reason}");
                GameViewNotice.Show(reason, 4.0);
            }
            else
            {
                SetStatus("Terminando el archivo…", false);
                GameViewNotice.Show("■ Grabación parada: guardando el vídeo…", 2.0);
            }
        }

        private static void SetStatus(string text, bool error)
        {
            Status = text;
            StatusIsError = error;
        }

        private static void Update()
        {
            while (MainThread.TryDequeue(out Action action))
            {
                action();
            }

            if (_session != null && _session.ReadyToFinish(EditorApplication.timeSinceStartup))
            {
                Session finishing = _session;
                Task.Run(() => finishing.Finish()).ContinueWith(task =>
                    MainThread.Enqueue(() => OnFinished(finishing, task.Exception?.GetBaseException())));
            }

            // Marca en la pestaña de la vista Game con el tiempo grabado.
            if (IsRecording && EditorApplication.timeSinceStartup > _nextTabUpdate)
            {
                _nextTabUpdate = EditorApplication.timeSinceStartup + 0.5;
                TimeSpan length = RecordedLength;
                GameViewNotice.SetTabLabel($"● REC {(int)length.TotalMinutes}:{length.Seconds:00}");
            }
        }

        /// <summary>La tecla (ver <see cref="PlayHotkeys"/>).</summary>
        private static void OnHotkey()
        {
            if (IsRecording)
            {
                Stop();
            }
            else if (IsBusy)
            {
                GameViewNotice.Show("Aún se está guardando el vídeo anterior…", 2.0);
            }
            else
            {
                Start();
            }
        }

        private static void OnFinished(Session session, Exception error)
        {
            if (_session == session)
            {
                _session = null;
            }

            if (error != null || session.Error != null)
            {
                string message = error?.Message ?? session.Error;
                SetStatus($"La grabación falló: {message}", true);
                Debug.LogError($"{LogTag} La grabación falló: {message}\n{session.FfmpegLog}");
                GameViewNotice.Show("La grabación falló (mira la consola)", 4.0);
                return;
            }

            LastFile = session.FinalPath;
            if (!StatusIsError)
            {
                SetStatus($"Guardado: {Path.GetFileName(session.FinalPath)}", false);
            }

            string skipped = session.SkippedCaptures > 0
                ? $", {session.SkippedCaptures} fotogramas repetidos porque ffmpeg no daba abasto"
                : string.Empty;
            Debug.Log($"{LogTag} {session.FinalPath} ({session.FramesRequested / (double)session.Fps:0.0} s{skipped})");
            GameViewNotice.Show($"✔ Vídeo guardado: {Path.GetFileName(session.FinalPath)}", 3.0);
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                Stop();
            }
            else if (change == PlayModeStateChange.EnteredPlayMode && AutoOnPlay && !IsBusy)
            {
                Start();
            }
        }

        private static void OnBeforeReload()
        {
            // Con la recarga se pierde todo lo estático: hay que cerrar el archivo ya, aunque se espere un poco.
            if (_session == null)
            {
                return;
            }

            _session.RequestStop();
            try
            {
                _session.Finish();
                Debug.Log($"{LogTag} Recarga de scripts: grabación cerrada en {_session.FinalPath}");
            }
            catch (Exception e)
            {
                Debug.LogError($"{LogTag} Recarga de scripts: no se pudo cerrar la grabación: {e.Message}");
            }

            _session = null;
        }

        /// <summary>Lo llama el componente del AudioListener desde el hilo de audio.</summary>
        internal static void OnAudio(float[] data, int channels)
        {
            _session?.OnAudio(data, channels);
        }

        /// <summary>Lo llama el componente de captura al acabar cada fotograma.</summary>
        internal static void OnEndOfFrame()
        {
            Session session = _session;
            if (session == null || session.Stopping)
            {
                return;
            }

            string error;
            try
            {
                error = session.CaptureFrame();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                error = $"Error al grabar: {e.Message}";
            }

            if (error != null)
            {
                Stop(error);
            }
        }

        // ---------- Una grabación ----------

        private sealed class Session
        {
            public readonly string FinalPath;
            public readonly int Fps;

            private readonly string _ffmpegPath;
            private readonly string _videoPath;
            private readonly string _audioPath;
            private readonly bool _fixedRate;
            private readonly bool _withAudio;
            private readonly int _quality;
            private readonly int _maxHeight;
            private readonly int _encoder;
            private readonly bool _flip;

            private readonly BlockingCollection<Frame> _frames = new BlockingCollection<Frame>(new ConcurrentQueue<Frame>());
            private readonly ConcurrentBag<byte[]> _pool = new ConcurrentBag<byte[]>();
            private readonly ConcurrentQueue<float[]> _audioChunks = new ConcurrentQueue<float[]>();
            private readonly StringBuilder _ffmpegLog = new StringBuilder();

            private GameObject _driver;
            private RecorderAudioTap _tap;
            private double _nextTapSearch;
            private RenderTexture _texture;
            private Process _ffmpeg;
            private Stream _stdin;
            private Thread _writer;
            private FileStream _audioFile;
            private byte[] _audioBytes = new byte[0];
            private volatile bool _audioOpen;
            private volatile int _audioChannels;
            private int _audioSampleRate;
            private long _audioFloats;

            private bool _started;
            private int _endOfFrameCalls;
            private string _lastScreen = "?";
            private int _width;
            private int _height;
            private double _elapsed;
            private int _pendingReadbacks;
            private double _stopRequestedAt;
            private bool _finishing;
            private volatile string _writeError;

            public Session(string ffmpegPath, string folder)
            {
                _ffmpegPath = ffmpegPath;
                Fps = FrameRate;
                _fixedRate = FixedRate;
                _withAudio = RecordAudio && !_fixedRate;
                _quality = Mathf.Clamp(Quality, 0, QualityLabels.Length - 1);
                _maxHeight = MaxHeight;
                _encoder = Mathf.Clamp(Encoder, 0, EncoderLabels.Length - 1);

                // En el editor (D3D11/12) la copia de la vista Game ya llega derecha (comprobado); la casilla es por si otra API la da al revés.
                _flip = InvertFlip;

                string name = "GranVia_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
                FinalPath = Path.Combine(folder, name + ".mp4");
                _videoPath = Path.Combine(folder, name + ".solo-video.mp4");
                _audioPath = Path.Combine(folder, name + ".audio.raw");

                if (_fixedRate)
                {
                    Time.captureFramerate = Fps;
                }

                _driver = new GameObject("GameplayRecorder") { hideFlags = HideFlags.HideInHierarchy };
                Object.DontDestroyOnLoad(_driver);
                _driver.AddComponent<RecorderFrameDriver>();
            }

            public bool Stopping { get; private set; }

            public int FramesRequested { get; private set; }

            public int SkippedCaptures { get; private set; }

            public string Error { get; private set; }

            public string FfmpegLog
            {
                get
                {
                    lock (_ffmpegLog)
                    {
                        return _ffmpegLog.ToString();
                    }
                }
            }

            /// <summary>Hilo principal, al acabar el fotograma. Devuelve un error si hay que parar.</summary>
            public string CaptureFrame()
            {
                int width = Screen.width;
                int height = Screen.height;
                _endOfFrameCalls++;
                _lastScreen = $"{width}×{height}";
                if (!_started)
                {
                    if (width < 16 || height < 16)
                    {
                        return null; // La vista Game aún no tiene tamaño.
                    }

                    Begin(width, height);
                    _started = true;
                }
                else
                {
                    // Se acota para que una pausa del editor (o un tirón enorme) no llene el vídeo de copias.
                    _elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
                }

                if (width != _width || height != _height)
                {
                    return $"La vista Game cambió de tamaño ({_width}×{_height} → {width}×{height}): grabación parada.";
                }

                if (_writeError != null)
                {
                    return $"ffmpeg dejó de recibir fotogramas: {_writeError}";
                }

                if (_ffmpeg.HasExited)
                {
                    return "ffmpeg se cerró antes de tiempo. " + LastLines(FfmpegLog, 4);
                }

                EnsureAudioTap();
                FlushAudio();

                int count;
                if (_fixedRate)
                {
                    // Aquí no se puede saltar nada: se espera a que ffmpeg coja sitio (el juego va más lento, da igual).
                    count = 1;
                    var watch = Stopwatch.StartNew();
                    while (_frames.Count > MaxBacklog && _writeError == null && watch.ElapsedMilliseconds < 5000)
                    {
                        Thread.Sleep(1);
                    }
                }
                else
                {
                    // Los fotogramas que le tocan al vídeo por el tiempo pasado: 0 si el juego va más rápido que el
                    // vídeo, varios si va más lento (se repite la imagen).
                    int target = (int)Math.Floor(_elapsed * Fps) + 1;
                    count = target - FramesRequested;
                    if (count <= 0)
                    {
                        return null;
                    }

                    if (_frames.Count + _pendingReadbacks > MaxBacklog)
                    {
                        SkippedCaptures++;
                        return null; // El siguiente fotograma cubre el hueco.
                    }
                }

                ScreenCapture.CaptureScreenshotIntoRenderTexture(_texture);
                FramesRequested += count;
                _pendingReadbacks++;
                int copies = count;
                AsyncGPUReadback.Request(_texture, 0, TextureFormat.RGBA32, request => OnReadback(request, copies));
                return null;
            }

            private void Begin(int width, int height)
            {
                _width = width;
                _height = height;
                _texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
                {
                    name = "GameplayRecorder",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                _texture.Create();

                int outHeight = _maxHeight > 0 && height > _maxHeight ? _maxHeight : height;
                int outWidth = (int)Math.Round(width * (double)outHeight / height);
                outWidth &= ~1; // yuv420p pide lados pares.
                outHeight &= ~1;

                var filters = new StringBuilder();
                if (_flip)
                {
                    filters.Append("vflip");
                }

                if (outWidth != width || outHeight != height)
                {
                    filters.Append(filters.Length > 0 ? "," : string.Empty)
                        .Append($"scale={outWidth}:{outHeight}:flags=lanczos");
                }

                string vf = filters.Length > 0 ? $"-vf \"{filters}\" " : string.Empty;
                string args = "-hide_banner -loglevel warning -y "
                              + $"-f rawvideo -pix_fmt rgba -s {width}x{height} -framerate {Fps} -i - "
                              + vf + EncoderArgs() + " -pix_fmt yuv420p -movflags +faststart "
                              + $"\"{_videoPath}\"";

                _ffmpeg = StartFfmpeg(args, redirectInput: true);
                _stdin = _ffmpeg.StandardInput.BaseStream;
                _writer = new Thread(WriteFrames) { IsBackground = true, Name = "GameplayRecorder ffmpeg" };
                _writer.Start();

                if (_withAudio)
                {
                    _audioSampleRate = AudioSettings.outputSampleRate;
                    _audioFile = new FileStream(_audioPath, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
                    _audioOpen = true;
                }
            }

            private string EncoderArgs()
            {
                switch (_encoder)
                {
                    case 0:
                    {
                        int cq = new[] { 19, 23, 28 }[_quality];
                        return $"-c:v h264_nvenc -preset p5 -tune hq -rc vbr -cq {cq} -b:v 0";
                    }

                    case 1:
                    {
                        int qp = new[] { 18, 23, 28 }[_quality];
                        return $"-c:v h264_amf -quality quality -rc cqp -qp_i {qp} -qp_p {qp}";
                    }

                    default:
                    {
                        int crf = new[] { 17, 21, 26 }[_quality];
                        return $"-c:v libx264 -preset veryfast -crf {crf}";
                    }
                }
            }

            private Process StartFfmpeg(string args, bool redirectInput)
            {
                var process = new Process
                {
                    StartInfo = new ProcessStartInfo(_ffmpegPath, args)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardInput = redirectInput,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true,
                    },
                };

                // Hay que vaciar la salida de ffmpeg: si se llena la tubería, ffmpeg se queda parado.
                process.ErrorDataReceived += (_, e) => AppendLog(e.Data);
                process.OutputDataReceived += (_, e) => AppendLog(e.Data);
                process.Start();
                process.BeginErrorReadLine();
                process.BeginOutputReadLine();
                return process;
            }

            private void AppendLog(string line)
            {
                if (line == null)
                {
                    return;
                }

                lock (_ffmpegLog)
                {
                    if (_ffmpegLog.Length < 20000)
                    {
                        _ffmpegLog.AppendLine(line);
                    }
                }
            }

            private void OnReadback(AsyncGPUReadbackRequest request, int copies)
            {
                _pendingReadbacks--;
                if (request.hasError || _frames.IsAddingCompleted)
                {
                    return;
                }

                var data = request.GetData<byte>();
                if (!_pool.TryTake(out byte[] buffer) || buffer.Length != data.Length)
                {
                    buffer = new byte[data.Length];
                }

                data.CopyTo(buffer);
                _frames.Add(new Frame(buffer, copies));
            }

            private void WriteFrames()
            {
                foreach (Frame frame in _frames.GetConsumingEnumerable())
                {
                    if (_writeError == null)
                    {
                        try
                        {
                            for (int i = 0; i < frame.Copies; i++)
                            {
                                _stdin.Write(frame.Pixels, 0, frame.Pixels.Length);
                            }
                        }
                        catch (Exception e)
                        {
                            _writeError = e.Message;
                        }
                    }

                    _pool.Add(frame.Pixels);
                }
            }

            private void EnsureAudioTap()
            {
                if (!_withAudio || _tap != null || EditorApplication.timeSinceStartup < _nextTapSearch)
                {
                    return;
                }

                // Se vuelve a buscar de vez en cuando: si se recarga la escena, el AudioListener es otro.
                _nextTapSearch = EditorApplication.timeSinceStartup + 0.5;
                AudioListener listener = Object.FindAnyObjectByType<AudioListener>();
                if (listener != null)
                {
                    _tap = listener.gameObject.AddComponent<RecorderAudioTap>();
                    _tap.hideFlags = HideFlags.HideInInspector;
                }
            }

            /// <summary>Hilo de audio.</summary>
            public void OnAudio(float[] data, int channels)
            {
                if (!_audioOpen)
                {
                    return;
                }

                _audioChannels = channels;
                var copy = new float[data.Length];
                Array.Copy(data, copy, data.Length);
                _audioChunks.Enqueue(copy);
            }

            private void FlushAudio()
            {
                if (_audioFile == null)
                {
                    return;
                }

                while (_audioChunks.TryDequeue(out float[] chunk))
                {
                    int bytes = chunk.Length * sizeof(float);
                    if (_audioBytes.Length < bytes)
                    {
                        _audioBytes = new byte[bytes];
                    }

                    Buffer.BlockCopy(chunk, 0, _audioBytes, 0, bytes);
                    _audioFile.Write(_audioBytes, 0, bytes);
                    _audioFloats += chunk.Length;
                }
            }

            public void RequestStop()
            {
                if (Stopping)
                {
                    return;
                }

                Stopping = true;
                _audioOpen = false;
                _stopRequestedAt = EditorApplication.timeSinceStartup;
                if (_fixedRate)
                {
                    Time.captureFramerate = 0;
                }

                if (_tap != null)
                {
                    Object.DestroyImmediate(_tap);
                }

                if (_driver != null)
                {
                    Object.DestroyImmediate(_driver);
                }

                // Que lleguen los fotogramas que la GPU aún está copiando.
                AsyncGPUReadback.WaitAllRequests();
            }

            /// <summary>Hilo principal: ya han llegado (o no van a llegar) los últimos fotogramas.</summary>
            public bool ReadyToFinish(double now)
            {
                if (!Stopping || _finishing)
                {
                    return false;
                }

                if (_pendingReadbacks > 0 && now - _stopRequestedAt < 3.0)
                {
                    return false;
                }

                // Lo que toca a Unity se cierra aquí, en el hilo principal.
                _finishing = true;
                FlushAudio();
                _audioFile?.Dispose();
                _audioFile = null;
                if (_texture != null)
                {
                    _texture.Release();
                    Object.DestroyImmediate(_texture);
                    _texture = null;
                }

                _frames.CompleteAdding();
                return true;
            }

            /// <summary>Cierra el vídeo y le pone el sonido. Puede ir en otro hilo.</summary>
            public void Finish()
            {
                if (!_finishing)
                {
                    // Recarga de scripts: no ha pasado por ReadyToFinish.
                    _finishing = true;
                    FlushAudio();
                    _audioFile?.Dispose();
                    _audioFile = null;
                    _frames.CompleteAdding();
                }

                if (!_started)
                {
                    Error = $"No llegó a grabarse ningún fotograma (avisos de fin de fotograma: {_endOfFrameCalls}, vista Game: {_lastScreen}).";
                    return;
                }

                _writer.Join(30000);
                try
                {
                    _stdin.Dispose(); // Fin de la entrada: ffmpeg cierra el MP4.
                }
                catch (IOException)
                {
                    // ffmpeg ya se había ido; se ve abajo.
                }

                if (!_ffmpeg.WaitForExit(120000))
                {
                    _ffmpeg.Kill();
                    Error = "ffmpeg no terminó de escribir el vídeo.";
                    return;
                }

                _ffmpeg.WaitForExit(); // Para que acabe de leer su salida.
                if (_ffmpeg.ExitCode != 0 || !File.Exists(_videoPath))
                {
                    Error = $"ffmpeg acabó con error ({_ffmpeg.ExitCode}). " + LastLines(FfmpegLog, 6);
                    return;
                }

                if (_audioFloats > 0 && _audioChannels > 0)
                {
                    string args = "-hide_banner -loglevel warning -y "
                                  + $"-i \"{_videoPath}\" "
                                  + $"-f f32le -ar {_audioSampleRate} -ac {_audioChannels} -i \"{_audioPath}\" "
                                  + "-map 0:v -map 1:a -c:v copy -c:a aac -b:a 192k -movflags +faststart "
                                  + $"\"{FinalPath}\"";
                    Process mux = StartFfmpeg(args, redirectInput: false);
                    mux.WaitForExit();
                    if (mux.ExitCode == 0 && File.Exists(FinalPath))
                    {
                        File.Delete(_videoPath);
                        File.Delete(_audioPath);
                        return;
                    }

                    AppendLog("No se pudo añadir el sonido; queda el vídeo sin sonido y el audio en crudo.");
                }
                else if (File.Exists(_audioPath))
                {
                    File.Delete(_audioPath);
                }

                File.Move(_videoPath, FinalPath);
            }

            private static string LastLines(string text, int count)
            {
                string[] lines = text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                return string.Join(" | ", lines, Math.Max(0, lines.Length - count), Math.Min(count, lines.Length));
            }

            private readonly struct Frame
            {
                public readonly byte[] Pixels;
                public readonly int Copies;

                public Frame(byte[] pixels, int copies)
                {
                    Pixels = pixels;
                    Copies = copies;
                }
            }
        }
    }
}
