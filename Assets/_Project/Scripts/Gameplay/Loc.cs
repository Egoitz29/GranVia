using System;
using System.Globalization;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Idiomas del juego.</summary>
    public enum GameLanguage
    {
        Spanish = 0,
        English = 1,
    }

    /// <summary>
    /// Idioma del juego (español o inglés). Los textos van en el propio código, los dos juntos:
    /// <c>Loc.T("Almas", "Souls")</c>. Se guarda en PlayerPrefs; la primera vez se toma el del sistema
    /// (español si el sistema está en español, inglés en cualquier otro caso).
    /// </summary>
    public static class Loc
    {
        private const string PrefsKey = "GranVia.Idioma";

        private static readonly CultureInfo SpanishCulture = CultureInfo.GetCultureInfo("es-ES");
        private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");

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
                PlayerPrefs.SetInt(PrefsKey, (int)value);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static bool English => Language == GameLanguage.English;

        /// <summary>Formato de números del idioma actual (1.234,5 en español; 1,234.5 en inglés).</summary>
        public static CultureInfo Culture => English ? EnglishCulture : SpanishCulture;

        /// <summary>El texto del idioma actual.</summary>
        public static string T(string spanish, string english) => English ? english : spanish;

        /// <summary>Pasa al otro idioma.</summary>
        public static void Toggle() => Language = English ? GameLanguage.Spanish : GameLanguage.English;

        /// <summary>Nombre del idioma actual, en ese idioma.</summary>
        public static string LanguageName => English ? "English" : "Español";

        private static void Load()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            if (PlayerPrefs.HasKey(PrefsKey))
            {
                _language = PlayerPrefs.GetInt(PrefsKey) == (int)GameLanguage.English ? GameLanguage.English : GameLanguage.Spanish;
            }
            else
            {
                _language = Application.systemLanguage == SystemLanguage.Spanish || Application.systemLanguage == SystemLanguage.Basque
                            || Application.systemLanguage == SystemLanguage.Catalan
                    ? GameLanguage.Spanish
                    : GameLanguage.English;
            }
        }
    }
}
