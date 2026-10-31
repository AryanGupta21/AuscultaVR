using UnityEngine;

namespace AuscultaVR.Data
{
    /// <summary>
    /// Marks a field written by the ManifestImporter. The Inspector shows it read-only; edit the
    /// manifest and re-import instead.
    /// </summary>
    public sealed class ImporterOwnedAttribute : PropertyAttribute
    {
    }
}
