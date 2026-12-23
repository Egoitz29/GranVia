using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>
    /// Los ragdolls del pool a los que les pasa algo (caen, llevan el sombrero por el aire...), por su número. El pool tiene
    /// cientos repartidos por la memoria, y preguntárselo a todos en cada fotograma costaba más que atender a los pocos que
    /// tenían algo que hacer. Se recorre en el orden del pool y se puede quitar al que se está mirando.
    /// </summary>
    internal sealed class CrowdSlotSet
    {
        private ulong[] _bits = new ulong[8];

        public int Count { get; private set; }

        public void Set(int index, bool member)
        {
            int word = index >> 6;
            if (word >= _bits.Length)
            {
                System.Array.Resize(ref _bits, math.max(word + 1, _bits.Length * 2));
            }

            ulong bit = 1ul << (index & 63);
            if (((_bits[word] & bit) != 0) != member)
            {
                _bits[word] ^= bit;
                Count += member ? 1 : -1;
            }
        }

        /// <summary>El que va detrás de <paramref name="index"/> (el primero, con -1), o -1 si no quedan.</summary>
        public int Next(int index)
        {
            index++;
            int word = index >> 6;
            if (word >= _bits.Length)
            {
                return -1;
            }

            ulong left = _bits[word] & (ulong.MaxValue << (index & 63));
            while (left == 0)
            {
                if (++word >= _bits.Length)
                {
                    return -1;
                }

                left = _bits[word];
            }

            return (word << 6) + math.tzcnt(left);
        }

        /// <summary>El número más bajo que no está.</summary>
        public int FirstMissing()
        {
            for (int word = 0; word < _bits.Length; word++)
            {
                if (_bits[word] != ulong.MaxValue)
                {
                    return (word << 6) + math.tzcnt(~_bits[word]);
                }
            }

            return _bits.Length << 6;
        }

        public void Clear()
        {
            System.Array.Clear(_bits, 0, _bits.Length);
            Count = 0;
        }
    }
}
