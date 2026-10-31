using System;

// Plain classes that JsonUtility fills from clips_manifest.json (schema v1, see
// docs/dataset-and-audio.md §6). Field names match the JSON keys, so they are snake_case.
// Only the fields Unity needs are declared; the rest of the manifest is ignored.
#pragma warning disable IDE1006 // naming
namespace AuscultaVR.Editor
{
    [Serializable]
    sealed class ClipManifest
    {
        public int schema_version;
        public string audio_root;
        public string[] labels;
        public ManifestPosition[] positions;
        public ManifestClip[] clips;
    }

    [Serializable]
    sealed class ManifestPosition
    {
        public string id;
        public string icbhi_code;
        public string name;
    }

    [Serializable]
    sealed class ManifestClip
    {
        public string id;
        public string file;
        public string label;
        public string position;
        public string subject_id;
        public string source_recording_id;
        public ManifestSource source;
        public ManifestAudio audio;
    }

    [Serializable]
    sealed class ManifestSource
    {
        public string device;
        public float start_s;
        public float end_s;
    }

    [Serializable]
    sealed class ManifestAudio
    {
        public int sample_rate;
        public int channels;
        public float duration_s;
    }

    [Serializable]
    class StudySplit
    {
        public int schema_version;
        public StudySplitGroups groups;
    }

    [Serializable]
    class StudySplitGroups
    {
        public StudySplitGroup training;
        public StudySplitGroup test_a;
        public StudySplitGroup test_b;
    }

    [Serializable]
    class StudySplitGroup
    {
        public string[] subjects;
    }
}
