using System;
using System.Collections.Generic;
using UnityEngine;

namespace AuscultaVR.Data
{
    /// <summary>
    /// Which anatomy to show for each listening zone. Educational approximation, pending medical
    /// review. A highlight shows what lies near a listening point, not where a recorded sound arose.
    /// </summary>
    [CreateAssetMenu(menuName = "AuscultaVR/Anatomy Mapping", fileName = "AnatomyMapping")]
    public sealed class AnatomyMappingSO : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public AuscultationZoneSO zone;
            [Tooltip("Plain-language name of the region near this point.")]
            public string regionName;
            [Tooltip("Structure ids to highlight; a point can overlie more than one.")]
            public string[] structures = Array.Empty<string>();
        }

        [SerializeField] List<Entry> entries = new List<Entry>();

        public IReadOnlyList<Entry> Entries => entries;

        public bool TryGet(AuscultationZoneSO zone, out Entry entry)
        {
            foreach (var candidate in entries)
            {
                if (candidate.zone == zone)
                {
                    entry = candidate;
                    return true;
                }
            }
            entry = null;
            return false;
        }

        internal void SetEntries(List<Entry> values) => entries = values;
    }
}
