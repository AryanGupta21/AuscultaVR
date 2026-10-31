using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Where the ManifestImporter reads from and writes to. One asset in the project; created with
    /// defaults on first import.
    /// </summary>
    public sealed class ManifestImportSettings : ScriptableObject
    {
        public const string DefaultAssetPath = "Assets/_Project/Editor/ManifestImportSettings.asset";

        [Tooltip("Manifest path relative to the Unity project folder.")]
        [SerializeField] string manifestPath = "../../data/processed/clips_manifest.json";
        [SerializeField] string audioFolder = "Assets/_Project/Audio/Clips";
        [SerializeField] string clipsFolder = "Assets/_Project/ScriptableObjects/Clips";
        [SerializeField] string zonesFolder = "Assets/_Project/ScriptableObjects/Zones";
        [SerializeField] string libraryPath = "Assets/_Project/ScriptableObjects/ClipLibrary.asset";

        public string ManifestPath => manifestPath;
        public string AudioFolder => audioFolder;
        public string ClipsFolder => clipsFolder;
        public string ZonesFolder => zonesFolder;
        public string LibraryPath => libraryPath;

        internal void Configure(string manifest, string audio, string clips, string zones, string library)
        {
            manifestPath = manifest;
            audioFolder = audio;
            clipsFolder = clips;
            zonesFolder = zones;
            libraryPath = library;
        }
    }
}
