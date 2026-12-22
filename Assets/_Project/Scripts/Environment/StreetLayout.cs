using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Trazado de la avenida de lado a lado: paseo central, calzadas y aceras, con sus bordillos, y las
    /// calles laterales. Lo comparten el suelo, los edificios y el mobiliario. Las medidas dependen de la ciudad
    /// (<see cref="StreetTheme"/>): las constantes son las de la Gran Vía.
    /// </summary>
    public sealed class StreetLayout
    {
        /// <summary>Medio ancho del paseo central de la Gran Vía.</summary>
        public const float PromenadeHalfWidth = 10f;

        /// <summary>Distancia del eje al bordillo de la acera en la Gran Vía.</summary>
        public const float RoadHalfWidth = 30f;

        /// <summary>Medio ancho de la calzada dentro de una calle lateral.</summary>
        public const float SideRoadHalfWidth = 5.8f;

        public const float KerbHeight = 0.14f;

        /// <summary>Plazoleta de cada punta: lo que sigue la avenida desde el final del trazado hasta las casas que la cierran.</summary>
        public const float EndLength = 42f;

        /// <summary>Pasos de cebra (x) de la Gran Vía. Los mismos que en el material del suelo.</summary>
        public static readonly float[] Crossings = { -330f, -160f, 40f, 160f };

        private readonly StreetTerrainProfile _profile;

        public StreetLayout(StreetEnvironmentConfig config, StreetTerrainProfile profile, Rect street, Rect walkable)
        {
            _profile = profile;
            Street = street;
            Walkable = walkable;
            AxisZ = walkable.center.y;
            SideHalfWidth = 0.5f * config.SideStreetWidth;
            Theme = config.Theme;
            switch (Theme)
            {
                case StreetTheme.CamposEliseos:
                    Promenade = 0f;
                    Road = ParisPlan.RoadHalfWidth;
                    StreetCrossings = ParisPlan.Crossings;
                    break;
                case StreetTheme.TimesSquare:
                    Promenade = TimesPlan.PlazaHalfWidth;
                    Road = TimesPlan.RoadHalfWidth;
                    StreetCrossings = TimesPlan.Crossings;
                    break;
                default:
                    Promenade = PromenadeHalfWidth;
                    Road = RoadHalfWidth;
                    StreetCrossings = Crossings;
                    break;
            }

            var positions = new List<float>();
            foreach (float normalized in config.SideStreetPositions)
            {
                positions.Add(street.xMin + normalized * street.width);
            }

            positions.Sort();
            SideStreets = positions;
        }

        /// <summary>El trazado, sin las plazoletas de las puntas: de él salen el relieve, los monumentos y lo demás que va en un sitio fijo.</summary>
        public Rect Street { get; }

        /// <summary>Por donde anda la gente: el trazado y las plazoletas, hasta las fachadas.</summary>
        public Rect Walkable { get; }
        public float AxisZ { get; }
        public float SideHalfWidth { get; }
        public IReadOnlyList<float> SideStreets { get; }

        public StreetTheme Theme { get; }

        /// <summary>Medio ancho del paseo central (0 = no hay: la calzada va de bordillo a bordillo).</summary>
        public float Promenade { get; }

        /// <summary>Distancia del eje al bordillo de las aceras.</summary>
        public float Road { get; }

        /// <summary>Pasos de cebra de esta ciudad (x).</summary>
        public IReadOnlyList<float> StreetCrossings { get; }

        /// <summary>Distancia al centro de la calle lateral más cercana.</summary>
        public float SideStreetDistance(float x)
        {
            float distance = float.MaxValue;
            foreach (float side in SideStreets)
            {
                distance = Mathf.Min(distance, Mathf.Abs(x - side));
            }

            return distance;
        }

        /// <summary>Distancia al paso de cebra más cercano de la Gran Vía.</summary>
        public static float CrossingDistance(float x)
        {
            float distance = float.MaxValue;
            foreach (float crossing in Crossings)
            {
                distance = Mathf.Min(distance, Mathf.Abs(x - crossing));
            }

            return distance;
        }

        /// <summary>Distancia al paso de cebra más cercano de esta ciudad.</summary>
        public float CrossingDistanceAt(float x)
        {
            float distance = float.MaxValue;
            foreach (float crossing in StreetCrossings)
            {
                distance = Mathf.Min(distance, Mathf.Abs(x - crossing));
            }

            return distance;
        }

        /// <summary>¿Está en la calzada (más baja que las aceras)?</summary>
        public bool IsRoad(float x, float z)
        {
            if (Theme == StreetTheme.CamposEliseos && x < Walkable.xMin)
            {
                return false; // La calzada acaba en los jardines: de ahí a la torre, césped y arena.
            }

            float across = Mathf.Abs(z - AxisZ);
            return (across > Promenade - 1e-4f && across < Road)
                || (across >= Road && SideStreetDistance(x) < SideRoadHalfWidth);
        }

        /// <summary>Altura del suelo terminado (relieve más bordillo).</summary>
        public float GroundHeight(float x, float z)
        {
            return _profile.SampleHeight(x, z) - (IsRoad(x, z) ? KerbHeight : 0f);
        }
    }
}
