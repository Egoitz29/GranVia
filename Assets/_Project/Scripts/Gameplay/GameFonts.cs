using System.Text;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La letra del juego: una romana de libro antiguo (Palatino, o la más parecida que haya), la misma en el
    /// árbol de mejoras, el marcador, la Lista, los rótulos y el final. Los títulos van en versalitas
    /// espaciadas (<see cref="Spaced"/>), como el del árbol.
    /// </summary>
    internal static class GameFonts
    {
        private static readonly string[] Names = { "Palatino Linotype", "Book Antiqua", "Georgia", "Constantia", "Cambria", "Times New Roman" };

        private static Font _serif;

        public static Font Serif => _serif != null ? _serif : _serif = Font.CreateDynamicFontFromOSFont(Names, 32);

        /// <summary>Separa las letras (versalitas espaciadas de los títulos): «LA LISTA» → «L A   L I S T A».</summary>
        public static string Spaced(string text)
        {
            var spaced = new StringBuilder(text.Length * 2);
            foreach (char character in text)
            {
                spaced.Append(character).Append(character == ' ' ? "  " : " ");
            }

            return spaced.ToString().TrimEnd();
        }
    }
}
