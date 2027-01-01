using System.Collections.Generic;
using System.Linq;
using Random = Unity.Mathematics.Random;

namespace GranVia.Crowd
{
    /// <summary>Con qué frecuencia sale cada cosa al combinar las piezas (ver <see cref="CrowdRenderConfig"/>).</summary>
    public struct CrowdLookOdds
    {
        public float Hat;
        public float Beard;
        public float Glasses;
        public float Accessory;
    }

    /// <summary>Las piezas de un peatón (índices del <see cref="CrowdWardrobe"/>).</summary>
    public sealed class CrowdLookRecipe
    {
        /// <summary>Las que se dibujan en vivo.</summary>
        public int[] Living;

        /// <summary>Las del cuerpo caído: ojos en aspa y sin sombrero ni gafas, que se sueltan aparte.</summary>
        public int[] Fallen;

        /// <summary>Como <see cref="Fallen"/>, con sus ojos de siempre: quien flota en un agujero negro aún está vivo (<see cref="AgentLimp"/>).</summary>
        public int[] Limp;

        /// <summary>El sombrero, o -1.</summary>
        public int Hat = -1;

        /// <summary>Las gafas, o -1.</summary>
        public int Glasses = -1;

        /// <summary>La prenda de arriba, sin el hueco: «Traje», «Marinera»... Vacío si no lleva ninguna (algún cameo).</summary>
        public string Garment = string.Empty;

        /// <summary>De vestir (traje, abrigo, falda): usa los conjuntos de colores formales.</summary>
        public bool Formal;

        /// <summary>Solo los personajes especiales: sus colores fijos, en el orden de <see cref="CrowdLookZone"/>.</summary>
        public UnityEngine.Color32[] Colors;

        /// <summary>Un cameo (<see cref="CrowdCameo"/>): se dibuja con huesos, igual a cualquier distancia. Su nombre, o null.</summary>
        public string Cameo;

        /// <summary>Solo los personajes especiales: nada de la Muerte le alcanza (<see cref="AgentUntouchable"/>).</summary>
        public bool Untouchable;
    }

    /// <summary>
    /// Qué se combina con qué. Aquí se decide cómo es la gente: una pieza nueva de Blender solo tiene que añadirse a su
    /// lista (y, si abriga o es de verano, a <see cref="WinterWear"/> o <see cref="SummerWear"/>). Las que no existan en el
    /// ropero se ignoran, así que nunca rompe nada.
    /// </summary>
    public static class CrowdLookRecipes
    {
        private static readonly string[] Outfits =
        {
            "Traje", "Traje", "Abrigo", "Falda", "Vestido", "VestidoRayas", "Camisa", "Camiseta", "Camiseta", "Jersey", "Sudadera",
            "Cuadros", "Marinera", "Polo",
        };

        private static readonly string[] LongHair = { "Melena", "Melena", "Flequillo", "Coleta", "Mono", "Afro", "Corto" };
        private static readonly string[] AnyHair = { "Corto", "Corto", "Corto", "Tupe", "Calvo", "Corona", "Afro", "Cresta", "Melena", "Flequillo", "Coleta", "Mono" };
        private static readonly string[] HairUnderHat = { "Corto", "Corto", "Melena", "Flequillo", "Coleta" };
        private static readonly string[] FormalHats = { "Bombin", "Bombin", "Chistera", "Panama", "Boina" };
        private static readonly string[] CasualHats = { "Gorra", "Gorra", "Gorro", "Gorro", "Boina", "Panama" };
        private static readonly string[] DressHats = { "Pamela", "Pamela", "Boina", "Panama", "Gorro" };
        private static readonly string[] CoatHats = { "Bombin", "Bombin", "Chistera", "Boina", "Gorro", "Gorro" };

        // La poblada, dos veces: solo sale con el cuello despejado, y así no hay menos que antes en la calle.
        private static readonly string[] Beards = { "Bigote", "Manillar", "Perilla", "Poblada", "Poblada" };

        /// <summary>Las que no llegan al cuello: con <see cref="HighNeck"/>, las otras se hunden en la ropa.</summary>
        private static readonly string[] ShortBeards = { "Bigote", "Manillar" };

        /// <summary>Lo que sube hasta la barbilla.</summary>
        private static readonly HashSet<string> HighNeck = new HashSet<string>
        {
            "Extra_Bufanda", "Torso_Abrigo", "Torso_Traje", "Torso_Jersey",
        };

