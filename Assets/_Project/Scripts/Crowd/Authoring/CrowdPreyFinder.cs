using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Cómo puntúa cada posible presa de los cuervos. Gana la puntuación más alta:
    /// <c>AloneWeight × soledad + NearWeight × cercanía</c>, las dos de 0 a 1.
    ///  - soledad = 1 / √(1 + compañía), y la compañía es la suma de los que tiene a menos de <see cref="CompanyRadius"/>: 1 si está
    ///    pegado, 0 si está justo en el borde. Sin nadie cerca, 1.
    ///  - cercanía = 1 / (1 + metros hasta el jugador / <see cref="NearHalf"/>): nunca llega a 0, así que más cerca siempre puntúa más.
    /// La raíz es para que en plena multitud, donde todos tienen mucha compañía, siga notándose quién tiene menos.
    /// Con la soledad a 6 y la cercanía a 1, quien no tiene a nadie alrededor va siempre antes que quien tiene a alguien a menos de
    /// 4 m, por lejos que esté; entre los que están igual de solos, manda la cercanía.
    /// </summary>
    [Serializable]
    public struct PreyScoring
    {
        /// <summary>Lo que vale estar completamente solo.</summary>
        public float AloneWeight;

        /// <summary>Lo que vale estar pegado al jugador.</summary>
        public float NearWeight;

        /// <summary>Hasta cuántos metros alguien hace compañía.</summary>
        public float CompanyRadius;

        /// <summary>A cuántos metros del jugador la cercanía vale la mitad.</summary>
        public float NearHalf;

        /// <summary>Más cerca del jugador que esto (m) no se elige a nadie: el picado pasaría por la cara de la cámara.</summary>
        public float PlayerGap;

        public static PreyScoring Default => new PreyScoring
        {
            AloneWeight = 6f,
            NearWeight = 1f,
            CompanyRadius = 8f,
            NearHalf = 30f,
            PlayerGap = 4f,
        };
    }

    /// <summary>
    /// Puntúa a toda la calle (ver <see cref="PreyScoring"/>) y guarda las mejores presas, de mejor a peor. Va en dos trabajos que
    /// nadie espera: se pide con <see cref="Request"/> y se recoge en otro frame con <see cref="Collect"/>, cuando ya ha acabado.
    ///
    /// Lo que calcula CrowdNeighborSystem no sirve aquí: son fuerzas, solo de los que están a un paso, cuenta también a los muertos y
    /// se está escribiendo mientras se dibuja (leerlo sería esperarlo). Esto tiene su propia rejilla y no compara a todos con todos:
    /// con la cuenta de cada celda sale lo máximo que puede puntuar cada uno, y la puntuación de verdad solo se calcula, de más a
    /// menos prometedor, hasta que ninguno de los que quedan puede entrar en la lista. El resultado es el exacto.
    /// Solo desde el hilo principal.
    /// </summary>
    public sealed class CrowdPreyFinder : IDisposable
    {
        /// <summary>Una presa, con lo que puntúa.</summary>
        public struct Prey
        {
            public Entity Agent;
            public float Score;
        }

        /// <summary>Cuántas presas se guardan de cada búsqueda.</summary>
        public const int Kept = 12;

        private const float CellSize = 2f;
        private const int Buckets = 64;

        private NativeList<Person> _people = new NativeList<Person>(Allocator.Persistent);
        private NativeList<Person> _sorted = new NativeList<Person>(Allocator.Persistent);
        private NativeList<int> _starts = new NativeList<int>(Allocator.Persistent);
        private NativeList<int> _next = new NativeList<int>(Allocator.Persistent);
        private NativeList<Entity> _skip = new NativeList<Entity>(Allocator.Persistent);
        private NativeList<Prey> _best = new NativeList<Prey>(Kept + 1, Allocator.Persistent);
        private readonly List<Prey> _found = new List<Prey>(Kept);
        private JobHandle _job;

        /// <summary>Hay una búsqueda en marcha o sin recoger.</summary>
        public bool Busy { get; private set; }

        /// <summary>Las presas de la última búsqueda recogida, de mejor a peor.</summary>
        public IReadOnlyList<Prey> Found => _found;

        /// <summary>
        /// Empieza a buscar entre los vivos sin marcar. No elige a los de <paramref name="skip"/> (ya va alguien a por ellos), pero sí
        /// cuentan como compañía. Devuelve false si no se puede o si la anterior sigue sin recoger.
        /// </summary>
        public bool Request(float3 player, List<Entity> skip, in PreyScoring scoring, World world = null)
        {
            if (Busy || !CrowdCommands.TryGetWalkableBounds(out Rect bounds, world)
                || !CrowdCommands.TryGetUnmarked(out EntityManager entityManager, out EntityQuery query, world))
            {
                return false;
            }

            _skip.Clear();
            foreach (Entity agent in skip)
            {
                _skip.Add(agent);
            }

            _people.Clear();

            // Detrás de quien esté moviendo a la gente, y quien la mueva luego, detrás de la copia: el hilo principal no espera a nadie.
            JobHandle copied = new CopyJob
            {
                Entities = entityManager.GetEntityTypeHandle(),
                Transforms = entityManager.GetComponentTypeHandle<LocalTransform>(true),
                People = _people,
            }.Schedule(query, query.GetDependency());
            query.AddDependency(copied);

            _job = new ScoreJob
            {
                People = _people,
                Sorted = _sorted,
                Starts = _starts,
                Next = _next,
                Skip = _skip,
                Best = _best,
                Scoring = scoring,
                Player = player.xz,
                Origin = new float2(bounds.xMin, bounds.yMin),
                Size = math.max(1, (int2)math.ceil(new float2(bounds.width, bounds.height) / CellSize)),
            }.Schedule(copied);
            JobHandle.ScheduleBatchedJobs();
            Busy = true;
            return true;
        }

        /// <summary>Si la búsqueda ya ha acabado, pone sus presas en <see cref="Found"/> y devuelve true. Si no, no espera.</summary>
        public bool Collect()
        {
            if (!Busy || !_job.IsCompleted)
            {
                return false;
            }

            _job.Complete();
            Busy = false;
            _found.Clear();
            foreach (Prey prey in _best)
            {
                _found.Add(prey);
            }

            return true;
        }

        public void Dispose()
        {
            _job.Complete();
            Busy = false;
            _people.Dispose();
            _sorted.Dispose();
            _starts.Dispose();
            _next.Dispose();
            _skip.Dispose();
            _best.Dispose();
        }

        private struct Person
        {
            public Entity Agent;
            public float2 Position;
        }

        [BurstCompile]
        private struct CopyJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle Entities;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> Transforms;
            public NativeList<Person> People;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<Entity> entities = chunk.GetNativeArray(Entities);
                NativeArray<LocalTransform> transforms = chunk.GetNativeArray(ref Transforms);
                var alive = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (alive.NextEntityIndex(out int i))
                {
                    People.Add(new Person { Agent = entities[i], Position = transforms[i].Position.xz });
                }
            }
        }

        [BurstCompile]
        private struct ScoreJob : IJob
        {
            public NativeList<Person> People;
            public NativeList<Person> Sorted; // Por celdas: los de la celda c van de Starts[c] a Starts[c + 1].
            public NativeList<int> Starts;
            public NativeList<int> Next; // El siguiente de su mismo montón (-1 = el último).
            [ReadOnly] public NativeList<Entity> Skip;
            public NativeList<Prey> Best;
            public PreyScoring Scoring;
            public float2 Player;
            public float2 Origin;
            public int2 Size;

            public void Execute()
            {
                Best.Clear();
                SortByCell();

                // Lo mínimo que acompaña alguien de una celda a tantas de distancia: como mucho, están de esquina a esquina.
                float radius = math.max(0.1f, Scoring.CompanyRadius);
                int reach = math.max(1, (int)math.ceil(radius / CellSize));
                int across = 2 * reach + 1;
                var least = new NativeArray<float>(across * across, Allocator.Temp);
                for (int y = -reach; y <= reach; y++)
                {
                    for (int x = -reach; x <= reach; x++)
                    {
                        float farthest = CellSize * math.length(new float2(math.abs(x) + 1, math.abs(y) + 1));
                        least[(y + reach) * across + x + reach] = math.max(0f, 1f - farthest / radius);
                    }
                }

                // Montones según lo máximo que puede puntuar cada uno.
                float top = math.max(1e-3f, Scoring.AloneWeight + Scoring.NearWeight);
                var heads = new NativeArray<int>(Buckets, Allocator.Temp);
                for (int b = 0; b < Buckets; b++)
                {
                    heads[b] = -1;
                }

                Next.ResizeUninitialized(Sorted.Length);
                for (int y = 0; y < Size.y; y++)
                {
                    for (int x = 0; x < Size.x; x++)
                    {
                        int cell = y * Size.x + x;
                        int from = Starts[cell], to = Starts[cell + 1];
                        if (from == to)
                        {
                            continue;
                        }

                        float company = LeastCompany(x, y, reach, least) - least[reach * across + reach]; // Sin contarse a sí mismo.
                        for (int i = from; i < to; i++)
                        {
                            float distance = math.distance(Sorted[i].Position, Player);
                            if (distance < Scoring.PlayerGap)
                            {
                                Next[i] = -1;
                                continue;
                            }

                            int bucket = math.clamp((int)(Score(company, distance) / top * Buckets), 0, Buckets - 1);
                            Next[i] = heads[bucket];
                            heads[bucket] = i;
                        }
                    }
                }

                for (int b = Buckets - 1; b >= 0; b--)
                {
                    // El montón, con un pelo de margen por el redondeo.
                    if (Best.Length == Kept && (b + 1.001f) * top / Buckets <= Best[Kept - 1].Score)
                    {
                        break;
                    }

                    for (int i = heads[b]; i >= 0; i = Next[i])
                    {
                        Consider(i, radius);
                    }
                }
            }

            private float Score(float company, float distance) =>
                Scoring.AloneWeight / math.sqrt(1f + company) + Scoring.NearWeight / (1f + distance / math.max(0.1f, Scoring.NearHalf));

            private int2 Cell(float2 position) => math.clamp((int2)math.floor((position - Origin) / CellSize), 0, Size - 1);

            private void SortByCell()
            {
                int cells = Size.x * Size.y;
                Starts.Clear();
                Starts.Resize(cells + 1, NativeArrayOptions.ClearMemory);
                Sorted.ResizeUninitialized(People.Length);
                for (int i = 0; i < People.Length; i++)
                {
                    int2 cell = Cell(People[i].Position);
                    Starts[cell.y * Size.x + cell.x]++;
                }

                int total = 0;
                for (int c = 0; c <= cells; c++)
                {
                    total += Starts[c];
                    Starts[c] = total; // De momento, el final; al repartir de atrás adelante acaba siendo el principio.
                }

                for (int i = People.Length - 1; i >= 0; i--)
                {
                    int2 cell = Cell(People[i].Position);
                    Sorted[--Starts.ElementAt(cell.y * Size.x + cell.x)] = People[i];
                }
            }

            /// <summary>La compañía que tiene, como poco, cualquiera de la celda.</summary>
            private float LeastCompany(int x, int y, int reach, NativeArray<float> least)
            {
                float total = 0f;
                int first = math.max(0, x - reach), last = math.min(Size.x - 1, x + reach);
                for (int row = math.max(0, y - reach); row <= math.min(Size.y - 1, y + reach); row++)
                {
                    int weights = (row - y + reach) * (2 * reach + 1) + reach - x;
                    for (int column = first; column <= last; column++)
                    {
                        float weight = least[weights + column];
                        if (weight > 0f)
                        {
                            int cell = row * Size.x + column;
                            total += weight * (Starts[cell + 1] - Starts[cell]);
                        }
                    }
                }

                return total;
            }

            /// <summary>Calcula la puntuación de verdad y, si cabe, lo mete en la lista en su sitio.</summary>
            private void Consider(int index, float radius)
            {
                Person person = Sorted[index];
                float distance = math.distance(person.Position, Player);
                float worst = Best.Length == Kept ? Best[Kept - 1].Score : -1f;
                int2 low = Cell(person.Position - radius), high = Cell(person.Position + radius);
                float company = 0f;
                int middle = Cell(person.Position).y;
                for (int step = 0; step <= 2 * math.max(middle - low.y, high.y - middle); step++)
                {
                    // De su fila hacia fuera: los de al lado son los que más acompañan, y antes se ve que no llega.
                    int y = middle + ((step & 1) == 0 ? step / 2 : -(step + 1) / 2);
                    if (y < low.y || y > high.y)
                    {
                        continue;
                    }

                    int to = Starts[y * Size.x + high.x + 1];
                    for (int i = Starts[y * Size.x + low.x]; i < to; i++)
                    {
                        float apart = math.distance(Sorted[i].Position, person.Position);
                        company += i != index ? math.max(0f, 1f - apart / radius) : 0f;
                    }

                    if (Score(company, distance) <= worst)
                    {
                        return; // Con los que faltan por contar solo puede bajar.
                    }
                }

                if (Skip.Contains(person.Agent))
                {
                    return;
                }

                var prey = new Prey { Agent = person.Agent, Score = Score(company, distance) };
                int place = Best.Length;
                Best.Add(prey);
                for (; place > 0 && Best[place - 1].Score < prey.Score; place--)
                {
                    Best[place] = Best[place - 1];
                }

                Best[place] = prey;
                if (Best.Length > Kept)
                {
                    Best.RemoveAt(Kept);
                }
            }
        }
    }
}
