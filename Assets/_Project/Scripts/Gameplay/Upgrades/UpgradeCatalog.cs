using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>Valor de partida de un <see cref="UpgradeStat"/> sin ninguna mejora comprada.</summary>
    [Serializable]
    public struct UpgradeStatBase
    {
        public UpgradeStat stat;
        public float value;
    }

    /// <summary>
    /// Todas las mejoras del juego y los valores de partida del jugador (T5). Es la única fuente
    /// de verdad de esos valores: <see cref="UpgradeSystem"/> los aplica a la siega y a las almas.
    /// Se carga desde Resources con el nombre <see cref="ResourcePath"/>.
    /// </summary>
    [CreateAssetMenu(fileName = "UpgradeCatalog", menuName = "Gran Vía/Catálogo de mejoras")]
    public sealed class UpgradeCatalog : ScriptableObject
    {
        public const string ResourcePath = "UpgradeCatalog";

        /// <summary>El árbol nuevo, en pruebas: solo en la escena del laboratorio (ver <see cref="Laboratorio"/>).</summary>
        public const string LabResourcePath = "UpgradeCatalogLab";

        [SerializeField] private List<UpgradeStatBase> baseStats = new List<UpgradeStatBase>
        {
            new UpgradeStatBase { stat = UpgradeStat.ScytheRadius, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.ScytheCooldown, value = 0.8f },
            new UpgradeStatBase { stat = UpgradeStat.SoulsPerDeath, value = 1f },
            new UpgradeStatBase { stat = UpgradeStat.HoldToReap, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.ContagionChance, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.ContagionRadius, value = 1.6f },
            new UpgradeStatBase { stat = UpgradeStat.ContagionDelayScale, value = 1f },
            new UpgradeStatBase { stat = UpgradeStat.ContagionChain, value = 2f },
            new UpgradeStatBase { stat = UpgradeStat.AuraRadius, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.AuraInterval, value = 2.5f },
            new UpgradeStatBase { stat = UpgradeStat.ShadowDuration, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.ShadowRadius, value = 4f },
            new UpgradeStatBase { stat = UpgradeStat.ShadowCooldown, value = 20f },
            new UpgradeStatBase { stat = UpgradeStat.ReapEcho, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.ShadowKillInterval, value = 0.3f },
            new UpgradeStatBase { stat = UpgradeStat.AuraVictims, value = 1f },
            new UpgradeStatBase { stat = UpgradeStat.MoveSpeed, value = 1f },
            new UpgradeStatBase { stat = UpgradeStat.Pistol, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.Smg, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.Grenades, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.BulletPierce, value = 0f },
            new UpgradeStatBase { stat = UpgradeStat.ReloadScale, value = 1f },
            new UpgradeStatBase { stat = UpgradeStat.BlastRadius, value = 4f },
            new UpgradeStatBase { stat = UpgradeStat.CursedRounds, value = 0f },
        };

        [SerializeField] private List<UpgradeDefinition> upgrades = new List<UpgradeDefinition>();

        public IReadOnlyList<UpgradeDefinition> Upgrades => upgrades;

        public float BaseValue(UpgradeStat stat)
        {
            foreach (UpgradeStatBase entry in baseStats)
            {
                if (entry.stat == stat)
                {
                    return entry.value;
                }
            }

            return DefaultBase(stat);
        }

        /// <summary>Base de los valores que no están en la lista (assets antiguos): nunca 0 donde 0 rompería algo.</summary>
        private static float DefaultBase(UpgradeStat stat)
        {
            return stat switch
            {
                UpgradeStat.ScytheCooldown => 0.8f,
                UpgradeStat.SoulsPerDeath => 1f,
                UpgradeStat.ContagionDelayScale => 1f,
                UpgradeStat.ShadowKillInterval => 0.3f,
                UpgradeStat.AuraVictims => 1f,
                UpgradeStat.MoveSpeed => 1f,
                UpgradeStat.ReloadScale => 1f,
                UpgradeStat.BlastRadius => 4f,
                UpgradeStat.MeleeTime => 1f,
                UpgradeStat.MagazineScale => 1f,
                UpgradeStat.MagicWait => 1f,
                _ => 0f,
            };
        }

        public UpgradeDefinition Find(string id)
        {
            foreach (UpgradeDefinition upgrade in upgrades)
            {
                if (upgrade != null && upgrade.Id == id)
                {
                    return upgrade;
                }
            }

            return null;
        }

        private void OnValidate()
        {
            var seen = new HashSet<string>();
            foreach (UpgradeDefinition upgrade in upgrades)
            {
                if (upgrade != null && !seen.Add(upgrade.Id))
                {
                    Debug.LogWarning($"{name}: hay dos mejoras con el id '{upgrade.Id}'.", this);
                }
            }
        }
    }
}