        /// <summary>
        /// Prendas de abrigo: nunca salen con una de <see cref="SummerWear"/>. Lo que no está en ninguna de las dos listas
        /// (traje, sudadera, gorra, botas...) es de entretiempo y va con todo.
        /// </summary>
        private static readonly HashSet<string> WinterWear = new HashSet<string>
        {
            "Torso_Abrigo", "Torso_Jersey", "Extra_Bufanda", "Sombrero_Gorro",
        };

        /// <summary>Prendas de verano: la manga corta, las bermudas y los sombreros de paja.</summary>
        private static readonly HashSet<string> SummerWear = new HashSet<string>
        {
            "Torso_Camisa", "Torso_Camiseta", "Torso_Polo", "Torso_Vestido", "Torso_VestidoRayas", "Piernas_Corto",
            "Sombrero_Panama", "Sombrero_Pamela",
        };

        /// <summary>Lo que abulta en el cuello o la espalda: con ello, la melena es la corta.</summary>
        private static readonly HashSet<string> BulkyNeck = new HashSet<string>
        {
            "Extra_Bufanda", "Extra_Mochila", "Torso_Sudadera", "Torso_Jersey",
        };

        /// <summary>
        /// De manga larga y sin nada en el cuello que la bufanda tape (capucha, cuello vuelto, corbata). El abrigo tampoco:
        /// sus solapas la atraviesan.
        /// </summary>
        private static readonly string[] ScarfOutfits = { "Falda", "Cuadros", "Marinera" };

        /// <summary>Lo que aumenta la bufanda en esas prendas, para que se vean tantas como cuando la llevaba el abrigo.</summary>
        private const float ScarfBoost = 4f / 3f;

        /// <summary>El señor del bombín de siempre: el único que hay con la variedad apagada.</summary>
        private static readonly string[] Classic =
        {
            "Cuerpo_Base", "Ojos_Susto", "Cejas_Preocupadas", "Nariz_Patata", "Boca_Susto", "Barba_Bigote", "Pelo_Corto",
            "Sombrero_Bombin", "Torso_Traje", "Piernas_Pantalon", "Zapatos_Zapato",
        };

        /// <summary>
        /// El personaje especial: el magnate del cardado rubio, la corbata larguísima y los morritos. Hay uno solo en toda la
        /// ciudad; ya no es intocable, la Muerte le alcanza como a cualquiera. Sus colores, en <see cref="CrowdLookPalette.Special"/>.
        /// </summary>
        public static readonly string[] Special =
        {
            "Cuerpo_Base", "Ojos_Tranquilos", "Cejas_Enfadadas", "Nariz_Patata", "Boca_Morro", "Pelo_Barrido", "Torso_Traje",
            "Piernas_Pantalon", "Zapatos_Zapato", "Extra_Corbata",
        };

        /// <summary>
        /// El segundo personaje especial, de broma: el político canoso de las orejas de soplillo, la raya al lado, las cejas
        /// pobladas, la papada y el traje oscuro con corbata azul. Hay uno solo; ya no es intocable, la Muerte le
        /// alcanza como a cualquiera. Sus colores, en <see cref="CrowdLookPalette.Politician"/>.
        /// </summary>
        public static readonly string[] Politician =
        {
            "Cuerpo_Base", "Ojos_Tranquilos", "Cejas_Pobladas", "Nariz_Patata", "Boca_Seria", "Pelo_Raya", "Orejas_Grandes",
            "Cara_Papada", "Torso_Traje", "Piernas_Pantalon", "Zapatos_Zapato",
        };

        /// <summary>
        /// El tercer personaje especial, de broma: el líder del corte rapado por los lados con el bloque de pelo arriba,
        /// mofletes y papada, sonrisa satisfecha y chaqueta Mao abotonada hasta el cuello. Uno solo y, como el político, ya
        /// no es intocable. Sus colores, en <see cref="CrowdLookPalette.Leader"/>.
        /// </summary>
        public static readonly string[] Leader =
        {
            "Cuerpo_Base", "Ojos_Tranquilos", "Cejas_Rectas", "Nariz_Chata", "Boca_Sonrisa", "Pelo_Rapado", "Cara_Papada",
            "Torso_Mao", "Piernas_Pantalon", "Zapatos_Zapato",
        };

