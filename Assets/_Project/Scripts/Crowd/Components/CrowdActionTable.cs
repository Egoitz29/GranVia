namespace GranVia.Crowd
{
    /// <summary>
    /// Las acciones de la gente, en el orden de sus animaciones. NO EDITAR A MANO: lo escribe
    /// Tools/Blender/Acciones/para_el_juego.py. Su número sigue al de los gestos (<see cref="CrowdGesture"/>).
    /// </summary>
    public enum CrowdAction : byte
    {
        None = 0,
        PhoneWalk = 6,
        CallWalk = 7,
        CoffeeHold = 8,
        CoffeeRaise = 9,
        CoffeeSip = 10,
        CoffeeLower = 11,
        IceCreamHold = 12,
        IceCreamRaise = 13,
        IceCreamLick = 14,
        IceCreamLower = 15,
        Shopping = 16,
        Jog = 17,
        Selfie = 18,
        Photo = 19,
        Wave = 20,
        Point = 21,
        CrossArms = 22,
        CheckWatch = 23,
        TieLaces = 24,
        Map = 25,
        Stretch = 26,
        Clap = 27,
        Dance = 28,
        Guitar = 29,
        Juggle = 30,
        Statue = 31,
        Preach = 32,
        HandsOnHead = 33,
        Film = 34,
        Beg = 35,
        PointAtDeath = 36,
        CurlUp = 37,
        Newspaper = 38,
        Doze = 39,
    }

    public static class CrowdActionTable
    {
        public const int First = 6;
        public const int Count = 34;

        /// <summary>Las primeras son andando; desde aquí, de pie.</summary>
        public const int FirstStanding = 18;

        /// <summary>Y desde aquí, sentado.</summary>
        public const int FirstSeated = 38;

        /// <summary>Metros por zancada al correr, a escala 1.</summary>
        public const float JogCycleDistance = 1.859f;

        /// <summary>Segundos que dura cada una (las de andar van con el paso).</summary>
        public static readonly float[] Durations =
        {
            1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f, 5.0f, 5.0f, 3.2f, 4.0f, 8.0f, 3.6f, 5.0f, 8.0f, 4.0f, 2.8f, 3.6f, 3.2f, 2.4f, 9.0f, 4.0f, 4.0f, 6.0f, 5.0f, 4.0f, 5.0f, 9.0f, 10.0f
        };
    }
}
