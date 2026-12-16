using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>
    /// Progreso del jugador en las mejoras (T5): solo el nivel comprado de cada una, por id.
    /// Separado de los datos (<see cref="UpgradeDefinition"/>) para poder guardarlo y cargarlo
    /// (T15) con <see cref="ToJson"/> / <see cref="FromJson"/> sin tocar los assets.
    /// </summary>
    [Serializable]
    public sealed class UpgradeProgress
    {
        [Serializable]
        private struct Entry
        {
            public string id;
            public int level;
        }

        [SerializeField] private List<Entry> levels = new List<Entry>();

        public int GetLevel(string id)
        {
            foreach (Entry entry in levels)
            {
                if (entry.id == id)
                {
                    return entry.level;
                }
            }

            return 0;
        }

        public void SetLevel(string id, int level)
        {
            for (int i = 0; i < levels.Count; i++)
            {
                if (levels[i].id == id)
                {
                    levels[i] = new Entry { id = id, level = level };
                    return;
                }
            }

            levels.Add(new Entry { id = id, level = level });
        }

        public void Clear() => levels.Clear();

        public string ToJson() => JsonUtility.ToJson(this);

        public static UpgradeProgress FromJson(string json)
        {
            return string.IsNullOrEmpty(json) ? new UpgradeProgress() : JsonUtility.FromJson<UpgradeProgress>(json);
        }
    }
}
