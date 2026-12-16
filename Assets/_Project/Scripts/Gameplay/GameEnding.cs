using System.Collections.Generic;
using System.Globalization;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Final (T14). Cuenta los datos de la partida y, cuando no queda nadie vivo (y han llegado las
    /// últimas almas), funde a negro, escribe unas líneas y enseña el resumen: tiempo, almas,
    /// muertes por tu mano y por la marca, cadena más larga, mayor masacre en un segundo, racha de
    /// almas, mejoras y cuándo cayó cada cuarto de la ciudad. Desde ahí se puede volver a empezar
    /// (la calle se llena otra vez y amanece) o seguir paseando por la calle vacía.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class GameEnding : MonoBehaviour
    {
        private enum Phase { Playing, Waiting, Sequence, Summary, Wandering, Restarting }

        private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");
        private static readonly float[] Quarters = { 0.25f, 0.5f, 0.75f, 1f };

        [Tooltip("Segundos tras la última muerte antes de empezar la secuencia (para ver caer al último y el rótulo de la noche).")]
        [SerializeField, Min(0f)] private float delayAfterLastDeath = 4f;

        [SerializeField, Min(0.1f)] private float fadeToBlackTime = 3.5f;

        // Datos de la partida.
        private float _runStart;
        private int _byYou;
        private int _byMark;
        private int _longestChain;
        private int _bestSecond;
        private readonly Queue<(float time, int count)> _recent = new Queue<(float, int)>();
        private int _recentSum;
        private readonly float[] _quarterTimes = new float[4];

        // Secuencia.
        private Phase _phase = Phase.Playing;
        private float _phaseTime;
        private float _lastDeathTime;
        private float _black;
        private CrowdBloodEventSystem _events;
        private string[] _summaryLines;
        private GUIStyle _bigStyle;
        private GUIStyle _lineStyle;
        private GUIStyle _statStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _hintStyle;
        private Texture2D _black1x1;

        public static GameEnding Instance { get; private set; }

        public bool IsOver => _phase != Phase.Playing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<GameEnding>() == null)
            {
                new GameObject(nameof(GameEnding)).AddComponent<GameEnding>();
            }
        }

        private void Awake()
        {
            Instance = this;
            _black1x1 = new Texture2D(1, 1);
            _black1x1.SetPixel(0, 0, Color.black);
            _black1x1.Apply();
            ResetStats();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            GameInput.Cinematic = false;
            Destroy(_black1x1);
        }

        /// <summary>Datos de la partida para guardarlos.</summary>
        [System.Serializable]
        public sealed class RunStats
        {
            public float runSeconds;
            public int byYou;
            public int byMark;
            public int longestChain;
            public int bestSecond;
            public float[] quarterTimes = new float[4];
        }

        public RunStats CaptureStats()
        {
            return new RunStats
            {
                runSeconds = Time.time - _runStart,
                byYou = _byYou,
                byMark = _byMark,
                longestChain = _longestChain,
                bestSecond = _bestSecond,
                quarterTimes = (float[])_quarterTimes.Clone(),
            };
        }

        public void RestoreStats(RunStats stats)
        {
            if (stats == null)
            {
                return;
            }

            _runStart = Time.time - stats.runSeconds;
            _byYou = stats.byYou;
            _byMark = stats.byMark;
            _longestChain = stats.longestChain;
            _bestSecond = stats.bestSecond;
            for (int i = 0; i < _quarterTimes.Length; i++)
            {
                _quarterTimes[i] = stats.quarterTimes != null && i < stats.quarterTimes.Length ? stats.quarterTimes[i] : -1f;
            }
        }

        private void ResetStats()
        {
            _runStart = Time.time;
            _byYou = 0;
            _byMark = 0;
            _longestChain = 0;
            _bestSecond = 0;
            _recent.Clear();
            _recentSum = 0;
            for (int i = 0; i < _quarterTimes.Length; i++)
            {
                _quarterTimes[i] = -1f;
            }
        }

        // ------------------------------------------------------------ Datos

        private void LateUpdate()
        {
            CountDeaths();
            TrackQuarters();
            UpdatePhase();
        }

        private void CountDeaths()
        {
            if (_events == null)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                _events = world != null && world.IsCreated ? world.GetExistingSystemManaged<CrowdBloodEventSystem>() : null;
                if (_events == null)
                {
                    return;
                }
            }

            NativeArray<CrowdBloodEvent> events = _events.GetEvents();
            int deaths = 0;
            for (int i = 0; i < events.Length; i++)
            {
                if (events[i].IsStain)
                {
                    continue;
                }

                deaths++;
                int generation = events[i].Generation;
                if (generation == 0)
                {
                    _byYou++;
                }
                else
                {
                    _byMark++;
                    _longestChain = Mathf.Max(_longestChain, generation);
                }
            }

            // Mayor masacre: muertes en la ventana del último segundo.
            float now = Time.time;
            if (deaths > 0)
            {
                _recent.Enqueue((now, deaths));
                _recentSum += deaths;
                _lastDeathTime = now;
            }

            while (_recent.Count > 0 && now - _recent.Peek().time > 1f)
            {
                _recentSum -= _recent.Dequeue().count;
            }

            _bestSecond = Mathf.Max(_bestSecond, _recentSum);
        }

        private void TrackQuarters()
        {
            float faded = GameHud.CityFadedFraction();
            for (int i = 0; i < Quarters.Length; i++)
            {
                if (_quarterTimes[i] < 0f && faded >= Quarters[i] - 1e-5f)
                {
                    _quarterTimes[i] = Time.time - _runStart;
                }
            }
        }

        // ------------------------------------------------------------ Secuencia

        private void UpdatePhase()
        {
            _phaseTime += Time.deltaTime;
            switch (_phase)
            {
                case Phase.Playing:
                    if (CrowdCommands.TryGetPopulation(out CrowdPopulation population) && population.Spawned > 0 && population.Alive == 0)
                    {
                        SetPhase(Phase.Waiting);
                    }

                    break;

                case Phase.Waiting:
                    // Que caiga el último, lleguen sus almas y se vea el rótulo de la noche.
                    bool soulsLanded = SoulCollectFx.Instance == null || SoulCollectFx.Instance.Pending <= 0;
                    if ((Time.time - _lastDeathTime >= delayAfterLastDeath && soulsLanded) || _phaseTime > delayAfterLastDeath + 6f)
                    {
                        BuildSummary();
                        GameInput.Cinematic = true;
                        GameInput.MenuOpen = true;
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                        SetPhase(Phase.Sequence);
                    }

                    break;

                case Phase.Sequence:
                    _black = Mathf.Clamp01(_phaseTime / fadeToBlackTime);
                    if (_phaseTime > fadeToBlackTime + 4.5f)
                    {
                        SetPhase(Phase.Summary);
                    }

                    break;

                case Phase.Summary:
                    _black = Mathf.Lerp(1f, 0.74f, Mathf.Clamp01(_phaseTime / 4f)); // Detrás asoma la calle vacía.
                    break;

                case Phase.Wandering:
                    _black = Mathf.Clamp01(1f - _phaseTime / 2f);
                    UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
                    if (keyboard != null && keyboard.enterKey.wasPressedThisFrame)
                    {
                        Restart();
                    }

                    break;

                case Phase.Restarting:
                    // Negro un instante mientras se llena la calle; luego amanece.
                    _black = _phaseTime < 0.8f ? 1f : Mathf.Clamp01(1f - (_phaseTime - 0.8f) / 2.5f);
                    if (_phaseTime > 3.3f)
                    {
                        SetPhase(Phase.Playing);
                    }

                    break;
            }
        }

        private void SetPhase(Phase phase)
        {
            _phase = phase;
            _phaseTime = 0f;
        }

        private void KeepWandering()
        {
            GameInput.Cinematic = false;
            GameInput.MenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SetPhase(Phase.Wandering);
        }

        private void Restart()
        {
            FindAnyObjectByType<CrowdSimulationBootstrap>()?.RespawnPopulation();
            SoulBank.Instance?.ResetSouls();
            UpgradeSystem.Instance?.LoadProgress(new UpgradeProgress());
            BloodStains.Instance?.Clear();
            SoulCollectFx.Instance?.ResetFx();
            CityAtmosphere.Instance?.ResetMilestones();
            DeathList.Instance?.ResetRun();
            TitleCard.Instance?.Show();
            SaveGame.Instance?.DeleteSave(); // Partida nueva: la vieja ya no vale.
            ResetStats();

            GameInput.Cinematic = false;
            GameInput.MenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SetPhase(Phase.Restarting);
        }

        private void BuildSummary()
        {
            float total = Time.time - _runStart;
            int upgradeLevels = 0;
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            if (upgrades != null && upgrades.Catalog != null)
            {
                foreach (UpgradeDefinition upgrade in upgrades.Catalog.Upgrades)
                {
                    upgradeLevels += upgrade != null ? upgrades.GetLevel(upgrade) : 0;
                }
            }

            CrowdCommands.TryGetPopulation(out CrowdPopulation population);
            double souls = SoulBank.Instance != null ? SoulBank.Instance.TotalEarned : 0;
            int streak = SoulCollectFx.Instance != null ? SoulCollectFx.Instance.MaxStreak : 0;

            var lines = new List<string>
            {
                $"Tiempo|{FormatTime(total)}",
                $"Almas recogidas|{GameHud.FormatAmount(souls)}",
                $"Muertos|{population.Spawned.ToString("N0", Spanish)}",
                $"Por tu mano|{_byYou.ToString("N0", Spanish)}",
                $"Por la marca|{_byMark.ToString("N0", Spanish)}",
                $"Cadena más larga|{(_longestChain > 0 ? _longestChain + (_longestChain == 1 ? " eslabón" : " eslabones") : "—")}",
                $"Mayor masacre|{_bestSecond.ToString("N0", Spanish)} en un segundo",
                $"Racha de almas|{streak.ToString("N0", Spanish)} seguidas",
                $"Encargos de la Lista|{(DeathList.Instance != null ? DeathList.Instance.Completed : 0).ToString("N0", Spanish)}",
                $"Niveles de mejora|{upgradeLevels.ToString("N0", Spanish)}",
            };

            string[] quarterNames = { "Un cuarto de la ciudad", "Media ciudad", "Tres cuartos", "Toda la ciudad" };
            for (int i = 0; i < Quarters.Length; i++)
            {
                if (_quarterTimes[i] >= 0f)
                {
                    lines.Add($"{quarterNames[i]}|{FormatTime(_quarterTimes[i])}");
                }
            }

            _summaryLines = lines.ToArray();
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int hours = total / 3600;
            int minutes = total / 60 % 60;
            int secs = total % 60;
            return hours > 0 ? $"{hours} h {minutes:00} min" : $"{minutes} min {secs:00} s";
        }

        // ------------------------------------------------------------ Pantalla

        private float _width;
        private float _height;

        private void OnGUI()
        {
            // Todo está medido para 900 de alto y crece con la pantalla.
            float scale = Mathf.Max(Screen.height / 900f, 0.5f);
            _width = Screen.width / scale;
            _height = Screen.height / scale;
            Matrix4x4 unscaled = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            DrawEnding();
            GUI.matrix = unscaled;
        }

        private void DrawEnding()
        {
            if (_phase == Phase.Wandering)
            {
                EnsureStyles();
                GUI.Label(new Rect(0f, _height - 64f, _width, 24f), "[Intro] volver a empezar", _hintStyle);
            }

            if (_black <= 0f && _phase != Phase.Sequence && _phase != Phase.Summary)
            {
                return;
            }

            GUI.depth = -100;
            EnsureStyles();
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _black);
            GUI.DrawTexture(new Rect(0f, 0f, _width, _height), _black1x1);
            GUI.color = previous;

            if (_phase == Phase.Sequence)
            {
                float start = fadeToBlackTime * 0.7f;
                DrawLine("La Gran Vía duerme.", _height * 0.4f, Fade(_phaseTime - start, 1.2f), _bigStyle);
                CrowdCommands.TryGetPopulation(out CrowdPopulation population);
                DrawLine($"{population.Spawned.ToString("N0", Spanish)} almas. Ni una sola queda en pie.",
                    _height * 0.4f + 60f, Fade(_phaseTime - start - 2f, 1.2f), _lineStyle);
            }
            else if (_phase == Phase.Summary)
            {
                DrawSummary(Fade(_phaseTime, 1f));
            }
        }

        private void DrawSummary(float alpha)
        {
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            float y = Mathf.Max(40f, _height * 0.12f);
            GUI.Label(new Rect(0f, y, _width, 50f), "La Gran Vía duerme", _bigStyle);
            y += 80f;

            const float columnWidth = 260f;
            float x = 0.5f * _width;
            foreach (string line in _summaryLines)
            {
                int split = line.IndexOf('|');
                _statStyle.alignment = TextAnchor.MiddleRight;
                _statStyle.normal.textColor = new Color(1f, 1f, 1f, 0.6f);
                GUI.Label(new Rect(x - columnWidth - 16f, y, columnWidth, 28f), line.Substring(0, split), _statStyle);
                _statStyle.alignment = TextAnchor.MiddleLeft;
                _statStyle.normal.textColor = new Color(0.82f, 0.9f, 1f);
                GUI.Label(new Rect(x + 16f, y, columnWidth + 80f, 28f), line.Substring(split + 1), _statStyle);
                y += 30f;
            }

            y += 30f;
            GUI.enabled = alpha > 0.6f;
            if (GUI.Button(new Rect(x - 250f, y, 230f, 44f), "Volver a empezar", _buttonStyle))
            {
                Restart();
            }

            if (GUI.Button(new Rect(x + 20f, y, 230f, 44f), "Seguir paseando", _buttonStyle))
            {
                KeepWandering();
            }

            GUI.enabled = true;
            GUI.Label(new Rect(0f, y + 56f, _width, 24f), "Si sigues paseando, la calle se queda vacía y a oscuras. [Intro] para volver a empezar.", _hintStyle);
            GUI.color = previous;
        }

        private static float Fade(float time, float duration) => Mathf.Clamp01(time / duration);

        private void DrawLine(string text, float y, float alpha, GUIStyle style)
        {
            if (alpha <= 0f)
            {
                return;
            }

            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(new Rect(0f, y, _width, 50f), text, style);
            GUI.color = previous;
        }

        private void EnsureStyles()
        {
            if (_bigStyle != null)
            {
                return;
            }

            Font serif = GameFonts.Serif;
            _bigStyle = new GUIStyle(GUI.skin.label) { font = serif, fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _bigStyle.normal.textColor = new Color(0.92f, 0.9f, 0.88f);
            _lineStyle = new GUIStyle(GUI.skin.label) { font = serif, fontSize = 22, alignment = TextAnchor.MiddleCenter };
            _lineStyle.normal.textColor = new Color(0.75f, 0.75f, 0.78f);
            _statStyle = new GUIStyle(GUI.skin.label) { font = serif, fontSize = 19 };
            _buttonStyle = new GUIStyle(GUI.skin.button) { font = serif, fontSize = 18 };
            _hintStyle = new GUIStyle(GUI.skin.label) { font = serif, fontSize = 14, alignment = TextAnchor.MiddleCenter };
            _hintStyle.normal.textColor = new Color(1f, 1f, 1f, 0.45f);
        }
    }
}
