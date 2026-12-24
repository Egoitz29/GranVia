using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Medidas fijas de los Campos Elíseos que comparten el trazado, los edificios, el mobiliario y el suelo
    /// (StreetGround.shader las recibe en _ThemeParams; si cambia una medida de árboles o jardín, cambia allí también).
    /// La avenida va de oeste (-X, jardines y Torre Eiffel) a este (+X, el Arco del Triunfo, donde se pone el sol).
    /// </summary>
    public static class ParisPlan
    {
        /// <summary>Medio ancho de la calzada de adoquines (no hay paseo central: los árboles van en las aceras).</summary>
        public const float RoadHalfWidth = 17f;

        /// <summary>Las dos hileras de árboles de cada acera (distancia al eje).</summary>
        public const float InnerTrees = 21f;
        public const float OuterTrees = 29.5f;

        /// <summary>Un árbol cada tantos metros, en x = Pitch·k + Pitch/2 (el alcorque del suelo va en el mismo sitio).</summary>
        public const float TreePitch = 8f;

        /// <summary>Metros de jardín, sin edificios, desde el principio del trazado (-X).</summary>
        public const float GardenLength = 150f;

        /// <summary>Pasos de cebra sobre los adoquines.</summary>
        public static readonly float[] Crossings = { -215f, -79f, 153f, 330f };

        /// <summary>Dónde acaban los jardines y empiezan las casas.</summary>
        public static float GardenEnd(Rect street) => street.xMin + GardenLength;

        /// <summary>Centro del Arco del Triunfo: pasado el final transitable de +X, en la plaza de la Estrella.</summary>
        public static float ArcX(Rect street) => street.xMax + StreetLayout.EndLength + 15f;

        /// <summary>Centro de la Torre Eiffel, al fondo de los jardines de -X.</summary>
        public static float EiffelX(Rect street) => street.xMin - StreetLayout.EndLength - 82f;

        /// <summary>Medio lado de la base de la torre (sus cuatro patas).</summary>
        public const float EiffelHalfBase = 46f;

        /// <summary>Metros de suelo de más tras cada punta: el césped hasta la torre y la plaza del arco.</summary>
        public const float WestGround = 230f;
        public const float EastGround = 70f;

        /// <summary>Metros de suelo de más a cada lado: el césped hasta las casas que rodean los jardines.</summary>
        public const float SideGround = 20f;

        /// <summary>Del eje a las fachadas que cierran los jardines por los lados, detrás de los bosquetes.</summary>
        public const float ParkHalfWidth = 122f;

        /// <summary>Dónde se acaba el suelo por el oeste, detrás de la torre.</summary>
        public static float WestEnd(Rect street) => street.xMin - 60f - WestGround;

        public static bool InGarden(Rect street, float x) => x < GardenEnd(street);
    }

    /// <summary>
    /// Medidas fijas de Times Square: plaza peatonal en el centro, una calzada a cada lado y aceras anchas, sin
    /// calles transversales. Al fondo (+X) la torre estrecha de las pantallas con la bola; al principio (-X), la
    /// escalinata roja.
    /// </summary>
    public static class TimesPlan
    {
        /// <summary>Medio ancho de la plaza peatonal del centro.</summary>
        public const float PlazaHalfWidth = 16f;

        /// <summary>Del eje al bordillo de las aceras.</summary>
        public const float RoadHalfWidth = 30f;

        /// <summary>Pasos de cebra.</summary>
        public static readonly float[] Crossings = { -252f, -92f, 68f, 228f };

        /// <summary>Metros de suelo de más tras cada punta (la escalinata roja y la torre de la bola).</summary>
        public const float ExtraGround = 60f;
    }
}
