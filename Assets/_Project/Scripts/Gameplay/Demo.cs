using System.Collections.Generic;
using GranVia.Gameplay.Upgrades;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La demo: la Gran Vía entera, con toda su gente, hasta que caen <see cref="DeathGoal"/> y da la medianoche. Es el mismo
    /// juego con estas reglas, no una copia:
    ///  - La noche avanza con los muertos sobre esa meta, no sobre toda la población (<see cref="Goal"/>).
    ///  - Del árbol se compra una parte (<see cref="Levels"/>), a los precios de siempre; el resto se ve con candado.
    ///  - Los otros mapas salen en el menú con candado.
    ///  - A medianoche se guarda la partida y, durante <see cref="MidnightSeconds"/>, se juega con todo el árbol; luego, el cierre
    ///    (<see cref="GameEnding"/>). Lo de esos segundos no se guarda: al continuar esa partida, vuelve a dar la medianoche.
    ///  - La partida va en su propio archivo (<see cref="SaveFiles.PathFor"/>).
    ///
    /// En la versión compilada la pone GRANVIA_DEMO (menú GranVia > Demo > Compilar la demo). En el editor, GranVia > Demo >
    /// Jugar en modo demo. En el laboratorio y en las capturas no cuenta, salvo que la captura lo pida («demo on»).
    /// </summary>
    public static class Demo
    {
        /// <summary>Muertos con los que da la medianoche y se acaba.</summary>
        public const int DeathGoal = 5000;

        /// <summary>Lo que dura la medianoche: con todo el árbol, hasta el final.</summary>
        public const float MidnightSeconds = 90f;

        /// <summary>Página de Steam del juego, para el botón de la lista de deseados. Vacía, el botón solo sale en el editor.</summary>
        public static readonly string StorePage = string.Empty;

        /// <summary>Preferencia del editor: jugar en modo demo al dar a Play.</summary>
        public const string EditorKey = "GranVia.ModoDemo";

        /// <summary>Hasta qué nivel se compra cada mejora. Las que no están, en el juego completo.</summary>
        private static readonly Dictionary<string, int> Levels = new Dictionary<string, int>
        {
            // Cuerpo a cuerpo.
            { "knife", 1 }, { "chainsaw", 1 }, { "hold_to_attack", 1 }, { "scythe", 1 }, { "melee_speed", 3 }, { "melee_reach", 2 },

            // A distancia.
            { "pistol", 1 }, { "smg", 1 }, { "reload", 3 }, { "magazine", 2 }, { "bullet_pierce", 1 }, { "cursed_rounds", 1 },

            // Magia.
            { "hand", 1 }, { "shadow", 1 }, { "cold_breath", 3 }, { "magic_wait", 3 }, { "magic_power", 2 }, { "death_mark", 1 },

            // Jugador.
            { "souls", 7 }, { "greed", 3 }, { "stride", 5 },
        };

        private static bool _forced; // Pedido por una captura.

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _forced = false;

        /// <summary>Se está jugando a la demo.</summary>
        public static bool Active
        {
            get
            {
#if GRANVIA_DEMO
                return true;
#elif UNITY_EDITOR
                return _forced || (!DevCapture.Active && !Laboratorio.Active && UnityEditor.EditorPrefs.GetBool(EditorKey, false));
#else
                return false;
#endif
            }
        }

        /// <summary>Para las capturas y las partidas del bot.</summary>
        internal static void Force(bool on) => _forced = on;

        /// <summary>Muertos con los que se acaba la partida: en el juego, todos.</summary>
        public static int Goal(int population) => Active ? Mathf.Min(DeathGoal, population) : population;

        /// <summary>Con <paramref name="level"/> niveles, el siguiente ya solo está en el juego completo.</summary>
        public static bool Blocks(UpgradeDefinition upgrade, int level) =>
            Active && level >= (Levels.TryGetValue(upgrade.Id, out int most) ? most : 0);

        /// <summary>El mapa solo está en el juego completo.</summary>
        public static bool Blocks(GameMap map) => Active && map.Scene != SaveFiles.OriginalMap;

        /// <summary>Parte de las luces de la calle que no se apaga nunca: en la demo la medianoche llega con la ciudad viva.</summary>
        public static float LightsLeft => Active ? 0.35f : 0f;

        /// <summary>El cierre enseña el botón de la lista de deseados.</summary>
        public static bool ShowsWishlist => Active && (StorePage.Length > 0 || Application.isEditor);

        public static void OpenWishlist()
        {
            if (StorePage.Length > 0)
            {
                Application.OpenURL(StorePage);
            }
            else
            {
                Debug.LogWarning("Demo: falta la página de Steam (Demo.StorePage).");
            }
        }

        /// <summary>Todas las mejoras del árbol, al máximo.</summary>
        public static UpgradeProgress WholeTree(UpgradeCatalog catalog)
        {
            var progress = new UpgradeProgress();
            foreach (UpgradeDefinition upgrade in catalog.Upgrades)
            {
                if (upgrade != null && upgrade.HasMaxLevel)
                {
                    progress.SetLevel(upgrade.Id, upgrade.MaxLevel);
                }
            }

            return progress;
        }

        /// <summary>Lo que se lee en todo lo que lleva candado.</summary>
        public static string OnlyInFullGame => Loc.T("En el juego completo", "In the full game");
    }
}
