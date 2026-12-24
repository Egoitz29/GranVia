using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Todo lo que viste la calle: materiales y piezas de mobiliario. Lo rellena el menú
    /// "Gran Vía/Preparar el arte de la calle" y se carga de Resources al arrancar.
    /// </summary>
    public sealed class StreetKit : ScriptableObject
    {
        public const string ResourcePath = "StreetKit";

        /// <summary>El de los Campos Elíseos: los mismos materiales, árboles y monumentos, con su propio mobiliario.</summary>
        public const string ParisResourcePath = "StreetKitParis";

        /// <summary>El kit de cada mapa; si el suyo no está preparado, el de la Gran Vía.</summary>
        public static StreetKit Load(StreetTheme theme)
        {
            StreetKit own = theme == StreetTheme.CamposEliseos ? Resources.Load<StreetKit>(ParisResourcePath) : null;
            return own != null ? own : Resources.Load<StreetKit>(ResourcePath);
        }

        [Header("Materiales")]
        public Material ground;
        public Material facade;
        public Material sky;

        [Header("Arbolado")]
        public GameObject[] trees;
        public GameObject planter;

        [Header("Mobiliario")]
        public GameObject streetLamp;
        public GameObject bench;
        public GameObject bollard;
        public GameObject litterBin;
        public GameObject utilityBox;
        public GameObject kiosk;
        public GameObject busStop;
        public GameObject metroEntrance;
        public GameObject coffeeCart;
        public GameObject terraceSet;
        public GameObject parasol;

        [Header("Vida")]
        public Material bird;
        public Material leafParticle;

        [Header("Monumentos")]
        public GameObject fountain;
        public GameObject horseMonument;
    }
}