        /// <summary>
        /// Las siluetas de los personajes especiales, en orden (el magnate primero). Falta el que necesite alguna pieza que
        /// el ropero no tenga (FBX sin rehacer).
        /// </summary>
        public static List<CrowdLookRecipe> CreateSpecials(CrowdWardrobe wardrobe)
        {
            var specials = new List<CrowdLookRecipe>();
            AddSpecial(specials, wardrobe, Special, CrowdLookPalette.Special, false);
            AddSpecial(specials, wardrobe, Politician, CrowdLookPalette.Politician, false);
            AddSpecial(specials, wardrobe, Leader, CrowdLookPalette.Leader, false);

            // Los cameos, siempre al final: van con otro material (CrowdLookSet.FirstCameo).
            for (int i = 0; i < CrowdCameo.All.Length && wardrobe.BoneMaterial != null; i++)
            {
                CrowdCameo cameo = CrowdCameo.All[i];
                if (AddSpecial(specials, wardrobe, cameo.Pieces.Split(' '), CrowdLookPalette.Hex(cameo.Colors.Split(' ')), false))
                {
                    specials[specials.Count - 1].Cameo = cameo.Name;
                }
            }

            return specials;
        }

        private static bool AddSpecial(List<CrowdLookRecipe> specials, CrowdWardrobe wardrobe, string[] pieces,
            UnityEngine.Color32[] colors, bool untouchable)
        {
            if (!pieces.All(name => wardrobe.FindPiece(name) >= 0))
            {
                return false;
            }

            CrowdLookRecipe recipe = Finish(wardrobe, new List<string>(pieces), true);
            recipe.Colors = colors;
            recipe.Untouchable = untouchable;
            specials.Add(recipe);
            return true;
        }

        /// <summary>
        /// <paramref name="count"/> siluetas distintas, primero las de vestir. La misma semilla da siempre la misma gente.
        /// Si el ropero no da para tantas, salen menos.
        /// </summary>
        public static List<CrowdLookRecipe> Create(CrowdWardrobe wardrobe, int count, uint seed, in CrowdLookOdds odds)
        {
            var random = new Random(Unity.Mathematics.math.hash(new Unity.Mathematics.uint2(seed, 0x9E3779B9u)) | 1u);
            var known = new HashSet<string>();
            var recipes = new List<CrowdLookRecipe>();
            for (int attempt = 0; recipes.Count < count && attempt < count * 20; attempt++)
            {
                // Las prendas por turno y no al azar: con pocas siluetas también se ven todas.
                CrowdLookRecipe recipe = Compose(wardrobe, Outfits[recipes.Count % Outfits.Length], odds, ref random);
                if (known.Add(string.Join(",", recipe.Living)))
                {
                    recipes.Add(recipe);
                }
            }

            return recipes.OrderBy(recipe => recipe.Formal ? 0 : 1).ToList();
        }

        public static CrowdLookRecipe CreateClassic(CrowdWardrobe wardrobe) => Finish(wardrobe, new List<string>(Classic), true);

