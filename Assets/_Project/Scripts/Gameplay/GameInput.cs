namespace GranVia.Gameplay
{
    /// <summary>
    /// Estado de entrada compartido. Mientras hay un menú abierto (p. ej. el árbol de mejoras) el
    /// ratón es para el menú: no se mira, no se siega y un clic no vuelve a capturar el cursor.
    /// </summary>
    public static class GameInput
    {
        /// <summary>Teclas de prueba (F, T, O, B, Shift+F9): solo en el editor y en versiones de desarrollo, no en el juego final.</summary>
        public static bool DevKeys => UnityEngine.Debug.isDebugBuild;

        private static bool _menuOpen;
        private static int _menuClosed = -1;

        public static bool MenuOpen
        {
            get => _menuOpen;
            set
            {
                if (_menuOpen && !value)
                {
                    _menuClosed = UnityEngine.Time.frameCount;
                }

                _menuOpen = value;
            }
        }

        /// <summary>Se ha cerrado un menú en este fotograma: el botón del mando que lo cierra no llega al juego.</summary>
        public static bool MenuJustClosed => UnityEngine.Time.frameCount == _menuClosed;

        private static bool _paused;
        private static int _pauseChanged = -1;

        /// <summary>
        /// El menú de pausa está abierto. Sigue siendo verdad el frame en que se cierra: la tecla que lo cierra (Intro, Esc)
        /// no le llega a nadie más.
        /// </summary>
        public static bool Paused => _paused || UnityEngine.Time.frameCount == _pauseChanged;

        public static void SetPaused(bool paused)
        {
            _paused = paused;
            _pauseChanged = UnityEngine.Time.frameCount;
        }

        /// <summary>La rueda de armas está abierta: el ratón elige arma (se sigue andando, pero ni se mira ni se dispara).</summary>
        public static bool WheelOpen { get; set; }

        /// <summary>
        /// El menú de inicio está delante, con la calle viva detrás (<see cref="MenuBackdrop"/>). Va junto con <see cref="MenuOpen"/>
        /// y para lo que un menú normal deja seguir: el jugador ni anda ni lleva la cámara, y ni el final ni el reloj de la partida corren.
        /// </summary>
        public static bool AtMenu { get; set; }

        /// <summary>Secuencia final en pantalla: no se abre el árbol de mejoras.</summary>
        public static bool Cinematic { get; set; }
    }
}
