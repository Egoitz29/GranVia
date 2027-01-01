using System;
using System.Globalization;
using System.IO;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Guardar y cargar la partida (T15). Se guarda en un JSON en la carpeta de datos del juego:
    /// almas, mejoras, cuántos han muerto, dónde estaba el jugador y hacia dónde miraba, los datos del resumen final y si la sangre está puesta.
    /// Cada mapa tiene la suya (<see cref="SaveFiles"/>): guardar, cargar y borrar solo tocan la del mapa en el que se está.
    /// Para saber qué partidas hay sin cargarlas, <see cref="TryGetSummary"/>.
    ///
    /// Se guarda solo cada <see cref="autosaveInterval"/> segundos, al comprar una mejora y al salir;
    /// F5 guarda a mano y Shift+F9 borra la partida guardada. Al empezar, si hay partida, se carga:
    /// la calle se llena como siempre y se mata en silencio a los que ya habían muerto (con su cuerpo
    /// y su mancha, pero sin contagio, sin almas nuevas y sin sustos), y la luz pasa directamente a
    /// la hora que le toca. No se guardan las posiciones de los muertos: quedan repartidos al azar.
    /// </summary>
    [DefaultExecutionOrder(80)]
    public sealed class SaveGame : MonoBehaviour
    {
        private const int CurrentVersion = 1;

        /// <summary>
        /// Árbol de mejoras con el que se guardó: 0, el de seis ramas de antes; 1, el de cuatro; 2, sin los tres conjuros. Aparte de la versión para que
        /// un juego más antiguo siga pudiendo leer la partida.
        /// </summary>
        private const int CurrentTree = 2;

        /// <summary>Lo que se quitó del árbol 1, con lo que costaba: a quien lo tuviera se le devuelven esas almas.</summary>
        private static readonly (string Id, float BaseCost, float CostGrowth)[] RemovedFromTree1 =
        {
            ("cold_breath", 250f, 2.6f),
            ("danse_macabre", 3000f, 2f),
            ("final_hour", 15000f, 1.6f),
        };

        private static CultureInfo Culture => Loc.Culture;

        [Serializable]
        private sealed class SaveData
        {
            public int version = CurrentVersion;
            public string savedAt;
            public double souls;
            public double totalEarned;
            public string upgrades;
            public int tree; // Las partidas de antes no lo traen: 0.
            public int spawned;
            public int dead;
            public int maxStreak;
            public int errands;
            public int flockKills;
            public string prestige; // La habilidad de prestigio comprada para este mapa (PrestigeSkill); vacía, ninguna.
            public string nextPrestige; // La comprada aquí, al acabarlo, para el siguiente.
            public bool prestigeUnlocked; // Se llegó a este mapa pasándose el anterior.
            public GameEnding.RunStats stats;
            public PlayerPlace player; // Las partidas de antes no lo traen: se empieza al principio de la calle.
        }

        /// <summary>Lo básico de una partida guardada, para enseñarla sin cargarla.</summary>
        public readonly struct Summary
        {
            public Summary(int dead, int total, DateTime savedAt, PrestigeSkill skill, PrestigeSkill forNext)
            {
                Skill = skill;
                Dead = dead;
                Total = total;
                SavedAt = savedAt;
                ForNext = forNext;
            }

            public int Dead { get; }

            /// <summary>Población de la calle cuando se guardó.</summary>
            public int Total { get; }

            /// <summary>Cuándo se guardó, en hora local.</summary>
            public DateTime SavedAt { get; }

            /// <summary>La habilidad de prestigio comprada para ese mapa.</summary>
            public PrestigeSkill Skill { get; }

            /// <summary>La comprada en él para el siguiente.</summary>
            public PrestigeSkill ForNext { get; }

            /// <summary>No queda nadie vivo.</summary>
            public bool Finished => Total > 0 && Dead >= Total;
        }

        private enum LoadState { WaitingForCrowd, Restoring, Done }

        [Tooltip("Cargar la partida guardada al empezar.")]
        [SerializeField] private bool loadOnStart = true;

        [Tooltip("Segundos entre guardados automáticos.")]
        [SerializeField, Min(5f)] private float autosaveInterval = 30f;

        private LoadState _state = LoadState.WaitingForCrowd;
        private SaveData _pending;
        private float _restoreTime;
        private float _nextAutosave;
        private bool _savingPaused;
        private bool _untouchable;
        private bool _held; // La medianoche de la demo: la partida se queda como estaba al llegar.
        private bool _startedOver;
        private bool _refunded; // La partida venía del árbol de antes: hay que decir que las almas han vuelto.
        private static bool _fromDemo; // Se acaba de traer la partida de la demo: hay que decirlo al entrar en ella.
        private bool _onlySeen; // De fondo en el menú de inicio, sin haber entrado: no hay nada que guardar.
        private UpgradeSystem _upgrades;
        private string _toast;
        private float _toastTime = -10f;
        private float _toastSeconds;

        public static SaveGame Instance { get; private set; }

        /// <summary>La partida ya está puesta (cargada, o nueva si no había).</summary>
        internal bool Loaded => _state == LoadState.Done;

        /// <summary>Preferencia del editor: cargar la partida al dar a Play (la escribe el menú GranVia).</summary>
        public const string EditorLoadKey = "GranVia.CargarPartidaEnPlay";

        /// <summary>Mapa de esta partida: el nombre de su escena. Se fija al empezar para no guardar nunca en el de otra.</summary>
        public string Map { get; private set; }

        public string SavePath => SaveFiles.PathFor(Map);

        public bool HasSave => SaveFiles.Exists(SavePath);

        /// <summary>
        /// Lo básico de la partida de un mapa (nombre de su escena, p. ej. <see cref="SaveFiles.OriginalMap"/>) sin
        /// cargarla. Falso si no tiene o si no se puede leer. Lee el archivo: no llamarlo en cada fotograma.
        /// </summary>
        public static bool TryGetSummary(string map, out Summary summary)
        {
            summary = default;
            SaveFiles.ConvertOldSave();
            BringDemoSave();
            SaveData data = SaveFiles.Read(SaveFiles.PathFor(map), ReadSave, out string path);
            if (data == null)
            {
                return false;
            }

            if (!DateTime.TryParse(data.savedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime savedAt))
            {
                savedAt = File.GetLastWriteTime(path);
            }

            summary = new Summary(data.dead, data.spawned, savedAt, Prestige.Parse(data.prestige), Prestige.Parse(data.nextPrestige));
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _fromDemo = false;

        /// <summary>
        /// En el juego completo, quien jugó a la demo sigue desde donde la dejó: su partida se copia como la de la Gran Vía. Solo
        /// una vez, y solo si aún no tiene una suya. La de la demo se queda como está.
        /// </summary>
        private static void BringDemoSave()
        {
            string target = SaveFiles.PathFor(SaveFiles.OriginalMap);
            string demo = SaveFiles.DemoPathFor(SaveFiles.OriginalMap);
            if (Demo.Active || DevCapture.Active || Laboratorio.Active || !SaveFiles.Exists(demo) || SaveFiles.Exists(target) || SaveFiles.DemoTaken)
            {
                return;
            }

            SaveData data = SaveFiles.Read(demo, ReadSave, out _);
            if (!HasProgress(data))
            {
                return;
            }

            if (data.stats?.quarterTimes != null)
            {
                // Eran cuartos de la meta de la demo: los de la ciudad entera están por llegar.
                for (int i = 0; i < data.stats.quarterTimes.Length; i++)
                {
                    data.stats.quarterTimes[i] = -1f;
                }
            }

            try
            {
                SaveFiles.Write(target, JsonUtility.ToJson(data, true));
                SaveFiles.MarkDemoTaken();
                _fromDemo = true;
                Debug.Log($"SaveGame: la partida de la demo sigue ahora en el juego completo ({target}).");
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"SaveGame: no se pudo traer la partida de la demo {demo}: {exception.Message}");
            }
        }

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<SaveGame>() == null)
            {
                new GameObject(nameof(SaveGame)).AddComponent<SaveGame>();
            }
        }

        private void Awake()
        {
            Instance = this;
            Map = gameObject.scene.name;
            // Capturas automáticas y laboratorio: la partida guardada ni se lee ni se escribe. Se decide aquí porque una
            // captura que se pasa de tiempo deja de estar activa justo antes del guardado de salida.
            _untouchable = DevCapture.Active || Laboratorio.Active;
            _onlySeen = GameInput.AtMenu;
            SaveFiles.ConvertOldSave();
            BringDemoSave();
            _nextAutosave = Time.time + autosaveInterval;
            bool load = loadOnStart;
#if UNITY_EDITOR
            // Menú GranVia > Partida > «Cargar partida al dar a Play» (SaveGame no existe hasta Play).
            load &= UnityEditor.EditorPrefs.GetBool(EditorLoadKey, true);
#endif
            load &= !_untouchable;
            if (load && HasSave)
            {
                _pending = SaveFiles.Read(SavePath, ReadSave, out string source);
                SaveFiles.Repair(SavePath, source);
            }

            LoadPrestige(_pending);
        }

        /// <summary>El jugador entra en la partida que se veía detrás del menú: desde ahora se guarda.</summary>
        internal void Enter()
        {
            _onlySeen = false;
            _nextAutosave = Time.time + autosaveInterval;
        }

        /// <summary>
        /// La habilidad de prestigio de este mapa: la suya o, si no tiene, la que se compró para él al acabar el anterior. Con
        /// <paramref name="data"/> null, la de una partida nueva.
        /// </summary>
        private void LoadPrestige(SaveData data)
        {
            PrestigeSkill bought = PrestigeSkill.None; // En el mapa anterior, para este.
            bool unlocked = data != null && data.prestigeUnlocked;
            if (DevCapture.Active)
            {
                unlocked |= Prestige.TryTakeCarried(Map, out PrestigeSkill carried);
                bought = unlocked ? carried : PrestigeSkill.None;
            }
            else if (!_untouchable && !Demo.Active)
            {
                GameMap map = Array.Find(GameMap.All, known => known.Scene == Map);
                if (map?.Previous != null && TryGetSummary(map.Previous.Scene, out Summary before))
                {
                    unlocked |= before.Finished;
                    bought = before.ForNext;
                }
            }

            PrestigeSkill own = Prestige.Parse(data?.prestige);
            Prestige.SetOwned(own != PrestigeSkill.None ? own : bought, Prestige.Parse(data?.nextPrestige), unlocked || own != PrestigeSkill.None || bought != PrestigeSkill.None);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (_upgrades != null)
            {
                _upgrades.Changed -= OnUpgradesChanged;
            }
        }

        private void OnApplicationQuit()
        {
            Save(false);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                Save(false);
            }
        }

        private void OnUpgradesChanged()
        {
            Save(false);
        }

        private void Update()
        {
            if (_upgrades == null && UpgradeSystem.Instance != null)
            {
                _upgrades = UpgradeSystem.Instance;
                _upgrades.Changed += OnUpgradesChanged;
            }

            switch (_state)
            {
                case LoadState.WaitingForCrowd:
                    TryStartRestore();
                    break;

                case LoadState.Restoring:
                    // Cuando el recuento ya incluye a los muertos restaurados: la luz salta a su hora.
                    if (Time.time - _restoreTime > 0.3f)
                    {
                        CityAtmosphere.Instance?.SnapToCurrent();
                        _state = LoadState.Done;
                    }

                    break;

                case LoadState.Done:
                    // Ya jugando y con el juego suelto: en los tirones de la carga el aviso se gastaría sin verse.
                    if ((_refunded || _fromDemo) && !_onlySeen && !GameFlow.Busy && !GameInput.MenuOpen && Time.unscaledDeltaTime < 0.1f)
                    {
                        Announce();
                    }

                    if (Time.time >= _nextAutosave)
                    {
                        Save(false);
                    }

                    break;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || _state != LoadState.Done || GameInput.AtMenu)
            {
                return;
            }

            if (keyboard.f5Key.wasPressedThisFrame)
            {
                Save(true);
            }
            else if (GameInput.DevKeys && keyboard.f9Key.wasPressedThisFrame && keyboard.shiftKey.isPressed)
            {
                DeleteSave();
                _savingPaused = true;
                ShowToast(Loc.T("Partida borrada: al volver a dar a Play empiezas de cero", "Save deleted: next time you press Play you start from scratch"));
            }
        }

        // ------------------------------------------------------------ Cargar

        private void TryStartRestore()
        {
            if (!CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Spawned <= 0
                || population.Alive != population.Spawned || SoulBank.Instance == null || UpgradeSystem.Instance == null)
            {
                return; // Aún no está todo listo (o la calle no está recién llenada).
            }

            if (_pending == null)
            {
                _state = LoadState.Done; // Partida nueva.
                return;
            }

            SaveData data = _pending;
            _pending = null;

            // Si cambió el tamaño de la población, se conserva la proporción de muertos.
            int dead = data.spawned > 0
                ? Mathf.RoundToInt((float)data.dead / data.spawned * population.Spawned)
                : data.dead;

            SoulBank.Instance.SuspendCounting(1f);
            CrowdCommands.KillSilently(dead, (uint)System.Environment.TickCount | 1u);
            if (data.tree < 1)
            {
                // Las mejoras del árbol de antes no valen en este (otros precios, niveles y nombres): vuelven todas las almas ganadas.
                _refunded = data.totalEarned > data.souls;
                data.souls = Math.Max(data.souls, data.totalEarned);
                data.upgrades = null;
            }

            UpgradeProgress progress = string.IsNullOrEmpty(data.upgrades) ? new UpgradeProgress() : UpgradeProgress.FromJson(data.upgrades);
            if (data.tree < 2)
            {
                double back = RefundRemoved(progress);
                data.souls += back;
                _refunded |= back > 0;
            }

            SoulBank.Instance.LoadState(data.souls, data.totalEarned);
            UpgradeSystem.Instance.LoadProgress(progress);

            if (SoulCollectFx.Instance != null)
            {
                SoulCollectFx.Instance.ResetFx();
                SoulCollectFx.Instance.SetMaxStreak(data.maxStreak);
            }

            DeathList.Instance?.LoadState(data.errands);
            CityLife.RestoreHuntKills(data.flockKills);
            GameEnding.Instance?.RestoreStats(data.stats);
            FindAnyObjectByType<FirstPersonPlayer>()?.ReturnTo(data.player);
            _restoreTime = Time.time;
            _state = LoadState.Restoring;
        }

        /// <summary>Quita de <paramref name="progress"/> lo que ya no está en el árbol y devuelve las almas que costó.</summary>
        private static double RefundRemoved(UpgradeProgress progress)
        {
            double back = 0;
            foreach ((string id, float baseCost, float costGrowth) in RemovedFromTree1)
            {
                int level = progress.GetLevel(id);
                if (level <= 0)
                {
                    continue;
                }

                for (int i = 0; i < level; i++)
                {
                    back += Math.Ceiling(baseCost * Math.Pow(costGrowth, i)); // Como UpgradeDefinition.CostAtLevel.
                }

                progress.SetLevel(id, 0);
            }

            return back;
        }

        /// <summary>Dice una vez que el árbol ha cambiado o que la partida viene de la demo.</summary>
        private void Announce()
        {
            if (_refunded)
            {
                _refunded = false;
                ShowToast(Loc.T("El árbol de mejoras ha cambiado: has recuperado almas", "The upgrade tree has changed: you got souls back"), 5f);
            }
            else if (Map == SaveFiles.OriginalMap)
            {
                _fromDemo = false;
                ShowToast(Loc.T("Sigues donde lo dejaste en la demo", "You pick up where you left off in the demo"), 5f);
            }
        }

        private static SaveData ReadSave(string path)
        {
            try
            {
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (data == null || data.version > CurrentVersion)
                {
                    Debug.LogWarning($"SaveGame: {path} no se puede leer (versión {data?.version}).");
                    return null;
                }

                return data;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"SaveGame: no se pudo leer {path}: {exception.Message}");
                return null;
            }
        }

        // ------------------------------------------------------------ Guardar

        /// <summary>Si en la partida ya ha pasado algo.</summary>
        private static bool HasProgress(SaveData data) =>
            data != null && (data.dead > 0 || data.totalEarned > 0 || data.souls > 0 || data.errands > 0);

        /// <summary>Guarda por última vez: lo que pase después no cuenta, hasta que se empiece otra (<see cref="DeleteSave"/>).</summary>
        internal void Hold()
        {
            Save(false);
            _held = true;
        }

        /// <summary>Guarda ahora. Con <paramref name="announce"/> lo dice en pantalla.</summary>
        public void Save(bool announce)
        {
            if (_untouchable || _onlySeen)
            {
                return;
            }

            if (_held)
            {
                if (announce)
                {
                    ShowToast(Loc.T("La partida ya se guardó a medianoche", "Your game was already saved at midnight"));
                }

                return;
            }

            if (_savingPaused && !announce)
            {
                return; // Tras Shift+F9 no se guarda solo (ni al parar): la próxima vez se empieza de cero.
            }

            _savingPaused = false; // F5 vuelve a guardar.
            _nextAutosave = Time.time + autosaveInterval;
            if (_state != LoadState.Done || SoulBank.Instance == null
                || !CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Spawned <= 0)
            {
                return; // Mientras se carga no se pisa la partida guardada.
            }

            var player = FindAnyObjectByType<FirstPersonPlayer>();
            var data = new SaveData
            {
                savedAt = DateTime.Now.ToString("o", CultureInfo.InvariantCulture),
                souls = SoulBank.Instance.Souls,
                totalEarned = SoulBank.Instance.TotalEarned,
                upgrades = UpgradeSystem.Instance != null ? UpgradeSystem.Instance.Progress.ToJson() : null,
                tree = CurrentTree,
                spawned = population.Spawned,
                dead = population.Dead,
                maxStreak = SoulCollectFx.Instance != null ? SoulCollectFx.Instance.MaxStreak : 0,
                errands = DeathList.Instance != null ? DeathList.Instance.Completed : 0,
                flockKills = CityLife.HuntKills,
                prestige = Prestige.Chosen != PrestigeSkill.None ? Prestige.Chosen.ToString() : null,
                nextPrestige = Prestige.ForNext != PrestigeSkill.None ? Prestige.ForNext.ToString() : null,
                prestigeUnlocked = Prestige.Unlocked,
                stats = GameEnding.Instance != null ? GameEnding.Instance.CaptureStats() : null,
                player = player != null ? player.CurrentPlace : default,
            };

            // Una partida vacía no pisa otra con progreso, salvo al volver a empezar a propósito. Solo se mira el disco si está vacía.
            if (!_startedOver && !HasProgress(data) && HasProgress(SaveFiles.Read(SavePath, ReadSave, out _)))
            {
                if (announce)
                {
                    ShowToast(Loc.T("Sin guardar: aún no hay nada nuevo y ya tienes una partida", "Not saved: nothing new yet and you already have a saved game"));
                }

                return;
            }

            try
            {
                SaveFiles.Write(SavePath, JsonUtility.ToJson(data, true));
                if (announce)
                {
                    ShowToast($"{Loc.T("Partida guardada", "Game saved")} ({DateTime.Now.ToString("HH:mm", Culture)})");
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"SaveGame: no se pudo guardar en {SavePath}: {exception.Message}");
                if (announce)
                {
                    ShowToast(Loc.T("No se pudo guardar", "Could not save"));
                }
            }
        }

        /// <summary>Borra la partida guardada de este mapa y su copia (al empezar otra desde el final, o con Shift+F9).</summary>
        public void DeleteSave()
        {
            _held = false;
            bool unlocked = Prestige.Unlocked;
            LoadPrestige(null); // Lo comprado en este mapa se va con sus almas; lo que se trajo del anterior, no.
            Prestige.SetOwned(Prestige.Chosen, PrestigeSkill.None, unlocked || Prestige.Unlocked);
            Prestige.Apply();
            if (_untouchable)
            {
                return;
            }

            _startedOver = true;
            Delete(Map);

            // La partida nueva se guarda en cuanto la calle esté llena otra vez.
            _nextAutosave = Time.time + 5f;
        }

        /// <summary>Borra la partida de un mapa y su copia sin estar en él (al empezar de cero desde el menú de inicio).</summary>
        public static void Delete(string map)
        {
            if (DevCapture.Active)
            {
                return;
            }

            string path = SaveFiles.PathFor(map);
            try
            {
                SaveFiles.Delete(path);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"SaveGame: no se pudo borrar {path}: {exception.Message}");
            }
        }

        // ------------------------------------------------------------ Aviso en pantalla

        private void ShowToast(string text, float seconds = 2.5f)
        {
            _toast = text;
            _toastSeconds = seconds;
            _toastTime = Time.time;
        }

        private void OnGUI()
        {
            float age = Time.time - _toastTime;
            if (string.IsNullOrEmpty(_toast) || age > _toastSeconds || Event.current.type != EventType.Repaint || FirstPersonPlayer.FreeCameraActive)
            {
                return;
            }

            float u = HudPainter.Unit;
            float alpha = Mathf.Clamp01((_toastSeconds - age) / 0.6f);
            float y = Screen.height - 112f * u;
            if (HudPainter.Begin())
            {
                HudPainter.Glow(new Vector2(0.5f * Screen.width, y + 12f * u), new Vector2(520f, 110f) * u, HudPainter.WithAlpha(HudPainter.Ink, 0.5f * alpha));
                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, y, Screen.width, 26f * u), _toast, 18f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, 0.9f * alpha), FontStyle.Italic);
        }
    }
}
