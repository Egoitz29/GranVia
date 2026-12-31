using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Materiales de las armas y de los brazos (WeaponSurface.shader), por el nombre que traen de Blender.
    /// </summary>
    internal static class WeaponSurface
    {
        private const string ShaderPath = "Arsenal/Shaders/WeaponSurface";

        /// <summary>
        /// Manos y armas low poly (Tools/Blender/create_hands_toon.py y create_arsenal_toon.py). En false vuelven las detalladas.
        /// </summary>
        public static readonly bool LowPoly = true;

        /// <summary>Hueso o tela de las manos, en el estilo que esté puesto.</summary>
        public static Material CreateHand(bool cloth)
        {
            string name = cloth ? "Cloth" : "Bone";
            return CreateExact(LowPoly ? "Toon" + name : name);
        }

        private enum Kind
        {
            Steel = 0,
            Wood = 1,
            Bone = 2,
            Cloth = 3,
            Leather = 4,
            Plain = 5,
        }

        /// <summary>Material de una pieza de arma, en el estilo que esté puesto.</summary>
        public static Material Create(string name)
        {
            return CreateExact(LowPoly && name != "Ember" && name != "Rune" ? "Toon" + name : name);
        }

        private static Material CreateExact(string name)
        {
            Shader shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null)
            {
                Debug.LogError($"{nameof(WeaponSurface)}: falta Resources/{ShaderPath}.shader.");
                shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            var material = new Material(shader) { name = name };
            switch (name)
            {
                case "Steel": // Pavonado casi negro.
                    Set(material, Kind.Steel, new Color(0.15f, 0.155f, 0.17f), new Color(0.62f, 0.61f, 0.6f), 0.85f, 0.58f, 0.85f, 0.7f);
                    break;
                case "SteelWorn":
                    Set(material, Kind.Steel, new Color(0.4f, 0.4f, 0.43f), new Color(0.85f, 0.84f, 0.82f), 0.8f, 0.6f, 0.8f, 0.8f);
                    break;
                case "Edge":
                    Set(material, Kind.Steel, new Color(0.9f, 0.9f, 0.9f), new Color(1f, 0.99f, 0.97f), 0.5f, 0.74f, 0.8f, 0.4f);
                    break;
                case "Brass":
                    Set(material, Kind.Steel, new Color(0.74f, 0.53f, 0.25f), new Color(0.97f, 0.8f, 0.48f), 1f, 0.66f, 0.7f, 0.85f);
                    break;
                case "Wood":
                    Set(material, Kind.Wood, new Color(0.27f, 0.145f, 0.08f), new Color(0.5f, 0.33f, 0.2f), 0f, 0.46f, 0.75f, 0.75f);
                    break;
                case "Bone":
                    Set(material, Kind.Bone, new Color(0.86f, 0.83f, 0.75f), Color.white, 0f, 0.4f, 0f, 0.6f);
                    material.SetColor("_GrimeColor", new Color(0.2f, 0.13f, 0.07f));
                    break;
                case "Cloth":
                    Set(material, Kind.Cloth, new Color(0.165f, 0.16f, 0.185f), new Color(0.36f, 0.33f, 0.31f), 0f, 0.06f, 0.6f, 0.5f);
                    break;
                case "ToonSteel": // En low poly, un color liso por material y apenas brillo.
                    Set(material, Kind.Plain, new Color(0.26f, 0.275f, 0.36f), Color.white, 0f, 0.3f, 0f, 0f);
                    break;
                case "ToonSteelWorn":
                    Set(material, Kind.Plain, new Color(0.47f, 0.51f, 0.61f), Color.white, 0f, 0.3f, 0f, 0f);
                    break;
                case "ToonEdge":
                    Set(material, Kind.Plain, new Color(0.84f, 0.88f, 0.93f), Color.white, 0f, 0.35f, 0f, 0f);
                    break;
                case "ToonBrass":
                    Set(material, Kind.Plain, new Color(0.9f, 0.63f, 0.2f), Color.white, 0f, 0.3f, 0f, 0f);
                    break;
                case "ToonWood":
                    Set(material, Kind.Plain, new Color(0.5f, 0.29f, 0.17f), Color.white, 0f, 0.05f, 0f, 0f);
                    break;
                case "ToonBlood": // La sangre del cuchillo, la guadaña y la motosierra: los rojos de las gotas y los charcos (Resources/Blood), sin brillo.
                case "Blood":
                    Set(material, Kind.Plain, new Color(0.74f, 0.075f, 0.065f), Color.white, 0f, 0.05f, 0f, 0f);
                    break;
                case "ToonWrap":
                    Set(material, Kind.Plain, new Color(0.62f, 0.165f, 0.19f), Color.white, 0f, 0.05f, 0f, 0f);
                    break;
                case "ToonVioletWrap": // Vendas de la guadaña: el violeta del contagio (#AD8AFF), más oscuro para que no compita con él.
                    Set(material, Kind.Plain, new Color(0.42f, 0.29f, 0.68f), Color.white, 0f, 0.05f, 0f, 0f);
                    break;
                case "VioletWrap":
                    Set(material, Kind.Leather, new Color(0.24f, 0.13f, 0.42f), new Color(0.55f, 0.42f, 0.8f), 0f, 0.36f, 0.7f, 0.85f);
                    break;
                case "Rune": // Runas de la hoja: brasa violeta. ScytheRig le pone la emisión según las mejoras.
                    Set(material, Kind.Plain, new Color(0.3f, 0.16f, 0.55f), Color.white, 0f, 0.3f, 0f, 0f);
                    material.SetColor("_EmissionColor", new Color(1.3f, 0.75f, 2.6f));
                    break;
                case "ToonDarkSteel": // El acero de las armas con su habilidad de prestigio puesta (PrestigeDress).
                case "DarkSteel":
                    Set(material, Kind.Plain, new Color(0.18f, 0.175f, 0.24f), Color.white, 0f, 0.35f, 0f, 0f);
                    break;
                case "ToonDarkSteelWorn":
                case "DarkSteelWorn":
                    Set(material, Kind.Plain, new Color(0.34f, 0.345f, 0.43f), Color.white, 0f, 0.35f, 0f, 0f);
                    break;
                case "ToonVioletGlow": // Las brasas violetas de los adornos de prestigio y su centro, casi blanco: PrestigeDress las hace latir.
                case "VioletGlow":
                    Set(material, Kind.Plain, new Color(0.5f, 0.3f, 0.95f), Color.white, 0f, 0.1f, 0f, 0f);
                    material.SetColor("_EmissionColor", new Color(0.17f, 0.07f, 0.62f));
                    break;
                case "ToonVioletCore":
                case "VioletCore":
                    Set(material, Kind.Plain, new Color(0.86f, 0.8f, 1f), Color.white, 0f, 0.1f, 0f, 0f);
                    material.SetColor("_EmissionColor", new Color(0.42f, 0.34f, 0.62f));
                    break;
                case "ToonVioletSteel": // Acero ahumado, entre negro y morado.
                case "VioletSteel":
                    Set(material, Kind.Plain, new Color(0.2f, 0.16f, 0.3f), Color.white, 0f, 0.35f, 0f, 0f);
                    break;
                case "ToonHole":
                    Set(material, Kind.Plain, new Color(0.07f, 0.06f, 0.09f), Color.white, 0f, 0f, 0f, 0f);
                    break;
                case "ToonPaint": // La motosierra: naranja de obra, óxido, goma y cinta americana.
                case "Paint":
                    Set(material, Kind.Plain, new Color(0.88f, 0.42f, 0.13f), Color.white, 0f, 0.2f, 0f, 0f);
                    break;
                case "ToonRust":
                case "Rust":
                    Set(material, Kind.Plain, new Color(0.44f, 0.235f, 0.15f), Color.white, 0f, 0f, 0f, 0f);
                    break;
                case "ToonRubber":
                case "Rubber":
                    Set(material, Kind.Plain, new Color(0.17f, 0.165f, 0.2f), Color.white, 0f, 0.1f, 0f, 0f);
                    break;
                case "ToonTape":
                case "Tape":
                    Set(material, Kind.Plain, new Color(0.64f, 0.66f, 0.68f), Color.white, 0f, 0.25f, 0f, 0f);
                    break;
                case "ToonBone":
                    Set(material, Kind.Plain, new Color(0.80f, 0.72f, 0.56f), Color.white, 0f, 0.05f, 0f, 0f);
                    break;
                case "ToonCloth": // Morado noche, con el ribete granate de la cinta del bombín.
                    Set(material, Kind.Plain, new Color(0.25f, 0.2f, 0.36f), new Color(0.62f, 0.165f, 0.19f), 0f, 0.02f, 1f, 0f);
                    break;
                case "Wrap":
                    Set(material, Kind.Leather, new Color(0.36f, 0.055f, 0.06f), new Color(0.6f, 0.26f, 0.2f), 0f, 0.36f, 0.7f, 0.85f);
                    break;
                default: // Brasa.
                    Set(material, Kind.Plain, new Color(0.4f, 0.05f, 0.03f), Color.white, 0f, 0.3f, 0f, 0f);
                    material.SetColor("_EmissionColor", new Color(2.6f, 0.28f, 0.1f));
                    break;
            }

            return material;
        }

        private static void Set(Material material, Kind kind, Color color, Color wornColor, float metallic, float smoothness, float wear, float grime)
        {
            material.SetFloat("_Kind", (float)kind);
            material.SetColor("_BaseColor", color);
            material.SetColor("_WearColor", wornColor);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Wear", wear);
            material.SetFloat("_Grime", grime);
        }
    }
}
