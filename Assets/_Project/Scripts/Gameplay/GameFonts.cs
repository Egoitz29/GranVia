using System.Globalization;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La letra del juego, la misma en el árbol de mejoras, el marcador, la Lista, las armas y el final:
    ///  - <see cref="Display"/>: New Rocker, una gótica con guasa, para números, nombres y títulos (lo que va en negrita).
    ///  - <see cref="Text"/>, <see cref="TextBold"/> y <see cref="TextItalic"/>: Grenze, para el resto.
    ///  - Noto Sans, para los alfabetos que esas no tienen: cirílico, chino, japonés y coreano. Pesan: solo se cargan si hacen falta.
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

        /// <summary>La letra de un estilo para un texto concreto: la de <see cref="For(FontStyle)"/>, o la Noto de su alfabeto si aquella no lo tiene.</summary>
        public static Font For(FontStyle style, string text)
        {
            Script script = ScriptOf(text);
            if (script == Script.Latin)
            {
                return For(style);
            }

            int weight = style == FontStyle.Bold || style == FontStyle.BoldAndItalic ? 1 : 0;
            return Load(ref Noto[(int)script * 2 + weight], NotoNames[(int)script] + (weight == 1 ? "-Bold" : "-Regular"));
        }

        /// <summary>Si es una de las Noto, que con tantos dibujos distintos necesita más sitio.</summary>
        public static bool IsNoto(Font font) => System.Array.IndexOf(Noto, font) >= 0;

        private enum Script
        {
            Latin,
            Cyrillic,
            Chinese,
            Japanese,
            Korean,
        }

        /// <summary>Por <see cref="Script"/>.</summary>
        private static readonly string[] NotoNames = { null, "NotoSans", "NotoSansSC", "NotoSansJP", "NotoSansKR" };
        private static readonly Font[] Noto = new Font[10];

        /// <summary>El alfabeto con el que hay que escribir un texto. Si mezcla varios (el nombre de otro idioma en el pie del árbol), manda el del idioma puesto.</summary>
        private static Script ScriptOf(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return Script.Latin;
            }

            foreach (char letter in text)
            {
                // Ni las letras latinas ni los signos sueltos (…, →, ·), que están entre el cirílico y el chino.
                if (letter < '\u0400' || (letter > '\u052F' && letter < '\u2E80'))
                {
                    continue;
                }

                switch (Loc.Language)
                {
                    case GameLanguage.Russian:
                        return Script.Cyrillic;
                    case GameLanguage.SimplifiedChinese:
                        return Script.Chinese;
                    case GameLanguage.Japanese:
                        return Script.Japanese;
                    case GameLanguage.Korean:
                        return Script.Korean;
                }

                return letter <= '\u052F' ? Script.Cyrillic
                    : letter >= '\uAC00' && letter <= '\uD7A3' ? Script.Korean
                    : letter >= '\u3040' && letter <= '\u30FF' ? Script.Japanese : Script.Chinese;
            }

            return Script.Latin;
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