        private static CrowdLookRecipe Compose(CrowdWardrobe wardrobe, string outfit, in CrowdLookOdds odds, ref Random random)
        {
            bool dress = outfit == "Falda" || outfit == "Vestido" || outfit == "VestidoRayas";
            bool formal = outfit == "Traje" || outfit == "Abrigo" || outfit == "Falda";
            var names = new List<string> { "Cuerpo_Base", "Torso_" + outfit };

            // Lo primero, el complemento: con bufanda, las demás prendas se eligen a juego. La mochila no pega con el traje.
            bool scarf = ScarfOutfits.Contains(outfit);
            if (random.NextFloat() < odds.Accessory * (scarf ? ScarfBoost : 1f))
            {
                if (scarf)
                {
                    names.Add("Extra_Bufanda");
                }
                else if (!formal)
                {
                    names.Add("Extra_Mochila");
                }
            }

            // Piernas y calzado, según lo de arriba.
            string legs = dress ? "Medias"
                : outfit == "Traje" ? "Pantalon"
                : outfit == "Abrigo" ? Pick(ref random, "Pantalon", "Pantalon", "Medias")
                : outfit == "Camiseta" ? Pick(ref random, "Corto", "Pitillo", "Pantalon")
                : outfit == "Sudadera" ? Pick(ref random, "Pitillo", "Pitillo", "Corto")
                : outfit == "Marinera" ? Pick(ref random, Matching(names, "Piernas_", "Pitillo", "Pantalon", "Corto"))
                : outfit == "Polo" ? Pick(ref random, "Pantalon", "Pantalon", "Pitillo", "Corto")
                : Pick(ref random, "Pantalon", "Pitillo");
            names.Add("Piernas_" + legs);
            names.Add("Zapatos_" + (outfit == "Traje" ? "Zapato"
                : formal || dress ? Pick(ref random, "Zapato", "Zapato", "Bota")
                : Pick(ref random, "Deportiva", "Deportiva", "Zapato", "Bota")));

            // Pelo y sombrero.
            bool longHair = dress || legs == "Medias" || random.NextFloat() < 0.35f;
            string hair;
            if (random.NextFloat() < odds.Hat)
            {
                hair = longHair ? Pick(ref random, LongHair.Where(HairUnderHat.Contains).ToArray()) : Pick(ref random, HairUnderHat);
                names.Add("Sombrero_" + Pick(ref random, Matching(names, "Sombrero_",
                    dress ? DressHats : outfit == "Abrigo" ? CoatHats : formal ? FormalHats : CasualHats)));
            }
            else
            {
                hair = Pick(ref random, longHair ? LongHair : AnyHair);
            }

            // «Corona» es el corto sin coronilla; «Calvo», nada; afro y cresta van solos.
            if (hair != "Calvo")
            {
                // Con algo en el cuello o la espalda, la melena acaba encima: larga, se atravesaban.
                bool shortened = hair == "Melena" && names.Any(BulkyNeck.Contains) && wardrobe.FindPiece("Pelo_MelenaCorta") >= 0;
                names.Add("Pelo_" + (hair == "Corona" ? "Corto" : shortened ? "MelenaCorta" : hair));
            }

            if (hair != "Calvo" && hair != "Corona" && hair != "Afro" && hair != "Cresta")
            {
                names.Add("Coronilla_Pelo");
            }

            // Cara.
            bool lashes = longHair && random.NextFloat() < 0.75f;
            names.Add("Ojos_" + (lashes ? "Pestanas" : Pick(ref random, "Susto", "Susto", "Tranquilos")));
            names.Add("Cejas_" + Pick(ref random, "Preocupadas", "Rectas", "Enfadadas"));
            names.Add("Nariz_" + Pick(ref random, "Patata", "Larga", "Chata"));
            names.Add("Boca_" + Pick(ref random, "Susto", "Sonrisa", "Seria"));
            if (!longHair && random.NextFloat() < odds.Beard)
            {
                names.Add("Barba_" + Pick(ref random, names.Any(HighNeck.Contains) ? ShortBeards : Beards));
            }

            if (random.NextFloat() < odds.Glasses)
            {
                names.Add("Gafas_" + Pick(ref random, "Redondas", "Sol"));
            }

            return Finish(wardrobe, names, formal);
        }

        private static CrowdLookRecipe Finish(CrowdWardrobe wardrobe, List<string> names, bool formal)
        {
            string hat = names.Find(name => name.StartsWith("Sombrero_"));
            string glasses = names.Find(name => name.StartsWith("Gafas_"));
            return new CrowdLookRecipe
            {
                Garment = (names.Find(name => name.StartsWith("Torso_")) ?? "Torso_").Substring("Torso_".Length),
                Formal = formal,
                Hat = hat != null ? wardrobe.FindPiece(hat) : -1,
                Glasses = glasses != null ? wardrobe.FindPiece(glasses) : -1,
                // Bajo el sombrero la coronilla no se ve (y asomaría por los bajos).
                Living = Indices(wardrobe, names.Where(name => hat == null || name != "Coronilla_Pelo")),
                Fallen = Indices(wardrobe, names.Where(name => name != hat && name != glasses).Select(name => name.StartsWith("Ojos_") ? "Ojos_Muertos" : name)),
                Limp = Indices(wardrobe, names.Where(name => name != hat && name != glasses)),
            };
        }

        private static int[] Indices(CrowdWardrobe wardrobe, IEnumerable<string> names) =>
            names.Select(wardrobe.FindPiece).Where(piece => piece >= 0).Distinct().OrderBy(piece => piece).ToArray();

        /// <summary>Las opciones que no chocan con lo que ya lleva puesto: ni verano con abrigo ni al revés.</summary>
        private static string[] Matching(List<string> worn, string slot, params string[] options)
        {
            bool winter = worn.Any(WinterWear.Contains);
            bool summer = worn.Any(SummerWear.Contains);
            return options.Where(option => !(winter && SummerWear.Contains(slot + option)) && !(summer && WinterWear.Contains(slot + option))).ToArray();
        }

        private static string Pick(ref Random random, params string[] options) => options[random.NextInt(options.Length)];
    }
}
