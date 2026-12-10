using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AuscultaVR.Study
{
    /// <summary>
    /// Carries the study run in progress between scenes, the same way <c>AppStateSO</c> carries the
    /// application state. Nothing here is serialized, and every instance is cleared when Play
    /// starts, because this project enters Play mode without reloading the domain.
    /// </summary>
    [CreateAssetMenu(menuName = "AuscultaVR/Study Run", fileName = "StudyRun")]
    public sealed class StudyRunSO : ScriptableObject
    {
        static readonly HashSet<StudyRunSO> Instances = new HashSet<StudyRunSO>();

        [NonSerialized] StudyRun current;
        [NonSerialized] RunLog log;
        [NonSerialized] string dataRoot;

        /// <summary>The run in progress, or null outside a run.</summary>
        public StudyRun Current => current;

        /// <summary>The run's file; null for a demo run.</summary>
        public RunLog Log => log;

        /// <summary>The stage that has just finished, for the menu to report.</summary>
        public StageResult LastResult { get; set; }

        /// <summary>A message for the menu's next screen, e.g. why a run stopped.</summary>
        public string Notice { get; set; }

        /// <summary>Where session and run files go; tests point this at a temporary folder.</summary>
        public string DataRoot
        {
            get => string.IsNullOrEmpty(dataRoot) ? Application.persistentDataPath : dataRoot;
            internal set => dataRoot = value;
        }

        public string SessionDirectory => Path.Combine(DataRoot, "sessions");
        public string RunDirectory => Path.Combine(DataRoot, "runs");

        void OnEnable() => Instances.Add(this);
        void OnDisable() => Instances.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAll()
        {
            foreach (var instance in Instances)
                instance.Clear();
        }

        /// <summary>Makes <paramref name="run"/> current and opens its run file if it saves.</summary>
        public void Begin(StudyRun run, bool resumed)
        {
            current = run;
            LastResult = null;
            log = run.Saving ? new RunLog(RunDirectory, run, Application.version) : null;
            if (resumed) log?.RunResumed();
            else log?.RunStarted();
        }

        public void Clear()
        {
            current = null;
            log = null;
            LastResult = null;
            Notice = null;
        }
    }
}
