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

        [Header("Materiales")]
        public Material ground;
        public Material facade;
        public Material sky;

        [Header("Arbolado")]
        public GameObject[] trees;
        public GameObject planter;

        [Tooltip("Árboles y jardineras low poly en vez de los detallados. Se lee al arrancar.")]
        public bool lowPolyTrees = true;
        public GameObject[] treesToon;
        public GameObject planterToon;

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
        public Material softParticle;

        [Header("Monumentos")]
        public GameObject fountain;
        public GameObject horseMonument;

        /// <summary>Los árboles del estilo que esté puesto.</summary>
        public GameObject[] Trees => lowPolyTrees && treesToon != null && treesToon.Length > 0 ? treesToon : trees;

        /// <summary>La jardinera del estilo que esté puesto.</summary>
        public GameObject Planter => lowPolyTrees && planterToon != null ? planterToon : planter;
    }
}
