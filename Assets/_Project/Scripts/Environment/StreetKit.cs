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

        [Tooltip("Suelo y edificios low poly en vez de los detallados. Se lee al arrancar.")]
        public bool lowPolyStreet = true;
        public Material groundToon;
        public Material facadeToon;

        [Tooltip("Cielo low poly en vez del detallado. Se lee al arrancar.")]
        public bool lowPolySky = true;
        public Material skyToon;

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

        [Tooltip("Mobiliario y monumentos low poly en vez de los detallados. Se lee al arrancar.")]
        public bool lowPolyProps = true;

        [Tooltip("Las piezas low poly: cada una se llama como la detallada, acabada en \"Toon\".")]
        public GameObject[] propsToon;

        [Header("Vida")]
        public Material bird;
        public Material leafParticle;
        public Material softParticle;

        [Header("Monumentos")]
        public GameObject fountain;
        public GameObject horseMonument;

        /// <summary>El suelo del estilo que esté puesto.</summary>
        public Material Ground => lowPolyStreet && groundToon != null ? groundToon : ground;

        /// <summary>¿Se levantan los edificios en low poly?</summary>
        public bool LowPolyBuildings => lowPolyStreet && facadeToon != null;

        /// <summary>La fachada del estilo que esté puesto.</summary>
        public Material Facade => LowPolyBuildings ? facadeToon : facade;

        /// <summary>El cielo del estilo que esté puesto.</summary>
        public Material Sky => lowPolySky && skyToon != null ? skyToon : sky;

        /// <summary>Los árboles del estilo que esté puesto.</summary>
        public GameObject[] Trees => lowPolyTrees && treesToon != null && treesToon.Length > 0 ? treesToon : trees;

        /// <summary>La jardinera del estilo que esté puesto.</summary>
        public GameObject Planter => lowPolyTrees && planterToon != null ? planterToon : planter;

        /// <summary>La misma pieza en el estilo que esté puesto; si no hay versión low poly, la detallada.</summary>
        public GameObject Styled(GameObject prop)
        {
            if (!lowPolyProps || prop == null || propsToon == null)
            {
                return prop;
            }

            string toon = prop.name + "Toon";
            foreach (GameObject candidate in propsToon)
            {
                if (candidate != null && candidate.name == toon)
                {
                    return candidate;
                }
            }

            return prop;
        }
    }
}
