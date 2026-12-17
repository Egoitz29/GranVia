using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace GranVia.Crowd
{
    /// <summary>
    /// Para pruebas: cuánto rato seguido se queda quieta cada persona y por qué. Se llama a <see cref="Sample"/> varias
    /// veces por segundo y al final se pide el resumen. Recorre a toda la gente: no usar en la partida.
    /// </summary>
    public sealed class CrowdStillness
    {
        private const float StillSpeed = 0.25f; // m/s: por debajo no se anda.

        private struct Track
        {
            public float Streak;
            public float Longest;
            public bool Resting; // Se ha parado porque quiere (en este rato quieto).
        }

        private readonly Dictionary<Entity, Track> _tracks = new Dictionary<Entity, Track>();
        private readonly float2 _center;
        private readonly float _radius;
        private float _zoneSpeed;
        private int _zoneCount;
        private int _zoneStill;
        private readonly HashSet<int2> _besideCells = new HashSet<int2>();
        private float _besideSpeed;
        private int _besideCount;
        private int _besideSlow;

        private static int2 CellOf(float3 position) => (int2)math.floor(position.xz / 1.5f);

        /// <param name="center">Zona que se mide aparte (por ejemplo, donde hay muertos).</param>
        public CrowdStillness(float2 center, float radius)
        {
            _center = center;
            _radius = radius;
        }

        public void Sample(float elapsed)
        {
            EntityManager entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, LocalTransform, AgentVelocity, AgentLocomotion, AgentNavigation, AgentActivity>()
                .WithDisabled<AgentDeath>()
                .Build(entityManager);
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<LocalTransform> transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using NativeArray<AgentVelocity> velocities = query.ToComponentDataArray<AgentVelocity>(Allocator.Temp);
            using NativeArray<AgentLocomotion> locomotions = query.ToComponentDataArray<AgentLocomotion>(Allocator.Temp);
            using NativeArray<AgentNavigation> navigations = query.ToComponentDataArray<AgentNavigation>(Allocator.Temp);
            using NativeArray<AgentActivity> activities = query.ToComponentDataArray<AgentActivity>(Allocator.Temp);
            _besideCells.Clear(); // Alrededor de quien está de pie en un corrillo o mirando algo.
            for (int i = 0; i < entities.Length; i++)
            {
                if (activities[i].Stage == ActivityStage.Using && !activities[i].IsSeated)
                {
                    int2 cell = CellOf(transforms[i].Position);
                    for (int n = 0; n < 9; n++)
                    {
                        _besideCells.Add(cell + new int2(n % 3 - 1, n / 3 - 1));
                    }
                }
            }

            for (int i = 0; i < entities.Length; i++)
            {
                if (activities[i].Stage == ActivityStage.None && _besideCells.Contains(CellOf(transforms[i].Position)))
                {
                    float share = math.length(velocities[i].Value) / locomotions[i].PreferredSpeed;
                    _besideCount++;
                    _besideSpeed += share;
                    _besideSlow += share < 0.5f ? 1 : 0;
                }

                _tracks.TryGetValue(entities[i], out Track track);
                float speed = math.length(velocities[i].Value);
                bool still = speed < StillSpeed && !activities[i].IsPlaced; // Los de los bancos y corrillos no cuentan.
                track.Resting = still && (track.Resting || navigations[i].Pause > 0f);
                track.Streak = still ? track.Streak + elapsed : 0f;
                track.Longest = math.max(track.Longest, track.Resting ? 0f : track.Streak);
                _tracks[entities[i]] = track;
                if (track.Resting)
                {
                    _resting.Add(entities[i]);
                }

                if (!activities[i].IsPlaced && math.distance(transforms[i].Position.xz, _center) < _radius)
                {
                    _zoneCount++;
                    _zoneSpeed += speed / locomotions[i].PreferredSpeed;
                    _zoneStill += still ? 1 : 0;
                }
            }
        }

        private readonly HashSet<Entity> _resting = new HashSet<Entity>();

        public string Summary()
        {
            int one = 0, two = 0, five = 0;
            foreach (Track track in _tracks.Values)
            {
                one += track.Longest >= 1f ? 1 : 0;
                two += track.Longest >= 2f ? 1 : 0;
                five += track.Longest >= 5f ? 1 : 0;
            }

            int count = math.max(_zoneCount, 1);
            return $"de {_tracks.Count}: se paran porque quieren {_resting.Count}; atascados 1 s o más {one}, 2 s {two}, 5 s {five}"
                   + $" | zona: velocidad {_zoneSpeed / count:P0}, quietos {(float)_zoneStill / count:P1}, muestras {_zoneCount}"
                   + $" | junto a corrillos y mirones: velocidad {_besideSpeed / math.max(_besideCount, 1):P0}, frenados {(float)_besideSlow / math.max(_besideCount, 1):P1}";
        }
    }
}
