using System.Collections.Generic;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Lleva las habilidades de prestigio (<see cref="Prestige"/>) que hacen algo cada fotograma y cuenta los muertos por minuto, para
    /// compararlas. En prueba: solo la crea <see cref="Laboratorio"/>.
    /// </summary>
    internal sealed class PrestigeRunner : MonoBehaviour
    {
        private const float RateWindow = 60f;

        private readonly Queue<(float time, int kills)> _recent = new Queue<(float, int)>();
        private int _lastDead = -1;
        private float _clock; // Segundos jugados desde la última puesta a cero (con el panel abierto no corre).
        private int _recentKills;

        public static PrestigeRunner Instance { get; private set; }

        /// <summary>Muertos desde la última puesta a cero, y los que más han caído en un fotograma.</summary>
        public int Kills { get; private set; }

        public int MostAtOnce { get; private set; }

        /// <summary>Muertos por minuto en el último minuto de juego.</summary>
        public float PerMinute => _recentKills * 60f / Mathf.Clamp(_clock, 5f, RateWindow);

        public MoonBlade Moon { get; } = new MoonBlade();

        public SentenceSkill Sentence { get; } = new SentenceSkill();

        public WanderSkill Wander { get; } = new WanderSkill();

        public DownpourSkill Downpour { get; } = new DownpourSkill();

        public ChoirSkill Choir { get; } = new ChoirSkill();

        public RumorSkill Rumor { get; } = new RumorSkill();

        public PowderSkill Powder { get; } = new PowderSkill();

        public CanalSkill Canal { get; } = new CanalSkill();

        public SplinterSkill Splinter { get; } = new SplinterSkill();

        public TracaSkill Traca { get; } = new TracaSkill();

        public TagSkill Tag { get; } = new TagSkill();

        public RisenSkill Risen { get; } = new RisenSkill();

        public AbyssSkill Abyss { get; } = new AbyssSkill();

        public StringsSkill Strings { get; } = new StringsSkill();

        public RosarySkill Rosary { get; } = new RosarySkill();

        public SaintsSkill Saints { get; } = new SaintsSkill();

        public DaggerSkill Daggers { get; } = new DaggerSkill();

        public PatternSkill Pattern { get; } = new PatternSkill();

        internal static void CreateInstance()
        {
            if (Instance == null)
            {
                new GameObject(nameof(PrestigeRunner)).AddComponent<PrestigeRunner>();
            }
        }

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Sentence.Dispose();
                Instance = null;
                Prestige.Forget();
            }
        }

        public void ResetCount()
        {
            Kills = 0;
            MostAtOnce = 0;
            _clock = 0f;
            _recentKills = 0;
            _recent.Clear();
        }

        /// <summary>Se cambia de habilidad, o se llena la calle otra vez: lo que hubiera a medias se olvida.</summary>
        public void Drop()
        {
            Moon.Drop();
            Sentence.Drop();
            Wander.Drop();
            Downpour.Drop();
            Choir.Drop();
            Rumor.Drop();
            Powder.Drop();
            Canal.Drop();
            Splinter.Drop();
            Traca.Drop();
            Tag.Drop();
            Risen.Drop();
            Abyss.Drop();
            Strings.Drop();
            Rosary.Drop();
            Saints.Drop();
            Daggers.Drop();
            Pattern.Drop();
            Arsenal.Instance?.Knife?.DropMarks();
            BlackHole.CloseAll();
            ResetCount();
        }

        /// <summary>Cómo va la habilidad ahora mismo, para el letrero.</summary>
        public string Status() => Prestige.Current switch
        {
            PrestigeSkill.Sentence => Sentence.Status,
            PrestigeSkill.Wander => Wander.Status,
            PrestigeSkill.Downpour => Downpour.Status,
            PrestigeSkill.Choir => Choir.Status,
            PrestigeSkill.Rumor => Rumor.Status,
            PrestigeSkill.Powder => Powder.Status,
            PrestigeSkill.Canal => Canal.Status,
            PrestigeSkill.Splinter => Splinter.Status,
            PrestigeSkill.Traca => Traca.Status,
            PrestigeSkill.Tag => Tag.Status,
            PrestigeSkill.FullMoon => Moon.Status,
            PrestigeSkill.Risen => Risen.Status,
            PrestigeSkill.Abyss => Abyss.Status,
            PrestigeSkill.Strings => Strings.Status,
            PrestigeSkill.Rosary => Rosary.Status,
            PrestigeSkill.Saints => Saints.Status,
            PrestigeSkill.Daggers => Daggers.Status,
            PrestigeSkill.Pattern => Pattern.Status,
            PrestigeSkill.Trumpet when Arsenal.Instance != null && Arsenal.Instance.Launcher != null => BlackHole.Current != null ? $"Tragados: {BlackHole.Current.Swallowed} · tírale más granadas" : Arsenal.Instance.Launcher.TrumpetNext ? "La próxima es la trompeta" : "Cargando la trompeta",
            PrestigeSkill.Amen when Arsenal.Instance != null && Arsenal.Instance.Minigun != null => Arsenal.Instance.Minigun.AmenHeat >= 1f ? "Rayo" : $"Cañones: {Arsenal.Instance.Minigun.AmenHeat * 100f:0} %",
            PrestigeSkill.NoBrakes when Arsenal.Instance != null && Arsenal.Instance.Chainsaw != null => $"Velocidad: {Arsenal.Instance.Chainsaw.RideSpeed:0.0} m/s{(Arsenal.Instance.Chainsaw.RideShare >= Chainsaw.SkidShare ? " · suelta y derrapas" : string.Empty)}",
            PrestigeSkill.Visit when Arsenal.Instance != null && Arsenal.Instance.Knife != null => $"Visitas seguidas: {Arsenal.Instance.Knife.Visits}",
            _ => string.Empty,
        };

        private void Update()
        {
            if (!GameInput.MenuOpen)
            {
                _clock += Time.deltaTime;
            }

            Arsenal arsenal = Arsenal.Instance;
            if (arsenal == null || arsenal.View == null || arsenal.Player == null)
            {
                return;
            }

            Sentence.Tick(arsenal);
            Wander.Tick(arsenal);
            Downpour.Tick(arsenal);
            Rumor.Tick(arsenal);
            Powder.Tick(arsenal);
            Canal.Tick(arsenal);
            Splinter.Tick(arsenal);
            Traca.Tick(arsenal);
            Tag.Tick(arsenal);
            Moon.Tick(arsenal);
            Risen.Tick(arsenal);
            Abyss.Tick(arsenal);
            Saints.Tick(arsenal);
            Daggers.Tick(arsenal);
            Pattern.Tick(arsenal);
        }

        private void LateUpdate()
        {
            ReadDeaths();
            Arsenal arsenal = Arsenal.Instance;
            if (arsenal != null && arsenal.View != null && arsenal.Player != null)
            {
                Choir.Tick(arsenal); // Con la cámara ya en su sitio: van con ella.
                Strings.Tick(arsenal);
                Rosary.Tick(arsenal);
            }
        }

        /// <summary>Lo mismo que cuentan las almas y el marcador. En los avisos de sangre no salen todos los muertos.</summary>
        private void ReadDeaths()
        {
            if (!CrowdCommands.TryGetPopulation(out CrowdPopulation population))
            {
                return;
            }

            int kills = _lastDead >= 0 ? population.Dead - _lastDead : 0; // Con la calle recién llenada sale negativo: no cuenta.
            _lastDead = population.Dead;
            if (kills > 0)
            {
                Kills += kills;
                MostAtOnce = Mathf.Max(MostAtOnce, kills);
                _recentKills += kills;
                _recent.Enqueue((_clock, kills));
                Moon.Killed(kills);
                Sentence.Killed(kills);
                Choir.Killed(kills);
            }

            while (_recent.Count > 0 && _recent.Peek().time < _clock - RateWindow)
            {
                _recentKills -= _recent.Dequeue().kills;
            }
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Repaint && !GameInput.MenuOpen && HudPainter.Begin())
            {
                Sentence.Draw();
                Wander.Draw();
                HudPainter.End();
                Sentence.DrawCount();
                Wander.DrawCount();
            }
        }
    }
}
