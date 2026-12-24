using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace GranVia.Crowd
{
    /// <summary>
    /// Zonas de color de las piezas: columnas del atlas. Mismo orden que ZONAS en
    /// Tools/Blender/PeatonVario/peaton_vario.py; las nuevas, al final.
    /// </summary>
    public enum CrowdLookZone
    {
        Skin, Nose, Hair, Eye, Pupil, Mouth, Hat, HatBand, Torso, TorsoTrim, Shirt, Accent, Legs, Stockings, Shoe, Sole,
        Button, Glasses, Bag, Scarf, BagTrim, Buckle,
        // Solo las usan los cameos.
        Stripe, Number, Tooth, Gold, Glove, Cane, Ribbon, Flower,
    }

    /// <summary>
    /// Los colores de la gente: una textura con una columna por zona y una fila por conjunto. Cada peatón solo guarda el
    /// número de su fila (<see cref="AgentLook"/>). Los colores salen de la paleta de Docs/GuiaDeEstilo.md y se combinan
    /// con reglas (pantalón a juego con la chaqueta, cinta distinta del sombrero...), no del todo al azar.
    /// </summary>
    public static class CrowdLookPalette
    {
        /// <summary>Columnas del atlas (COLUMNAS en peaton_vario.py).</summary>
        public const int Columns = 32;

        private static readonly Color32[] Skins = Hex("F6CDAA", "ECB486", "E7B999", "D69E70", "C98E6A", "B07650", "8D5A3D", "7A4E36", "5C3A2A");
        private static readonly Color32[] DarkHair = Hex("2A2228", "3B2A22", "4A2F22");
        private static readonly Color32[] LightHair = Hex("5C3824", "8A5A34", "B98545", "D9B06A", "A8482E");
        private static readonly Color32[] GreyHair = Hex("9E9480", "DED6C6", "7F7A78");
        private static readonly Color32[] DyedHair = Hex("3F7A5A", "C8453A", "B0614A", "4FA3B8", "DB9A7C");

        private static readonly Color32[] Suits = Hex("2F4A7D", "3E63A0", "4A4C55", "6A4E3B", "3D3238", "4F5866", "3E5248", "7A3B3B", "B4A386", "D9B98E");
        private static readonly Color32[] Tops = Hex("C8453A", "3F7A5A", "EFE3C8", "CF9B5C", "C9805F", "4FA3B8", "8DB359", "E0A04F", "6F7C8A", "9FB08C", "DB9A7C", "2F4A7D", "B0614A", "8AA5B8", "F1EBDD");
        private static readonly Color32[] Trousers = Hex("3F5577", "5B7596", "4A4C55", "B4A386", "6A4E3B", "2F3542", "7A6A58", "6E4A4A");
        private static readonly Color32[] Shirts = Hex("F1EBDD", "F1EBDD", "DCE6EC", "F3E2C0", "E9CFCB");
        private static readonly Color32[] Accents = Hex("B5302A", "3F7A5A", "E0A04F", "4FA3B8", "DB9A7C", "EFE3C8", "2F4A7D", "C9805F", "4A4C55", "8AA5B8");
        private static readonly Color32[] Hats = Hex("382F38", "382F38", "4A4C55", "6A4E3B", "D9B98E", "EFE3C8", "7A3B3B", "3E5248", "2F4A7D", "C8453A");
        private static readonly Color32[] Tights = Hex("3D3238", "4A4C55", "7A3B3B", "EFE3C8");
        private static readonly Color32[] Shoes = Hex("683C26", "4A2F22", "2F2A2E", "7A4B32", "B4A386");
        private static readonly Color32[] Sneakers = Hex("C8453A", "3F5577", "3F7A5A", "2F2A2E", "E0A04F", "6F7C8A", "DB9A7C");
        private static readonly Color32[] Frames = Hex("221E24", "221E24", "6A4E3B", "7A3B3B");
        private static readonly Color32[] Bags = Hex("A8754B", "3E5248", "C8453A", "2F4A7D", "4A4C55", "E0A04F", "6A4E3B", "B4A386");

        private static readonly Color32 Blush = new Color32(200, 84, 78, 255);
        private static readonly Color32 EyeWhite = new Color32(252, 250, 242, 255);
        private static readonly Color32 Ink = new Color32(26, 22, 26, 255);
        private static readonly Color32 MouthRed = new Color32(112, 34, 42, 255);
        private static readonly Color32 SoleBrown = new Color32(54, 38, 30, 255);
        private static readonly Color32 BagLeather = new Color32(142, 92, 56, 255);
        private static readonly Color32 Brass = new Color32(232, 206, 148, 255);

        /// <summary>
        /// Los colores del personaje especial (<see cref="CrowdLookRecipes.Special"/>), en el orden de <see cref="CrowdLookZone"/>:
        /// piel anaranjada, cardado rubio, traje azul marino, camisa blanca y corbata roja.
        /// </summary>
        public static readonly Color32[] Special = Hex("E8955A", "E07F52", "EEC860", "FCFAF2", "1A161A", "A0453F", "382F38", "9E2A30",
            "26324F", "33426A", "F6F3EC", "D3222C", "222C46", "222C46", "1E1B1E", "36261E", "151B2C", "221E24", "96603A", "C9805F",
            "5E3A26", "E8CE94");

        /// <summary>
        /// Los colores del político (<see cref="CrowdLookRecipes.Politician"/>): pelo canoso, orejas sonrosadas, traje azul
        /// noche, camisa blanca y corbata azul.
        /// </summary>
        public static readonly Color32[] Politician = Hex("F0C4A2", "E39A84", "D2CEC6", "FCFAF2", "1A161A", "8A3A3A", "382F38", "9E2A30",
            "1F2840", "2C3757", "F6F3EC", "4A7FC1", "1B2236", "1B2236", "1E1B1E", "36261E", "121826", "221E24", "96603A", "C9805F",
            "5E3A26", "E8CE94");

        /// <summary>
        /// Los colores del líder (<see cref="CrowdLookRecipes.Leader"/>): pelo negro, chaqueta Mao y pantalón casi negros,
        /// botones grises.
        /// </summary>
        public static readonly Color32[] Leader = Hex("EBC29C", "DEA286", "1C191B", "FCFAF2", "1A161A", "70222A", "382F38", "9E2A30",
            "2A2A2E", "37373C", "2A2A2E", "2A2A2E", "232327", "232327", "161416", "36261E", "5A5A62", "221E24", "96603A", "C9805F",
            "5E3A26", "E8CE94");

        /// <summary>
        /// Crea la textura con <paramref name="rows"/> conjuntos: los <paramref name="formalRows"/> primeros, de vestir; el resto, de calle.
        /// </summary>
        /// <remarks>Detrás, una fila más por cada personaje especial de <paramref name="specials"/>, con sus colores.</remarks>
        public static Texture2D Create(int rows, int formalRows, uint seed, System.Collections.Generic.IReadOnlyList<Color32[]> specials = null)
        {
            var random = new Random(Unity.Mathematics.math.hash(new Unity.Mathematics.uint2(seed, 0xC2B2AE35u)) | 1u);
            int extra = specials?.Count ?? 0;
            int total = rows + extra;
            var pixels = new Color32[Columns * total];
            var row = new Color32[Columns];
            var decks = new Decks();
            for (int r = 0; r < rows; r++)
            {
                Fill(row, r < formalRows, decks, ref random);
                row.CopyTo(pixels, r * Columns);
            }

            for (int k = 0; k < extra; k++)
            {
                System.Array.Clear(row, 0, row.Length);
                specials[k].CopyTo(row, 0);
                row.CopyTo(pixels, (rows + k) * Columns);
            }

            return Build(pixels, total);
        }

        /// <summary>Una sola fila con el señor de azul de siempre (la variedad está apagada).</summary>
        public static Texture2D CreateClassic()
        {
            var row = new Color32[Columns];
            Color32[] classic = Hex("ECB486", "E28A70", "5C3824", "FCFAF2", "1A161A", "70222A", "382F38", "9E2A30", "3E63A0", "567EBC",
                "F4EEDE", "D6342E", "2E487A", "ECB486", "683C26", "36261E", "223254", "221E24", "96603A", "C9805F", "5E3A26", "E8CE94");
            classic.CopyTo(row, 0);
            return Build(row, 1);
        }

        /// <summary>
        /// Los colores de una prenda, por turno y barajados: salen todos antes de repetir ninguno, así que ninguno abunda por
        /// azar y dos conjuntos seguidos nunca llevan el mismo.
        /// </summary>
        private sealed class Deck
        {
            private readonly Color32[] _cards;
            private int _next;

            public Deck(Color32[] colors)
            {
                _cards = (Color32[])colors.Clone();
                _next = _cards.Length;
            }

            /// <summary>El siguiente que vaya bien con <paramref name="worn"/>. Si no queda ninguno, el siguiente sin más.</summary>
            public Color32 Draw(ref Random random, params Color32[] worn)
            {
                if (_next >= _cards.Length)
                {
                    Color32 last = _cards[_cards.Length - 1];
                    for (int i = _cards.Length - 1; i > 0; i--)
                    {
                        Swap(i, random.NextInt(i + 1));
                    }

                    if (Difference(_cards[0], last) == 0)
                    {
                        Swap(0, _cards.Length - 1);
                    }

                    _next = 0;
                }

                for (int i = _next; i < _cards.Length; i++)
                {
                    if (GoesWith(_cards[i], worn))
                    {
                        Swap(_next, i); // Los que se saltan siguen en el mazo para el siguiente.
                        return _cards[_next++];
                    }
                }

                // Con lo que queda en el mazo no pega nada: uno de los ya repartidos que sí.
                int start = random.NextInt(_cards.Length);
                for (int i = 0; i < _cards.Length; i++)
                {
                    Color32 card = _cards[(start + i) % _cards.Length];
                    if (GoesWith(card, worn))
                    {
                        return card;
                    }
                }

                return _cards[_next++];
            }

            private void Swap(int a, int b) => (_cards[a], _cards[b]) = (_cards[b], _cards[a]);
        }

        /// <summary>Un mazo por prenda (ver <see cref="Deck"/>).</summary>
        private sealed class Decks
        {
            public readonly Deck Suits = new Deck(CrowdLookPalette.Suits);
            public readonly Deck Tops = new Deck(CrowdLookPalette.Tops);
            public readonly Deck Trims = new Deck(CrowdLookPalette.Tops);
            public readonly Deck Trousers = new Deck(CrowdLookPalette.Trousers);
            public readonly Deck Accents = new Deck(CrowdLookPalette.Accents);
            public readonly Deck Scarves = new Deck(CrowdLookPalette.Accents);
            public readonly Deck Hats = new Deck(CrowdLookPalette.Hats);
            public readonly Deck Bands = new Deck(CrowdLookPalette.Accents);
            public readonly Deck Tights = new Deck(CrowdLookPalette.Tights);
            public readonly Deck Shoes = new Deck(CrowdLookPalette.Shoes);
            public readonly Deck Sneakers = new Deck(CrowdLookPalette.Sneakers);
            public readonly Deck Bags = new Deck(CrowdLookPalette.Bags);
        }

        private static void Fill(Color32[] row, bool formal, Decks decks, ref Random random)
        {
            Color32 skin = Pick(Skins, ref random);
            Set(row, CrowdLookZone.Skin, skin);
            Set(row, CrowdLookZone.Nose, Color32.Lerp(skin, Blush, 0.32f));
            Set(row, CrowdLookZone.Hair, PickHair(Luminance(skin) < 0.52f, ref random));
            Set(row, CrowdLookZone.Eye, EyeWhite);
            Set(row, CrowdLookZone.Pupil, Ink);
            Set(row, CrowdLookZone.Mouth, MouthRed);

            // Manda la prenda de arriba: todo lo demás se elige para que vaya con ella (GoesWith).
            Color32 torso = (formal ? decks.Suits : decks.Tops).Draw(ref random);
            Color32 accent = decks.Accents.Draw(ref random, torso);
            Set(row, CrowdLookZone.Torso, torso);
            Set(row, CrowdLookZone.TorsoTrim, formal || random.NextFloat() < 0.5f ? Trim(torso) : decks.Trims.Draw(ref random, torso));
            Set(row, CrowdLookZone.Shirt, Pick(Shirts, ref random));
            Set(row, CrowdLookZone.Accent, accent);
            Set(row, CrowdLookZone.Button, Darken(torso, 0.5f));

            // De vestir, más de la mitad llevan el pantalón a juego.
            Color32 legs = formal && random.NextFloat() < 0.6f ? Darken(torso, 0.78f) : decks.Trousers.Draw(ref random, torso);
            Set(row, CrowdLookZone.Legs, legs);
            // Las piernas al aire, solo con ropa de calle: con abrigo o falda de vestir, siempre medias.
            Set(row, CrowdLookZone.Stockings, random.NextFloat() < 0.55f && !formal ? skin : decks.Tights.Draw(ref random, torso));
            Set(row, CrowdLookZone.Shoe, formal || random.NextFloat() < 0.4f ? decks.Shoes.Draw(ref random) : decks.Sneakers.Draw(ref random, torso, legs));
            Set(row, CrowdLookZone.Sole, SoleBrown);

            Color32 hat = decks.Hats.Draw(ref random, torso);
            Set(row, CrowdLookZone.Hat, hat);
            Set(row, CrowdLookZone.HatBand, decks.Bands.Draw(ref random, hat, torso));
            Set(row, CrowdLookZone.Glasses, Pick(Frames, ref random));
            Color32 bag = decks.Bags.Draw(ref random, torso);
            Set(row, CrowdLookZone.Bag, bag);
            // Fondo, tapa y cintas de la mochila: de cuero en las oscuras y del mismo color, más oscuro, en las claras.
            Set(row, CrowdLookZone.BagTrim, Luminance(bag) < 0.32f ? BagLeather : Darken(bag, 0.55f));
            Set(row, CrowdLookZone.Buckle, Brass);
            Set(row, CrowdLookZone.Scarf, decks.Scarves.Draw(ref random, torso));
        }

        /// <summary>
        /// Si ese color va con todo lo que ya lleva puesto: que se distinga (si no, la corbata o la cinta desaparecerían) y, si
        /// los dos son vivos, que sean vecinos o casi opuestos en la rueda de color. Los apagados van con todo.
        /// </summary>
        private static bool GoesWith(Color32 color, Color32[] worn)
        {
            foreach (Color32 other in worn)
            {
                if (Difference(color, other) < 70)
                {
                    return false;
                }

                Color.RGBToHSV(color, out float hue, out float saturation, out _);
                Color.RGBToHSV(other, out float otherHue, out float otherSaturation, out _);
                float apart = Mathf.Abs(hue - otherHue);
                apart = Mathf.Min(apart, 1f - apart) * 360f;
                if (saturation > Vivid && otherSaturation > Vivid && apart > 50f && apart < 135f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>A partir de esta saturación un color es vivo y puede chocar con otro.</summary>
        private const float Vivid = 0.42f;

        private static Color32 PickHair(bool darkSkin, ref Random random)
        {
            float dice = random.NextFloat();
            return dice < 0.05f ? Pick(DyedHair, ref random)
                : dice < 0.20f ? Pick(GreyHair, ref random)
                : darkSkin || dice < 0.55f ? Pick(DarkHair, ref random)
                : Pick(LightHair, ref random);
        }

        private static Color32 Pick(Color32[] options, ref Random random) => options[random.NextInt(options.Length)];

        private static int Difference(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        private static float Luminance(Color32 c) => (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;

        /// <summary>Solapas, puños y ribetes: un tono más claro, o más oscuro si la prenda ya es clara.</summary>
        private static Color32 Trim(Color32 c) => Luminance(c) > 0.6f ? Darken(c, 0.82f) : Color32.Lerp(c, new Color32(255, 250, 240, 255), 0.18f);

        private static Color32 Darken(Color32 c, float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255);

        private static void Set(Color32[] row, CrowdLookZone zone, Color32 color) => row[(int)zone] = color;

        private static Texture2D Build(Color32[] pixels, int rows)
        {
            // Sin mipmaps ni filtro: cada texel es el color exacto de una zona de una persona.
            var texture = new Texture2D(Columns, rows, TextureFormat.RGBA32, false, false)
            {
                name = "Colores de la gente",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        internal static Color32[] Hex(params string[] codes) => System.Array.ConvertAll(codes, code =>
        {
            int value = System.Convert.ToInt32(code, 16);
            return new Color32((byte)(value >> 16), (byte)(value >> 8), (byte)value, 255);
        });
    }
}
