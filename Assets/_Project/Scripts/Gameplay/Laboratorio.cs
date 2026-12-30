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
    /// cosas nuevas. Al darle a Play allí:
    ///  - El árbol de mejoras a cero y almas de sobra para comprar (en el panel, todo al máximo de un botón).
    ///  - Munición y granadas infinitas.
    ///  - No se carga ni se guarda la partida (la de verdad no se toca) y la partida no se acaba al matar a todos.
    ///  - F1 abre el panel: mejoras una a una, velocidad del tiempo, repoblar la calle y los interruptores de prueba.
    ///  - El árbol tiene su propia lista (<see cref="UpgradeCatalog.LabResourcePath"/>) con las mismas mejoras que la partida: para probar una nueva, se añade solo a esa.
    ///  - Las armas se compran en el árbol; con «Armas sin comprar» en el panel están todas.
    ///  - 4: las armas experimentales (<see cref="LabArsenal"/>; una clase por arma en Arsenal/Lab/Weapons).
    /// Se crea sola en esa escena; en la del juego no hace nada.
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
        private Rect _window = new Rect(20f, 40f, 470f, 900f);

        /// <summary>Estamos en el laboratorio.</summary>
        public static bool Active => SceneManager.GetActiveScene().name == SceneName;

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
        }

        // ------------------------------------------------------------ Panel

        private void SetPanel(bool open)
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
            GUI.Label(new Rect(Screen.width / scale - 260f, 8f, 250f, 24f), "LABORATORIO · F1 panel");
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
            GUILayout.Label("Todo se resetea al salir de Play. La partida guardada no se toca.");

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

            _scroll = GUILayout.BeginScrollView(_scroll);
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
