using System.IO;
using System.Linq;
using AuscultaVR.Editor;
using NUnit.Framework;
using UnityEngine;

namespace AuscultaVR.Tests
{
    public class ManifestValidatorTests
    {
        static void AssertError(ClipManifest m, string fragment, string dir = null)
        {
            var r = ManifestValidator.Validate(m, dir);
            Assert.IsTrue(r.Errors.Any(e => e.Contains(fragment)),
                $"expected an error containing '{fragment}', got: {string.Join(" | ", r.Errors)}");
        }

        [Test]
        public void ValidManifestPasses()
        {
            var r = ManifestValidator.Validate(TestManifests.Valid(), null);
            Assert.IsEmpty(r.Errors, string.Join(" | ", r.Errors));
            Assert.IsEmpty(r.Warnings);
        }

        [Test]
        public void NullManifestIsAnError() => AssertError(null, "could not be parsed");

        [Test]
        public void WrongSchemaVersionIsAnError()
        {
            var m = TestManifests.Valid();
            m.schema_version = 2;
            AssertError(m, "schema_version");
        }

        [Test]
        public void ChangedLabelListIsAnError()
        {
            var m = TestManifests.Valid();
            m.labels = new[] { "normal", "crackle", "wheeze" };
            AssertError(m, "labels must be exactly");
        }

        [Test]
        public void UnknownLabelIsAnError()
        {
            var m = TestManifests.Valid();
            m.clips[0].label = "rhonchi";
            AssertError(m, "invalid label 'rhonchi'");
        }

        [Test]
        public void UnknownPositionIsAnError()
        {
            var m = TestManifests.Valid();
            m.clips[0].position = "abdomen";
            AssertError(m, "position 'abdomen' is not in the positions table");
        }

        [Test]
        public void DuplicateIdIsAnError()
        {
            var m = TestManifests.Valid();
            m.clips[1].id = m.clips[0].id;
            AssertError(m, "duplicate id");
        }

        [TestCase("../outside.wav")]
        [TestCase("sub/clip.wav")]
        [TestCase("clip.mp3")]
        [TestCase("")]
        public void NonBareFileNameIsAnError(string file)
        {
            var m = TestManifests.Valid();
            m.clips[0].file = file;
            AssertError(m, "bare .wav file name");
        }

        [Test]
        public void AudioRootWithPathIsAnError()
        {
            var m = TestManifests.Valid();
            m.audio_root = "../clips";
            AssertError(m, "audio_root");
        }

        [Test]
        public void LabelWordInIdIsAnError()
        {
            var m = TestManifests.Valid();
            m.clips[0].id = "icbhi-901-wheeze-000000";
            m.clips[0].file = "icbhi-901-wheeze-000000.wav";
            AssertError(m, "label word 'wheeze'");
        }

        [Test]
        public void StereoOrMissingAudioBlockIsAnError()
        {
            var m = TestManifests.Valid();
            m.clips[0].audio.channels = 2;
            m.clips[1].audio = null;
            AssertError(m, "expected mono");
            AssertError(m, "missing audio block");
        }

        [Test]
        public void InvalidSourceWindowIsAnError()
        {
            var m = TestManifests.Valid();
            m.clips[0].source.end_s = m.clips[0].source.start_s;
            AssertError(m, "invalid source window");
        }

        [Test]
        public void MissingWavIsAnError()
        {
            string dir = Path.Combine(Path.GetTempPath(), "auscultavr-validator-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                AssertError(TestManifests.Valid(), "audio file not found", dir);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void PositionWithoutClipsIsAWarning()
        {
            var m = TestManifests.Valid();
            m.positions = m.positions.Concat(new[] { new ManifestPosition { id = "trachea", icbhi_code = "Tc", name = "Trachea" } }).ToArray();
            var r = ManifestValidator.Validate(m, null);
            Assert.IsEmpty(r.Errors);
            Assert.IsTrue(r.Warnings.Any(w => w.Contains("'trachea' has no clips")));
        }

        [Test]
        public void ParsesManifestShapedJsonWithExtraFields()
        {
            const string json = @"{""schema_version"": 1, ""dataset"": {""name"": ""x""},
                ""pipeline"": {""params"": {""band_pass"": null}}, ""audio_root"": ""clips"",
                ""labels"": [""normal"", ""crackle"", ""wheeze"", ""both""],
                ""positions"": [{""id"": ""trachea"", ""icbhi_code"": ""Tc"", ""name"": ""Trachea""}],
                ""clips"": [{""id"": ""icbhi-901-1b1-Tc-000000"", ""file"": ""icbhi-901-1b1-Tc-000000.wav"",
                  ""label"": ""both"", ""position"": ""trachea"", ""subject_id"": ""901"",
                  ""source_recording_id"": ""901_1b1_Tc_sc_AKGC417L"",
                  ""source"": {""icbhi_location"": ""Tc"", ""device"": ""AKGC417L"", ""start_s"": 0.5, ""end_s"": 6.25, ""cycles"": []},
                  ""audio"": {""sample_rate"": 16000, ""channels"": 1, ""duration_s"": 5.75},
                  ""processing"": {""band_pass_hz"": null}, ""quality"": {""score"": 0.1}}]}";
            var m = JsonUtility.FromJson<ClipManifest>(json);
            var r = ManifestValidator.Validate(m, null);
            Assert.IsEmpty(r.Errors, string.Join(" | ", r.Errors));
            Assert.AreEqual(5.75f, m.clips[0].audio.duration_s, 1e-6f);
            Assert.AreEqual("AKGC417L", m.clips[0].source.device);
        }
    }
}
