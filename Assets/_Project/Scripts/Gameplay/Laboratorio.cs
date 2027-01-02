using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using GranVia.Gameplay.Upgrades;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Laboratorio: la escena <see cref="SceneName"/> es la misma calle que la del juego, pero para probar armas y
    /// cosas nuevas. Los otros mapas se abren igual con su propia escena (<see cref="GameMap.Laboratory"/>): se eligen al entrar
    /// desde el menú o arriba en el panel. Allí:
    ///  - El árbol de mejoras a cero y almas de sobra para comprar (en el panel, todo al máximo de un botón).
    ///  - Munición y granadas infinitas.
    ///  - No se carga ni se guarda la partida (la de verdad no se toca) y la partida no se acaba al matar a todos.
    ///  - F1 abre el panel: mejoras una a una, velocidad del tiempo, repoblar la calle y los interruptores de prueba.
    ///  - El árbol tiene su propia lista (<see cref="UpgradeCatalog.LabResourcePath"/>) con las mismas mejoras que la partida: para probar una nueva, se añade solo a esa.
    ///  - Las armas se compran en el árbol; con «Armas sin comprar» en el panel están todas.
    ///  - F2: las habilidades de prestigio (<see cref="Prestige"/>), una detrás de otra, y F3 cambia entre las de la misma arma; en el panel, arriba, con sus números.
    ///  - 4: las armas experimentales (<see cref="LabArsenal"/>; una clase por arma en Arsenal/Lab/Weapons).
    /// Se crea sola en el laboratorio; en la partida no hace nada.
    /// </summary>
    public sealed class Laboratorio : MonoBehaviour
    {
        public const string SceneName = "Laboratorio";

        /// <summary>Nivel que se pone a las mejoras sin máximo al desbloquearlo todo.</summary>
        private const int UnlimitedLevel = 5;

        private const double PlentyOfSouls = 1e9;

        private static readonly float[] TimeScales = { 0.1f, 0.25f, 0.5f, 1f, 2f };

        private readonly List<UpgradeDefinition> _sorted = new List<UpgradeDefinition>();
        private bool _unlocked;
        private bool _panelOpen;
        private bool _openedMenu;
        private Vector2 _scroll;
        private Rect _window = new Rect(20f, 40f, 580f, 900f);

        /// <summary>Estamos en el laboratorio.</summary>
        public static bool Active
        {
            get
            {
                string scene = SceneManager.GetActiveScene().name;
                return scene == SceneName || (_scene != null && scene == _scene);
            }
        }

        private static string _scene; // El mapa del juego que está abierto como laboratorio, o null.

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _scene = null;

        /// <summary>Justo antes de cargar un mapa: si es de laboratorio, su escena no toca la partida guardada.</summary>
        internal static void Prepare(GameMap map) => _scene = map != null && map.IsLaboratory ? map.Scene : null;

        public static Laboratorio Instance { get; private set; }

        internal static void CreateInstance()
        {
            if (Active && FindAnyObjectByType<Laboratorio>() == null)
            {
                new GameObject(nameof(Laboratorio)).AddComponent<Laboratorio>();
            }
        }

        private void Awake()
        {
            _freeWeapons = null; // Los estáticos sobreviven entre Plays si no se recarga el dominio.
            PrestigeRunner.CreateInstance();
            Instance = this; // LabArsenal se crea solo (también existe fuera del laboratorio).
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            Time.timeScale = 1f;
        }

        private void Update()
        {
            if (!_unlocked)
            {
                TryUnlockEverything();
            }

            if (Arsenal.Instance != null)
            {
                Arsenal.Instance.InfiniteAmmo = InfiniteAmmo;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame && !GameInput.Cinematic && !GameInput.Paused)
            {
                SetPanel(!_panelOpen);
            }

            if (keyboard != null && _unlocked && keyboard.f2Key.wasPressedThisFrame && !GameInput.Cinematic && !GameInput.Paused)
            {
                ChoosePrestige(Prestige.Next(Prestige.Current));
            }

            if (keyboard != null && _unlocked && keyboard.f3Key.wasPressedThisFrame && !GameInput.Cinematic && !GameInput.Paused)
            {
                PrestigeSkill other = Prestige.Sibling(Prestige.Current);
                if (other != Prestige.Current)
                {
                    ChoosePrestige(other);
                }
            }

            Equip();
        }

        // ------------------------------------------------------------ Interruptores

        /// <summary>Balas y granadas sin fin.</summary>
        public static bool InfiniteAmmo { get; set; } = true;

        private static bool? _freeWeapons;

        /// <summary>
        /// Todas las armas de prueba sin comprarlas. Apagado, solo están las del árbol (para probarlo como en una partida).
        /// En las capturas automáticas empieza encendido.
        /// </summary>
        public static bool FreeWeapons
        {
            get => _freeWeapons ?? DevCapture.Active;
            set => _freeWeapons = value;
        }

        private void TryUnlockEverything()
        {
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            if (upgrades == null || upgrades.Catalog == null || SoulBank.Instance == null || Arsenal.Instance == null)
            {
                return;
            }

            _sorted.Clear();
            foreach (UpgradeDefinition upgrade in upgrades.Catalog.Upgrades)
            {
                if (upgrade != null)
                {
                    _sorted.Add(upgrade);
                }
            }

            _sorted.Sort((a, b) => a.Branch != b.Branch ? a.Branch.CompareTo(b.Branch) : string.CompareOrdinal(a.DisplayName, b.DisplayName));
            SetAll(false); // El árbol empieza a cero: se compra con las almas de sobra o se sube desde el panel (F1).
            FillSouls();
            _unlocked = true;
            GiveWeapon(); // Al cambiar de mapa, la habilidad puesta sigue.
        }

        private static void FillSouls()
        {
            SoulBank.Instance?.LoadState(PlentyOfSouls, PlentyOfSouls);
        }

        private void SetAll(bool max)
        {
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            var progress = new UpgradeProgress();
            if (max)
            {
                foreach (UpgradeDefinition upgrade in _sorted)
                {
                    progress.SetLevel(upgrade.Id, upgrade.HasMaxLevel ? upgrade.MaxLevel : UnlimitedLevel);
                }
            }

            upgrades.LoadProgress(progress);
        }

        private static void SetLevel(UpgradeDefinition upgrade, int level)
        {
            UpgradeSystem.Instance.SetLevel(upgrade, level);
        }

        private static void Repopulate()
        {
            FindAnyObjectByType<CrowdSimulationBootstrap>()?.RespawnPopulation();
            BloodStains.Instance?.Clear();
            SoulCollectFx.Instance?.ResetFx();
            PrestigeRunner.Instance?.Drop();
        }

        // ------------------------------------------------------------ Prestigio

        private float _equipUntil;

        /// <summary>Se pone la habilidad y sale su arma en la mano, aunque no esté comprada.</summary>
        internal void ChoosePrestige(PrestigeSkill skill)
        {
            Prestige.Choose(skill);
            GiveWeapon();
        }

        private void GiveWeapon()
        {
            (WeaponId weapon, UpgradeStat stat) = Prestige.WeaponOf(Prestige.Current);
            if (weapon == WeaponId.None)
            {
                return;
            }

            foreach (UpgradeDefinition upgrade in _sorted)
            {
                if (upgrade.Stat == stat && UpgradeSystem.Instance.GetLevel(upgrade) == 0)
                {
                    SetLevel(upgrade, 1);
                    break;
                }
            }

            _equipUntil = Time.unscaledTime + 1f;
        }

        /// <summary>La saca en cuanto se pueda: recién comprada tarda un instante en estar.</summary>
        private void Equip()
        {
            Arsenal arsenal = Arsenal.Instance;
            if (Time.unscaledTime >= _equipUntil || arsenal == null)
            {
                return;
            }

            WeaponId weapon = Prestige.WeaponOf(Prestige.Current).weapon;
            if (weapon == WeaponId.Lab && (LabArsenal.Instance == null || !LabArsenal.Instance.Pick<PlagueChain>()))
            {
                return;
            }

            if (arsenal.Select(weapon))
            {
                _equipUntil = 0f;
            }
        }

        /// <summary>El árbol a cero o lleno, sin perder el arma de la habilidad.</summary>
        internal void SetTree(bool full)
        {
            SetAll(full);
            GiveWeapon();
        }

        /// <summary>Como se empezaría en París: nada comprado, sin almas, con las balas justas y la calle llena. La habilidad y su arma se quedan.</summary>
        internal void StartLikeParis()
        {
            FreeWeapons = false;
            InfiniteAmmo = false;
            CityLife.HuntEnabled = false;
            SetTree(false);
            SoulBank.Instance?.LoadState(0, 0);
            Time.timeScale = 1f;
            Repopulate();
        }

        private void DrawMaps()
        {
            GUILayout.Label("Mapa (al cambiar se empieza otra vez; la habilidad puesta se queda)");
            GUILayout.BeginHorizontal();
            for (int i = 0; i < GameMap.All.Length; i++)
            {
                bool here = GameMap.Current == GameMap.All[i];
                GameMap map = GameMap.Laboratory[i];
                if (GUILayout.Toggle(here, map.Name, GUI.skin.button) && !here && !GameFlow.Busy && Application.CanStreamedLevelBeLoaded(map.Scene))
                {
                    SetPanel(false);
                    GameInput.MenuOpen = true; // Que no se dispare mientras se va a negro. Lo quita GameFlow.
                    GameFlow.EnterMap(map, 0f, false);
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
        }

        private void DrawPrestige()
        {
            GUILayout.Label("Habilidades de prestigio (sin abrir el panel: F2, la siguiente; F3, la otra de la misma arma)");
            PrestigeSkill[] order = Prestige.Order;
            for (int first = 0; first < order.Length; first += 3)
            {
                GUILayout.BeginHorizontal();
                for (int i = first; i < Mathf.Min(first + 3, order.Length); i++)
                {
                    PrestigeSkill skill = order[i];
                    string label = i == 0 ? "Ninguna" : $"{Prestige.WeaponName(skill)}\n{Prestige.Name(skill)}";
                    if (GUILayout.Toggle(Prestige.Current == skill, label, GUI.skin.button, GUILayout.Width(146f), GUILayout.Height(38f)) && Prestige.Current != skill)
                    {
                        ChoosePrestige(skill);
                    }
                }

                GUILayout.EndHorizontal();
            }

            GUILayout.Label(Prestige.HowTo(Prestige.Current));
            Prestige.Tuning values = Prestige.Values;
            switch (Prestige.Current)
            {
                case PrestigeSkill.Visit:
                    values.VisitReach = HuntSlider("Hasta dónde salta (m)", values.VisitReach, 3f, 25f);
                    values.VisitSlow = HuntSlider("Saltos por segundo al empezar", values.VisitSlow, 1f, 10f);
                    values.VisitFast = HuntSlider("Saltos por segundo lanzado", values.VisitFast, 2f, 15f);
                    values.VisitEvery = Mathf.Round(HuntSlider("Un tajo en redondo cada (visitas)", values.VisitEvery, 2f, 30f));
                    values.VisitCircle = HuntSlider("Alcance de ese tajo (m)", values.VisitCircle, 1f, 8f);
                    break;

                case PrestigeSkill.Daggers:
                    values.DaggerCount = Mathf.Round(HuntSlider("Sombras", values.DaggerCount, 1f, 15f));
                    values.DaggerSpread = HuntSlider("Abanico (grados)", values.DaggerSpread, 0f, 180f);
                    values.DaggerRange = HuntSlider("Hasta dónde llegan (m)", values.DaggerRange, 4f, 30f);
                    values.DaggerPierce = Mathf.Round(HuntSlider("A cuántos mata cada una, y otros tantos al volver", values.DaggerPierce, 1f, 10f));
                    break;

                case PrestigeSkill.Pattern:
                    values.PatternRadius = HuntSlider("Hasta dónde llega (m)", values.PatternRadius, 5f, 60f);
                    values.PatternMax = Mathf.Round(HuntSlider("Cuántos caen como mucho", values.PatternMax, 1f, 60f));
                    break;

                case PrestigeSkill.Sentence:
                    values.SentenceTime = HuntSlider("Segundos congelada", values.SentenceTime, 1f, 10f);
                    values.SentenceMarks = Mathf.Round(HuntSlider("Marcas", values.SentenceMarks, 5f, 80f));
                    values.SentenceKills = Mathf.Round(HuntSlider("Muertos para recargarla", values.SentenceKills, 1f, 60f));
                    values.SentenceBurst = HuntSlider("Reventón de la última (m)", values.SentenceBurst, 0.5f, 10f);
                    break;

                case PrestigeSkill.Wander:
                    values.WanderSpeed = HuntSlider("Velocidad (m/s)", values.WanderSpeed, 8f, 50f);
                    values.WanderLife = HuntSlider("Segundos hasta que estalla", values.WanderLife, 0.5f, 8f);
                    values.WanderRate = Mathf.Round(HuntSlider("Muertos por segundo como mucho", values.WanderRate, 2f, 60f));
                    values.WanderRange = HuntSlider("Hasta dónde se aleja (m)", values.WanderRange, 5f, 60f);
                    values.WanderBurst = HuntSlider("Explosión (m)", values.WanderBurst, 0.5f, 10f);
                    break;

                case PrestigeSkill.Downpour:
                    values.RainTime = HuntSlider("Segundos que llueve", values.RainTime, 1f, 10f);
                    values.RainRadius = HuntSlider("Radio de la nube (m)", values.RainRadius, 1f, 8f);
                    values.RainRate = Mathf.Round(HuntSlider("Muertos por segundo de cada nube", values.RainRate, 1f, 40f));
                    values.RainClouds = Mathf.Round(HuntSlider("Nubes a la vez", values.RainClouds, 1f, 8f));
                    break;

                case PrestigeSkill.Choir:
                    values.ChoirEvery = Mathf.Round(HuntSlider("Muertos por cada voz", values.ChoirEvery, 1f, 100f));
                    values.ChoirMax = Mathf.Round(HuntSlider("Voces como mucho", values.ChoirMax, 1f, 6f));
                    values.ChoirSpread = HuntSlider("Dispersión de más (grados)", values.ChoirSpread, 0f, 15f);
                    values.ChoirPatience = HuntSlider("Segundos sin matar hasta perder una", values.ChoirPatience, 2f, 30f);
                    break;

                case PrestigeSkill.Rumor:
                    values.RumorMax = Mathf.Round(HuntSlider("Saltos de cada bala como mucho", values.RumorMax, 1f, 12f));
                    values.RumorGrow = HuntSlider("Segundos de ráfaga por salto", values.RumorGrow, 0.1f, 3f);
                    values.RumorReach = HuntSlider("Lo que salta (m)", values.RumorReach, 1f, 12f);
                    break;

                case PrestigeSkill.Powder:
                    values.PowderMax = Mathf.Round(HuntSlider("Cargas de un reguero", values.PowderMax, 2f, 25f));
                    values.PowderBullets = Mathf.Round(HuntSlider("Balas por carga", values.PowderBullets, 1f, 15f));
                    values.PowderBlast = HuntSlider("Explosión de cada carga (m)", values.PowderBlast, 1f, 6f);
                    break;

                case PrestigeSkill.NoBrakes:
                    values.RideSpeed = HuntSlider("Velocidad al empezar (m/s)", values.RideSpeed, 3f, 20f);
                    values.RideMax = HuntSlider("Velocidad máxima (m/s)", values.RideMax, 5f, 30f);
                    values.RidePerKill = FineSlider("Lo que acelera cada muerto", values.RidePerKill, 0f, 1f);
                    values.RideSkid = HuntSlider("Tajo del derrape (m)", values.RideSkid, 1f, 12f);
                    break;

                case PrestigeSkill.Canal:
                    values.CanalTime = HuntSlider("Segundos en cargarla", values.CanalTime, 0.2f, 4f);
                    values.CanalLength = HuntSlider("Hasta dónde llega (m)", values.CanalLength, 5f, 60f);
                    values.CanalWidth = HuntSlider("Ancho del corte (m)", values.CanalWidth, 0.5f, 8f);
                    break;

                case PrestigeSkill.Splinter:
                    values.SplinterCount = Mathf.Round(HuntSlider("Astillas de cada cortado", values.SplinterCount, 1f, 15f));
                    values.SplinterChildren = Mathf.Round(HuntSlider("Astillas de los demás", values.SplinterChildren, 0f, 6f));
                    values.SplinterChain = Mathf.Round(HuntSlider("Eslabones de la cadena", values.SplinterChain, 1f, 8f));
                    values.SplinterRange = HuntSlider("Lo que vuelan (m)", values.SplinterRange, 2f, 20f);
                    break;

                case PrestigeSkill.FullMoon:
                    values.MoonRange = HuntSlider("Lo que recorre la onda (m)", values.MoonRange, 10f, 100f);
                    values.MoonWidth = HuntSlider("Ancho donde es más grande (m)", values.MoonWidth, 2f, 20f);
                    values.MoonPeak = HuntSlider("A cuántos metros es más grande", values.MoonPeak, 1f, 40f);
                    values.MoonSpeed = HuntSlider("Velocidad (m/s)", values.MoonSpeed, 10f, 80f);
                    break;

                case PrestigeSkill.Trumpet:
                    values.TrumpetWorth = HuntSlider("Junta a la gente de cuántas granadas", values.TrumpetWorth, 1f, 5f);
                    values.TrumpetTime = HuntSlider("Segundos abierto", values.TrumpetTime, 1f, 8f);
                    values.TrumpetForce = HuntSlider("Fuerza con la que salen (m/s)", values.TrumpetForce, 1f, 12f);
                    break;

                case PrestigeSkill.Traca:
                    values.TracaHops = Mathf.Round(HuntSlider("Explosiones de cada traca", values.TracaHops, 1f, 15f));
                    values.TracaHop = HuntSlider("Metros de cada bote", values.TracaHop, 2f, 12f);
                    values.TracaBlast = FineSlider("Tamaño de cada explosión", values.TracaBlast, 0.3f, 1.5f);
                    values.TracaFinale = FineSlider("Tamaño de la última", values.TracaFinale, 0.5f, 3f);
                    break;

                case PrestigeSkill.Tag:
                    values.TagFuse = HuntSlider("Segundos de mecha", values.TagFuse, 0.5f, 6f);
                    values.TagEvery = FineSlider("Cada cuánto se la pasan (s)", values.TagEvery, 0.05f, 1f);
                    values.TagMax = Mathf.Round(HuntSlider("A cuántos llega", values.TagMax, 1f, 25f));
                    values.TagReach = HuntSlider("Hasta dónde se la pasan (m)", values.TagReach, 1.5f, 10f);
                    values.TagBlast = FineSlider("Tamaño de cada explosión", values.TagBlast, 0.3f, 1.5f);
                    break;

                case PrestigeSkill.Risen:
                    values.RisenKills = Mathf.Round(HuntSlider("A cuántos mata cada uno", values.RisenKills, 1f, 10f));
                    values.RisenMax = Mathf.Round(HuntSlider("Levantados a la vez", values.RisenMax, 1f, 80f));
                    values.RisenSpeed = HuntSlider("Velocidad (m/s)", values.RisenSpeed, 2f, 15f);
                    break;

                case PrestigeSkill.Abyss:
                    values.AbyssRadius = HuntSlider("Radio del pozo (m)", values.AbyssRadius, 1.5f, 10f);
                    values.AbyssPull = HuntSlider("Atrae desde (m de más)", values.AbyssPull, 0f, 12f);
                    values.AbyssTime = HuntSlider("Segundos abierto", values.AbyssTime, 0.5f, 8f);
                    values.AbyssRate = Mathf.Round(HuntSlider("Se llevan por segundo", values.AbyssRate, 1f, 40f));
                    values.AbyssGiant = Mathf.Round(HuntSlider("Se lleva la mano grande", values.AbyssGiant, 0f, 100f));
                    values.AbyssMax = Mathf.Round(HuntSlider("Pozos a la vez", values.AbyssMax, 1f, 5f));
                    break;

                case PrestigeSkill.Strings:
                    values.StringsMax = Mathf.Round(HuntSlider("Marionetas", values.StringsMax, 1f, 20f));
                    values.StringsTime = HuntSlider("Segundos colgadas", values.StringsTime, 1f, 10f);
                    values.StringsRadius = HuntSlider("Radio del corro (m)", values.StringsRadius, 0.5f, 5f);
                    values.StringsSpin = Mathf.Round(HuntSlider("Giro (grados por segundo)", values.StringsSpin, 0f, 900f));
                    values.StringsBlast = HuntSlider("Reventón de cada una (m)", values.StringsBlast, 0.5f, 6f);
                    break;

                case PrestigeSkill.Amen:
                    values.AmenWidth = FineSlider("Ancho del láser (m)", values.AmenWidth, 0.1f, 3f);
                    break;

                case PrestigeSkill.Rosary:
                    values.RosaryMax = Mathf.Round(HuntSlider("Cuentas como mucho", values.RosaryMax, 5f, 80f));
                    values.RosaryBullets = Mathf.Round(HuntSlider("Balas por cuenta", values.RosaryBullets, 1f, 15f));
                    values.RosaryKills = Mathf.Round(HuntSlider("Muertos por cuenta", values.RosaryKills, 1f, 10f));
                    break;

                case PrestigeSkill.Saints:
                    values.SaintBullets = Mathf.Round(HuntSlider("Balas por estatua", values.SaintBullets, 1f, 20f));
                    values.SaintTopple = Mathf.Round(HuntSlider("A cuántos tira cada una", values.SaintTopple, 1f, 5f));
                    values.SaintChain = Mathf.Round(HuntSlider("Pasos del dominó", values.SaintChain, 1f, 8f));
                    break;
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Árbol a cero"))
            {
                SetTree(false);
            }

            if (GUILayout.Button("Árbol lleno"))
            {
                SetTree(true);
            }

            if (GUILayout.Button("Contador a cero"))
            {
                PrestigeRunner.Instance?.ResetCount();
            }

            if (GUILayout.Button("Valores de fábrica"))
            {
                Prestige.ResetValues();
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button("Empezar como en París (árbol a cero, sin almas, balas justas, calle llena)"))
            {
                StartLikeParis();
                SetPanel(false);
            }
        }

        private static float FineSlider(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {value:0.00}", GUILayout.Width(220f));
            value = GUILayout.HorizontalSlider(value, min, max);
            GUILayout.EndHorizontal();
            return value;
        }

        // ------------------------------------------------------------ Panel

        internal void SetPanel(bool open)
        {
            _panelOpen = open;
            if (open)
            {
                if (!GameInput.MenuOpen)
                {
                    GameInput.MenuOpen = true;
                    _openedMenu = true;
                }

                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (_openedMenu)
            {
                _openedMenu = false;
                GameInput.MenuOpen = false;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void OnGUI()
        {
            float scale = Mathf.Max(0.75f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float right = Screen.width / scale;
            GUI.Label(new Rect(right - 288f, 8f, 280f, 24f), "F1 panel · F2 habilidad · F3 la otra del arma");
            PrestigeRunner runner = PrestigeRunner.Instance;
            if (runner != null)
            {
                string skill = Prestige.Current == PrestigeSkill.None ? "Ninguna habilidad" : $"{Prestige.WeaponName(Prestige.Current)} · {Prestige.Name(Prestige.Current)}";
                GUI.Box(new Rect(right - 288f, 32f, 280f, 62f), $"{skill}\n{runner.Kills} muertos · {runner.PerMinute:0} por minuto\n{runner.Status()}");
                if (Prestige.Current != PrestigeSkill.None && !_panelOpen)
                {
                    GUI.Label(new Rect(right - 288f, 96f, 280f, 44f), Prestige.HowTo(Prestige.Current));
                }
            }

            if (_panelOpen)
            {
                _window = GUI.Window(0x1AB, _window, DrawWindow, "Laboratorio");
            }

            GUI.matrix = Matrix4x4.identity;
        }

        private static float HuntSlider(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {value:0.#}", GUILayout.Width(220f));
            value = GUILayout.HorizontalSlider(value, min, max);
            GUILayout.EndHorizontal();
            return value;
        }

        private static void DrawLabWeapons()
        {
            LabArsenal lab = LabArsenal.Instance;
            if (lab == null || lab.Weapons.Count == 0)
            {
                return;
            }

            GUILayout.Space(6f);
            GUILayout.Label("Armas experimentales (tecla 4; otra vez 4, la siguiente)");
            bool inHand = Arsenal.Instance != null && Arsenal.Instance.Current == WeaponId.Lab;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < lab.Weapons.Count; i++)
            {
                bool selected = inHand && i == lab.Index;
                if (GUILayout.Toggle(selected, lab.Weapons[i].Name, GUI.skin.button) && !selected)
                {
                    lab.Select(i);
                    Arsenal.Instance?.Select(WeaponId.Lab);
                }
            }

            GUILayout.EndHorizontal();
            LabWeapon current = lab.Current;
            if (current != null)
            {
                if (!string.IsNullOrEmpty(current.Description))
                {
                    GUILayout.Label(current.Description);
                }

                current.Settings();
            }
        }

        private void DrawWindow(int id)
        {
            _scroll = GUILayout.BeginScrollView(_scroll); // Todo, que ya no cabe de una vez.
            GUILayout.Label("Todo se resetea al salir de Play. La partida guardada no se toca.");
            DrawMaps();
            DrawPrestige();
            GUILayout.Space(6f);

            GUILayout.BeginHorizontal();
            InfiniteAmmo = GUILayout.Toggle(InfiniteAmmo, " Munición infinita");
            FreeWeapons = GUILayout.Toggle(FreeWeapons, " Armas sin comprar");
            AgentCut.TouchFade = GUILayout.Toggle(AgentCut.TouchFade, " Toque: lerp con pulso");
            GUILayout.EndHorizontal();

            bool blood = GUILayout.Toggle(GameSettings.Blood, " Sangre");
            if (blood != GameSettings.Blood)
            {
                GameSettings.Blood = blood;
            }

            if (Arsenal.Instance != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Granada, cuánto suben: {Arsenal.Instance.BlastLift:0.0}", GUILayout.Width(220f));
                Arsenal.Instance.BlastLift = GUILayout.HorizontalSlider(Arsenal.Instance.BlastLift, 0.3f, 3f);
                GUILayout.EndHorizontal();
                Arsenal.Instance.GibRadius = HuntSlider("Granada, radio en trozos (m)", Arsenal.Instance.GibRadius, 0f, 6f);
            }

            GUILayout.Space(4f);
            CityLife.HuntEnabled = GUILayout.Toggle(CityLife.HuntEnabled, " Bandada de la Muerte (los cuervos cazan por toda la calle)");
            if (CityLife.HuntEnabled)
            {
                CityLife.HuntInterval = HuntSlider("Segundos entre cazas", CityLife.HuntInterval, 0.2f, 5f);
                CityLife.HuntScoring.AloneWeight = HuntSlider("Presa: lo que vale estar solo", CityLife.HuntScoring.AloneWeight, 0f, 12f);
                CityLife.HuntScoring.NearWeight = HuntSlider("Presa: lo que vale estar cerca de ti", CityLife.HuntScoring.NearWeight, 0f, 6f);
                CityLife.HuntDiveSpeed = HuntSlider("Velocidad del picado", CityLife.HuntDiveSpeed, 10f, 60f);
            }

            GUILayout.Space(4f);
            GUILayout.Label($"Tiempo: x{Time.timeScale:0.##}");
            GUILayout.BeginHorizontal();
            foreach (float timeScale in TimeScales)
            {
                if (GUILayout.Button($"x{timeScale:0.##}"))
                {
                    Time.timeScale = timeScale;
                }
            }

            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Repoblar calle"))
            {
                Repopulate();
            }

            if (GUILayout.Button("Matar 100"))
            {
                CrowdCommands.KillRandom(100);
            }

            if (GUILayout.Button("Almas"))
            {
                FillSouls();
            }

            if (GUILayout.Button("Almas a 0"))
            {
                SoulBank.Instance?.LoadState(0, 0); // Para probar los precios como en una partida.
            }

            GUILayout.EndHorizontal();
            DrawLabWeapons();

            UpgradeSystem upgrades = UpgradeSystem.Instance;
            if (upgrades == null || !_unlocked)
            {
                GUILayout.Label("Esperando a que arranque la calle...");
                GUILayout.EndScrollView();
                GUI.DragWindow();
                return;
            }

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Mejoras");
            if (GUILayout.Button("Todo al máximo", GUILayout.Width(120f)))
            {
                SetAll(true);
            }

            if (GUILayout.Button("Todo a cero", GUILayout.Width(100f)))
            {
                SetAll(false);
            }

            GUILayout.EndHorizontal();

            UpgradeBranch? branch = null;
            foreach (UpgradeDefinition upgrade in _sorted)
            {
                if (branch != upgrade.Branch)
                {
                    branch = upgrade.Branch;
                    GUILayout.Space(4f);
                    GUILayout.Label($"— {branch} —");
                }

                int level = upgrades.GetLevel(upgrade);
                GUILayout.BeginHorizontal();
                GUILayout.Label(upgrade.DisplayName, GUILayout.Width(250f));
                GUILayout.Label(upgrade.HasMaxLevel ? $"{level}/{upgrade.MaxLevel}" : $"{level}", GUILayout.Width(50f));
                if (GUILayout.Button("−", GUILayout.Width(30f)))
                {
                    SetLevel(upgrade, level - 1);
                }

                if (GUILayout.Button("+", GUILayout.Width(30f)))
                {
                    SetLevel(upgrade, level + 1);
                }

                GUILayout.EndHorizontal();
            }

            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 22f));
        }
    }
}
