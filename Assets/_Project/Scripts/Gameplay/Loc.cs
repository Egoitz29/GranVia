using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Idiomas del juego. El número es lo que se guarda: los nuevos, al final.</summary>
    public enum GameLanguage
    {
        Spanish = 0,
        English = 1,
        French = 2,
        German = 3,
        BrazilianPortuguese = 4,
        SimplifiedChinese = 5,
        Russian = 6,
        Japanese = 7,
        Korean = 8,
        Polish = 9,
    }

    /// <summary>
    /// Idioma del juego. El español y el inglés van en el propio código, los dos juntos: <c>Loc.T("Almas", "Souls")</c>, o
    /// <c>Loc.F($"Radio {r} m", $"Radius {r} m")</c> si llevan datos dentro. Los demás salen de la tabla
    /// <c>Resources/Idiomas.txt</c>, donde se buscan por el texto en inglés; lo que no esté allí se lee en inglés.
    /// Se guarda en PlayerPrefs; la primera vez se toma el del sistema (inglés si no está entre los del juego).
    /// Para ver qué falta por traducir: <c>perl Tools/Idiomas/comprobar.pl</c>.
    /// </summary>
    public static class Loc
    {
        private const string PrefsKey = "GranVia.Idioma";
        private const string TablePath = "Idiomas";

        /// <summary>Un idioma: su nombre, sus siglas, su formato de números y su columna en la tabla (0: va en el código).</summary>
        private readonly struct Info
        {
            public readonly string Name, Code;
            public readonly CultureInfo Culture;
            public readonly int Column;

            public Info(string name, string code, string culture, int column)
            {
                Name = name;
                Code = code;
                Culture = (CultureInfo)CultureInfo.GetCultureInfo(culture).Clone();
                Column = column;
                if (culture == "fr-FR" || culture == "ru-RU" || culture == "pl-PL")
                {
                    Culture.NumberFormat.NumberGroupSeparator = "\u00A0"; // Un espacio que no parte el renglón; el U+202F que usan algunos no está en las letras del juego.
                }
            }
        }

        /// <summary>Por <see cref="GameLanguage"/>.</summary>
        private static readonly Info[] Languages =
        {
            new Info("Español", "ES", "es-ES", 0),
            new Info("English", "EN", "en-US", 0),
            new Info("Français", "FR", "fr-FR", 1),
            new Info("Deutsch", "DE", "de-DE", 2),
            new Info("Português (Brasil)", "PT", "pt-BR", 3),
            new Info("简体中文", "中文", "zh-CN", 4),
            new Info("Русский", "RU", "ru-RU", 5),
            new Info("日本語", "日本", "ja-JP", 6),
            new Info("한국어", "한국", "ko-KR", 7),
            new Info("Polski", "PL", "pl-PL", 8),
        };

        private static readonly Dictionary<string, string> Table = new Dictionary<string, string>(StringComparer.Ordinal);

        private static bool _loaded;
        private static GameLanguage _language;

        /// <summary>Se lanza al cambiar de idioma.</summary>
        public static event Action Changed;

        public static GameLanguage Language
        {
            get
            {
                Load();
                return _language;
            }
            set
            {
                Load();
                if (_language == value)
                {
                    return;
                }

                _language = value;
                FillTable();
                PlayerPrefs.SetInt(PrefsKey, (int)value);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static bool Spanish => Language == GameLanguage.Spanish;

        /// <summary>Formato de números del idioma actual (1.234,5 en español; 1,234.5 en inglés).</summary>
        public static CultureInfo Culture => Languages[(int)Language].Culture;

        /// <summary>El texto del idioma actual.</summary>
        public static string T(string spanish, string english) =>
            Language == GameLanguage.Spanish ? spanish : Translate(english);

        /// <summary>Como <see cref="T"/>, para textos con datos dentro (<c>$"…"</c>). En la tabla, cada dato es {0}, {1}… por su orden en inglés.</summary>
        public static string F(FormattableString spanish, FormattableString english)
        {
            if (Language == GameLanguage.Spanish)
            {
                return spanish.ToString();
            }

            return string.Format(Translate(english.Format), english.GetArguments());
        }

        /// <summary>En minúsculas, salvo en alemán, que escribe los nombres con mayúscula.</summary>
        public static string Lower(string text) => Language == GameLanguage.German ? text : text.ToLower(Culture);

        /// <summary>Pasa al idioma siguiente (o al anterior, con -1), dando la vuelta.</summary>
        public static void Toggle(int step = 1) => Language = Neighbour(step);

        /// <summary>Nombre del idioma actual, en ese idioma.</summary>
        public static string LanguageName => Languages[(int)Language].Name;

        /// <summary>Nombre del idioma al que pasa <see cref="Toggle"/>.</summary>
        public static string NextLanguageName => Languages[(int)Neighbour(1)].Name;

        /// <summary>Siglas del idioma actual.</summary>
        public static string LanguageCode => Languages[(int)Language].Code;

        private static GameLanguage Neighbour(int step) =>
            (GameLanguage)(((int)Language + step + Languages.Length) % Languages.Length);

        private static string Translate(string english) =>
            english != null && Table.TryGetValue(english, out string text) ? text : english;

        private static void Load()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            int saved = PlayerPrefs.GetInt(PrefsKey, -1);
            _language = saved >= 0 && saved < Languages.Length ? (GameLanguage)saved : FromSystem();
            FillTable();
        }

        private static GameLanguage FromSystem()
        {
            switch (Application.systemLanguage)
            {
                case SystemLanguage.Spanish:
                case SystemLanguage.Basque:
                case SystemLanguage.Catalan:
                    return GameLanguage.Spanish;
                case SystemLanguage.French:
                    return GameLanguage.French;
                case SystemLanguage.German:
                    return GameLanguage.German;
                case SystemLanguage.Portuguese:
                    return GameLanguage.BrazilianPortuguese;
                case SystemLanguage.Chinese:
                case SystemLanguage.ChineseSimplified:
                    return GameLanguage.SimplifiedChinese;
                case SystemLanguage.Russian:
                    return GameLanguage.Russian;
                case SystemLanguage.Japanese:
                    return GameLanguage.Japanese;
                case SystemLanguage.Korean:
                    return GameLanguage.Korean;
                case SystemLanguage.Polish:
                    return GameLanguage.Polish;
                default:
                    return GameLanguage.English;
            }
        }

        /// <summary>Lee de la tabla la columna del idioma actual. Los espacios de los lados cuentan: no se recortan.</summary>
        private static void FillTable()
        {
            Table.Clear();
            int column = Languages[(int)_language].Column;
            if (column == 0)
            {
                return;
            }

            var asset = Resources.Load<TextAsset>(TablePath);
            if (asset == null)
            {
                Debug.LogWarning($"Loc: no está Resources/{TablePath}; se usa el inglés.");
                return;
            }

            foreach (string raw in asset.text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                string[] cells = line.Split('|');
                if (cells.Length > column && cells[column].Length > 0)
                {
                    Table[cells[0]] = cells[column];
                }
            }

            Resources.UnloadAsset(asset);
        }
    }
}
