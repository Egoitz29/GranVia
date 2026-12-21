#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>
    /// Depuración de las mejoras (solo en el editor y en builds de desarrollo) hasta que exista el
    /// árbol de mejoras (T6):
    ///  - U: +100 almas.  Shift + U: +10.000.
    ///  - Ctrl + 1…9: compra un nivel de la mejora con ese número (con Shift, de la 10 a la 18).
    /// Con <see cref="DeathDebugControls.ShowText"/>, muestra arriba a la derecha la lista de mejoras con su nivel, coste y estado.
    /// Se crea sola al cargar la escena.
    /// </summary>
    public sealed class UpgradeDebugControls : MonoBehaviour
    {
        private static readonly Key[] NumberKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9,
        };

        private readonly StringBuilder _text = new StringBuilder();
        private GUIStyle _style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            new GameObject(nameof(UpgradeDebugControls)).AddComponent<UpgradeDebugControls>();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.uKey.wasPressedThisFrame && SoulBank.Instance != null)
            {
                SoulBank.Instance.Add(keyboard.shiftKey.isPressed ? 10000 : 100);
            }

            if (upgrades == null || upgrades.Catalog == null || !keyboard.ctrlKey.isPressed)
            {
                return;
            }

            // Con Shift, las mejoras de la 10 a la 18.
            int offset = keyboard.shiftKey.isPressed ? NumberKeys.Length : 0;
            for (int i = 0; i < NumberKeys.Length && offset + i < upgrades.Catalog.Upgrades.Count; i++)
            {
                if (keyboard[NumberKeys[i]].wasPressedThisFrame)
                {
                    upgrades.TryBuy(upgrades.Catalog.Upgrades[offset + i]);
                }
            }
        }

        private void OnGUI()
        {
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            if (!DeathDebugControls.ShowText || upgrades == null || upgrades.Catalog == null || GameInput.MenuOpen || DevCapture.Active)
            {
                return;
            }

            _text.Clear();
            _text.AppendLine("[U] +100 almas   [Shift+U] +10.000   [Ctrl+nº] comprar (10-18: Ctrl+Shift+nº)");
            for (int i = 0; i < upgrades.Catalog.Upgrades.Count; i++)
            {
                UpgradeDefinition upgrade = upgrades.Catalog.Upgrades[i];
                if (upgrade == null)
                {
                    continue;
                }

                int level = upgrades.GetLevel(upgrade);
                string levelText = upgrade.HasMaxLevel ? $"{level}/{upgrade.MaxLevel}" : level.ToString();
                string state = upgrades.GetAvailability(upgrade) switch
                {
                    UpgradeAvailability.Maxed => "máximo",
                    UpgradeAvailability.Locked => "bloqueada",
                    UpgradeAvailability.NotEnoughSouls => $"{GameHud.FormatAmount(upgrades.GetCost(upgrade))} almas (faltan)",
                    _ => $"{GameHud.FormatAmount(upgrades.GetCost(upgrade))} almas",
                };
                _text.AppendLine($"{i + 1}. {upgrade.DisplayName}  nv {levelText}  — {state}");
            }

            _text.Append($"Radio {upgrades.GetStat(UpgradeStat.ScytheRadius):0.0} m · " +
                         $"recarga {upgrades.GetStat(UpgradeStat.ScytheCooldown):0.00} s · " +
                         $"almas/muerte {upgrades.GetStat(UpgradeStat.SoulsPerDeath):0} · " +
                         $"crítico {100f * upgrades.GetStat(UpgradeStat.CritChance):0} %\n" +
                         $"Marca {100f * upgrades.GetStat(UpgradeStat.ContagionChance):0} % · " +
                         $"alcance {upgrades.GetStat(UpgradeStat.ContagionRadius):0.0} m · " +
                         $"tiempo x{upgrades.GetStat(UpgradeStat.ContagionDelayScale):0.00} · " +
                         $"generaciones {upgrades.GetStat(UpgradeStat.ContagionChain):0}");

            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperRight };
            GUI.Label(new Rect(Screen.width - 612f, 52f, 600f, 200f), _text.ToString(), _style);
        }
    }
}
#endif
