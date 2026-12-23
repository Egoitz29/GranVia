namespace GranVia.Gameplay
{
    /// <summary>
    /// Estado de entrada compartido. Mientras hay un menú abierto (p. ej. el árbol de mejoras) el
    /// ratón es para el menú: no se mira, no se siega y un clic no vuelve a capturar el cursor.
    /// </summary>
    public static class GameInput
    {
        /// <summary>Teclas de prueba (F, T, O, Shift+F9): solo en el editor y en versiones de desarrollo, no en el juego final.</summary>
        public static bool DevKeys => UnityEngine.Debug.isDebugBuild;

        public static bool MenuOpen { get; set; }

        /// <summary>La rueda de armas está abierta: el ratón elige arma (se sigue andando, pero ni se mira ni se dispara).</summary>
        public static bool WheelOpen { get; set; }

        /// <summary>Secuencia final en pantalla: no se abre el árbol de mejoras.</summary>
        public static bool Cinematic { get; set; }
    }
}
