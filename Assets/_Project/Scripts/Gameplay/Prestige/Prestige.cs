using GranVia.Crowd;
using GranVia.Gameplay.Upgrades;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Las habilidades de prestigio, las de cada arma del árbol (ver Docs/ArmasDePrestigio.md).</summary>
    public enum PrestigeSkill
    {
        None,
        Visit, // Cuchillo.
        Sentence, // Pistola.
        Choir, // Metralleta.
        NoBrakes, // Motosierra.
        FullMoon, // Guadaña.
        Trumpet, // Lanzagranadas.
        Risen, // Báculo.
        Amen, // Minigun.
        Daggers, // Cuchillo, la segunda.
        Pattern, // Cuchillo, la tercera.
        Wander, // Pistola, la segunda.
        Downpour, // Pistola, la tercera.
        Rumor, // Metralleta, la segunda.
        Powder, // Metralleta, la tercera.
        Canal, // Motosierra, la segunda.
        Splinter, // Motosierra, la tercera.
        Traca, // Lanzagranadas, la segunda.
        Tag, // Lanzagranadas, la tercera.
        Abyss, // Báculo, la segunda.
        Strings, // Báculo, la tercera.
        Rosary, // Minigun, la segunda.
        Saints, // Minigun, la tercera.
    }

    /// <summary>
    /// La habilidad de prestigio que se lleva puesta y sus números. En prueba: solo la pone el laboratorio (panel F1 o tecla F2);
    /// en la partida es siempre <see cref="PrestigeSkill.None"/> y las armas van como siempre.
    /// Lo que pasa cada fotograma lo lleva <see cref="PrestigeRunner"/>.
    /// </summary>
    internal static class Prestige
    {
        /// <summary>En el orden en que se enseñan: las de la misma arma, seguidas.</summary>
        public static readonly PrestigeSkill[] Order =
        {
            PrestigeSkill.None, PrestigeSkill.Visit, PrestigeSkill.Daggers, PrestigeSkill.Pattern, PrestigeSkill.Sentence, PrestigeSkill.Wander,
            PrestigeSkill.Downpour, PrestigeSkill.Choir, PrestigeSkill.Rumor, PrestigeSkill.Powder,
            PrestigeSkill.NoBrakes, PrestigeSkill.Canal, PrestigeSkill.Splinter, PrestigeSkill.FullMoon,
            PrestigeSkill.Trumpet, PrestigeSkill.Traca, PrestigeSkill.Tag, PrestigeSkill.Risen, PrestigeSkill.Abyss, PrestigeSkill.Strings,
            PrestigeSkill.Amen, PrestigeSkill.Rosary, PrestigeSkill.Saints,
        };

        public static PrestigeSkill Next(PrestigeSkill skill) => Order[(System.Array.IndexOf(Order, skill) + 1) % Order.Length];

        /// <summary>La siguiente de la misma arma; si solo tiene una, ella misma.</summary>
        public static PrestigeSkill Sibling(PrestigeSkill skill)
        {
            PrestigeSkill other = Next(skill);
            while (WeaponOf(other).weapon != WeaponOf(skill).weapon)
            {
                other = Next(other);
            }

            return other;
        }

        /// <summary>Los números de cada una, para ajustarlos en marcha desde el panel.</summary>
        internal sealed class Tuning
        {
            // La visita.
            public float VisitReach = 12f;
            public float VisitSlow = 4f; // Saltos por segundo al empezar la cadena...
            public float VisitFast = 10f; // ...y con ella lanzada.
            public float VisitEvery = 10f; // Cada cuántas visitas, un tajo en redondo.
            public float VisitCircle = 3.5f;

            // Siete puñales.
            public float DaggerCount = 7f;
            public float DaggerSpread = 50f; // Grados de punta a punta del abanico.
            public float DaggerRange = 14f;
            public float DaggerPierce = 2f; // A cuántos atraviesa cada uno a la ida, y otros tantos a la vuelta.
            public float DaggerVolleys = 3f; // Tandas seguidas antes de que vuelvan solos.

            // Cortados por el mismo patrón.
            public float PatternRadius = 25f;
            public float PatternMax = 20f;

            // Sentencia.
            public float SentenceTime = 4f;
            public float SentenceMarks = 30f;
            public float SentenceKills = 15f;
            public float SentenceBurst = 4.5f; // Metros: el reventón de la última, con todas las marcas.

            // Alma en pena.
            public float WanderSpeed = 26f;
            public float WanderLife = 3f; // La mecha, en segundos.
            public float WanderRate = 18f; // Muertos por segundo como mucho.
            public float WanderRange = 15f;
            public float WanderBurst = 4.5f;

            // Chaparrón.
            public float RainTime = 3f;
            public float RainRadius = 3.2f;
            public float RainRate = 9f; // Muertos por segundo de cada nube.
            public float RainClouds = 3f;

            // El coro.
            public float ChoirEvery = 25f;
            public float ChoirMax = 6f;
            public float ChoirRate = 3f; // Disparos por segundo de cada una.
            public float ChoirPatience = 10f;
            public float ChoirGlory = 150f; // Muertos con el coro completo hasta el Aleluya.
            public float ChoirGloryTime = 3f;

            // De boca en boca.
            public float RumorMax = 4f; // Saltos de cada bala, con la ráfaga lanzada.
            public float RumorGrow = 1f; // Segundos de ráfaga por cada salto más.
            public float RumorReach = 5f;

            // Reguero de pólvora.
            public float PowderMax = 10f; // Cargas de un reguero.
            public float PowderBullets = 5f; // Balas por carga.
            public float PowderBlast = 2.8f;

            // Sin frenos.
            public float RideSpeed = 9f;
            public float RideMax = 14f;
            public float RidePerKill = 0.12f;
            public float RideSkid = 5f; // Alcance del tajo del derrape, a toda velocidad.

            // Abrir en canal.
            public float CanalTime = 1f; // Segundos en cargarla entera.
            public float CanalLength = 26f;
            public float CanalWidth = 2.4f;

            // De tal palo, tal astilla.
            public float SplinterCount = 5f; // Astillas de cada cortado...
            public float SplinterChildren = 3f; // ...y de cada uno que mata una astilla.
            public float SplinterChain = 3f; // Cuántas veces pasa de uno a otro.
            public float SplinterRange = 9f;

            // Luna llena.
            public float MoonReach = 12f;
            public float MoonKills = 75f; // Muertos hasta el máximo.
            public float MoonWait = 3f;
            public float MoonShrink = 5f; // Segundos en encoger del todo.

            // La séptima trompeta.
            public float TrumpetEvery = 4f;
            public float TrumpetRadius = 12f;
            public float TrumpetTime = 1.5f;

            // Traca.
            public float TracaHops = 6f; // Explosiones, contando la última.
            public float TracaHop = 5.5f; // Metros de cada bote.
            public float TracaBlast = 0.7f; // Lo que abarca cada una, respecto a una granada normal.
            public float TracaFinale = 1.3f;

            // Tú la llevas.
            public float TagFuse = 2.2f;
            public float TagEvery = 0.24f; // Cada cuánto se la pasa a otro.
            public float TagMax = 8f; // A cuántos llega cada granada.
            public float TagReach = 4.5f;
            public float TagBlast = 0.72f;

            // Los que vuelven.
            public float RisenKills = 3f;
            public float RisenMax = 40f;
            public float RisenSpeed = 6.5f;
            public float RisenGiant = 10f; // Uno de cada tantos se levanta gigante.

            // Tierra, trágame.
            public float AbyssRadius = 4.2f;
            public float AbyssPull = 4f; // Metros de más desde donde atrae.
            public float AbyssTime = 2.4f;
            public float AbyssRate = 9f; // A cuántos se llevan las manos por segundo.
            public float AbyssGiant = 25f; // A cuántos se lleva la mano grande.
            public float AbyssMax = 2f; // Pozos a la vez.

            // Mover los hilos.
            public float StringsMax = 7f;
            public float StringsTime = 3.5f;
            public float StringsRadius = 2.5f; // Del corro que hacen.
            public float StringsSpin = 300f; // Grados por segundo.
            public float StringsBlast = 2.2f;

            // Amén.
            public float AmenWarm = 3f;
            public float AmenWidth = 1f;
            public float AmenMax = 2.4f; // El ancho al que llega si no se suelta...
            public float AmenGrow = 3f; // ...en estos segundos.
            public float AmenEnd = 2.6f; // Lo que abarca cada explosión del final.

            // El rosario.
            public float RosaryMax = 50f;
            public float RosaryBullets = 3f; // Balas por cuenta.
            public float RosaryKills = 2f; // A cuántos mata cada una.

            // Santos de plomo.
            public float SaintBullets = 3f; // Una estatua cada tantas balas.
            public float SaintTopple = 2f; // A cuántos tira cada una.
            public float SaintChain = 3f; // Pasos del dominó.
        }

        public static PrestigeSkill Current { get; private set; }

        public static Tuning Values { get; private set; } = new Tuning();

        public static bool Has(PrestigeSkill skill) => Current == skill;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Forget()
        {
            Current = PrestigeSkill.None;
            Values = new Tuning();
        }

        public static void Choose(PrestigeSkill skill)
        {
            Current = skill;
            PrestigeRunner.Instance?.Drop();
        }

        public static void ResetValues() => Values = new Tuning();

        /// <summary>El arma de cada una y la mejora del árbol que la da.</summary>
        public static (WeaponId weapon, UpgradeStat stat) WeaponOf(PrestigeSkill skill) => skill switch
        {
            PrestigeSkill.Visit or PrestigeSkill.Daggers or PrestigeSkill.Pattern => (WeaponId.Knife, UpgradeStat.Knife),
            PrestigeSkill.Sentence or PrestigeSkill.Wander or PrestigeSkill.Downpour => (WeaponId.Pistol, UpgradeStat.Pistol),
            PrestigeSkill.Choir or PrestigeSkill.Rumor or PrestigeSkill.Powder => (WeaponId.Smg, UpgradeStat.Smg),
            PrestigeSkill.NoBrakes or PrestigeSkill.Canal or PrestigeSkill.Splinter => (WeaponId.Chainsaw, UpgradeStat.Chainsaw),
            PrestigeSkill.FullMoon => (WeaponId.Scythe, UpgradeStat.ScytheRadius),
            PrestigeSkill.Trumpet or PrestigeSkill.Traca or PrestigeSkill.Tag => (WeaponId.Launcher, UpgradeStat.Launcher),
            PrestigeSkill.Risen or PrestigeSkill.Abyss or PrestigeSkill.Strings => (WeaponId.Lab, UpgradeStat.PlagueStaff),
            PrestigeSkill.Amen or PrestigeSkill.Rosary or PrestigeSkill.Saints => (WeaponId.Minigun, UpgradeStat.Minigun),
            _ => (WeaponId.None, default),
        };

        public static string Name(PrestigeSkill skill) => skill switch
        {
            PrestigeSkill.Visit => "La visita",
            PrestigeSkill.Daggers => "Siete puñales",
            PrestigeSkill.Pattern => "El mismo patrón",
            PrestigeSkill.Sentence => "Sentencia",
            PrestigeSkill.Wander => "Alma en pena",
            PrestigeSkill.Downpour => "Chaparrón",
            PrestigeSkill.Choir => "El coro",
            PrestigeSkill.Rumor => "De boca en boca",
            PrestigeSkill.Powder => "Reguero de pólvora",
            PrestigeSkill.NoBrakes => "Sin frenos",
            PrestigeSkill.Canal => "Abrir en canal",
            PrestigeSkill.Splinter => "De tal palo",
            PrestigeSkill.FullMoon => "Luna llena",
            PrestigeSkill.Trumpet => "La séptima trompeta",
            PrestigeSkill.Traca => "Traca",
            PrestigeSkill.Tag => "Tú la llevas",
            PrestigeSkill.Risen => "Los que vuelven",
            PrestigeSkill.Abyss => "Tierra, trágame",
            PrestigeSkill.Strings => "Mover los hilos",
            PrestigeSkill.Amen => "Amén",
            PrestigeSkill.Rosary => "El rosario",
            PrestigeSkill.Saints => "Santos de plomo",
            _ => "Ninguna",
        };

        public static string WeaponName(PrestigeSkill skill) => skill switch
        {
            PrestigeSkill.Visit or PrestigeSkill.Daggers or PrestigeSkill.Pattern => "Cuchillo",
            PrestigeSkill.Sentence or PrestigeSkill.Wander or PrestigeSkill.Downpour => "Pistola",
            PrestigeSkill.Choir or PrestigeSkill.Rumor or PrestigeSkill.Powder => "Metralleta",
            PrestigeSkill.NoBrakes or PrestigeSkill.Canal or PrestigeSkill.Splinter => "Motosierra",
            PrestigeSkill.FullMoon => "Guadaña",
            PrestigeSkill.Trumpet or PrestigeSkill.Traca or PrestigeSkill.Tag => "Lanzagranadas",
            PrestigeSkill.Risen or PrestigeSkill.Abyss or PrestigeSkill.Strings => "Báculo",
            PrestigeSkill.Amen or PrestigeSkill.Rosary or PrestigeSkill.Saints => "Minigun",
            _ => "Sin habilidad",
        };

        /// <summary>Cómo se usa, en una línea.</summary>
        public static string HowTo(PrestigeSkill skill) => skill switch
        {
            PrestigeSkill.Visit => "Mantén el clic: cada puñalada te lleva a la siguiente persona. Cada diez, un tajo en redondo.",
            PrestigeSkill.Daggers => "Clic: lanzas siete puñales. Suelta y vuelven a tu mano, matando también a la vuelta.",
            PrestigeSkill.Pattern => "Apuñala a uno: caen los de alrededor que visten la misma prenda. Las puntadas dicen quiénes.",
            PrestigeSkill.Sentence => "Mantén Q, pasa la mira por la gente y suelta. Una bala recorre a todos los marcados.",
            PrestigeSkill.Wander => "Dispara y no sueltes: la bala va adonde miras. Estalla al soltar o a los 3 segundos.",
            PrestigeSkill.Downpour => "Dispara: donde pega la bala llueve plomo. Otro tiro debajo agranda la nube.",
            PrestigeSkill.Choir => "Mata con la metralleta: van apareciendo otras que disparan contigo. Con todas, sigue matando y llega el Aleluya.",
            PrestigeSkill.Rumor => "Mantén el clic: cada bala salta de uno a otro, y cuanto más dura la ráfaga, más saltos da.",
            PrestigeSkill.Powder => "Barre la calle a tiros y suelta: la pólvora que dejan prende y explota de punta a punta.",
            PrestigeSkill.NoBrakes => "Mantén el clic: la sierra tira de ti. Gira con la mirada. Suelta lanzado y derrapas con un tajo en redondo.",
            PrestigeSkill.Canal => "Mantén el clic y suelta: una sierra enorme sale del suelo y parte la calle en línea recta.",
            PrestigeSkill.Splinter => "Corta a uno con gente detrás: le saltan astillas que matan a otros, y a esos también les saltan.",
            PrestigeSkill.FullMoon => "Siega sin parar: la hoja crece con cada muerto.",
            PrestigeSkill.Trumpet => "Dispara: una de cada cuatro granadas abre un agujero negro. Las que le tires dentro lo agrandan.",
            PrestigeSkill.Traca => "Dispara a lo largo de la calle: la granada va a botes, explota en cada uno y el último es el más gordo.",
            PrestigeSkill.Tag => "Dale a uno entre la gente: se van pasando la bomba y, al acabarse la mecha, explotan todos.",
            PrestigeSkill.Risen => "Lanza el rayo: los que mata se levantan y van adonde apuntes después. Uno de cada diez se levanta gigante.",
            PrestigeSkill.Abyss => "Apunta a la gente: se abre un pozo, salen manos y se los llevan. Al cerrarse sale la grande.",
            PrestigeSkill.Strings => "Mantén el clic sobre un grupo: los cuelgas y los usas de maza con la mirada. Suelta y salen lanzados.",
            PrestigeSkill.Amen => "Mantén el clic 3 segundos: las balas se vuelven un rayo que engorda. Al soltar, explota todo por donde pasó.",
            PrestigeSkill.Rosary => "Mantén el clic: los casquillos giran a tu alrededor. Suelta y salen todos a por la gente.",
            PrestigeSkill.Saints => "Dispara a un grupo: se vuelven estatuas de plomo y caen unas sobre otras, como un dominó.",
            _ => "Las armas, como siempre.",
        };

        private static readonly RaycastHit[] Solids = new RaycastHit[32];

        /// <summary>Hasta dónde llega un rayo antes de dar en algo que no sea un cuerpo ni el jugador.</summary>
        public static float SolidDistance(Vector3 from, Vector3 direction, float range, out RaycastHit first)
        {
            first = default;
            float nearest = range;
            int count = Physics.RaycastNonAlloc(from, direction, Solids, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (Solids[i].rigidbody == null && !(Solids[i].collider is CharacterController) && Solids[i].distance < nearest)
                {
                    first = Solids[i];
                    nearest = first.distance;
                }
            }

            return nearest;
        }
    }
}
