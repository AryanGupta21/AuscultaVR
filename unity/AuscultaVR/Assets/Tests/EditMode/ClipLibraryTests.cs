using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Data;
using NUnit.Framework;
using UnityEngine;

namespace AuscultaVR.Tests
{
    public class ClipLibraryTests
    {
        readonly List<Object> created = new List<Object>();
        AuscultationZoneSO left, right;
        ClipLibrarySO library;

        T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        [SetUp]
        public void SetUp()
        {
            left = Track(TestManifests.Zone("anterior-left"));
            right = Track(TestManifests.Zone("anterior-right"));
            var clips = new List<ClipEntry>
            {
                Track(TestManifests.Entry("a", ClipLabel.Normal, left)),
                Track(TestManifests.Entry("b", ClipLabel.Crackle, left)),
                Track(TestManifests.Entry("c", ClipLabel.Crackle, right)),
            };
            library = Track(ScriptableObject.CreateInstance<ClipLibrarySO>());
            library.ApplyImport(new List<AuscultationZoneSO> { left, right }, clips);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in created)
            {
                if (obj is ClipEntry e && e.AudioClip != null) Object.DestroyImmediate(e.AudioClip);
                Object.DestroyImmediate(obj);
            }
            created.Clear();
        }

        static string[] Ids(IEnumerable<ClipEntry> clips) => clips.Select(c => c.ClipId).ToArray();

        [Test]
        public void ClipsForReturnsOnlyThatZone()
        {
            CollectionAssert.AreEquivalent(new[] { "a", "b" }, Ids(library.ClipsFor(left)));
            CollectionAssert.AreEquivalent(new[] { "c" }, Ids(library.ClipsFor(right)));
        }

        [Test]
        public void ClipsWithReturnsOnlyThatLabel()
        {
            CollectionAssert.AreEquivalent(new[] { "b", "c" }, Ids(library.ClipsWith(ClipLabel.Crackle)));
            Assert.IsEmpty(library.ClipsWith(ClipLabel.Both));
        }

        [Test]
        public void ExcludedAndStaleClipsAreNotUsable()
        {
            library.TryGet("a", out var a);
            library.TryGet("b", out var b);
            a.SetAuthoredForTests(true, "noisy", "");
            b.MarkStale();
            CollectionAssert.AreEquivalent(new[] { "c" }, Ids(library.Usable));
            Assert.AreEqual(3, library.All.Count, "All still lists excluded clips");
        }

        [Test]
        public void ClipWithoutAudioIsInvalidAndNotUsable()
        {
            var entry = Track(TestManifests.Entry("x", ClipLabel.Normal, left, withAudio: false));
            Assert.IsFalse(entry.IsUsable);
            CollectionAssert.Contains(entry.Validate(), "missing AudioClip");
        }

        [Test]
        public void TryGetFindsClipsAndZonesById()
        {
            Assert.IsTrue(library.TryGet("c", out var c));
            Assert.AreEqual(right, c.Zone);
            Assert.AreEqual("anterior-right", c.PositionId);
            Assert.IsFalse(library.TryGet("missing", out _));
            Assert.IsTrue(library.TryGetZone("anterior-left", out var zone));
            Assert.AreEqual(left, zone);
        }

        [Test]
        public void SessionConfigValidation()
        {
            var config = Track(ScriptableObject.CreateInstance<SessionConfig>());
            CollectionAssert.Contains(config.Validate(), "config id is empty");
            CollectionAssert.Contains(config.Validate(), "no clip library assigned");

            config.SetForTests("training-test", library);
            Assert.IsEmpty(config.Validate());

            config.Quiz.questionCount = 0;
            config.Playback.volume = 1.5f;
            var problems = config.Validate();
            CollectionAssert.Contains(problems, "question count must be at least 1");
            CollectionAssert.Contains(problems, "volume must be between 0 and 1");
        }

        [Test]
        public void SessionConfigRejectsLibraryWithoutUsableClips()
        {
            foreach (var clip in library.All) clip.MarkStale();
            var config = Track(ScriptableObject.CreateInstance<SessionConfig>());
            config.SetForTests("t", library);
            CollectionAssert.Contains(config.Validate(), "clip library has no usable clips");
        }
    }
}
