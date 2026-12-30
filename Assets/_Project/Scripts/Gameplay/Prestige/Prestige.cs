using GranVia.Crowd;
using GranVia.Gameplay.Upgrades;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Las habilidades de prestigio, una por arma del árbol (ver Docs/ArmasDePrestigio.md).</summary>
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
    }

    /// <summary>
    /// La habilidad de prestigio que se lleva puesta y sus números. En prueba: solo la pone el laboratorio (panel F1 o tecla F2);
    /// en la partida es siempre <see cref="PrestigeSkill.None"/> y las armas van como siempre.
    /// Lo que pasa cada fotograma lo lleva <see cref="PrestigeRunner"/>.
    /// </summary>
    internal static class Prestige
    {
        public const int Count = 9; // Con «ninguna».

        /// <summary>Los números de cada una, para ajustarlos en marcha desde el panel.</summary>
        internal sealed class Tuning
        {
            // La visita.
            public float VisitReach = 12f;
            public float VisitSlow = 4f; // Saltos por segundo al empezar la cadena...
            public float VisitFast = 10f; // ...y con ella lanzada.

            // Sentencia.
            public float SentenceTime = 4f;
            public float SentenceMarks = 30f;
            public float SentenceKills = 15f;

            // El coro.
            public float ChoirEvery = 25f;
            public float ChoirMax = 6f;
            public float ChoirRate = 3f; // Disparos por segundo de cada una.
            public float ChoirPatience = 10f;

            // Sin frenos.
            public float RideSpeed = 9f;
            public float RideMax = 14f;
            public float RidePerKill = 0.12f;

            // Luna llena.
            public float MoonReach = 12f;
            public float MoonKills = 75f; // Muertos hasta el máximo.
            public float MoonWait = 3f;
            public float MoonShrink = 5f; // Segundos en encoger del todo.

            // La séptima trompeta.
            public float TrumpetEvery = 4f;
            public float TrumpetRadius = 12f;
            public float TrumpetTime = 1.5f;

            // Los que vuelven.
            public float RisenKills = 3f;
            public float RisenMax = 40f;
            public float RisenSpeed = 6.5f;

            // Amén.
            public float AmenWarm = 3f;
            public float AmenWidth = 1f;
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
            PrestigeSkill.Visit => (WeaponId.Knife, UpgradeStat.Knife),
            PrestigeSkill.Sentence => (WeaponId.Pistol, UpgradeStat.Pistol),
            PrestigeSkill.Choir => (WeaponId.Smg, UpgradeStat.Smg),
            PrestigeSkill.NoBrakes => (WeaponId.Chainsaw, UpgradeStat.Chainsaw),
            PrestigeSkill.FullMoon => (WeaponId.Scythe, UpgradeStat.ScytheRadius),
            PrestigeSkill.Trumpet => (WeaponId.Launcher, UpgradeStat.Launcher),
            PrestigeSkill.Risen => (WeaponId.Lab, UpgradeStat.PlagueStaff),
            PrestigeSkill.Amen => (WeaponId.Minigun, UpgradeStat.Minigun),
            _ => (WeaponId.None, default),
        };

        public static string Name(PrestigeSkill skill) => skill switch
        {
            PrestigeSkill.Visit => "La visita",
            PrestigeSkill.Sentence => "Sentencia",
            PrestigeSkill.Choir => "El coro",
            PrestigeSkill.NoBrakes => "Sin frenos",
            PrestigeSkill.FullMoon => "Luna llena",
            PrestigeSkill.Trumpet => "La séptima trompeta",
            PrestigeSkill.Risen => "Los que vuelven",
            PrestigeSkill.Amen => "Amén",
            _ => "Ninguna",
        };

        public static string WeaponName(PrestigeSkill skill) => skill switch
        {
            PrestigeSkill.Visit => "Cuchillo",
            PrestigeSkill.Sentence => "Pistola",
            PrestigeSkill.Choir => "Metralleta",
            PrestigeSkill.NoBrakes => "Motosierra",
            PrestigeSkill.FullMoon => "Guadaña",
            PrestigeSkill.Trumpet => "Lanzagranadas",
            PrestigeSkill.Risen => "Báculo",
            PrestigeSkill.Amen => "Minigun",
            _ => "Sin habilidad",
        };

        /// <summary>Cómo se usa, en una línea.</summary>
        public static string HowTo(PrestigeSkill skill) => skill switch
        {
            PrestigeSkill.Visit => "Mantén el clic: cada puñalada te lleva a la siguiente persona.",
            PrestigeSkill.Sentence => "Mantén Q, pasa la mira por la gente y suelta.",
            PrestigeSkill.Choir => "Mata con la metralleta: van apareciendo otras que disparan contigo.",
            PrestigeSkill.NoBrakes => "Mantén el clic: la sierra tira de ti. Gira con la mirada.",
            PrestigeSkill.FullMoon => "Siega sin parar: la hoja crece con cada muerto.",
            PrestigeSkill.Trumpet => "Dispara: una de cada cuatro granadas abre un agujero negro.",
            PrestigeSkill.Risen => "Lanza el rayo: los que mata se levantan y matan por ti.",
            PrestigeSkill.Amen => "Mantén el clic 3 segundos: las balas se vuelven un rayo.",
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
