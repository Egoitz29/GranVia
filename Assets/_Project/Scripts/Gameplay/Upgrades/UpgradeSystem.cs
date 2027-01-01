using System;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>Por qué se puede o no se puede comprar una mejora.</summary>
    public enum UpgradeAvailability
    {
        Available = 0,
        Maxed = 1,
        Locked = 2,
        NotEnoughSouls = 3,

        /// <summary>En la demo: el siguiente nivel solo está en el juego completo.</summary>
        FullGame = 4,
    }

    /// <summary>
    /// Une datos y progreso (T5): calcula costes y valores finales, compra mejoras gastando almas
    /// de <see cref="SoulBank"/> y aplica los valores a la siega (<see cref="ScytheAttack"/>) y a las
    /// almas por muerte. Lo usará el árbol de mejoras (T6).
    ///
    /// Carga <see cref="UpgradeCatalog"/> de Resources (en el laboratorio, el suyo). Se crea sola al cargar la escena.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class UpgradeSystem : MonoBehaviour
    {
        private UpgradeCatalog _catalog;
        private ScytheAttack _scythe;
        private SoulBank _bank;
        private FirstPersonPlayer _player;
        private bool _applied;
        private float _nextApplyAttempt;

        public static UpgradeSystem Instance { get; private set; }

        public UpgradeCatalog Catalog => _catalog;

        public UpgradeProgress Progress { get; private set; } = new UpgradeProgress();

        /// <summary>Se lanza al comprar una mejora o cargar otro progreso.</summary>
        public event Action Changed;

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<UpgradeSystem>() != null)
            {
                return;
            }

            new GameObject(nameof(UpgradeSystem)).AddComponent<UpgradeSystem>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            string path = Laboratorio.Active ? UpgradeCatalog.LabResourcePath : UpgradeCatalog.ResourcePath;
            _catalog = Resources.Load<UpgradeCatalog>(path);
            if (_catalog == null)
            {
                Debug.LogError($"{nameof(UpgradeSystem)}: no hay ningún {nameof(UpgradeCatalog)} en Resources/{path}.", this);
            }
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
            // La siega y el monedero se crean solos al cargar la escena, en un orden que no se
            // controla: se aplica en cuanto existen.
            if (!_applied && Time.unscaledTime >= _nextApplyAttempt)
            {
                _nextApplyAttempt = Time.unscaledTime + 0.25f;
                ApplyStats();
            }
        }

        // ------------------------------------------------------------ Consultas

        public int GetLevel(UpgradeDefinition upgrade) => upgrade != null ? Progress.GetLevel(upgrade.Id) : 0;

        /// <summary>Almas que cuesta el siguiente nivel de <paramref name="upgrade"/>.</summary>
        public double GetCost(UpgradeDefinition upgrade) => upgrade.CostAtLevel(GetLevel(upgrade));

        public bool MeetsRequirements(UpgradeDefinition upgrade)
        {
            foreach (UpgradeRequirement requirement in upgrade.Requirements)
            {
                if (requirement.upgrade != null && GetLevel(requirement.upgrade) < requirement.minLevel)
                {
                    return false;
                }
            }

            return true;
        }

        public UpgradeAvailability GetAvailability(UpgradeDefinition upgrade)
        {
            if (Prestige.IsSkill(upgrade))
            {
                return UpgradeAvailability.Locked; // Las habilidades de prestigio se compran en su pestaña (PrestigeMenu).
            }

            if (upgrade.IsMaxed(GetLevel(upgrade)))
            {
                return UpgradeAvailability.Maxed;
            }

            if (Demo.Blocks(upgrade, GetLevel(upgrade)))
            {
                return UpgradeAvailability.FullGame;
            }

            if (!MeetsRequirements(upgrade))
            {
                return UpgradeAvailability.Locked;
            }

            double souls = SoulBank.Instance != null ? SoulBank.Instance.Souls : 0;
            return souls < GetCost(upgrade) ? UpgradeAvailability.NotEnoughSouls : UpgradeAvailability.Available;
        }

        /// <summary>Valor final de <paramref name="stat"/>: la base con todas las mejoras compradas (sumas y luego productos).</summary>
        public float GetStat(UpgradeStat stat) => ComputeStat(stat, null, 0);

        /// <summary>El charco de sombra ya ha evolucionado en la Oleada negra y no se puede lanzar. Con la bandada sola, sigue.</summary>
        internal bool ShadowEvolved => GetStat(UpgradeStat.FlockCharge) >= 1f;

        /// <summary>Valor que tendría el stat de <paramref name="upgrade"/> si se comprara un nivel más.</summary>
        public float PreviewNextLevel(UpgradeDefinition upgrade) => ComputeStat(upgrade.Stat, upgrade, GetLevel(upgrade) + 1);

        private float ComputeStat(UpgradeStat stat, UpgradeDefinition overridden, int overriddenLevel)
        {
            if (_catalog == null)
            {
                return 0f;
            }

            float added = _catalog.BaseValue(stat);
            float factor = 1f;
            foreach (UpgradeDefinition upgrade in _catalog.Upgrades)
            {
                if (upgrade == null || upgrade.Stat != stat)
                {
                    continue;
                }

                float effect = upgrade.EffectAtLevel(upgrade == overridden ? overriddenLevel : GetLevel(upgrade));
                if (upgrade.Mode == UpgradeEffectMode.Multiply)
                {
                    factor *= effect;
                }
                else
                {
                    added += effect;
                }
            }

            return added * factor;
        }

        // ------------------------------------------------------------ Acciones

        /// <summary>Compra un nivel si se puede: gasta las almas, sube el nivel y aplica los valores.</summary>
        public bool TryBuy(UpgradeDefinition upgrade)
        {
            if (upgrade == null || GetAvailability(upgrade) != UpgradeAvailability.Available
                || !SoulBank.Instance.TrySpend(GetCost(upgrade)))
            {
                return false;
            }

            Progress.SetLevel(upgrade.Id, GetLevel(upgrade) + 1);
            ApplyStats();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Pone una mejora a un nivel sin gastar ni devolver almas (el laboratorio, para probar).</summary>
        public void SetLevel(UpgradeDefinition upgrade, int level)
        {
            if (upgrade == null)
            {
                return;
            }

            level = Mathf.Max(0, upgrade.HasMaxLevel ? Mathf.Min(level, upgrade.MaxLevel) : level);
            Progress.SetLevel(upgrade.Id, level);
            ApplyStats();
            Changed?.Invoke();
        }

        /// <summary>Sustituye el progreso (p. ej. al cargar una partida) y aplica sus valores.</summary>
        public void LoadProgress(UpgradeProgress progress)
        {
            Progress = progress ?? new UpgradeProgress();
            ApplyStats();
            Changed?.Invoke();
        }

        /// <summary>Lleva los valores finales a los sistemas que los usan.</summary>
        private void ApplyStats()
        {
            if (_catalog == null)
            {
                return;
            }

            if (_scythe == null)
            {
                _scythe = FindAnyObjectByType<ScytheAttack>();
            }

            if (_bank == null)
            {
                _bank = SoulBank.Instance;
            }

            float magicWait = GetStat(UpgradeStat.MagicWait);
            int magicPower = Mathf.RoundToInt(GetStat(UpgradeStat.MagicPower));
            int handVictims = Mathf.RoundToInt(GetStat(UpgradeStat.HandVictims));
            if (_scythe != null)
            {
                _scythe.Radius = GetStat(UpgradeStat.ScytheRadius);
                _scythe.Cooldown = GetStat(UpgradeStat.ScytheCooldown) * GetStat(UpgradeStat.MeleeTime);
                _scythe.ExtraReach = GetStat(UpgradeStat.MeleeReach);

                // Con 1 víctima (la mano sin comprar) la zona no cuenta: empieza a sumar con la mano mejorada.
                _scythe.HandVictims = handVictims > 1 ? handVictims + magicPower : handVictims;
                _scythe.HandCooldown = GetStat(UpgradeStat.ScytheCooldown) * magicWait;
                _scythe.HoldToReap = GetStat(UpgradeStat.HoldToReap) >= 1f;
            }

            if (_bank != null)
            {
                _bank.SoulsPerDeath = GetStat(UpgradeStat.SoulsPerDeath);
            }

            bool contagionApplied = CrowdCommands.SetContagionUpgrades(
                GetStat(UpgradeStat.ContagionChance),
                GetStat(UpgradeStat.ContagionRadius),
                GetStat(UpgradeStat.ContagionDelayScale));

            if (DeathAura.Instance != null)
            {
                DeathAura.Instance.Radius = GetStat(UpgradeStat.AuraRadius);
                DeathAura.Instance.Interval = GetStat(UpgradeStat.AuraInterval);
                DeathAura.Instance.VictimsPerPulse = Mathf.RoundToInt(GetStat(UpgradeStat.AuraVictims));
            }

            if (ShadowPower.Instance != null)
            {
                // Lanzar la bandada (la Oleada negra) es la evolución del charco: al comprarla, ocupa su lugar.
                ShadowPower.Instance.Duration = ShadowEvolved ? 0f : GetStat(UpgradeStat.ShadowDuration);
                ShadowPower.Instance.Radius = GetStat(UpgradeStat.ShadowRadius) + magicPower;
                ShadowPower.Instance.Cooldown = GetStat(UpgradeStat.ShadowCooldown) * magicWait;
                ShadowPower.Instance.KillInterval = GetStat(UpgradeStat.ShadowKillInterval);
            }

            if (Arsenal.Instance != null)
            {
                Arsenal.Instance.ApplyUnlocks(new Arsenal.Unlocks
                {
                    Pistol = GetStat(UpgradeStat.Pistol) >= 1f,
                    Smg = GetStat(UpgradeStat.Smg) >= 1f,
                    Grenades = Mathf.RoundToInt(GetStat(UpgradeStat.Grenades)),
                    Knife = GetStat(UpgradeStat.Knife) >= 1f,
                    Chainsaw = GetStat(UpgradeStat.Chainsaw) >= 1f,
                    Minigun = GetStat(UpgradeStat.Minigun) >= 1f,
                    Launcher = GetStat(UpgradeStat.Launcher) >= 1f,
                    SoulMagnet = GetStat(UpgradeStat.SoulMagnet) >= 1f,
                    ScytheBoomerang = Mathf.RoundToInt(GetStat(UpgradeStat.ScytheBoomerang)),
                    PlagueStaff = GetStat(UpgradeStat.PlagueStaff) >= 1f,
                });
                Arsenal.Instance.MeleeTime = GetStat(UpgradeStat.MeleeTime);
                Arsenal.Instance.MeleeReach = GetStat(UpgradeStat.MeleeReach);
                Arsenal.Instance.MagazineScale = GetStat(UpgradeStat.MagazineScale);
                Arsenal.Instance.MagicWait = magicWait;
                Arsenal.Instance.MagicPower = magicPower;
                Arsenal.Instance.Pierce = Mathf.RoundToInt(GetStat(UpgradeStat.BulletPierce));
                Arsenal.Instance.ReloadScale = GetStat(UpgradeStat.ReloadScale);
                Arsenal.Instance.BlastRadius = GetStat(UpgradeStat.BlastRadius);
                Arsenal.Instance.CursedLevel = Mathf.RoundToInt(GetStat(UpgradeStat.CursedRounds));
            }

            CityLife.ApplyUpgrade(Mathf.RoundToInt(GetStat(UpgradeStat.FlockCrows)), magicWait, magicPower);
            CityLife.ApplyCharge(Mathf.RoundToInt(GetStat(UpgradeStat.FlockCharge)), magicWait, magicPower);

            if (DeathAbilities.Instance != null)
            {
                DeathAbilities.Instance.Apply(Mathf.RoundToInt(GetStat(UpgradeStat.ColdBreath)), Mathf.RoundToInt(GetStat(UpgradeStat.DanseMacabre)),
                    Mathf.RoundToInt(GetStat(UpgradeStat.FinalHour)), magicWait, magicPower);
            }

            Prestige.Apply();

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            if (_player != null)
            {
                _player.SpeedMultiplier = GetStat(UpgradeStat.MoveSpeed);
            }

            _applied = _scythe != null && _bank != null && contagionApplied && DeathAura.Instance != null && ShadowPower.Instance != null
                       && _player != null && Arsenal.Instance != null && DeathAbilities.Instance != null;
        }
    }
}
