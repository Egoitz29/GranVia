using Unity.Mathematics;

namespace GranVia.Core
{
    /// <summary>Qué se hace en un sitio de la ciudad.</summary>
    public enum StreetPlaceKind : byte
    {
        /// <summary>Sentarse en un banco.</summary>
        Bench = 0,

        /// <summary>Sentarse a la mesa de una terraza: también se bebe.</summary>
        Terrace = 1,

        /// <summary>De pie en un corrillo, charlando.</summary>
        Chat = 2,

        /// <summary>De pie mirando algo: un escaparate, la fuente, el quiosco, si viene el autobús.</summary>
        Look = 3,
    }

    /// <summary>
    /// Un sitio de la ciudad que ocupa una persona un rato. Lo pone el entorno; la multitud decide quién lo usa.
    /// </summary>
    public struct StreetPlace
    {
        public StreetPlaceKind Kind;

        /// <summary>Centro del asiento, a la altura a la que se sienta. De pie, el punto del suelo.</summary>
        public float3 Position;

        /// <summary>Hacia dónde mira quien lo usa (unitario, plano XZ).</summary>
        public float2 Facing;

        /// <summary>Dónde se pone de pie para sentarse (plano XZ). De pie, el mismo punto.</summary>
        public float2 Stand;

        /// <summary>Punto libre de obstáculos por el que se entra y se sale (plano XZ).</summary>
        public float2 Access;

        /// <summary>Quienes comparten banco, mesa o corrillo llevan el mismo número: si hay compañía, se charla.</summary>
        public int Group;

        public bool IsSeat => Kind == StreetPlaceKind.Bench || Kind == StreetPlaceKind.Terrace;
    }
}
