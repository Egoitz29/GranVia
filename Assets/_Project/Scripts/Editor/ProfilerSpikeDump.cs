using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Árbol de los frames más lentos de la última captura (las de <see cref="ProfilerAutoCapture"/> incluidas), para
    /// ver qué provoca un tirón sin abrir el Profiler. Si aparece Temp/GranViaEditor/spikes_request.txt (con «frames=N»
    /// y «minimo=MS», ambos opcionales) se vuelca en Temp/GranViaEditor/spikes.txt: solo el hilo principal y solo las
    /// muestras que duran al menos MS.
    /// </summary>
    [InitializeOnLoad]
    internal static class ProfilerSpikeDump
    {
        private const string Folder = "Temp/GranViaEditor";
        private static double _nextPoll;

        static ProfilerSpikeDump()
        {
            EditorApplication.update += Poll;
        }

        private static string RequestPath => Path.Combine(Folder, "spikes_request.txt");

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            _nextPoll = EditorApplication.timeSinceStartup + 1.0;
            if (File.Exists(RequestPath))
            {
                Dictionary<string, string> request = File.ReadAllLines(RequestPath)
                    .Select(l => l.Split(new[] { '=' }, 2)).Where(p => p.Length == 2)
                    .ToDictionary(p => p[0].Trim(), p => p[1].Trim());
                File.Delete(RequestPath);
                int count = request.TryGetValue("frames", out string f) ? int.Parse(f) : 4;
                float minimum = request.TryGetValue("minimo", out string m) ? float.Parse(m, System.Globalization.CultureInfo.InvariantCulture) : 0.3f;
                File.WriteAllText(Path.Combine(Folder, "spikes.txt"), Dump(count, minimum));
            }
        }

        [MenuItem("Gran Vía/Perfil/Tirones de la última captura")]
        private static void DumpMenu()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, "spikes.txt"), Dump(4, 0.3f));
        }

        private static string Dump(int count, float minimum)
        {
            string capture = new[] { "ProfilerCaptures", Path.Combine(Folder, "captures") }
                .Where(Directory.Exists)
                .SelectMany(folder => Directory.GetFiles(folder, "*.data"))
                .OrderBy(File.GetLastWriteTimeUtc)
                .LastOrDefault();
            if (capture == null || !ProfilerDriver.LoadProfile(Path.GetFullPath(capture), false))
            {
                return "sin captura";
            }

            int first = ProfilerDriver.firstFrameIndex;
            int last = ProfilerDriver.lastFrameIndex;
            var times = new List<(int frame, float ms)>();
            for (int frame = first; frame <= last; frame++)
            {
                using RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, 0);
                if (view != null && view.valid)
                {
                    times.Add((frame, view.frameTimeMs));
                }
            }

            float median = times.Select(t => t.ms).OrderBy(t => t).ElementAtOrDefault(times.Count / 2);
            var text = new StringBuilder($"Captura {capture}\n{times.Count} frames, mediana {median:0.00} ms\n");
            // Los primeros segundos (carga y arranque) no interesan: se saltan los frames del primer 30 %.
            int skip = times.Count * 3 / 10;
            foreach ((int frame, float ms) in times.Skip(skip).OrderByDescending(t => t.ms).Take(count).OrderBy(t => t.frame))
            {
                text.AppendLine($"\n### frame {frame - first} ({ms:0.00} ms)");
                using RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, 0);
                int index = 0;
                while (index < view.sampleCount)
                {
                    index = Walk(view, index, 0, minimum, text);
                }
            }

            return text.ToString();
        }

        private static int Walk(RawFrameDataView view, int index, int depth, float minimum, StringBuilder text)
        {
            float ms = view.GetSampleTimeMs(index);
            if (ms >= minimum && depth <= 30)
            {
                string name = view.GetSampleName(index) ?? $"marker#{view.GetSampleMarkerId(index)}";
                text.AppendLine($"{new string(' ', depth * 2)}{ms:0.00}  {name}");
            }

            int children = view.GetSampleChildrenCount(index);
            int next = index + 1;
            for (int i = 0; i < children; i++)
            {
                next = Walk(view, next, ms >= minimum ? depth + 1 : depth, minimum, text);
            }

            return next;
        }
    }
}
