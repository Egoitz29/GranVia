using UnityEditor;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Si el código cambia mientras se juega, Unity espera a salir de Play para recargarlo. Recargar a media partida
    /// borra lo que los sistemas guardan en memoria (armas, efectos, pájaros) y llena la consola de errores.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlayReloadGuard
    {
        static PlayReloadGuard()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    EditorApplication.LockReloadAssemblies();
                }
                else if (state == PlayModeStateChange.ExitingPlayMode)
                {
                    EditorApplication.UnlockReloadAssemblies();
                }
            };
        }
    }
}
