using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Material de la mano y de las armas de la Muerte: la paleta de la ciudad (shader GranVia/City/Prop, atlas
    /// Art/Estilo/Paleta.png) con contorno de tinta, en Resources/Arsenal/PaletaMuerte.mat (Docs/GuiaDeEstilo.md,
    /// punto 8). El color sale del atlas; lo que brilla lo marca el color de vértice g (hueso de las manos, brasas de
    /// las armas) y se enciende con <see cref="SetGlow"/>.
    /// </summary>
    internal static class WeaponSurface
    {
        private const string MaterialPath = "Arsenal/PaletaMuerte";
        private static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
        private static readonly int DayGlowId = Shader.PropertyToID("_DayGlow");
        private static readonly int NightGlowId = Shader.PropertyToID("_NightGlow");

        /// <summary>Una copia propia del material (cada uso enciende su brillo por separado).</summary>
        public static Material Create(string name)
        {
            var source = Resources.Load<Material>(MaterialPath);
            if (source == null)
            {
                Debug.LogError($"{nameof(WeaponSurface)}: falta Resources/{MaterialPath}.mat.");
                return new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            }

            var material = new Material(source) { name = name };
            SetGlow(material, Color.black);
            return material;
        }

        /// <summary>Brillo (HDR) de lo marcado para brillar, igual de día que de noche. Negro = apagado.</summary>
        public static void SetGlow(Material material, Color color)
        {
            material.SetColor(GlowColorId, color);
            material.SetFloat(DayGlowId, 1f);
            material.SetFloat(NightGlowId, 1f);
        }
    }
}
