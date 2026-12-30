using System;
using System.Collections.Generic;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>Rama del árbol de mejoras: da nombre y color a sus nodos.</summary>
    public enum UpgradeBranch
    {
        Siega = 0,
        Sombra = 1,
        /// <summary>Antes «Marca» (el contagio, ya fuera del árbol): ahora las armas de matanza cuerpo a cuerpo.</summary>
        Carniceria = 2,
        Cosecha = 3,
        Aura = 4,
        Arsenal = 5,

        // Las cuatro ramas del árbol de ahora. Las de arriba son del de antes.
        CuerpoACuerpo = 6,
        Distancia = 7,
        Magia = 8,
        Jugador = 9,
    }

    /// <summary>Requisito para poder comprar una mejora: tener otra a cierto nivel.</summary>
    [Serializable]
    public struct UpgradeRequirement
    {
        public UpgradeDefinition upgrade;

        [Min(1)] public int minLevel;
    }

    /// <summary>
    /// Datos de una mejora (T5): solo datos, nunca el progreso del jugador (ese va en
    /// <see cref="UpgradeProgress"/>). Coste por nivel = <see cref="BaseCost"/> × <see cref="CostGrowth"/>^nivel,
    /// redondeado hacia arriba. Con <see cref="laterCost"/>, el primero cuesta <see cref="BaseCost"/> y la cuenta empieza ahí en el segundo.
    /// </summary>
    [CreateAssetMenu(fileName = "Upgrade", menuName = "Gran Vía/Mejora")]
    public sealed class UpgradeDefinition : ScriptableObject
    {
        [Tooltip("Identificador estable para guardar la partida. No cambiarlo una vez publicado.")]
        [SerializeField] private string id;

        [SerializeField] private string displayName;

        [SerializeField, TextArea(2, 4)] private string description;

        [Tooltip("Imagen propia (aún sin usar: el árbol dibuja el icono de «glyph»).")]
        [SerializeField] private Sprite icon;

        [Header("Árbol")]
        [Tooltip("Rama del árbol: color de su halo y nombre en la ficha.")]
        [SerializeField] private UpgradeBranch branch;

        [Tooltip("Posición del nodo, en unidades del árbol: la calavera está en (0, 0) y la y sube.")]
        [SerializeField] private Vector2 nodePosition;

        [Tooltip("Icono del nodo, dibujado por código.")]
        [SerializeField] private UpgradeGlyph glyph = UpgradeGlyph.Skull;

        [Tooltip("Piedra angular: nodo grande (un rombo), normalmente de un solo nivel, que cambia el juego.")]
        [SerializeField] private bool keystone;

        [Tooltip("Frase de ambiente al pie de la ficha.")]
        [SerializeField, TextArea(1, 3)] private string flavor;

        [Header("Inglés")]
        [Tooltip("Nombre en inglés. Vacío = el de español.")]
        [SerializeField] private string displayNameEn;

        [SerializeField, TextArea(2, 4)] private string descriptionEn;

        [SerializeField, TextArea(1, 3)] private string flavorEn;

        [Header("Coste")]
        [Tooltip("Almas que cuesta el primer nivel.")]
        [SerializeField, Min(0f)] private float baseCost = 10f;

        [Tooltip("Cuánto se multiplica el coste con cada nivel comprado.")]
        [SerializeField, Min(1f)] private float costGrowth = 1.5f;

        [Tooltip("Lo que cuesta el segundo nivel; desde ahí se multiplica. 0 = sigue la cuenta del primero. Para lo que se desbloquea caro y se mejora por menos.")]
        [SerializeField, Min(0f)] private float laterCost;

        [Tooltip("Nivel máximo. 0 = sin límite.")]
        [SerializeField, Min(0)] private int maxLevel;

        [Header("Efecto")]
        [SerializeField] private UpgradeStat stat;

        [SerializeField] private UpgradeEffectMode mode;

        [Tooltip("Suma: lo que da el primer nivel. Multiplica: el factor por nivel.")]
        [SerializeField] private float firstLevelValue = 1f;

        [Tooltip("Solo para Suma: lo que da cada nivel a partir del segundo.")]
        [SerializeField] private float perLevelValue = 1f;

        [Header("Requisitos")]
        [SerializeField] private List<UpgradeRequirement> requirements = new List<UpgradeRequirement>();

        public string Id => string.IsNullOrEmpty(id) ? name : id;
        public string DisplayName => Pick(string.IsNullOrEmpty(displayName) ? name : displayName, displayNameEn);
        public string Description => Pick(description, descriptionEn);
        public Sprite Icon => icon;
        public UpgradeBranch Branch => branch;
        public Vector2 NodePosition => nodePosition;
        public UpgradeGlyph Glyph => glyph;
        public bool Keystone => keystone;
        public string Flavor => Pick(flavor, flavorEn);
        public float BaseCost => baseCost;
        public float CostGrowth => costGrowth;
        public int MaxLevel => maxLevel;
        public bool HasMaxLevel => maxLevel > 0;
        public UpgradeStat Stat => stat;
        public UpgradeEffectMode Mode => mode;
        public IReadOnlyList<UpgradeRequirement> Requirements => requirements;

        /// <summary>Almas que cuesta pasar del nivel <paramref name="currentLevel"/> al siguiente.</summary>
        public double CostAtLevel(int currentLevel)
        {
            return laterCost > 0f && currentLevel > 0
                ? Math.Ceiling(laterCost * Math.Pow(costGrowth, currentLevel - 1))
                : Math.Ceiling(baseCost * Math.Pow(costGrowth, currentLevel));
        }

        /// <summary>El texto en el idioma del juego. Si no hay inglés, que es por el que se buscan los demás, el español.</summary>
        private static string Pick(string spanish, string english) =>
            string.IsNullOrEmpty(english) ? spanish : Loc.T(spanish, english);

        public bool IsMaxed(int level) => HasMaxLevel && level >= maxLevel;

        /// <summary>
        /// Lo que aporta la mejora con <paramref name="level"/> niveles comprados: para Suma, la
        /// cantidad sumada; para Multiplica, el factor (1 = sin efecto).
        /// </summary>
        public float EffectAtLevel(int level)
        {
            if (mode == UpgradeEffectMode.Multiply)
            {
                return level <= 0 ? 1f : Mathf.Pow(firstLevelValue, level);
            }

            return level <= 0 ? 0f : firstLevelValue + (level - 1) * perLevelValue;
        }

        private void OnValidate()
        {
            for (int i = 0; i < requirements.Count; i++)
            {
                UpgradeRequirement requirement = requirements[i];
                requirement.minLevel = Mathf.Max(1, requirement.minLevel);
                requirements[i] = requirement;
            }
        }
    }
}
