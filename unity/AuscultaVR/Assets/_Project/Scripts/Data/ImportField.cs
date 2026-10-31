using System.Collections.Generic;

namespace AuscultaVR.Data
{
    static class ImportField
    {
        /// <summary>Assigns <paramref name="value"/> and records <paramref name="name"/> if it differed.</summary>
        public static void Set<T>(ref T field, T value, string name, List<string> changed)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return;
            field = value;
            changed.Add(name);
        }
    }
}
