using System.Collections.Generic;
using GranVia.Core;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Los sitios que usa la gente: asientos de bancos, terrazas y marquesinas, corrillos, escaparates y monumentos
    /// que mirar. <see cref="StreetDresser"/> los apunta al colocar cada pieza, así que van siempre con ella.
    /// Medidas de los muebles: Tools/Blender/City/props.py y landmarks.py.
    /// </summary>
    public sealed class StreetPlaces
    {
        /// <summary>Altura del asiento de bancos y sillas.</summary>
        private const float BenchSeatHeight = 0.49f;
        private const float ChairSeatHeight = 0.482f;

        /// <summary>De la espalda a los pies de quien está sentado: ahí delante se pone de pie.</summary>
        private const float SeatToFeet = 0.42f;

        /// <summary>Separación mínima entre dos personas de pie de sitios distintos.</summary>
        private const float StandingGap = 0.6f;

        // Sillas alrededor de la mesa (SILLAS en props.py): ángulo, distancia al centro y desvío.
        private static readonly Vector3[] Chairs =
        {
            new Vector3(20f, 0.72f, 8f), new Vector3(145f, 0.70f, -10f), new Vector3(262f, 0.74f, 5f),
        };

        private readonly StreetLayout _layout;
        private readonly List<StreetPlace> _places = new List<StreetPlace>();
        private int _groups;

        public StreetPlaces(StreetLayout layout)
        {
            _layout = layout;
        }

        public IReadOnlyList<StreetPlace> All => _places;

        public int NextGroup() => _groups++;

        /// <summary>Banco: tres asientos, el respaldo detrás.</summary>
        public void Bench(Vector3 position, float yaw)
        {
            int group = NextGroup();
            for (int i = -1; i <= 1; i++)
            {
                Seat(StreetPlaceKind.Bench, position, yaw, new Vector3(0.55f * i, BenchSeatHeight, 0.05f), 1.05f, group);
            }
        }

        /// <summary>Marquesina: dos sentados y dos de pie, por si viene el autobús.</summary>
        public void BusStop(Vector3 position, float yaw)
        {
            int group = NextGroup();
            foreach (float x in new[] { -0.65f, 0.65f })
            {
                Seat(StreetPlaceKind.Bench, position, yaw, new Vector3(x, BenchSeatHeight, -0.32f), 1.35f, group);
            }

            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            foreach (float x in new[] { -1.05f, 1.2f })
            {
                Vector3 spot = position + turn * new Vector3(x, 0f, 1.6f);
                Standing(StreetPlaceKind.Look, spot.x, spot.z, turn * new Vector3(0.5f * Mathf.Sign(x), 0f, 1f), group);
            }
        }

        /// <summary>Mesa con sus tres sillas. Se entra por un lado: de frente está la mesa.</summary>
        public void Terrace(Vector3 position, float yaw)
        {
            int group = NextGroup();
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            foreach (Vector3 chair in Chairs)
            {
                // De Blender (X, Y, frente a -Y) a Unity (-X, Z = -Y, frente a +Z).
                float angle = chair.x * Mathf.Deg2Rad;
                float facing = (chair.x - 90f + chair.z) * Mathf.Deg2Rad;
                Vector3 seat = turn * new Vector3(-chair.y * Mathf.Cos(angle), 0f, -chair.y * Mathf.Sin(angle));
                Vector3 forward = turn * new Vector3(-Mathf.Sin(facing), 0f, Mathf.Cos(facing));
                Vector3 side = new Vector3(forward.z, 0f, -forward.x);
                Vector3 stand = seat * 1.08f + side * 0.55f;
                Vector3 access = stand.normalized * 1.65f;
                _places.Add(new StreetPlace
                {
                    Kind = StreetPlaceKind.Terrace,
                    Position = position + seat + Vector3.up * ChairSeatHeight,
                    Facing = Flat(forward),
                    Stand = Point(position + stand),
                    Access = Point(position + access),
                    Group = group,
                });
            }
        }

        /// <summary>Alguien de pie en ese punto. Devuelve false si ya hay otro sitio pegado.</summary>
        /// <param name="access">Desde qué distancia, por la espalda, se llega a pie. 0 = el propio punto.</param>
        public bool Standing(StreetPlaceKind kind, float x, float z, Vector3 facing, int group, float access = 0f)
        {
            var point = new float2(x, z);
            foreach (StreetPlace other in _places)
            {
                if (other.Group != group && (math.distancesq(other.Stand, point) < StandingGap * StandingGap
                                             || math.distancesq(other.Access, point) < StandingGap * StandingGap))
                {
                    return false;
                }
            }

            _places.Add(new StreetPlace
            {
                Kind = kind,
                Position = new float3(x, _layout.GroundHeight(x, z), z),
                Facing = Flat(facing),
                Stand = point,
                Access = point - access * Flat(facing),
                Group = group,
            });
            return true;
        }

        private void Seat(StreetPlaceKind kind, Vector3 position, float yaw, Vector3 local, float access, int group)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 seat = position + turn * local;
            Vector3 forward = turn * Vector3.forward;
            _places.Add(new StreetPlace
            {
                Kind = kind,
                Position = seat,
                Facing = Flat(forward),
                Stand = Point(seat + forward * SeatToFeet),
                Access = Point(position + turn * new Vector3(local.x, 0f, access)),
                Group = group,
            });
        }

        private static float2 Point(Vector3 v) => new float2(v.x, v.z);

        private static float2 Flat(Vector3 v) => math.normalizesafe(new float2(v.x, v.z), new float2(0f, 1f));
    }
}
