using Unity.Entities;

namespace GranVia.Crowd
{
    /// <summary>
    /// Lo que va haciendo un peatón por la calle: mirar el móvil, tomarse un café, hacerse un selfie, reaccionar a la
    /// Muerte... Las animaciones y los objetos salen de Tools/Blender/Acciones. Solo se ven cerca de la cámara (ver
    /// <see cref="CrowdDetailLevelSystem"/>); de lejos se le ve andar o parado. Lo lleva <see cref="AgentActionSystem"/>.
    /// </summary>
    public struct AgentAction : IComponentData
    {
        /// <summary>Lo que hace siempre que anda (nada, móvil, café...). El café y el helado se llevan, se suben, se toman y se bajan.</summary>
        public CrowdAction Habit;

        /// <summary>Lo que hace un cameo de vez en cuando, y a menudo.</summary>
        public CrowdAction Favorite;

        /// <summary>La acción que se le ve ahora mismo.</summary>
        public CrowdAction Current;

        /// <summary>La que hará en cuanto se pare.</summary>
        public CrowdAction Next;

        /// <summary>Qué modelo de objeto lleva (se reparte entre los que haya).</summary>
        public byte Variant;

        /// <summary>De pie, veces que la repite aún; andando, pasos que le quedan en esta parte.</summary>
        public byte Repeats;

        /// <summary>¿Es de los pocos que hacen estas cosas (<see cref="AgentActionSystem.ActorShare"/>)? Los demás solo andan, se sientan y charlan.</summary>
        public bool IsActor;

        /// <summary>Progreso (0..1) de la acción de pie; parándose, segundos que lleva; si no, los que faltan para poder hacer otra.</summary>
        public float Time;

        /// <summary>¿Lleva su propia animación, y no la de andar?</summary>
        public readonly bool IsStanding => (int)Current >= CrowdActionTable.FirstStanding;

        /// <summary>¿Está parándose para hacer algo?</summary>
        public readonly bool IsStopping => Next != CrowdAction.None;

        /// <summary>Al acabar un paso, la parte siguiente de las acciones de andar que tienen varias.</summary>
        public void Step(uint luck)
        {
            if (Repeats > 0)
            {
                Repeats--;
                return;
            }

            switch (Current)
            {
                case CrowdAction.CoffeeHold:
                case CrowdAction.CoffeeRaise:
                case CrowdAction.IceCreamHold:
                case CrowdAction.IceCreamRaise:
                    Current++;
                    Repeats = (byte)(Current == CrowdAction.CoffeeSip || Current == CrowdAction.IceCreamLick ? luck % 3 : 0);
                    break;
                case CrowdAction.CoffeeSip:
                case CrowdAction.IceCreamLick:
                    Current++;
                    break;
                case CrowdAction.CoffeeLower:
                    Current = CrowdAction.CoffeeHold;
                    Repeats = (byte)(3 + luck % 9);
                    break;
                case CrowdAction.IceCreamLower:
                    Current = CrowdAction.IceCreamHold;
                    Repeats = (byte)(1 + luck % 5);
                    break;
            }
        }
    }
}
