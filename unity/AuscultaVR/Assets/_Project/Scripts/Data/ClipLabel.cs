using System;
using System.Collections.Generic;

namespace AuscultaVR.Data
{
    /// <summary>
    /// Canonical sound classes. Values are serialized as integers: do not reorder or renumber.
    /// </summary>
    public enum ClipLabel
    {
        Normal = 0,
        Crackle = 1,
        Wheeze = 2,
        Both = 3,
    }

    /// <summary>Fixed mapping between <see cref="ClipLabel"/> and the manifest's label strings.</summary>
    public static class ClipLabels
    {
        static readonly string[] Ids = { "normal", "crackle", "wheeze", "both" };

        /// <summary>Manifest label strings in enum order.</summary>
        public static IReadOnlyList<string> AllIds => Ids;

        public static string ToId(ClipLabel label) => Ids[(int)label];

        /// <summary>Exact, case-sensitive match. Unknown strings are rejected, never guessed.</summary>
        public static bool TryParse(string id, out ClipLabel label)
        {
            int index = Array.IndexOf(Ids, id);
            label = index >= 0 ? (ClipLabel)index : default;
            return index >= 0;
        }
    }
}
