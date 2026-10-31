using System.Collections.Generic;
using AuscultaVR.Data;

namespace AuscultaVR.Audio
{
    /// <summary>Chooses the next clip from a pool. Replaceable selection policy.</summary>
    public interface IClipSelector
    {
        /// <param name="poolKey">Identifies the pool, e.g. a position id. Each pool is tracked on its own.</param>
        /// <param name="pool">Usable clips; may be empty.</param>
        /// <returns>The chosen clip, or null if the pool is empty.</returns>
        ClipEntry Next(string poolKey, IReadOnlyList<ClipEntry> pool);
    }
}
