using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>La letra del juego: una romana de libro antiguo, la misma en el marcador, la Lista, los rótulos y el final.</summary>
    internal static class GameFonts
    {
        private static Font _serif;

        public static Font Serif => _serif != null
            ? _serif
            : _serif = Font.CreateDynamicFontFromOSFont(new[] { "Palatino Linotype", "Book Antiqua", "Georgia", "Times New Roman" }, 32);
    }
}
