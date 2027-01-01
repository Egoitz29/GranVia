using System.Globalization;
using System.Text;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>Textos de las mejoras: valores en palabras, números romanos y el resumen de poderes.</summary>
    public static class UpgradeText
    {
        public static CultureInfo Culture => Loc.Culture;

        private static readonly int[] RomanValues = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
        private static readonly string[] RomanSymbols = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };

        /// <summary>Nivel en números romanos (I, II, III...); a partir de 4000, en cifras.</summary>
        public static string Roman(int value)
        {
            if (value <= 0 || value >= 4000)
            {
                return value.ToString(Culture);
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
                UpgradeBranch.Siega => Loc.T("Siega", "Reaping"),
                UpgradeBranch.Sombra => Loc.T("Sombra", "Shadow"),
                UpgradeBranch.Carniceria => Loc.T("Carnicería", "Butchery"),
                UpgradeBranch.Cosecha => Loc.T("Cosecha", "Harvest"),
                UpgradeBranch.Aura => "Aura",
                UpgradeBranch.Arsenal => Loc.T("Arsenal", "Arsenal"),
                UpgradeBranch.CuerpoACuerpo => Loc.T("Cuerpo a cuerpo", "Melee"),
                UpgradeBranch.Distancia => Loc.T("A distancia", "Ranged"),
                UpgradeBranch.Magia => Loc.T("Magia", "Magic"),
                UpgradeBranch.Jugador => Loc.T("La Muerte", "Death"),
                _ => branch.ToString(),
            };
        }

        private static string F(float value, string format) => value.ToString(format, Culture);

        /// <summary>Valor de un stat en palabras.</summary>
        public static string FormatStat(UpgradeStat stat, float value)
        {
            return stat switch
            {
                UpgradeStat.ScytheRadius => value <= 0f
                    ? Loc.T("Un solo peatón", "A single pedestrian")
                    : Loc.F($"Radio {F(value, "0.0")} m", $"Radius {F(value, "0.0")} m") + SwingVictims(value),
                UpgradeStat.ScytheCooldown => Loc.F($"Recarga {F(value, "0.00")} s", $"Cooldown {F(value, "0.00")} s"),
                UpgradeStat.SoulsPerDeath => value == 1f
                    ? Loc.F($"{Number(value)} alma por muerte", $"{Number(value)} soul per death")
                    : Loc.F($"{Number(value)} almas por muerte", $"{Number(value)} souls per death"),
                UpgradeStat.HoldToReap => value >= 1f
                    ? Loc.T("Mantener el clic: ataca sin parar", "Hold the click: keeps attacking")
                    : Loc.T("Un ataque por clic", "One attack per click"),
                UpgradeStat.ContagionChance => value <= 0f
                    ? Loc.T("Sin marca", "No mark")
                    : Loc.F($"Infecta a cada vecino: {F(100f * value, "0")} %", $"Infects each neighbour: {F(100f * value, "0")}%"),
                UpgradeStat.ContagionRadius => Loc.F($"Alcance {F(value, "0.0")} m", $"Reach {F(value, "0.0")} m"),
                // 3–6 s es el rango por defecto de CrowdSimulationConfig.
                UpgradeStat.ContagionDelayScale => Loc.F($"Caen en {F(3f * value, "0.0")}–{F(6f * value, "0.0")} s",
                                                         $"They fall in {F(3f * value, "0.0")}–{F(6f * value, "0.0")} s"),
                UpgradeStat.AuraRadius => value <= 0f
                    ? Loc.T("Sin aura", "No aura")
                    : Loc.F($"Aura de {F(value, "0.0")} m", $"{F(value, "0.0")} m aura"),
                UpgradeStat.AuraInterval => Loc.F($"Una muerte cada {F(value, "0.0")} s", $"One death every {F(value, "0.0")} s"),
                UpgradeStat.ShadowDuration => value <= 0f
                    ? Loc.T("Sin sombra", "No shadow")
                    : Loc.F($"Siega {F(value, "0")} s", $"Reaps for {F(value, "0")} s"),
                UpgradeStat.ShadowRadius => Loc.F($"Sombra de {F(value, "0")} m", $"{F(value, "0")} m shadow"),
                UpgradeStat.ShadowCooldown => Loc.F($"Recarga {F(value, "0")} s", $"Cooldown {F(value, "0")} s"),
                UpgradeStat.ShadowKillInterval => Loc.F($"Siega cada {F(value, "0.00")} s", $"Reaps every {F(value, "0.00")} s"),
                UpgradeStat.AuraVictims => value < 1.5f
                    ? Loc.T("1 víctima por pulso", "1 victim per pulse")
                    : Loc.F($"{F(value, "0")} víctimas por pulso", $"{F(value, "0")} victims per pulse"),
                UpgradeStat.MoveSpeed => value <= 1.001f
                    ? Loc.T("Paso normal", "Normal pace")
                    : Loc.F($"Paso +{F((value - 1f) * 100f, "0")} %", $"Pace +{F((value - 1f) * 100f, "0")}%"),
                UpgradeStat.Pistol => value >= 1f
                    ? Loc.T("Pistola: tecla 2", "Pistol: key 2")
                    : Loc.T("Sin pistola", "No pistol"),
                UpgradeStat.SevenShadows => value >= 1f
                    ? Loc.T("Cada puñalada lanza siete sombras", "Every stab throws seven shadows")
                    : Loc.T("Puñalada corriente", "Ordinary stab"),
                UpgradeStat.Downpour => value >= 1f
                    ? Loc.T("Donde disparas, llueve plomo", "Where you shoot, it rains lead")
                    : Loc.T("Balas corrientes", "Ordinary bullets"),
                UpgradeStat.Smg => value >= 1f
                    ? Loc.T("Metralleta: tecla 3", "Submachine gun: key 3")
                    : Loc.T("Sin metralleta", "No submachine gun"),
                UpgradeStat.Grenades => value < 0.5f ? Loc.T("Sin granadas", "No grenades")
                    : value < 1.5f ? Loc.T("1 granada (tecla G)", "1 grenade (key G)")
                    : Loc.F($"{F(value, "0")} granadas (tecla G)", $"{F(value, "0")} grenades (key G)"),
                UpgradeStat.BulletPierce => value < 0.5f
                    ? Loc.T("La bala se queda en el primero", "The bullet stops at the first one")
                    : Loc.F($"Atraviesa a {F(value, "0")} más", $"Goes through {F(value, "0")} more"),
                UpgradeStat.ReloadScale => value >= 0.999f
                    ? Loc.T("Recarga normal", "Normal reload")
                    : Loc.F($"Recarga un {F((1f - value) * 100f, "0")} % más rápida", $"Reloads {F((1f - value) * 100f, "0")}% faster"),
                UpgradeStat.BlastRadius => Loc.F($"Explosión de {F(value, "0.0")} m", $"{F(value, "0.0")} m blast"),
                UpgradeStat.CursedRounds => value >= 1f
                    ? Loc.F($"Estalla a {F(Arsenal.CursedRadiusAt((int)value), "0.0")} m · granadas hijas: {F(value, "0")}",
                            $"Bursts {F(Arsenal.CursedRadiusAt((int)value), "0.0")} m · small grenades: {F(value, "0")}")
                    : Loc.T("Balas corrientes", "Ordinary bullets"),
                UpgradeStat.Knife => value >= 1f
                    ? Loc.T("Cuchillo: tecla 6", "Knife: key 6")
                    : Loc.T("Sin cuchillo", "No knife"),
                UpgradeStat.Chainsaw => value >= 1f
                    ? Loc.T("Motosierra: tecla 5", "Chainsaw: key 5")
                    : Loc.T("Sin motosierra", "No chainsaw"),
                UpgradeStat.Minigun => value >= 1f
                    ? Loc.T("Minigun: tecla 7", "Minigun: key 7")
                    : Loc.T("Sin minigun", "No minigun"),
                UpgradeStat.Launcher => value >= 1f
                    ? Loc.T("Lanzagranadas: tecla 8", "Grenade launcher: key 8")
                    : Loc.T("Sin lanzagranadas", "No grenade launcher"),
                UpgradeStat.SoulMagnet => value >= 1f
                    ? Loc.T("Imán de almas: tecla 4", "Soul magnet: key 4")
                    : Loc.T("Sin imán", "No magnet"),
                UpgradeStat.ScytheBoomerang => value >= 1f
                    ? Loc.F($"Llega a {F(Lab.ScytheBoomerang.ReachAt((int)value), "0")} m · tamaño {F(100f * Lab.ScytheBoomerang.SizeAt((int)value), "0")} %",
                            $"Flies {F(Lab.ScytheBoomerang.ReachAt((int)value), "0")} m · size {F(100f * Lab.ScytheBoomerang.SizeAt((int)value), "0")}%")
                    : Loc.T("La guadaña no se suelta", "The scythe stays in your hands"),
                UpgradeStat.FlockCrows => value < 0.5f ? Loc.T("Los cuervos no cazan", "The crows don't hunt")
                    : value <= CityLife.BaseCrows ? Loc.F($"{F(value, "0")} cuervos", $"{F(value, "0")} crows")
                    : Loc.F($"{F(value, "0")} cuervos · ritmo de caza ×{F(CityLife.HuntPace((int)value), "0.0")}",
                            $"{F(value, "0")} crows · hunting pace ×{F(CityLife.HuntPace((int)value), "0.0")}"),
                UpgradeStat.FlockCharge => value >= 1f
                    ? Loc.F($"Llega a {F(CityLife.ChargeRangeAt((int)value), "0")} m · {F(CityLife.ChargeWidthAt((int)value), "0")} m de ancho",
                            $"Reaches {F(CityLife.ChargeRangeAt((int)value), "0")} m · {F(CityLife.ChargeWidthAt((int)value), "0")} m wide")
                    : Loc.T("La bandada no se lanza", "The flock can't be sent"),
                UpgradeStat.ColdBreath => value >= 1f
                    ? Loc.F($"Hasta {DeathAbilities.BreathVictimsAt((int)value)} muertos por soplo", $"Up to {DeathAbilities.BreathVictimsAt((int)value)} deaths per breath")
                    : Loc.T("Sin hálito", "No breath"),
                UpgradeStat.DanseMacabre => value >= 1f
                    ? Loc.F($"Bailan en {F(DeathAbilities.DanceRadiusAt((int)value), "0")} m de radio", $"They dance within {F(DeathAbilities.DanceRadiusAt((int)value), "0")} m")
                    : Loc.T("Nadie baila", "Nobody dances"),
                UpgradeStat.FinalHour => value >= 1f
                    ? Loc.F($"Llega a {F(DeathAbilities.HourRadiusAt((int)value), "0")} m a la redonda", $"Reaches {F(DeathAbilities.HourRadiusAt((int)value), "0")} m all around")
                    : Loc.T("Aún no es la hora", "The hour has not come"),
                UpgradeStat.HandVictims => value < 1.5f
                    ? Loc.T("Un muerto por toque", "One death per touch")
                    : Loc.F($"{F(value, "0")} muertos por toque", $"{F(value, "0")} deaths per touch"),
                UpgradeStat.PlagueStaff => value >= 1f
                    ? Loc.T("Báculo: tecla 4", "Staff: key 4")
                    : Loc.T("Sin báculo", "No staff"),
                UpgradeStat.MeleeTime => value >= 0.999f
                    ? Loc.T("Golpes normales", "Normal strikes")
                    : Loc.F($"Golpes un {F((1f - value) * 100f, "0")} % más cortos", $"Strikes {F((1f - value) * 100f, "0")}% shorter"),
                UpgradeStat.MeleeReach => value <= 0.001f
                    ? Loc.T("Alcance normal", "Normal reach")
                    : Loc.F($"Alcance +{F(value, "0.0#")} m", $"Reach +{F(value, "0.0#")} m"),
                UpgradeStat.MagazineScale => value <= 1.001f
                    ? Loc.T("Cargadores normales", "Normal magazines")
                    : Loc.F($"Cargadores +{F((value - 1f) * 100f, "0")} %", $"Magazines +{F((value - 1f) * 100f, "0")}%"),
                UpgradeStat.MagicWait => value >= 0.999f
                    ? Loc.T("Espera normal", "Normal wait")
                    : Loc.F($"Espera un {F((1f - value) * 100f, "0")} % menor", $"Wait {F((1f - value) * 100f, "0")}% shorter"),
                UpgradeStat.MagicPower => value < 0.5f
                    ? Loc.T("Magia sin ampliar", "Magic not widened")
                    : Loc.F($"Magia ampliada +{F(value, "0")}", $"Magic widened +{F(value, "0")}"),
                _ => F(value, "0.##"),
            };
        }

        /// <summary>« · hasta N por tajo»: el tope de la guadaña con ese radio (nada si no tiene, que es lo normal).</summary>
        private static string SwingVictims(float radius)
        {
            int victims = ScytheAttack.Instance != null ? ScytheAttack.Instance.MaxVictims(radius) : 0;
            return victims <= 0 ? string.Empty : Loc.F($" · hasta {victims} por tajo", $" · up to {victims} per swing");
        }

        /// <summary>Cantidad con decimales solo si hacen falta (1, 1,3, 12,5, 1.234).</summary>
        public static string Number(float value)
        {
            if (value >= 1000f)
            {
                return GameHud.FormatAmount(value);
            }

            return value.ToString(value >= 100f ? "0" : "0.#", Culture);
        }

        /// <summary>Lo que hace ahora la Muerte, una línea por poder desbloqueado (con texto enriquecido).</summary>
        public static string PowersSummary(UpgradeSystem upgrades)
        {
            var text = new StringBuilder();
            float radius = upgrades.GetStat(UpgradeStat.ScytheRadius);
            float cooldown = upgrades.GetStat(UpgradeStat.ScytheCooldown);
            float scytheCooldown = cooldown * upgrades.GetStat(UpgradeStat.MeleeTime);
            bool handApart = upgrades.GetStat(UpgradeStat.HandVictims) > 0f;
            if (!handApart || radius > 0f)
            {
                Line(text, Loc.T("Siega", "Reap"),
                    (radius <= 0f ? Loc.T("un solo peatón", "a single pedestrian") : Loc.F($"radio {F(radius, "0.0")} m", $"radius {F(radius, "0.0")} m") + SwingVictims(radius))
                    + Loc.F($" · recarga {F(scytheCooldown, "0.00")} s", $" · cooldown {F(scytheCooldown, "0.00")} s"));
            }

            bool boomerang = upgrades.GetStat(UpgradeStat.ScytheBoomerang) >= 1f;
            if (upgrades.GetStat(UpgradeStat.HoldToReap) >= 1f)
            {
                Line(text, Loc.T("Ataque", "Attack"), Loc.T("sin parar al mantener el clic", "nonstop while holding the click"));
            }

            if (boomerang)
            {
                Line(text, Loc.T("Guadaña", "Scythe"), Loc.T("errante (Q)", "wandering (Q)")
                    + " " + Meters(F(Lab.ScytheBoomerang.ReachAt((int)upgrades.GetStat(UpgradeStat.ScytheBoomerang)), "0")));
            }

            float hand = upgrades.GetStat(UpgradeStat.HandVictims);
            if (hand > 0f)
            {
                hand += hand > 1.5f ? upgrades.GetStat(UpgradeStat.MagicPower) : 0f;
                Line(text, Loc.T("Mano", "Hand"), Loc.Lower(FormatStat(UpgradeStat.HandVictims, hand))
                    + Loc.F($" · recarga {F(cooldown * upgrades.GetStat(UpgradeStat.MagicWait), "0.00")} s", $" · cooldown {F(cooldown * upgrades.GetStat(UpgradeStat.MagicWait), "0.00")} s"));
            }

            Line(text, Loc.T("Almas", "Souls"), Loc.F($"{Number(upgrades.GetStat(UpgradeStat.SoulsPerDeath))} por muerte",
                                                      $"{Number(upgrades.GetStat(UpgradeStat.SoulsPerDeath))} per death"));
            float mark = upgrades.GetStat(UpgradeStat.ContagionChance);
            if (mark > 0f)
            {
                Line(text, Loc.T("Marca", "Mark"), $"{F(100f * mark, "0")}{Loc.T(" %", "%")} · {Meters(F(upgrades.GetStat(UpgradeStat.ContagionRadius), "0.0"))}");
            }

            float cursed = upgrades.GetStat(UpgradeStat.CursedRounds);
            if (cursed >= 1f)
            {
                Line(text, Loc.T("Plomo", "Lead"), Loc.Lower(FormatStat(UpgradeStat.CursedRounds, cursed)));
            }

            float aura = upgrades.GetStat(UpgradeStat.AuraRadius);
            if (aura > 0f)
            {
                float victims = upgrades.GetStat(UpgradeStat.AuraVictims);
                string interval = F(upgrades.GetStat(UpgradeStat.AuraInterval), "0.0");
                Line(text, "Aura", Loc.F($"{F(aura, "0.0")} m · cada {interval} s", $"{F(aura, "0.0")} m · every {interval} s")
                                   + (victims >= 1.5f ? Loc.F($" · {F(victims, "0")} a la vez", $" · {F(victims, "0")} at once") : string.Empty));
            }

            float shadow = upgrades.GetStat(UpgradeStat.ShadowDuration);
            if (shadow > 0f && !upgrades.ShadowEvolved)
            {
                string shadowCooldown = F(upgrades.GetStat(UpgradeStat.ShadowCooldown) * upgrades.GetStat(UpgradeStat.MagicWait), "0");
                Line(text, Loc.T("Sombra", "Shadow"), $"{Seconds(F(shadow, "0"))} · {Meters(F(upgrades.GetStat(UpgradeStat.ShadowRadius) + upgrades.GetStat(UpgradeStat.MagicPower), "0"))}"
                                                      + Loc.F($" · recarga {shadowCooldown} s", $" · cooldown {shadowCooldown} s"));
            }

            float crows = upgrades.GetStat(UpgradeStat.FlockCrows);
            if (crows > 0f)
            {
                float hunt = CityLife.UpgradeInterval * upgrades.GetStat(UpgradeStat.MagicWait) / CityLife.HuntPace((int)crows);
                string every = F(hunt, hunt < 0.5f ? "0.00" : "0.0");
                Line(text, Loc.T("Bandada", "Flock"), Loc.F($"{F(crows, "0")} cuervos", $"{F(crows, "0")} crows")
                    + " · " + Loc.Lower(Loc.F($"Una caza cada {every} s", $"One hunt every {every} s"))
                    + (upgrades.GetStat(UpgradeStat.FlockCharge) >= 1f ? Loc.T(" · oleada", " · wave") + Controls.KeyOnly(" (X)") : string.Empty));
            }

            string spells = upgrades.GetStat(UpgradeStat.ColdBreath) >= 1f ? Loc.T("hálito", "breath") + Controls.KeyOnly($" ({DeathAbilities.BreathKey})") : string.Empty;
            spells += upgrades.GetStat(UpgradeStat.DanseMacabre) >= 1f ? Loc.T(" · danza", " · dance") + Controls.KeyOnly($" ({DeathAbilities.DanceKey})") : string.Empty;
            spells += upgrades.GetStat(UpgradeStat.FinalHour) >= 1f ? Loc.T(" · hora final", " · final hour") + Controls.KeyOnly($" ({DeathAbilities.HourKey})") : string.Empty;
            if (spells.Length > 0)
            {
                Line(text, Loc.T("Conjuros", "Spells"), spells.TrimStart(' ', '·'));
            }

            string guns = upgrades.GetStat(UpgradeStat.Pistol) >= 1f ? Loc.T("pistola", "pistol") : string.Empty;
            guns += upgrades.GetStat(UpgradeStat.Smg) >= 1f ? Loc.T(" · metralleta", " · submachine gun") : string.Empty;
            guns += upgrades.GetStat(UpgradeStat.Minigun) >= 1f ? " · minigun" : string.Empty;
            guns += upgrades.GetStat(UpgradeStat.Launcher) >= 1f ? Loc.T(" · lanzagranadas", " · grenade launcher") : string.Empty;
            guns += upgrades.GetStat(UpgradeStat.Knife) >= 1f ? Loc.T(" · cuchillo", " · knife") : string.Empty;
            guns += upgrades.GetStat(UpgradeStat.Chainsaw) >= 1f ? Loc.T(" · motosierra", " · chainsaw") : string.Empty;
            guns += upgrades.GetStat(UpgradeStat.SoulMagnet) >= 1f ? Loc.T(" · imán de almas", " · soul magnet") : string.Empty;
            guns += upgrades.GetStat(UpgradeStat.PlagueStaff) >= 1f ? Loc.T(" · báculo", " · staff") : string.Empty;
            float grenades = upgrades.GetStat(UpgradeStat.Grenades);
            guns += grenades >= 1f
                ? $" · {F(grenades, "0")} {(grenades < 1.5f ? Loc.T("granada", "grenade") : Loc.T("granadas", "grenades"))}"
                : string.Empty;
            if (guns.Length > 0)
            {
                Line(text, Loc.T("Arsenal", "Arsenal"), guns.TrimStart(' ', '·'));
            }

            float speed = upgrades.GetStat(UpgradeStat.MoveSpeed);
            if (speed > 1.001f)
            {
                Line(text, Loc.T("Paso", "Pace"), Loc.F($"+{F((speed - 1f) * 100f, "0")} %", $"+{F((speed - 1f) * 100f, "0")}%"));
            }

            return text.ToString().TrimEnd('\n');
        }

        private static string Meters(string value) => Loc.F($"{value} m", $"{value} m");

        private static string Seconds(string value) => Loc.F($"{value} s", $"{value} s");

        private static void Line(StringBuilder text, string label, string value)
        {
            text.Append("<b>").Append(label).Append("</b>  ").Append(value).Append('\n');
        }
    }
}
