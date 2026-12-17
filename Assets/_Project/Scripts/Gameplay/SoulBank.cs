using System;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Almas (T4): cada peatón que muere, por la causa que sea (siega, contagio, aura...), da
    /// <see cref="SoulsPerDeath"/> almas. Lee el recuento de muertos de la multitud cada frame y
    /// abona la diferencia, así que cualquier forma de matar futura cuenta sin tener que avisar aquí.
    ///
    /// Es el monedero del bucle incremental: las mejoras (T5–T6) gastan con <see cref="TrySpend"/>.
    /// Se crea sola al cargar la escena; no hace falta añadirla a mano.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public sealed class SoulBank : MonoBehaviour
    {
        [Tooltip("Almas que da cada muerte. Lo subirán las mejoras.")]
        [SerializeField] private double soulsPerDeath = 1;

        private int _lastSpawned = -1;
        private int _lastDead;
        private float _suspendUntil = -1f;

        public static SoulBank Instance { get; private set; }

        /// <summary>Almas disponibles para gastar.</summary>
        public double Souls { get; private set; }

        /// <summary>Almas ganadas en toda la partida (no baja al gastar).</summary>
        public double TotalEarned { get; private set; }

        public double SoulsPerDeath
        {
            get => soulsPerDeath;
            set => soulsPerDeath = Math.Max(0, value);
        }

        /// <summary>Por cuánto se multiplican las almas de cada muerte (sellos y frenesí de <see cref="DeathList"/>).</summary>
        public double Multiplier { get; set; } = 1;

        /// <summary>Almas que da ahora mismo una muerte, con todo.</summary>
        public double EffectiveSoulsPerDeath => soulsPerDeath * Multiplier;

        /// <summary>Se lanza al ganar almas, con la cantidad ganada.</summary>
        public event Action<double> SoulsGained;

        /// <summary>Se lanza cada vez que cambian las almas disponibles (al ganar o gastar).</summary>
        public event Action<double> SoulsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<SoulBank>() != null)
            {
                return;
            }

            new GameObject(nameof(SoulBank)).AddComponent<SoulBank>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (!CrowdCommands.TryGetPopulation(out CrowdPopulation population))
            {
                return;
            }

            if (population.Spawned != _lastSpawned)
            {
                // Población nueva (o regenerada): se empieza a contar desde aquí, sin abonar nada.
                _lastSpawned = population.Spawned;
                _lastDead = population.Dead;
                return;
            }

            int newDeaths = population.Dead - _lastDead;
            _lastDead = population.Dead;
            if (Time.time < _suspendUntil)
            {
                return; // Restaurando una partida: esas muertes ya se cobraron.
            }

            if (newDeaths > 0)
            {
                Add(newDeaths * EffectiveSoulsPerDeath);
            }
        }

        public void Add(double amount)
        {
            if (amount <= 0)
            {
                return;
            }

            Souls += amount;
            TotalEarned += amount;
            SoulsGained?.Invoke(amount);
            SoulsChanged?.Invoke(Souls);
        }

        /// <summary>Gasta <paramref name="amount"/> almas si las hay. Devuelve false (y no gasta nada) si no llegan.</summary>
        /// <summary>Restaura las almas de una partida guardada.</summary>
        public void LoadState(double souls, double totalEarned)
        {
            Souls = Math.Max(0, souls);
            TotalEarned = Math.Max(Souls, totalEarned);
            SoulsChanged?.Invoke(Souls);
        }

        /// <summary>Durante unos segundos las muertes no dan almas (al restaurar la calle de una partida guardada).</summary>
        public void SuspendCounting(float seconds)
        {
            _suspendUntil = Time.time + seconds;
        }

        /// <summary>Vuelve a cero (otra partida).</summary>
        public void ResetSouls()
        {
            Souls = 0;
            TotalEarned = 0;
            SoulsChanged?.Invoke(Souls);
        }

        public bool TrySpend(double amount)
        {
            if (amount < 0 || amount > Souls)
            {
                return false;
            }

            Souls -= amount;
            SoulsChanged?.Invoke(Souls);
            return true;
        }
    }
}
