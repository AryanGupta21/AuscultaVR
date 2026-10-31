using System.IO;
using System.Linq;
using AuscultaVR.Data;
using AuscultaVR.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Tests
{
    /// <summary>
    /// Runs the real importer on synthetic manifests. The source files go to Temp/ (outside
    /// Assets, like data/processed) and generated assets to a temporary Assets folder; both are
    /// removed after each test.
    /// </summary>
    public class ManifestImporterTests
    {
        const string AssetRoot = "Assets/_ImporterTestTemp";
        const string SourceRel = "Temp/AuscultaVRImporterTest";

        string sourceDir;
        ManifestImportSettings settings;

        [SetUp]
        public void SetUp()
        {
            sourceDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), SourceRel);
            Cleanup();
            settings = ScriptableObject.CreateInstance<ManifestImportSettings>();
            settings.Configure(SourceRel + "/clips_manifest.json", AssetRoot + "/Audio", AssetRoot + "/Clips",
                AssetRoot + "/Zones", AssetRoot + "/ClipLibrary.asset");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(settings);
            Cleanup();
        }

        void Cleanup()
        {
            if (AssetDatabase.IsValidFolder(AssetRoot))
                AssetDatabase.DeleteAsset(AssetRoot);
            if (Directory.Exists(sourceDir))
                Directory.Delete(sourceDir, true);
        }

        ImportReport ImportManifest(ClipManifest m, bool writeWavs = true)
        {
            TestManifests.WriteToDisk(m, sourceDir, writeWavs);
            return ManifestImporter.Import(settings);
        }

        static int CountAssets<T>(string folder)
        {
            return AssetDatabase.IsValidFolder(folder) ? AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { folder }).Length : 0;
        }

        ClipLibrarySO Library => AssetDatabase.LoadAssetAtPath<ClipLibrarySO>(AssetRoot + "/ClipLibrary.asset");

        [Test]
        public void ImportCreatesClipsZonesAndLibrary()
        {
            var report = ImportManifest(TestManifests.Valid());

            Assert.IsTrue(report.Success, report.Summary());
            Assert.AreEqual(3, report.ClipsCreated);
            Assert.AreEqual(2, report.ZonesCreated);
            Assert.AreEqual(3, CountAssets<ClipEntry>(AssetRoot + "/Clips"));
            Assert.AreEqual(2, CountAssets<AuscultationZoneSO>(AssetRoot + "/Zones"));

            var lib = Library;
            Assert.IsNotNull(lib);
            Assert.AreEqual(3, lib.All.Count);
            Assert.AreEqual(2, lib.Zones.Count);
            Assert.IsTrue(lib.TryGet("icbhi-903-1b1-Pr-002000", out var entry));
            Assert.AreEqual(ClipLabel.Wheeze, entry.Label);
            Assert.AreEqual("posterior-right", entry.PositionId);
            Assert.AreEqual("903", entry.SubjectId);
            Assert.IsNotNull(entry.AudioClip);
            Assert.AreEqual(TestManifests.SampleRate, entry.AudioClip.frequency);
            Assert.IsEmpty(entry.Validate());
            Assert.IsTrue(entry.IsUsable);
            Assert.IsTrue(lib.TryGetZone("anterior-left", out var anteriorLeft));
            Assert.AreEqual(2, lib.ClipsFor(anteriorLeft).Count());
            StringAssert.Contains("positionId: posterior-right", File.ReadAllText(AssetRoot + "/Zones/Zone_posterior-right.asset"),
                "zone data must be saved to disk, not only held in memory");
            StringAssert.Contains("label: 2", File.ReadAllText(AssetRoot + "/Clips/icbhi-903-1b1-Pr-002000.asset"));
        }

        [Test]
        public void ReimportCreatesNoDuplicates()
        {
            ImportManifest(TestManifests.Valid());
            var second = ManifestImporter.Import(settings);

            Assert.IsTrue(second.Success, second.Summary());
            Assert.AreEqual(0, second.ClipsCreated);
            Assert.AreEqual(0, second.ZonesCreated);
            Assert.AreEqual(3, second.ClipsUnchanged);
            Assert.AreEqual(2, second.ZonesUnchanged);
            Assert.AreEqual(0, second.AudioCopied);
            Assert.AreEqual(3, CountAssets<ClipEntry>(AssetRoot + "/Clips"));
            Assert.AreEqual(2, CountAssets<AuscultationZoneSO>(AssetRoot + "/Zones"));
            Assert.AreEqual(1, CountAssets<ClipLibrarySO>(AssetRoot));
        }

        [Test]
        public void AuthoredFieldsSurviveReimport()
        {
            ImportManifest(TestManifests.Valid());
            Library.TryGet("icbhi-901-1b1-Al-000000", out var entry);
            entry.SetAuthoredForTests(true, "noisy", "checked by listener");
            entry.Zone.SetAuthoredForTests("upper lobe", 0.8f);
            EditorUtility.SetDirty(entry);
            EditorUtility.SetDirty(entry.Zone);
            AssetDatabase.SaveAssets();

            var m = TestManifests.Valid();
            m.clips[0].source.device = "LittC2SE";          // force an update of an importer-owned field
            var report = ImportManifest(m);

            Assert.IsTrue(report.Success, report.Summary());
            Assert.AreEqual(1, report.ClipsUpdated);
            Assert.IsTrue(report.Changes.Any(c => c.Contains("icbhi-901-1b1-Al-000000") && c.Contains("device")));
            Library.TryGet("icbhi-901-1b1-Al-000000", out entry);
            Assert.AreEqual("LittC2SE", entry.Device);
            Assert.IsTrue(entry.IsExcluded);
            Assert.AreEqual("noisy", entry.ExclusionReason);
            Assert.AreEqual("checked by listener", entry.Notes);
            Assert.AreEqual("upper lobe", entry.Zone.Description);
            Assert.AreEqual(0.8f, entry.Zone.VolumeTrim);
            Assert.IsFalse(entry.IsUsable, "excluded clips are not usable");
            string yaml = File.ReadAllText(AssetRoot + "/Clips/icbhi-901-1b1-Al-000000.asset");
            StringAssert.Contains("device: LittC2SE", yaml);
            StringAssert.Contains("notes: checked by listener", yaml);
        }

        [Test]
        public void DroppedClipIsMarkedStaleNotDeleted()
        {
            ImportManifest(TestManifests.Valid());
            var m = TestManifests.Valid();
            m.clips = m.clips.Take(2).ToArray();
            var report = ImportManifest(m);

            Assert.IsTrue(report.Success, report.Summary());
            Assert.AreEqual(1, report.ClipsMarkedStale);
            Assert.AreEqual(3, CountAssets<ClipEntry>(AssetRoot + "/Clips"), "stale entry must not be deleted");
            var stale = AssetDatabase.LoadAssetAtPath<ClipEntry>(AssetRoot + "/Clips/icbhi-903-1b1-Pr-002000.asset");
            Assert.IsTrue(stale.IsStale);
            Assert.IsFalse(stale.IsUsable);
            Assert.IsFalse(Library.TryGet("icbhi-903-1b1-Pr-002000", out _));
            Assert.AreEqual(2, Library.All.Count);

            var restored = ImportManifest(TestManifests.Valid());
            Assert.IsTrue(restored.Success, restored.Summary());
            Assert.IsFalse(stale.IsStale, "a clip that returns to the manifest is no longer stale");
        }

        [Test]
        public void InvalidManifestWritesNothing()
        {
            var m = TestManifests.Valid();
            m.clips[1].label = "rhonchi";
            var report = ImportManifest(m);

            Assert.IsTrue(report.Aborted);
            Assert.IsFalse(report.Success);
            StringAssert.Contains("invalid label 'rhonchi'", string.Join("\n", report.Errors));
            Assert.IsFalse(AssetDatabase.IsValidFolder(AssetRoot), "no assets may be written for an invalid manifest");
        }

        [Test]
        public void MissingWavAbortsImport()
        {
            var report = ImportManifest(TestManifests.Valid(), writeWavs: false);
            Assert.IsTrue(report.Aborted);
            StringAssert.Contains("audio file not found", string.Join("\n", report.Errors));
            Assert.IsFalse(AssetDatabase.IsValidFolder(AssetRoot));
        }

        [Test]
        public void MissingManifestIsReported()
        {
            var report = ManifestImporter.Import(settings);
            Assert.IsTrue(report.Aborted);
            StringAssert.Contains("manifest not found", string.Join("\n", report.Errors));
            StringAssert.Contains("Data preparation", string.Join("\n", report.Errors));
        }

        [Test]
        public void DurationMismatchIsReported()
        {
            var m = TestManifests.Valid();
            m.clips[0].audio.duration_s = 0.9f;
            var report = ImportManifest(m);

            Assert.IsFalse(report.Aborted);
            Assert.IsFalse(report.Success);
            StringAssert.Contains("imported duration 0.500 s, manifest says 0.900 s", string.Join("\n", report.Errors));
        }

        const string SplitJson = "{\"groups\":{\"training\":{\"subjects\":[\"901\"]},\"test_a\":{\"subjects\":[\"902\"]},\"test_b\":{\"subjects\":[\"903\"]}}}";

        [Test]
        public void MissingSplitOnlyWarns()
        {
            var report = ImportManifest(TestManifests.Valid());
            Assert.IsTrue(report.Success, report.Summary());
            StringAssert.Contains("build_split.py", string.Join("\n", report.Warnings));
        }

        [Test]
        public void SplitBecomesClipPools()
        {
            TestManifests.WriteToDisk(TestManifests.Valid(), sourceDir, true);
            File.WriteAllText(Path.Combine(sourceDir, "study_split.json"), SplitJson);
            var report = ManifestImporter.Import(settings);
            Assert.IsTrue(report.Success, report.Summary());

            var pool = AssetDatabase.LoadAssetAtPath<ClipPoolSO>(AssetRoot + "/Pools/Pool_test_b.asset");
            Assert.IsNotNull(pool);
            Assert.AreEqual("test_b", pool.PoolId);
            Library.TryGet("icbhi-903-1b1-Pr-002000", out var inPool);
            Library.TryGet("icbhi-901-1b1-Al-000000", out var outOfPool);
            Assert.IsTrue(pool.Contains(inPool));
            Assert.IsFalse(pool.Contains(outOfPool));
            StringAssert.Contains("poolId: test_b", File.ReadAllText(AssetRoot + "/Pools/Pool_test_b.asset"));

            var again = ManifestImporter.Import(settings);
            Assert.IsTrue(again.Success, again.Summary());
            Assert.AreEqual(3, CountAssets<ClipPoolSO>(AssetRoot + "/Pools"));
            Assert.IsFalse(again.Changes.Any(c => c.Contains("pool")));
        }

        [Test]
        public void SubjectInTwoGroupsIsAnError()
        {
            TestManifests.WriteToDisk(TestManifests.Valid(), sourceDir, true);
            File.WriteAllText(Path.Combine(sourceDir, "study_split.json"), SplitJson.Replace("903", "902"));
            var report = ManifestImporter.Import(settings);
            Assert.IsFalse(report.Success);
            StringAssert.Contains("in both test_a and test_b", string.Join("\n", report.Errors));
        }

        [Test]
        public void AudioImportSettingsAreApplied()
        {
            ImportManifest(TestManifests.Valid());
            foreach (var c in TestManifests.Valid().clips)
            {
                var importer = (AudioImporter)AssetImporter.GetAtPath($"{AssetRoot}/Audio/{c.file}");
                Assert.IsTrue(ClipAudioSettings.Matches(importer), c.file);
            }
        }

        [Test]
        public void DuplicateIdsInTargetFolderAbortImport()
        {
            ImportManifest(TestManifests.Valid());
            AssetDatabase.CopyAsset(AssetRoot + "/Clips/icbhi-901-1b1-Al-000000.asset", AssetRoot + "/Clips/copy.asset");
            var report = ManifestImporter.Import(settings);
            Assert.IsTrue(report.Aborted);
            StringAssert.Contains("share id 'icbhi-901-1b1-Al-000000'", string.Join("\n", report.Errors));
        }
    }
}
