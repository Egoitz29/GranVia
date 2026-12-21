using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Unity.Entities;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Para las capturas de desarrollo: en qué se va el tiempo de cada frame (marcadores del profiler, los más
    /// caros primero) y un interruptor de componentes o sistemas para aislar al culpable.
    /// </summary>
    internal static class DevProfile
    {
        public static IEnumerator Measure(string label, Action<string> log)
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var recorders = new List<(string name, ProfilerRecorder recorder)>();
            foreach (ProfilerRecorderHandle handle in handles)
            {
                ProfilerRecorderDescription description = ProfilerRecorderHandle.GetDescription(handle);
                if (description.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds)
                {
                    recorders.Add((description.Name, new ProfilerRecorder(handle, 30,
                        ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.WrapAroundWhenCapacityReached)));
                }
            }

            ProfilerRecorder batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            ProfilerRecorder triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            for (int i = 0; i < 34; i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
            }

            var timings = new FrameTiming[10];
            uint count = FrameTimingManager.GetLatestTimings(10, timings);
            double cpu = 0, main = 0, render = 0, gpu = 0;
            for (int i = 0; i < count; i++)
            {
                cpu += timings[i].cpuFrameTime / count;
                main += timings[i].cpuMainThreadFrameTime / count;
                render += timings[i].cpuRenderThreadFrameTime / count;
                gpu += timings[i].gpuFrameTime / count;
            }

            var text = new StringBuilder();
            text.AppendLine($"PERFIL {label}: cpu {cpu:0.0} · principal {main:0.0} · render {render:0.0} · gpu {gpu:0.0} ms · lotes {batches.LastValue} · triángulos {triangles.LastValue:N0}");
            batches.Dispose();
            triangles.Dispose();

            var costs = new List<(string name, double ms)>();
            foreach ((string name, ProfilerRecorder recorder) in recorders)
            {
                double sum = 0;
                for (int i = 0; i < recorder.Count; i++)
                {
                    sum += recorder.GetSample(i).Value;
                }

                if (recorder.Count > 0 && !IsTotal(name))
                {
                    costs.Add((name, sum / recorder.Count * 1e-6));
                }

                recorder.Dispose();
            }

            costs.Sort((a, b) => b.ms.CompareTo(a.ms));
            for (int i = 0; i < Mathf.Min(150, costs.Count); i++)
            {
                text.AppendLine($"    {costs[i].ms,7:0.00} ms  {costs[i].name}");
            }

            log(text.ToString());
        }

        /// <summary>Marcadores que solo suman a otros o esperan: tapan a los que de verdad gastan.</summary>
        private static bool IsTotal(string name)
        {
            if (name is "BeginJob" or "EndJob" or "ScheduleJob" or "KickJobs" or "ScheduleAllocJob" or "WaitForCompleted" or "Idle"
                or "Semaphore.WaitForSignal" or "Main Thread" or "Application.Tick" or "PlayerLoop" or "UpdateSceneIfNeeded"
                or "Application.UpdateScene" or "UpdateScene" or "CPU Total Frame Time")
            {
                return true;
            }

            foreach (string part in new[] { "Repaint", "GameView", "GUIView", "OnGUI", "UIR.", "IMGUI", "UIElements" })
            {
                if (name.Contains(part))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Enciende o apaga todos los componentes (o el sistema ECS) con ese nombre de tipo.</summary>
        public static string Toggle(string typeName)
        {
            int changed = 0;
            foreach (MonoBehaviour behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (behaviour != null && behaviour.GetType().Name == typeName)
                {
                    behaviour.enabled = !behaviour.enabled;
                    changed++;
                }
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null)
            {
                foreach (ComponentSystemBase system in world.Systems)
                {
                    if (system.GetType().Name == typeName)
                    {
                        system.Enabled = !system.Enabled;
                        changed++;
                    }
                }
            }

            return $"Interruptor {typeName}: {changed}";
        }
    }
}
