using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Profiling.LowLevel;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Resume en texto las capturas del Profiler guardadas en ProfilerCaptures/ para poder leerlas (y compararlas)
    /// sin abrir la ventana. Por cada captura deja en Temp/GranViaEditor/dumps/ un resumen legible (.txt) y una tabla
    /// (.tsv) con la media por frame de cada marcador y contador: en toda la captura, en los frames lentos y rápidos,
    /// y en diez tramos seguidos.
    /// </summary>
    internal static class ProfilerCaptureDump
    {
        private const string Folder = "Temp/GranViaEditor/dumps";
        private const string FormatVersion = "v2";

        /// <summary>Frames más largos que esto son tirones: se cuentan aparte y no entran en las medias.</summary>
        private const float SpikeMs = 250f;

        private const int Segments = 10;

        private enum ThreadKind
        {
            None,
            Main,
            Render,
            Worker,
        }

        [MenuItem("Gran Vía/Perfil/Volcar última captura")]
        private static void DumpLatest()
        {
            string capture = Captures().LastOrDefault();
            if (capture == null)
            {
                Debug.LogWarning("No hay capturas en ProfilerCaptures/");
                return;
            }

            Dump(capture, true);
        }

        [MenuItem("Gran Vía/Perfil/Volcar todas las capturas")]
        private static void DumpAll()
        {
            foreach (string capture in Captures())
            {
                Dump(capture, false);
            }
        }

        /// <summary>
        /// Árbol exacto (con instante de inicio y duración) de las muestras del hilo principal que contienen un texto, en
        /// unos frames concretos. Lee Temp/GranViaEditor/detail_request.txt: «captura=TEXTO», «marcadores=A;B»,
        /// «frames=DESDE-HASTA» y «profundidad=N». Escribe Temp/GranViaEditor/detail.txt.
        /// </summary>
        [MenuItem("Gran Vía/Perfil/Detalle de marcadores")]
        private static void DumpDetail()
        {
            var request = File.ReadAllLines("Temp/GranViaEditor/detail_request.txt")
                .Select(l => l.Split(new[] { '=' }, 2)).Where(p => p.Length == 2)
                .ToDictionary(p => p[0].Trim(), p => p[1].Trim());
            string capture = Captures().LastOrDefault(c => c.Contains(request["captura"]));
            if (capture == null || !ProfilerDriver.LoadProfile(Path.GetFullPath(capture), false))
            {
                File.WriteAllText("Temp/GranViaEditor/detail.txt", "captura no encontrada");
                return;
            }

            string[] markers = request["marcadores"].Split(';');
            string[] range = request["frames"].Split('-');
            int from = ProfilerDriver.firstFrameIndex + int.Parse(range[0]);
            int to = Math.Min(ProfilerDriver.lastFrameIndex, ProfilerDriver.firstFrameIndex + int.Parse(range[1]));
            int depth = request.TryGetValue("profundidad", out string d) ? int.Parse(d) : 6;
            var text = new StringBuilder($"Captura {capture}\n");
            for (int frame = from; frame <= to; frame++)
            {
                using RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, 0);
                if (view == null || !view.valid)
                {
                    continue;
                }

                text.AppendLine($"\n### frame {frame - ProfilerDriver.firstFrameIndex} ({Ms(view.frameTimeMs)} ms)");
                long start = (long)view.frameStartTimeNs;
                int index = 0;
                while (index < view.sampleCount)
                {
                    index = DetailWalk(view, index, markers, depth, -1, start, text);
                }
            }

            File.WriteAllText("Temp/GranViaEditor/detail.txt", text.ToString());
        }

        /// <summary>
        /// Los tirones sueltos de la última captura: los frames que tardan bastante más que la mediana, con el árbol del
        /// hilo principal recortado a las muestras de más de 0,4 ms. Para cazar parones de un frame que no bajan la media.
        /// Escribe Temp/GranViaEditor/tirones.txt.
        /// </summary>
        [MenuItem("Gran Vía/Perfil/Tirones de la última captura")]
        private static void DumpHitches()
        {
            string capture = Captures().LastOrDefault();
            if (capture == null || !ProfilerDriver.LoadProfile(Path.GetFullPath(capture), false))
            {
                File.WriteAllText("Temp/GranViaEditor/tirones.txt", "captura no encontrada");
                return;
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

            var sorted = times.Select(t => t.ms).OrderBy(t => t).ToList();
            float median = sorted.Count > 0 ? sorted[sorted.Count / 2] : 0f;
            float threshold = Mathf.Max(median * 1.5f, median + 5f);
            var text = new StringBuilder($"Captura {capture}\n{times.Count} frames, mediana {Ms(median)} ms, tirón > {Ms(threshold)} ms\n");
            foreach ((int frame, float ms) in times.Where(t => t.ms > threshold).Take(60))
            {
                text.AppendLine($"\n### frame {frame - first} ({Ms(ms)} ms)");
                using RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, 0);
                long start = (long)view.frameStartTimeNs;
                int index = 0;
                while (index < view.sampleCount)
                {
                    index = HitchWalk(view, index, 0, start, text);
                }
            }

            File.WriteAllText("Temp/GranViaEditor/tirones.txt", text.ToString());
        }

        private static int HitchWalk(RawFrameDataView view, int index, int depth, long frameStart, StringBuilder text)
        {
            double ms = view.GetSampleTimeMs(index);
            int children = view.GetSampleChildrenCount(index);
            bool show = ms >= 0.4 && depth <= 14;
            if (show)
            {
                string name = view.GetSampleName(index) ?? $"marker#{view.GetSampleMarkerId(index)}";
                double begin = ((long)view.GetSampleStartTimeNs(index) - frameStart) / 1e6;
                text.AppendLine($"{new string(' ', 2 + depth * 2)}@{Ms(begin)} +{Ms(ms)}  {name}");
            }

            int next = index + 1;
            for (int i = 0; i < children; i++)
            {
                if (show)
                {
                    next = HitchWalk(view, next, depth + 1, frameStart, text);
                }
                else
                {
                    next = SkipSubtree(view, next);
                }
            }

            return next;
        }

        private static int SkipSubtree(RawFrameDataView view, int index)
        {
            int children = view.GetSampleChildrenCount(index);
            int next = index + 1;
            for (int i = 0; i < children; i++)
            {
                next = SkipSubtree(view, next);
            }

            return next;
        }

        /// <summary>
        /// Línea de tiempo de unos frames en todos los hilos: para cada job (y cada marcador pedido), cuándo empieza el
        /// primero y acaba el último respecto al inicio del frame, cuánto suman y cuántas veces sale. Sirve para ver la
        /// cadena de jobs que marca cuánto espera el hilo principal. Lee Temp/GranViaEditor/detail_request.txt
        /// («captura=TEXTO», «marcadores=A;B», «frames=DESDE-HASTA») y escribe Temp/GranViaEditor/timeline.txt.
        /// </summary>
        [MenuItem("Gran Vía/Perfil/Línea de tiempo de jobs")]
        private static void DumpTimeline()
        {
            var request = File.ReadAllLines("Temp/GranViaEditor/detail_request.txt")
                .Select(l => l.Split(new[] { '=' }, 2)).Where(p => p.Length == 2)
                .ToDictionary(p => p[0].Trim(), p => p[1].Trim());
            string capture = Captures().LastOrDefault(c => c.Contains(request["captura"]));
            if (capture == null || !ProfilerDriver.LoadProfile(Path.GetFullPath(capture), false))
            {
                File.WriteAllText("Temp/GranViaEditor/timeline.txt", "captura no encontrada");
                return;
            }

            string[] markers = request.TryGetValue("marcadores", out string m) ? m.Split(';') : Array.Empty<string>();
            string[] range = request["frames"].Split('-');
            int from = ProfilerDriver.firstFrameIndex + int.Parse(range[0]);
            int to = Math.Min(ProfilerDriver.lastFrameIndex, ProfilerDriver.firstFrameIndex + int.Parse(range[1]));
            var text = new StringBuilder($"Captura {capture}\n");
            for (int frame = from; frame <= to; frame++)
            {
                var spans = new Dictionary<string, (double first, double last, double total, int count)>();
                long frameStart = 0;
                double frameMs = 0;
                for (int thread = 0; ; thread++)
                {
                    using RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, thread);
                    if (view == null || !view.valid)
                    {
                        break;
                    }

                    if (thread == 0)
                    {
                        frameStart = (long)view.frameStartTimeNs;
                        frameMs = view.frameTimeMs;
                    }

                    bool main = thread == 0;
                    for (int i = 0; i < view.sampleCount; i++)
                    {
                        string name = view.GetSampleName(i) ?? string.Empty;
                        bool job = name.EndsWith("(Burst)") || name.EndsWith("Job");
                        if (!job && !(main && markers.Any(marker => name.Contains(marker))))
                        {
                            continue;
                        }

                        string key = job ? name : "[principal] " + name;
                        double begin = ((long)view.GetSampleStartTimeNs(i) - frameStart) / 1e6;
                        double duration = view.GetSampleTimeMs(i);
                        spans[key] = spans.TryGetValue(key, out var span)
                            ? (Math.Min(span.first, begin), Math.Max(span.last, begin + duration), span.total + duration, span.count + 1)
                            : (begin, begin + duration, duration, 1);
                    }
                }

                text.AppendLine($"\n### frame {frame - ProfilerDriver.firstFrameIndex} ({Ms(frameMs)} ms)   desde   hasta   suma  veces");
                foreach (var pair in spans.OrderBy(p => p.Value.first))
                {
                    text.AppendLine($"  {Ms(pair.Value.first),8} {Ms(pair.Value.last),8} {Ms(pair.Value.total),8} {pair.Value.count,5}  {pair.Key}");
                }
            }

            File.WriteAllText("Temp/GranViaEditor/timeline.txt", text.ToString());
        }

        /// <param name="printDepth">-1 mientras no se ha encontrado un marcador; luego, la profundidad dentro de él.</param>
        private static int DetailWalk(RawFrameDataView view, int index, string[] markers, int maxDepth, int printDepth, long frameStart, StringBuilder text)
        {
            string name = view.GetSampleName(index) ?? $"marker#{view.GetSampleMarkerId(index)}";
            int children = view.GetSampleChildrenCount(index);
            int depth = printDepth;
            if (depth < 0 && markers.Any(m => name.Contains(m)))
            {
                depth = 0;
            }

            if (depth >= 0 && depth <= maxDepth)
            {
                double begin = ((long)view.GetSampleStartTimeNs(index) - frameStart) / 1e6;
                text.AppendLine($"{new string(' ', 2 + depth * 2)}@{Ms(begin)} +{Ms(view.GetSampleTimeMs(index))}  {name}");
            }

            int next = index + 1;
            for (int i = 0; i < children; i++)
            {
                next = DetailWalk(view, next, markers, maxDepth, depth < 0 ? -1 : depth + 1, frameStart, text);
            }

            return next;
        }

        private static IEnumerable<string> Captures()
        {
            // Las del usuario y las de las pruebas automáticas (ProfilerAutoCapture).
            return new[] { "ProfilerCaptures", "Temp/GranViaEditor/captures" }
                .Where(Directory.Exists)
                .SelectMany(folder => Directory.GetFiles(folder, "*.data"))
                .OrderBy(File.GetLastWriteTimeUtc);
        }

        private static void Dump(string capture, bool force)
        {
            string name = Path.GetFileNameWithoutExtension(capture);
            Directory.CreateDirectory(Folder);
            string textPath = Path.Combine(Folder, $"{name}.{FormatVersion}.txt");
            string tablePath = Path.Combine(Folder, $"{name}.{FormatVersion}.tsv");
            if (!force && File.Exists(textPath) && File.Exists(tablePath))
            {
                return;
            }

            if (!ProfilerDriver.LoadProfile(Path.GetFullPath(capture), false))
            {
                Debug.LogError($"No se pudo cargar {capture}");
                return;
            }

            int first = ProfilerDriver.firstFrameIndex;
            int last = ProfilerDriver.lastFrameIndex;

            // 1ª pasada: duración de cada frame, para separar lentos, rápidos y tirones.
            var frameTimes = new float[last - first + 1];
            for (int frame = first; frame <= last; frame++)
            {
                using RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, 0);
                frameTimes[frame - first] = view != null && view.valid ? view.frameTimeMs : -1f;
            }

            float[] normal = frameTimes.Where(t => t >= 0f && t < SpikeMs).OrderBy(t => t).ToArray();
            if (normal.Length == 0)
            {
                Debug.LogError($"{capture}: sin frames válidos");
                return;
            }

            float fastLimit = normal[normal.Length / 4];
            float slowLimit = normal[normal.Length * 3 / 4];

            // Contadores: la lista sale del último frame (el más completo).
            var counters = new List<FrameDataView.MarkerInfo>();
            using (RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(last, 0))
            {
                var markers = new List<FrameDataView.MarkerInfo>();
                view.GetMarkers(markers);
                counters.AddRange(markers.Where(m => (m.flags & MarkerFlags.Counter) != 0));
            }

            var all = new Acc();
            var slow = new Acc();
            var fast = new Acc();
            var segments = Enumerable.Range(0, Segments).Select(_ => new Acc()).ToArray();
            var frameAcc = new Acc();
            var spikes = new StringBuilder();
            int workerThreads = 0;
            int framesTotal = last - first + 1;

            // 2ª pasada: todos los hilos de cada frame.
            for (int frame = first; frame <= last; frame++)
            {
                float time = frameTimes[frame - first];
                if (time < 0f)
                {
                    continue;
                }

                frameAcc.Clear();
                int workers = 0;
                for (int thread = 0; ; thread++)
                {
                    using RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, thread);
                    if (view == null || !view.valid)
                    {
                        break;
                    }

                    ThreadKind kind = Kind(view.threadGroupName, view.threadName);
                    if (thread == 0)
                    {
                        frameAcc.Frames = 1;
                        frameAcc.FrameMs = view.frameTimeMs;
                        frameAcc.GpuMs = view.frameGpuTimeMs;
                        frameAcc.GpuFrames = view.frameGpuTimeMs > 0f ? 1 : 0;
                        foreach (FrameDataView.MarkerInfo counter in counters)
                        {
                            if (view.HasCounterValue(counter.id))
                            {
                                Add(frameAcc.Counters, counter.name, view.GetCounterValueAsDouble(counter.id));
                                Add(frameAcc.CounterFrames, counter.name, 1);
                            }
                        }
                    }

                    if (kind == ThreadKind.Worker)
                    {
                        workers++;
                    }

                    if (kind == ThreadKind.None || view.sampleCount == 0)
                    {
                        continue;
                    }

                    Ancestors.Clear();
                    int index = 0;
                    while (index < view.sampleCount)
                    {
                        index = Walk(view, index, kind, frameAcc, false);
                    }
                }

                workerThreads = Math.Max(workerThreads, workers);
                if (time >= SpikeMs)
                {
                    spikes.AppendLine($"  frame {frame}: {Ms(time)} ms. Más tiempo propio en el hilo principal: "
                                      + string.Join(", ", frameAcc.MainSelf.OrderByDescending(p => p.Value).Take(8).Select(p => $"{p.Key} {Ms(p.Value)}")));
                    spikes.AppendLine("      más tiempo total: "
                                      + string.Join(", ", frameAcc.MainTotal.OrderByDescending(p => p.Value).Skip(1).Take(10).Select(p => $"{p.Key} {Ms(p.Value)}")));
                    continue;
                }

                all.Merge(frameAcc);
                segments[Math.Min(Segments - 1, (frame - first) * Segments / framesTotal)].Merge(frameAcc);
                if (time >= slowLimit)
                {
                    slow.Merge(frameAcc);
                }
                else if (time <= fastLimit)
                {
                    fast.Merge(frameAcc);
                }
            }

            File.WriteAllText(textPath, Describe(capture, normal, frameTimes, fastLimit, slowLimit, workerThreads, all, slow, fast, segments, spikes));
            File.WriteAllText(tablePath, Table(all, slow, fast, segments));
            Debug.Log($"Volcado en {textPath}");
        }

        private static string Describe(string capture, float[] normal, float[] frameTimes, float fastLimit, float slowLimit, int workerThreads,
            Acc all, Acc slow, Acc fast, Acc[] segments, StringBuilder spikes)
        {
            var text = new StringBuilder();
            int spikeCount = frameTimes.Count(t => t >= SpikeMs);
            text.AppendLine($"Captura: {capture}");
            text.AppendLine($"Frames válidos {frameTimes.Count(t => t >= 0f)}, tirones (>{SpikeMs} ms) {spikeCount}, hilos de jobs {workerThreads}");
            text.AppendLine($"Frame ms (sin tirones): media {Ms(normal.Average())}  mediana {Ms(normal[normal.Length / 2])}  p10 {Ms(normal[normal.Length / 10])}  "
                            + $"p25 {Ms(fastLimit)}  p75 {Ms(slowLimit)}  p90 {Ms(normal[normal.Length * 9 / 10])}  máx {Ms(normal[normal.Length - 1])}");
            text.AppendLine($"GPU ms: {(all.GpuFrames > 0 ? Ms(all.GpuMs / all.GpuFrames) : "sin datos de GPU")}");

            text.AppendLine("\n== Por tramos (media por frame, ms) ==");
            string[] keys =
            {
                "EditorLoop", "PlayerLoop", "Default World GranVia.Crowd.CrowdSimulationSystemGroup",
                "Default World Unity.Entities.PresentationSystemGroup", "RenderPlayModeViewCameras", "FixedUpdate.PhysicsFixedUpdate",
                "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate", "GC.Collect",
            };
            text.AppendLine("  tramo  frames  frame   gpu  espera  workers  " + string.Join("  ", keys.Select(Short)));
            for (int i = 0; i < segments.Length; i++)
            {
                Acc s = segments[i];
                if (s.Frames == 0)
                {
                    continue;
                }

                text.AppendLine($"  {i,5}  {s.Frames,6}  {Ms(s.FrameMs / s.Frames),5}  {(s.GpuFrames > 0 ? Ms(s.GpuMs / s.GpuFrames) : "-"),4}  "
                                + $"{Ms(s.Waits.Values.Sum() / s.Frames),6}  {Ms(s.WorkerBusy() / s.Frames),7}  "
                                + string.Join("  ", keys.Select(k => Ms(Get(s.MainTotal, k) / s.Frames).PadLeft(Short(k).Length))));
            }

            text.AppendLine("\n== Tirones ==");
            text.Append(spikes.Length > 0 ? spikes.ToString() : "  ninguno\n");

            AppendDiff(text, "Hilo principal, tiempo TOTAL: lentos − rápidos", slow.MainTotal, slow.Frames, fast.MainTotal, fast.Frames, 30);
            AppendDiff(text, "Hilo principal, tiempo PROPIO: lentos − rápidos", slow.MainSelf, slow.Frames, fast.MainSelf, fast.Frames, 30);
            AppendDiff(text, "Workers, tiempo PROPIO (suma): lentos − rápidos", slow.WorkerSelf, slow.Frames, fast.WorkerSelf, fast.Frames, 25);
            AppendDiff(text, "Esperas del hilo principal: lentos − rápidos", slow.Waits, slow.Frames, fast.Waits, fast.Frames, 12);

            AppendTop(text, "Hilo principal, tiempo PROPIO (toda la captura)", all.MainSelf, all.Frames, 40);
            AppendTop(text, "Hilo principal, tiempo TOTAL (toda la captura)", all.MainTotal, all.Frames, 60);
            AppendTop(text, "Workers, tiempo PROPIO (suma, toda la captura)", all.WorkerSelf, all.Frames, 50);
            AppendTop(text, "Hilo de render, tiempo PROPIO", all.RenderSelf, all.Frames, 20);
            AppendTop(text, "Esperas del hilo principal por sitio", all.Waits, all.Frames, 25);

            text.AppendLine("\n== Contadores (media por frame en toda la captura | lentos | rápidos) ==");
            foreach (KeyValuePair<string, double> pair in all.Counters.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                text.AppendLine($"  {pair.Key}: {Num(all.CounterAverage(pair.Key))} | {Num(slow.CounterAverage(pair.Key))} | {Num(fast.CounterAverage(pair.Key))}");
            }

            return text.ToString();
        }

        private static string Table(Acc all, Acc slow, Acc fast, Acc[] segments)
        {
            var table = new StringBuilder();
            table.AppendLine("tramo\tseccion\tclave\tvalor");
            void Write(string bucket, Acc acc)
            {
                if (acc.Frames == 0)
                {
                    return;
                }

                table.AppendLine($"{bucket}\tframe\tframes\t{acc.Frames}");
                table.AppendLine($"{bucket}\tframe\tframe_ms\t{Num(acc.FrameMs / acc.Frames)}");
                table.AppendLine($"{bucket}\tframe\tgpu_ms\t{Num(acc.GpuFrames > 0 ? acc.GpuMs / acc.GpuFrames : 0)}");
                table.AppendLine($"{bucket}\tframe\tworker_busy_ms\t{Num(acc.WorkerBusy() / acc.Frames)}");
                foreach ((string section, Dictionary<string, double> map) in acc.Sections())
                {
                    foreach (KeyValuePair<string, double> pair in map)
                    {
                        double value = pair.Value / acc.Frames;
                        if (value >= 0.001)
                        {
                            table.AppendLine($"{bucket}\t{section}\t{pair.Key}\t{Num(value)}");
                        }
                    }
                }

                foreach (string counter in acc.Counters.Keys)
                {
                    table.AppendLine($"{bucket}\tcounter\t{counter}\t{Num(acc.CounterAverage(counter))}");
                }
            }

            Write("all", all);
            Write("slow", slow);
            Write("fast", fast);
            for (int i = 0; i < segments.Length; i++)
            {
                Write($"t{i}", segments[i]);
            }

            return table.ToString();
        }

        private static readonly List<string> Ancestors = new List<string>(64);

        private static int Walk(RawFrameDataView view, int index, ThreadKind kind, Acc acc, bool insideWait)
        {
            string name = view.GetSampleName(index) ?? $"marker#{view.GetSampleMarkerId(index)}";
            double time = view.GetSampleTimeMs(index);
            int children = view.GetSampleChildrenCount(index);
            bool isWait = kind == ThreadKind.Main && IsWait(name);
            switch (kind)
            {
                case ThreadKind.Main:
                    if (!Ancestors.Contains(name))
                    {
                        Add(acc.MainTotal, name, time);
                    }

                    Add(acc.MainCalls, name, 1);
                    if (isWait && !insideWait)
                    {
                        string where = string.Join(" > ", Ancestors.Skip(Math.Max(0, Ancestors.Count - 3)));
                        Add(acc.Waits, $"{where} > {name}", time);
                    }

                    break;
                case ThreadKind.Worker:
                    Add(acc.WorkerCalls, name, 1);
                    break;
            }

            double childTime = 0;
            int next = index + 1;
            Ancestors.Add(name);
            for (int i = 0; i < children; i++)
            {
                childTime += view.GetSampleTimeMs(next);
                next = Walk(view, next, kind, acc, insideWait || isWait);
            }

            Ancestors.RemoveAt(Ancestors.Count - 1);
            double self = Math.Max(0, time - childTime);
            switch (kind)
            {
                case ThreadKind.Main:
                    Add(acc.MainSelf, name, self);
                    break;
                case ThreadKind.Render:
                    Add(acc.RenderSelf, name, self);
                    break;
                case ThreadKind.Worker:
                    Add(acc.WorkerSelf, name, self);
                    break;
            }

            return next;
        }

        private static bool IsWait(string name)
        {
            return name == "WaitForJobGroupID" || name == "JobHandle.Complete" || name == "WaitForTargetFPS"
                   || name.StartsWith("Semaphore.Wait", StringComparison.Ordinal) || name.StartsWith("Gfx.Wait", StringComparison.Ordinal);
        }

        private static ThreadKind Kind(string group, string thread)
        {
            if (thread == "Main Thread")
            {
                return ThreadKind.Main;
            }

            if (thread == "Render Thread")
            {
                return ThreadKind.Render;
            }

            return thread.StartsWith("Job.Worker", StringComparison.Ordinal) || group == "Job" ? ThreadKind.Worker : ThreadKind.None;
        }

        private static void AppendDiff(StringBuilder text, string title, Dictionary<string, double> a, int aFrames, Dictionary<string, double> b, int bFrames, int count)
        {
            text.AppendLine($"\n== {title} (ms por frame: diferencia, lentos, rápidos) ==");
            if (aFrames == 0 || bFrames == 0)
            {
                text.AppendLine("  sin datos");
                return;
            }

            foreach (string key in a.Keys.Union(b.Keys)
                         .Select(k => (k, d: Get(a, k) / aFrames - Get(b, k) / bFrames))
                         .OrderByDescending(p => Math.Abs(p.d)).Take(count).Select(p => p.k))
            {
                double va = Get(a, key) / aFrames;
                double vb = Get(b, key) / bFrames;
                text.AppendLine($"  {Ms(va - vb),8}  {Ms(va),8}  {Ms(vb),8}  {key}");
            }
        }

        private static void AppendTop(StringBuilder text, string title, Dictionary<string, double> map, int frames, int count)
        {
            text.AppendLine($"\n== {title} (ms por frame) ==");
            if (frames == 0)
            {
                return;
            }

            foreach (KeyValuePair<string, double> pair in map.OrderByDescending(p => p.Value).Take(count))
            {
                text.AppendLine($"  {Ms(pair.Value / frames),8}  {pair.Key}");
            }
        }

        private static string Short(string key)
        {
            string name = key.Replace("Default World ", string.Empty).Replace("GranVia.Crowd.", string.Empty).Replace("Unity.Entities.", string.Empty);
            return name.Length > 18 ? name.Substring(0, 18) : name;
        }

        private static string Ms(double value) => value.ToString("0.000", CultureInfo.InvariantCulture);

        private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static double Get(Dictionary<string, double> map, string key) => map.TryGetValue(key, out double value) ? value : 0;

        private static void Add(Dictionary<string, double> map, string key, double value)
        {
            map[key] = (map.TryGetValue(key, out double v) ? v : 0) + value;
        }

        /// <summary>Sumas de un conjunto de frames (o de uno solo).</summary>
        private sealed class Acc
        {
            public readonly Dictionary<string, double> MainTotal = new Dictionary<string, double>();
            public readonly Dictionary<string, double> MainSelf = new Dictionary<string, double>();
            public readonly Dictionary<string, double> MainCalls = new Dictionary<string, double>();
            public readonly Dictionary<string, double> RenderSelf = new Dictionary<string, double>();
            public readonly Dictionary<string, double> WorkerSelf = new Dictionary<string, double>();
            public readonly Dictionary<string, double> WorkerCalls = new Dictionary<string, double>();
            public readonly Dictionary<string, double> Waits = new Dictionary<string, double>();
            public readonly Dictionary<string, double> Counters = new Dictionary<string, double>();
            public readonly Dictionary<string, double> CounterFrames = new Dictionary<string, double>();
            public int Frames;
            public double FrameMs;
            public double GpuMs;
            public int GpuFrames;

            public IEnumerable<(string, Dictionary<string, double>)> Sections()
            {
                yield return ("main_total", MainTotal);
                yield return ("main_self", MainSelf);
                yield return ("main_calls", MainCalls);
                yield return ("render_self", RenderSelf);
                yield return ("worker_self", WorkerSelf);
                yield return ("worker_calls", WorkerCalls);
                yield return ("waits", Waits);
            }

            public double WorkerBusy() => WorkerSelf.Where(p => p.Key != "Idle").Sum(p => p.Value);

            public double CounterAverage(string key)
            {
                double frames = Get(CounterFrames, key);
                return frames > 0 ? Get(Counters, key) / frames : 0;
            }

            public void Clear()
            {
                foreach ((string, Dictionary<string, double>) section in Sections())
                {
                    section.Item2.Clear();
                }

                Counters.Clear();
                CounterFrames.Clear();
                Frames = 0;
                FrameMs = 0;
                GpuMs = 0;
                GpuFrames = 0;
            }

            public void Merge(Acc other)
            {
                using (IEnumerator<(string, Dictionary<string, double>)> mine = Sections().GetEnumerator())
                using (IEnumerator<(string, Dictionary<string, double>)> theirs = other.Sections().GetEnumerator())
                {
                    while (mine.MoveNext() && theirs.MoveNext())
                    {
                        foreach (KeyValuePair<string, double> pair in theirs.Current.Item2)
                        {
                            Add(mine.Current.Item2, pair.Key, pair.Value);
                        }
                    }
                }

                foreach (KeyValuePair<string, double> pair in other.Counters)
                {
                    Add(Counters, pair.Key, pair.Value);
                }

                foreach (KeyValuePair<string, double> pair in other.CounterFrames)
                {
                    Add(CounterFrames, pair.Key, pair.Value);
                }

                Frames += other.Frames;
                FrameMs += other.FrameMs;
                GpuMs += other.GpuMs;
                GpuFrames += other.GpuFrames;
            }
        }
    }
}
