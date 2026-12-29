using System.Globalization;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La letra del juego, la misma en el árbol de mejoras, el marcador, la Lista, las armas y el final:
    ///  - <see cref="Display"/>: New Rocker, una gótica con guasa, para números, nombres y títulos (lo que va en negrita).
    ///  - <see cref="Text"/>, <see cref="TextBold"/> y <see cref="TextItalic"/>: Grenze, para el resto.
    /// Las dos vienen con el juego en <c>Resources/Fonts</c> (licencia OFL al lado); si faltaran, se usa una serif del
    /// sistema. Con letra gótica, los títulos van en minúsculas con mayúscula inicial (<see cref="Title"/>), no en
    /// versalitas: en mayúsculas no se leen.
    /// </summary>
    internal static class GameFonts
    {
        private static readonly string[] Fallback = { "Palatino Linotype", "Book Antiqua", "Georgia", "Times New Roman" };
        private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

        /// <summary>Palabras que van siempre con mayúscula en los títulos.</summary>
        private static readonly string[] Proper = { "lista", "muerte", "vía", "gran", "list", "death" };

        private static Font _display;
        private static Font _text;
        private static Font _textBold;
        private static Font _textItalic;
        private static Font _fallback;

        public static Font Display => Load(ref _display, "NewRocker-Regular");

        public static Font Text => Load(ref _text, "Grenze-Regular");

        public static Font TextBold => Load(ref _textBold, "Grenze-Bold");

        public static Font TextItalic => Load(ref _textItalic, "Grenze-Italic");

        /// <summary>
        /// La letra que toca a cada estilo: negrita = New Rocker (números, nombres, títulos), cursiva = Grenze cursiva,
        /// negrita y cursiva = Grenze negrita, normal = Grenze. Úsese con <c>fontStyle = Normal</c>: cada una ya es su cara.
        /// </summary>
        public static Font For(FontStyle style)
        {
            switch (style)
            {
                case FontStyle.Bold:
                    return Display;
                case FontStyle.Italic:
                    return TextItalic;
                case FontStyle.BoldAndItalic:
                    return TextBold;
                default:
                    return Text;
            }
        }

        /// <summary>«LA LISTA» → «La Lista», «EL ÁRBOL DE LA MUERTE» → «El árbol de la Muerte», «PISTOLA» → «Pistola». Los demás idiomas ya vienen escritos como van.</summary>
        public static string Title(string text)
        {
            if (string.IsNullOrEmpty(text) || (Loc.Language != GameLanguage.Spanish && Loc.Language != GameLanguage.English))
            {
                return text;
            }

            // Se pide cada frame desde el HUD (nombre del arma, la ficha de la lista) con unos pocos textos fijos:
            // se guarda el resultado en vez de partir y unir las palabras cada vez.
            if (TitleCache.TryGetValue(text, out string cached))
            {
                return cached;
            }

            if (TitleCache.Count >= MaxCachedTitles)
            {
                TitleCache.Clear(); // Por si algún día llegan textos variables: que no crezca sin límite.
            }

            string title = MakeTitle(text);
            TitleCache[text] = title;
            return title;
        }

        private const int MaxCachedTitles = 256;
        private static readonly System.Collections.Generic.Dictionary<string, string> TitleCache =
            new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);

        private static string MakeTitle(string text)
        {
            string[] words = text.ToLower(Spanish).Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                if (words[i].Length > 0 && (i == 0 || System.Array.IndexOf(Proper, words[i]) >= 0))
                {
                    words[i] = char.ToUpper(words[i][0], Spanish) + words[i].Substring(1);
                }
            }

            return string.Join(" ", words);
        }

        private static Font Load(ref Font font, string name)
        {
            if (font != null)
            {
                return font;
            }

            font = Resources.Load<Font>("Fonts/" + name);
            if (font == null)
            {
                Debug.LogWarning($"GameFonts: no está Resources/Fonts/{name}; se usa una serif del sistema.");
                font = _fallback != null ? _fallback : _fallback = Font.CreateDynamicFontFromOSFont(Fallback, 32);
            }

            return font;
        }
    }
}
