using System.Collections.Generic;
using GranVia.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace GranVia.Crowd
{
    /// <summary>
    /// Gestos horneados del peatón (Tools/Blender/PeatonVario/gestos.py), en el orden de sus archivos. No se mezclan:
    /// los de sentado empiezan y acaban en la misma postura, y los de pie en la del que se para.
    /// </summary>
    public enum CrowdGesture : byte
    {
        /// <summary>De pie a sentado; al revés, se levanta.</summary>
        SitDown = 0,
        SitLook = 1,
        SitTalk = 2,
        SitDrink = 3,
        StandTalk = 4,
        StandLook = 5,
    }

    /// <summary>Duración de los gestos (singleton). Solo existe si el modelo los trae.</summary>
    public struct CrowdGestures : IComponentData
    {
        public const int Count = 6;

        /// <summary>Los gestos y, detrás, las acciones (<see cref="CrowdAction"/>) si el modelo las trae.</summary>
        public FixedList512Bytes<float> Durations;

        public readonly bool HasActions => Durations.Length >= CrowdActionTable.First + CrowdActionTable.Count;
    }

    /// <summary>En qué punto está quien usa un sitio de la ciudad.</summary>
    public enum ActivityStage : byte
    {
        /// <summary>Va a lo suyo.</summary>
        None = 0,

        /// <summary>Anda hacia el sitio como uno más, esquivando a los demás.</summary>
        Going = 1,

        // A partir de aquí lo coloca AgentActivitySystem, no CrowdLocomotionSystem.

        /// <summary>Recién creada la multitud: aparece ya en su sitio.</summary>
        Appearing = 2,

        /// <summary>Los últimos pasos, entre los muebles.</summary>
        Entering = 3,

        /// <summary>Se para y se gira.</summary>
        Settling = 4,
        Sitting = 5,
        Using = 6,
        Rising = 7,

        /// <summary>Sale de entre los muebles.</summary>
        Leaving = 8,
    }

    /// <summary>Lo que hace un peatón en un sitio de la ciudad (<see cref="StreetPlace"/>).</summary>
    public struct AgentActivity : IComponentData
    {
        public const int NoPlace = -1;

        // Medidas de la postura de sentado a escala 1 (la pose está en gestos.py).

        /// <summary>Altura a la que apoya el muslo.</summary>
        public const float SeatHeight = 0.49f;

        /// <summary>Cuánto queda el asiento por detrás de los pies, que son el pivote del peatón.</summary>
        public const float SeatBack = 0.42f;

        /// <summary>Índice en <see cref="CrowdPlaceSet.Places"/>.</summary>
        public int Place;
        public ActivityStage Stage;
        public CrowdGesture Gesture;

        /// <summary>Progreso (0..1) de lo que esté haciendo, o segundos en esa etapa. Sin sitio: lo que tarda en apetecerle otro.</summary>
        public float Time;

        /// <summary>Segundos que le quedan en el sitio.</summary>
        public float Left;

        /// <summary>¿Lo coloca AgentActivitySystem? Entonces nadie lo empuja.</summary>
        public bool IsPlaced => Stage > ActivityStage.Going;

        /// <summary>¿Lleva su propia animación, y no la de andar?</summary>
        public bool IsAnimated => Stage >= ActivityStage.Settling && Stage <= ActivityStage.Rising;

        /// <summary>¿Está sentado, o casi?</summary>
        public bool IsSeated =>
            (Stage == ActivityStage.Using && (Gesture <= CrowdGesture.SitDrink || (int)Gesture >= CrowdActionTable.FirstSeated))
            || ((Stage == ActivityStage.Sitting || Stage == ActivityStage.Rising) && Time > 0.6f);
    }

    /// <summary>Sitios de la ciudad, repartidos en celdas para encontrar los de alrededor.</summary>
    public struct CrowdPlaceSet
    {
        public const float CellSize = 5f;

        public float2 Origin;
        public int2 Cells;
        public int Groups;
        public BlobArray<StreetPlace> Places;

        /// <summary>Por grupo, el sitio de quien da un espectáculo callejero (el resto lo mira), o -1 si es un corrillo normal.</summary>
        public BlobArray<int> Performer;

        /// <summary>Por celda, dónde empiezan sus sitios en <see cref="Sorted"/>; uno más al final.</summary>
        public BlobArray<int> CellStart;
        public BlobArray<int> Sorted;

        public int2 CellOf(float2 position) =>
            math.clamp((int2)math.floor((position - Origin) / CellSize), int2.zero, Cells - 1);

        public static BlobAssetReference<CrowdPlaceSet> Create(IReadOnlyList<StreetPlace> places, float2 min, float2 max)
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref CrowdPlaceSet root = ref builder.ConstructRoot<CrowdPlaceSet>();
            root.Origin = min;
            root.Cells = math.max((int2)math.ceil((max - min) / CellSize), 1);
            root.Groups = 0;
            BlobBuilderArray<StreetPlace> copies = builder.Allocate(ref root.Places, places.Count);
            BlobBuilderArray<int> starts = builder.Allocate(ref root.CellStart, root.Cells.x * root.Cells.y + 1);
            BlobBuilderArray<int> sorted = builder.Allocate(ref root.Sorted, places.Count);

            var cells = new int[places.Count];
            var next = new int[starts.Length];
            for (int i = 0; i < places.Count; i++)
            {
                copies[i] = places[i];
                root.Groups = math.max(root.Groups, places[i].Group + 1);
                int2 cell = root.CellOf(places[i].Access);
                cells[i] = cell.y * root.Cells.x + cell.x;
                next[cells[i] + 1]++;
            }

            // Uno de cada tres corrillos de tres o más es un espectáculo: actúa el primero y los demás lo rodean.
            BlobBuilderArray<int> performers = builder.Allocate(ref root.Performer, math.max(root.Groups, 1));
            var members = new int[performers.Length];
            for (int g = 0; g < performers.Length; g++)
            {
                performers[g] = -1;
            }

            for (int i = places.Count - 1; i >= 0; i--)
            {
                int group = places[i].Group;
                members[group] += places[i].Kind == StreetPlaceKind.Chat ? 1 : 0;
                if (members[group] >= 3 && math.hash(new int2(group, 77)) % 3 == 0)
                {
                    performers[group] = i; // Se queda el último en escribir, que es el primero del grupo.
                }
            }

            for (int c = 1; c < next.Length; c++)
            {
                next[c] += next[c - 1];
            }

            for (int c = 0; c < next.Length; c++)
            {
                starts[c] = next[c];
            }

            for (int i = 0; i < places.Count; i++)
            {
                sorted[next[cells[i]]++] = i;
            }

            return builder.CreateBlobAssetReference<CrowdPlaceSet>(Allocator.Persistent);
        }
    }

    /// <summary>Sitios que puede usar la gente (singleton).</summary>
    public struct CrowdPlaces : IComponentData
    {
        public BlobAssetReference<CrowdPlaceSet> Value;
    }
}
