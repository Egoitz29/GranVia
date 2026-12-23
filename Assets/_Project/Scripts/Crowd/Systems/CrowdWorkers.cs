using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Reparte el trabajo entre 15 hilos como mucho. Con los 31 de un procesador de 16 núcleos la multitud va más lenta: los
    /// datos de cada peatón van y vienen de un grupo de núcleos al otro, y al hilo principal y al de dibujado les quitan sitio.
    /// En procesadores de 8 núcleos o menos no cambia nada.
    /// </summary>
    internal static class CrowdWorkers
    {
        private const int Most = 15;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Limit()
        {
            JobsUtility.JobWorkerCount = Mathf.Min(JobsUtility.JobWorkerCount, Most);
            Application.quitting -= Restore;
            Application.quitting += Restore; // En el editor, al salir del juego vuelve a tener todos.
        }

        private static void Restore() => JobsUtility.ResetJobWorkerCount();
    }
}
