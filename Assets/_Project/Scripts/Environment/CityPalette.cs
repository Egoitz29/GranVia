using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Los colores de la ciudad de Docs/GuiaDeEstilo.md (fila «ciudad de día»), para la geometría que se genera
    /// por código (edificios). La fuente única es <c>FILAS</c> en Tools/Blender/estilo.py: si cambia un hex
    /// allí, se cambia aquí.
    /// </summary>
    public static class CityPalette
    {
        // Fachadas.
        public static readonly Color Crema = Hex(0xEBD9BA);
        public static readonly Color Arena = Hex(0xD9B98E);
        public static readonly Color Ocre = Hex(0xCF9B5C);
        public static readonly Color Terracota = Hex(0xC9805F);
        public static readonly Color Ladrillo = Hex(0xB0614A);
        public static readonly Color LadrilloOscuro = Hex(0x87473A);
        public static readonly Color Cornisa = Hex(0xF3EAD8);
        public static readonly Color Granito = Hex(0xA9A39A);
        public static readonly Color GranitoOscuro = Hex(0x7D776F);
        public static readonly Color Pizarra = Hex(0x4F5866);
        public static readonly Color Zinc = Hex(0x6F7C8A);

        // Suelo y metales.
        public static readonly Color Losa = Hex(0xD2C3A7);
        public static readonly Color LosaOscura = Hex(0xB4A386);
        public static readonly Color Fundicion = Hex(0x34322F);
        public static readonly Color VerdeForja = Hex(0x3E5248);
        public static readonly Color Laton = Hex(0xC9A15A);
        public static readonly Color Madera = Hex(0xA8754B);
        public static readonly Color MaderaOscura = Hex(0x7A5236);
        public static readonly Color FundicionLuz = Hex(0x4A4743);

        // Toldos y cristal.
        public static readonly Color ToldoRojo = Hex(0xC8453A);
        public static readonly Color ToldoVerde = Hex(0x3F7A5A);
        public static readonly Color ToldoCrudo = Hex(0xEFE3C8);
        public static readonly Color Cristal = Hex(0x8FB8C9);

        // Otras ciudades (al final de su fila, como manda la guía).
        public static readonly Color BronceEiffel = Hex(0x7A5B45);
        public static readonly Color Hoja = Hex(0x6E9A4B);
        public static readonly Color HojaOscura = Hex(0x4E7A3C);
        public static readonly Color HojaClara = Hex(0x8DB359);
        public static readonly Color CartelAzul = Hex(0x2F5E9E);
        public static readonly Color CartelAmarillo = Hex(0xF0C04A);
        public static readonly Color Asfalto = Hex(0x4B4A55);
        public static readonly Color Tinta = Hex(0x171112);
        public static readonly Color NeonRosa = Hex(0xFF5C8A);
        public static readonly Color NeonCian = Hex(0x5CE1FF);

        // Fachadas de color (al final de la fila de piedra y fachada): bloques de color como la ropa de la gente.
        public static readonly Color Salmon = Hex(0xDB9A7C);
        public static readonly Color Salvia = Hex(0x9FB08C);
        public static readonly Color Niebla = Hex(0x8AA5B8);
        public static readonly Color Mostaza = Hex(0xDDAF5A);

        /// <summary>Color sRGB desde 0xRRGGBB.</summary>
        public static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
        }
    }
}
