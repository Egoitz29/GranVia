using System.Globalization;
using System.Text;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>Textos de las mejoras: valores en palabras, números romanos y el resumen de poderes.</summary>
    public static class UpgradeText
    {
        public static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

        private static readonly int[] RomanValues = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
        private static readonly string[] RomanSymbols = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };

        /// <summary>Nivel en números romanos (I, II, III...); a partir de 4000, en cifras.</summary>
        public static string Roman(int value)
        {
            if (value <= 0 || value >= 4000)
            {
                return value.ToString(Spanish);
            }

            var text = new StringBuilder();
            for (int i = 0; i < RomanValues.Length; i++)
            {
                while (value >= RomanValues[i])
                {
                    text.Append(RomanSymbols[i]);
                    value -= RomanValues[i];
                }
            }

            return text.ToString();
        }

        public static string BranchName(UpgradeBranch branch)
        {
            return branch switch
            {
                UpgradeBranch.Siega => "Siega",
                UpgradeBranch.Sombra => "Sombra",
                UpgradeBranch.Marca => "Marca",
                UpgradeBranch.Cosecha => "Cosecha",
                UpgradeBranch.Aura => "Aura",
                UpgradeBranch.Arsenal => "Arsenal",
                _ => branch.ToString(),
            };
        }

        /// <summary>Valor de un stat en palabras.</summary>
        public static string FormatStat(UpgradeStat stat, float value)
        {
            return stat switch
            {
                UpgradeStat.ScytheRadius => value <= 0f ? "Un solo peatón" : $"Radio {value.ToString("0.0", Spanish)} m",
                UpgradeStat.ScytheCooldown => $"Recarga {value.ToString("0.00", Spanish)} s",
                UpgradeStat.SoulsPerDeath => $"{Number(value)} {(value == 1f ? "alma" : "almas")} por muerte",
                UpgradeStat.CritChance => $"Crítico {(100f * value).ToString("0", Spanish)} %",
                UpgradeStat.HoldToReap => value >= 1f ? "Mantener pulsado: sí" : "Mantener pulsado: no",
                UpgradeStat.ContagionChance => value <= 0f ? "Sin marca" : $"Marca {(100f * value).ToString("0", Spanish)} % por vecino",
                UpgradeStat.ContagionRadius => $"Alcance {value.ToString("0.0", Spanish)} m",
                // 3–6 s es el rango por defecto de CrowdSimulationConfig.
                UpgradeStat.ContagionDelayScale => $"Caen en {(3f * value).ToString("0.0", Spanish)}–{(6f * value).ToString("0.0", Spanish)} s",
                UpgradeStat.ContagionChain => value <= 1f ? "Solo contagian tus víctimas"
                    : value < 2.5f ? "Cadena de 1 eslabón"
                    : $"Cadena de {(value - 1f).ToString("0", Spanish)} eslabones",
                UpgradeStat.AuraRadius => value <= 0f ? "Sin aura" : $"Aura de {value.ToString("0.0", Spanish)} m",
                UpgradeStat.AuraInterval => $"Una muerte cada {value.ToString("0.0", Spanish)} s",
                UpgradeStat.ShadowDuration => value <= 0f ? "Sin sombra" : $"Siega {value.ToString("0", Spanish)} s",
                UpgradeStat.ShadowRadius => $"Sombra de {value.ToString("0", Spanish)} m",
                UpgradeStat.ShadowCooldown => $"Recarga {value.ToString("0", Spanish)} s",
                UpgradeStat.CritPower => $"Críticos ×{value.ToString("0.0", Spanish)}",
                UpgradeStat.ReapEcho => value >= 1f ? "Cada siega resuena" : "Sin eco",
                UpgradeStat.ShadowKillInterval => $"Siega cada {value.ToString("0.00", Spanish)} s",
                UpgradeStat.AuraVictims => value < 1.5f ? "1 víctima por pulso" : $"{value.ToString("0", Spanish)} víctimas por pulso",
                UpgradeStat.MoveSpeed => value <= 1.001f ? "Paso normal" : $"Paso +{((value - 1f) * 100f).ToString("0", Spanish)} %",
                UpgradeStat.Pistol => value >= 1f ? "Pistola: tecla 2" : "Sin pistola",
                UpgradeStat.Smg => value >= 1f ? "Metralleta: tecla 3" : "Sin metralleta",
                UpgradeStat.Grenades => value < 0.5f ? "Sin granadas" : value < 1.5f ? "1 granada (tecla G)" : $"{value.ToString("0", Spanish)} granadas (tecla G)",
                UpgradeStat.BulletPierce => value < 0.5f ? "La bala se queda en el primero" : $"Atraviesa a {value.ToString("0", Spanish)} más",
                UpgradeStat.ReloadScale => value >= 0.999f ? "Recarga normal" : $"Recarga un {((1f - value) * 100f).ToString("0", Spanish)} % más rápida",
                UpgradeStat.BlastRadius => $"Explosión de {value.ToString("0.0", Spanish)} m",
                UpgradeStat.CursedRounds => value >= 1f ? "Cada bala estalla" : "Balas corrientes",
                _ => value.ToString("0.##", Spanish),
            };
        }

        /// <summary>Cantidad con decimales solo si hacen falta (1, 1,3, 12,5, 1.234).</summary>
        public static string Number(float value)
        {
            if (value >= 1000f)
            {
                return GameHud.FormatAmount(value);
            }

            return value.ToString(value >= 100f ? "0" : "0.#", Spanish);
        }

        /// <summary>Lo que hace ahora la Muerte, una línea por poder desbloqueado (con texto enriquecido).</summary>
        public static string PowersSummary(UpgradeSystem upgrades)
        {
            var text = new StringBuilder();
            float radius = upgrades.GetStat(UpgradeStat.ScytheRadius);
            Line(text, "Siega", (radius <= 0f ? "un solo peatón" : $"radio {radius.ToString("0.0", Spanish)} m")
                                + $" · recarga {upgrades.GetStat(UpgradeStat.ScytheCooldown).ToString("0.00", Spanish)} s");

            float crit = upgrades.GetStat(UpgradeStat.CritChance);
            if (crit > 0f)
            {
                Line(text, "Crítico", $"{(100f * crit).ToString("0", Spanish)} % · radio ×{upgrades.GetStat(UpgradeStat.CritPower).ToString("0.0", Spanish)}");
            }

            if (upgrades.GetStat(UpgradeStat.HoldToReap) >= 1f || upgrades.GetStat(UpgradeStat.ReapEcho) >= 1f)
            {
                string extras = upgrades.GetStat(UpgradeStat.HoldToReap) >= 1f ? "siega continua" : string.Empty;
                if (upgrades.GetStat(UpgradeStat.ReapEcho) >= 1f)
                {
                    extras += (extras.Length > 0 ? " · " : string.Empty) + "eco";
                }

                Line(text, "Guadaña", extras);
            }

            Line(text, "Almas", $"{Number(upgrades.GetStat(UpgradeStat.SoulsPerDeath))} por muerte");
            float mark = upgrades.GetStat(UpgradeStat.ContagionChance);
            if (mark > 0f)
            {
                Line(text, "Marca", $"{(100f * mark).ToString("0", Spanish)} % · {upgrades.GetStat(UpgradeStat.ContagionRadius).ToString("0.0", Spanish)} m"
                                    + $" · {FormatStat(UpgradeStat.ContagionChain, upgrades.GetStat(UpgradeStat.ContagionChain)).ToLower(Spanish)}");
            }

            float aura = upgrades.GetStat(UpgradeStat.AuraRadius);
            if (aura > 0f)
            {
                float victims = upgrades.GetStat(UpgradeStat.AuraVictims);
                Line(text, "Aura", $"{aura.ToString("0.0", Spanish)} m · cada {upgrades.GetStat(UpgradeStat.AuraInterval).ToString("0.0", Spanish)} s"
                                   + (victims >= 1.5f ? $" · {victims.ToString("0", Spanish)} a la vez" : string.Empty));
            }

            float shadow = upgrades.GetStat(UpgradeStat.ShadowDuration);
            if (shadow > 0f)
            {
                Line(text, "Sombra", $"{shadow.ToString("0", Spanish)} s · {upgrades.GetStat(UpgradeStat.ShadowRadius).ToString("0", Spanish)} m"
                                     + $" · recarga {upgrades.GetStat(UpgradeStat.ShadowCooldown).ToString("0", Spanish)} s");
            }

            string guns = upgrades.GetStat(UpgradeStat.Pistol) >= 1f ? "pistola" : string.Empty;
            guns += upgrades.GetStat(UpgradeStat.Smg) >= 1f ? " · metralleta" : string.Empty;
            float grenades = upgrades.GetStat(UpgradeStat.Grenades);
            guns += grenades >= 1f ? $" · {grenades.ToString("0", Spanish)} {(grenades < 1.5f ? "granada" : "granadas")}" : string.Empty;
            if (guns.Length > 0)
            {
                Line(text, "Arsenal", guns.TrimStart(' ', '·'));
            }

            float speed = upgrades.GetStat(UpgradeStat.MoveSpeed);
            if (speed > 1.001f)
            {
                Line(text, "Paso", $"+{((speed - 1f) * 100f).ToString("0", Spanish)} %");
            }

            return text.ToString().TrimEnd('\n');
        }

        private static void Line(StringBuilder text, string label, string value)
        {
            text.Append("<b>").Append(label).Append("</b>  ").Append(value).Append('\n');
        }
    }
}
