using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AuscultaVR.Audio;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using AuscultaVR.Quiz;
using AuscultaVR.Study;
using AuscultaVR.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AuscultaVR.Tests
{
    /// <summary>Runs sessions in both conditions on synthetic clips and compares the saved files.</summary>
    public class SessionFlowTests
    {
        const int Questions = 4;
        const float ClipSeconds = 0.2f;

        readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();
        readonly Vector3 away = new Vector3(0f, 50f, 0f);

        string directory;
        ClipLibrarySO library;
        ClipPoolSO pool;
        AuscultationZoneSO zone;
        ZoneTrigger trigger;
        StethoscopeTip tip;
        ZoneAudioPlayer player;
        FlatListeningStage flat;
        QuizController quiz;
        GameObject root;

        T Track<T>(T item) where T : UnityEngine.Object
        {
            created.Add(item);
            return item;
        }

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "AuscultaVRSessionTest", Guid.NewGuid().ToString("N"));
            zone = Track(ScriptableObject.CreateInstance<AuscultationZoneSO>());
            zone.ApplyImport("z", "Zone", "Xx", new List<string>());

            var clips = new List<ClipEntry>();
            for (int s = 0; s < 8; s++)
            {
                var entry = Track(ScriptableObject.CreateInstance<ClipEntry>());
                string id = "c" + s;
                entry.ApplyImport(new ClipEntry.ImportData
                {
                    ClipId = id,
                    Label = (ClipLabel)(s % 4),
                    Zone = zone,
                    SubjectId = (900 + s).ToString(),
                    DurationS = ClipSeconds,
                    AudioClip = Track(AudioClip.Create(id, (int)(16000 * ClipSeconds), 1, 16000, false)),
                }, new List<string>());
                clips.Add(entry);
            }
            library = Track(ScriptableObject.CreateInstance<ClipLibrarySO>());
            library.ApplyImport(new List<AuscultationZoneSO> { zone }, clips);

            // Subjects 904 to 907 are the "training" patients and must never appear in this pool.
            pool = Track(ScriptableObject.CreateInstance<ClipPoolSO>());
            pool.ApplyImport("test_a", new List<string> { "900", "901", "902", "903" }, new List<string>());
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created) UnityEngine.Object.Destroy(item);
            created.Clear();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        SessionConfig Config(StudyCondition condition)
        {
            var config = Track(ScriptableObject.CreateInstance<SessionConfig>());
            config.SetStudy("cfg-" + condition, "Session", condition, SessionType.PreTest, library, pool, Questions, false);
            return config;
        }

        void BuildRig(SessionConfig config)
        {
            root = Track(new GameObject("Rig"));
            root.SetActive(false);
            root.AddComponent<AudioListener>();
            var state = Track(ScriptableObject.CreateInstance<AppStateSO>());
            state.State.TryTransitionTo(AppPhase.Ready);

            player = root.AddComponent<ZoneAudioPlayer>();
            quiz = root.AddComponent<QuizController>();
            if (config.Condition == StudyCondition.AudioOnly)
            {
                player.Configure(false);
                flat = root.AddComponent<FlatListeningStage>();
                flat.Configure(player, null);
                quiz.Configure(new[] { config }, flat, null, state, "");
            }
            else
            {
                var zoneObject = new GameObject("Zone") { layer = LayerMask.NameToLayer("AuscultationZone") };
                zoneObject.transform.SetParent(root.transform);
                zoneObject.transform.position = new Vector3(0f, 0f, 5f);
                zoneObject.AddComponent<SphereCollider>().isTrigger = true;
                trigger = zoneObject.AddComponent<ZoneTrigger>();
                trigger.Configure(zone, null);

                var tipObject = new GameObject("Tip") { layer = LayerMask.NameToLayer("StethoscopeTip") };
                tipObject.transform.SetParent(root.transform);
                tipObject.transform.position = away;
                tipObject.AddComponent<SphereCollider>().isTrigger = true;
                tipObject.AddComponent<Rigidbody>().isKinematic = true;
                tip = tipObject.AddComponent<StethoscopeTip>();

                var trainer = root.AddComponent<TrainerController>();
                trainer.Configure(config, tip, player, null, null, new[] { trigger }, null, null);
                quiz.Configure(new[] { config }, trainer, null, state, "");
            }
            root.SetActive(true);
            quiz.LogDirectory = directory;
        }

        IEnumerator Listen(SessionConfig config)
        {
            if (config.Condition == StudyCondition.AudioOnly)
            {
                flat.Play();
                yield return new WaitForSecondsRealtime(ClipSeconds + 0.1f);
                yield break;
            }
            tip.transform.position = trigger.transform.position;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            yield return new WaitForSecondsRealtime(0.3f);
            tip.transform.position = away;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            yield return new WaitForSecondsRealtime(0.55f);
        }

        IEnumerator RunSession(SessionConfig config)
        {
            Assert.IsTrue(quiz.StartSession(0, "P001"));
            for (int i = 0; i < Questions; i++)
            {
                yield return Listen(config);
                quiz.ChooseAnswer(quiz.Round.Current.Label);
                quiz.Submit();
                quiz.Next();
            }
            quiz.Close();
        }

        static string[][] Read(string path)
        {
            return File.ReadAllLines(path).Select(l => l.Split(',')).ToArray();
        }

        static string Cell(string[] row, string column) => row[Array.IndexOf(SessionLogger.Columns, column)];

        [UnityTest]
        public IEnumerator BothConditionsWriteComparableFiles()
        {
            var positioned = Config(StudyCondition.Positioned3D);
            BuildRig(positioned);
            yield return RunSession(positioned);
            string positionedFile = quiz.LastLogPath;
            UnityEngine.Object.Destroy(root);
            yield return null;

            var audio = Config(StudyCondition.AudioOnly);
            BuildRig(audio);
            yield return RunSession(audio);
            var a = Read(positionedFile);
            var b = Read(quiz.LastLogPath);

            CollectionAssert.AreEqual(a[0], b[0], "same columns");
            Assert.AreEqual(Questions + 2, a.Length);
            Assert.AreEqual(a.Length, b.Length);
            Assert.AreEqual("Positioned3D", Cell(a[1], "condition"));
            Assert.AreEqual("AudioOnly", Cell(b[1], "condition"));
            Assert.AreEqual("z", Cell(a[1], "position_id"));
            Assert.AreEqual("", Cell(b[1], "position_id"));
            Assert.AreEqual("complete", Cell(a[a.Length - 1], "status"));
            Assert.AreEqual("complete", Cell(b[b.Length - 1], "status"));

            foreach (var row in a.Skip(1).Take(Questions).Concat(b.Skip(1).Take(Questions)))
            {
                CollectionAssert.Contains(pool.SubjectIds, Cell(row, "subject_id"), "subject outside the pool");
                Assert.AreEqual("true", Cell(row, "correct"));
                Assert.AreEqual("1", Cell(row, "plays_used"));
                Assert.GreaterOrEqual(int.Parse(Cell(row, "latency_ms")), int.Parse(Cell(row, "first_play_ms")));
            }
        }

        [UnityTest]
        public IEnumerator AudioOnlyPlaysFlatAudioWithTheSameLimit()
        {
            var config = Config(StudyCondition.AudioOnly);
            config.Quiz.maxReplaysPerQuestion = 1;
            BuildRig(config);
            quiz.StartSession(0, "");
            flat.Play();
            yield return null;
            Assert.AreEqual(0f, player.ActiveSource.spatialBlend);
            Assert.IsFalse(player.ActiveSource.loop);
            flat.Play();
            flat.Play();
            Assert.AreEqual(2, quiz.Round.PlaysUsed);
        }

        [UnityTest]
        public IEnumerator CancellingMarksTheFileCancelled()
        {
            var config = Config(StudyCondition.AudioOnly);
            BuildRig(config);
            quiz.StartSession(0, "P002");
            quiz.ChooseAnswer(ClipLabel.Normal);
            quiz.Submit();
            quiz.Close();
            yield return null;

            var rows = Read(quiz.LastLogPath);
            Assert.AreEqual(3, rows.Length);
            Assert.AreEqual("0", Cell(rows[1], "plays_used"));
            Assert.AreEqual("", Cell(rows[1], "first_play_ms"), "answered without listening");
            Assert.AreEqual("cancelled", Cell(rows[2], "status"));
        }

        [UnityTest]
        public IEnumerator PracticeSavesNothingAndABadCodeIsRefused()
        {
            var config = Config(StudyCondition.AudioOnly);
            BuildRig(config);
            Assert.IsFalse(quiz.StartSession(0, "Asha"));
            Assert.IsNull(quiz.Round);

            Assert.IsTrue(quiz.StartSession(0, ""));
            quiz.ChooseAnswer(ClipLabel.Normal);
            quiz.Submit();
            quiz.Close();
            yield return null;
            Assert.IsFalse(Directory.Exists(directory));
        }

        [UnityTest]
        public IEnumerator SessionUsesOnlyItsPool()
        {
            var config = Config(StudyCondition.AudioOnly);
            BuildRig(config);
            quiz.StartSession(0, "");
            yield return null;
            Assert.AreEqual(4, quiz.Round.Count);
            CollectionAssert.AreEquivalent(pool.SubjectIds, Enumerable.Range(0, 4).Select(i => SubjectAt(i)).ToList());
        }

        string SubjectAt(int index)
        {
            var subject = quiz.Round.Current.SubjectId;
            quiz.ChooseAnswer(ClipLabel.Normal);
            quiz.Submit();
            quiz.Next();
            return subject;
        }

        [UnityTest]
        public IEnumerator AudioOnlySceneHidesPositionAndOffersEverySession()
        {
            SceneManager.LoadScene("AudioOnlyBaseline", LoadSceneMode.Single);
            yield return null;
            yield return null;

            Assert.IsEmpty(UnityEngine.Object.FindObjectsByType<ZoneTrigger>(FindObjectsInactive.Include));
            var panel = UnityEngine.Object.FindAnyObjectByType<QuizPanel>();
            var scene = UnityEngine.Object.FindAnyObjectByType<QuizController>();
            Assert.IsTrue(panel.StartButton.gameObject.activeSelf);
            Assert.IsFalse(panel.PlayButton.gameObject.activeSelf);

            panel.StartButton.onClick.Invoke();
            Assert.IsNotNull(scene.Round);
            Assert.IsTrue(panel.PlayButton.gameObject.activeSelf);
            StringAssert.DoesNotContain("Listen at", panel.Body);
            StringAssert.DoesNotContain(scene.Round.Current.Zone.DisplayName, panel.Body);

            panel.PlayButton.onClick.Invoke();
            StringAssert.Contains("Plays: 1", panel.Body);
            yield return null;

            var sources = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude);
            Assert.IsNotEmpty(sources);
            Assert.IsTrue(sources.All(s => s.spatialBlend == 0f));
            panel.CancelButton.onClick.Invoke();
        }
    }
}
