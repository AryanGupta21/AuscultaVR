using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Audio;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using AuscultaVR.Quiz;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AuscultaVR.Tests
{
    /// <summary>Runs quiz rounds through real physics and playback on very short synthetic clips.</summary>
    public class QuizFlowTests
    {
        const float ClipSeconds = 0.25f;
        const float Settle = 0.3f;

        readonly List<Object> created = new List<Object>();
        readonly Vector3 away = new Vector3(0f, 50f, 0f);
        readonly Dictionary<AuscultationZoneSO, ZoneTrigger> triggers = new Dictionary<AuscultationZoneSO, ZoneTrigger>();

        GameObject root;
        SessionConfig config;
        StethoscopeTip tip;
        ZoneAudioPlayer player;
        TrainerController trainer;
        QuizController quiz;
        AppStateSO appState;

        T Track<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }

        [SetUp]
        public void SetUp()
        {
            triggers.Clear();
            root = Track(new GameObject("QuizRig"));
            root.SetActive(false);
            root.AddComponent<AudioListener>();

            var zones = new List<AuscultationZoneSO>();
            var clips = new List<ClipEntry>();
            for (int z = 0; z < 2; z++)
            {
                var zone = Track(ScriptableObject.CreateInstance<AuscultationZoneSO>());
                zone.ApplyImport("z" + z, "Zone " + z, "Xx", new List<string>());
                zones.Add(zone);

                var go = new GameObject(zone.PositionId) { layer = LayerMask.NameToLayer("AuscultationZone") };
                go.transform.SetParent(root.transform);
                go.transform.position = new Vector3(z * 3f, 0f, 5f);
                go.AddComponent<SphereCollider>().isTrigger = true;
                var trigger = go.AddComponent<ZoneTrigger>();
                trigger.Configure(zone, null);
                triggers[zone] = trigger;

                for (int l = 0; l < 4; l++)
                {
                    var entry = Track(ScriptableObject.CreateInstance<ClipEntry>());
                    string id = $"c{z}{l}";
                    entry.ApplyImport(new ClipEntry.ImportData
                    {
                        ClipId = id,
                        Label = (ClipLabel)l,
                        Zone = zone,
                        SubjectId = id,
                        DurationS = ClipSeconds,
                        AudioClip = Track(AudioClip.Create(id, (int)(16000 * ClipSeconds), 1, 16000, false)),
                    }, new List<string>());
                    clips.Add(entry);
                }
            }

            var library = Track(ScriptableObject.CreateInstance<ClipLibrarySO>());
            library.ApplyImport(zones, clips);
            config = Track(ScriptableObject.CreateInstance<SessionConfig>());
            config.SetForTests("quiz-rig", library);
            config.Selection.useFixedSeed = true;
            config.Quiz.questionCount = 4;
            config.Quiz.maxReplaysPerQuestion = 1;

            var tipObject = new GameObject("Tip") { layer = LayerMask.NameToLayer("StethoscopeTip") };
            tipObject.transform.SetParent(root.transform);
            tipObject.transform.position = away;
            tipObject.AddComponent<SphereCollider>().isTrigger = true;
            tipObject.AddComponent<Rigidbody>().isKinematic = true;
            tip = tipObject.AddComponent<StethoscopeTip>();

            player = root.AddComponent<ZoneAudioPlayer>();
            trainer = root.AddComponent<TrainerController>();
            trainer.Configure(config, tip, player, null, null, triggers.Values.ToArray(), null, null);
            appState = Track(ScriptableObject.CreateInstance<AppStateSO>());
            appState.State.TryTransitionTo(AppPhase.Ready);
            quiz = root.AddComponent<QuizController>();
            quiz.Configure(new[] { config }, trainer, null, appState, "");
            root.SetActive(true);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created) Object.Destroy(item);
            created.Clear();
        }

        IEnumerator MoveTip(Vector3 position)
        {
            tip.transform.position = position;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
        }

        /// <summary>Touches a zone long enough to hear a clip through, then lifts off.</summary>
        IEnumerator Listen(AuscultationZoneSO zone)
        {
            yield return MoveTip(triggers[zone].transform.position);
            yield return new WaitForSecondsRealtime(Settle + ClipSeconds + 0.15f);
            yield return MoveTip(away);
            yield return new WaitForSecondsRealtime(0.05f);
        }

        ZoneTrigger OtherZone() => triggers.First(t => t.Key != quiz.Round.Current.Zone).Value;

        [UnityTest]
        public IEnumerator FullRoundScoresCorrectly()
        {
            quiz.StartQuiz();
            Assert.AreEqual(AppPhase.Assessment, appState.State.Current);
            Assert.AreEqual(4, quiz.Round.Count);

            for (int i = 0; i < 4; i++)
            {
                var clip = quiz.Round.Current;
                yield return Listen(clip.Zone);
                Assert.AreEqual(1, quiz.Round.PlaysUsed, $"question {i}");

                // Right on even questions, wrong on odd ones.
                quiz.ChooseAnswer(i % 2 == 0 ? clip.Label : (ClipLabel)(((int)clip.Label + 1) % 4));
                quiz.Submit();
                quiz.Submit();
                Assert.AreEqual(i + 1, quiz.Round.Score.Total);
                quiz.Next();
            }

            Assert.AreEqual(QuizState.Finished, quiz.Round.State);
            Assert.AreEqual(2, quiz.Round.Score.Correct);
            Assert.AreEqual(AppPhase.Results, appState.State.Current);

            quiz.Close();
            Assert.AreEqual(AppPhase.Ready, appState.State.Current);
            Assert.IsNull(quiz.Round);
        }

        [UnityTest]
        public IEnumerator OnlyTheTargetZoneSounds()
        {
            quiz.StartQuiz();
            yield return MoveTip(OtherZone().transform.position);
            yield return new WaitForSecondsRealtime(Settle);

            Assert.IsNotNull(trainer.ActiveZone);
            Assert.IsNull(player.ActiveSource);
            Assert.AreEqual(0, player.AudibleSourceCount);
            Assert.AreEqual(0, quiz.Round.PlaysUsed);
        }

        [UnityTest]
        public IEnumerator QuizPlaysTheQuestionClipOnce()
        {
            quiz.StartQuiz();
            var clip = quiz.Round.Current;
            yield return MoveTip(triggers[clip.Zone].transform.position);
            yield return new WaitForSecondsRealtime(Settle);

            Assert.AreSame(clip.AudioClip, player.ActiveSource.clip);
            Assert.IsFalse(player.ActiveSource.loop);

            yield return new WaitForSecondsRealtime(ClipSeconds + 0.25f);
            Assert.AreEqual(1, quiz.Round.PlaysUsed, "resting on the zone must not replay");
            Assert.AreEqual(0, player.AudibleSourceCount);
        }

        [UnityTest]
        public IEnumerator ReplayLimitIsEnforced()
        {
            quiz.StartQuiz();
            var zone = quiz.Round.Current.Zone;
            yield return Listen(zone);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Listen(zone);
            Assert.AreEqual(2, quiz.Round.PlaysUsed);

            yield return new WaitForSecondsRealtime(0.6f);
            yield return MoveTip(triggers[zone].transform.position);
            yield return new WaitForSecondsRealtime(Settle);
            Assert.IsNull(player.ActiveSource, "no plays left");
            Assert.AreEqual(2, quiz.Round.PlaysUsed);
        }

        [UnityTest]
        public IEnumerator LiftingEarlyStillCountsAsAPlay()
        {
            quiz.StartQuiz();
            var zone = quiz.Round.Current.Zone;
            yield return MoveTip(triggers[zone].transform.position);
            yield return new WaitForSecondsRealtime(Settle);
            Assert.IsNotNull(player.ActiveSource);
            yield return MoveTip(away);
            yield return new WaitForSecondsRealtime(0.1f);

            Assert.AreEqual(1, quiz.Round.PlaysUsed);
        }

        [UnityTest]
        public IEnumerator AnswerCanBeGivenWithoutListening()
        {
            quiz.StartQuiz();
            var clip = quiz.Round.Current;
            quiz.ChooseAnswer(clip.Label);
            quiz.Submit();
            Assert.AreEqual(1, quiz.Round.Score.Correct);
            Assert.AreEqual(0, quiz.Round.PlaysUsed);
            yield return null;
        }

        [UnityTest]
        public IEnumerator StartingWhileRestingOnTheTargetCountsOnePlay()
        {
            var zone = triggers.Keys.First();
            yield return MoveTip(triggers[zone].transform.position);
            yield return new WaitForSecondsRealtime(Settle);

            for (int attempt = 0; attempt < 20; attempt++)
            {
                config.Selection.seed = attempt;
                quiz.StartQuiz();
                if (quiz.Round.Current.Zone == zone) break;
                quiz.Close();
            }

            Assert.AreEqual(zone, quiz.Round.Current.Zone);
            Assert.AreEqual(1, quiz.Round.PlaysUsed);
        }

        [UnityTest]
        public IEnumerator SubmitStopsPlaybackAndNextQuestionPlaysUnderTheTip()
        {
            quiz.StartQuiz();
            var clip = quiz.Round.Current;
            yield return MoveTip(triggers[clip.Zone].transform.position);
            yield return new WaitForSecondsRealtime(Settle + ClipSeconds + 0.1f);

            quiz.ChooseAnswer(clip.Label);
            quiz.Submit();
            Assert.IsNull(player.ActiveSource);
            quiz.Next();
            if (quiz.Round.Current.Zone == clip.Zone)
                Assert.AreSame(quiz.Round.Current.AudioClip, player.ActiveSource.clip);
            else
                Assert.IsNull(player.ActiveSource);
        }

        [UnityTest]
        public IEnumerator CancellingReturnsToFreeListening()
        {
            quiz.StartQuiz();
            var zone = quiz.Round.Current.Zone;
            yield return MoveTip(OtherZone().transform.position);
            yield return new WaitForSecondsRealtime(Settle);
            Assert.IsNull(player.ActiveSource);

            quiz.Close();
            Assert.AreEqual(AppPhase.Ready, appState.State.Current);
            Assert.IsNull(quiz.Round);
            Assert.IsNotNull(player.ActiveSource, "the zone under the tip plays again");
            Assert.IsTrue(player.ActiveSource.loop);
        }

        [UnityTest]
        public IEnumerator DisablingMidRoundCleansUp()
        {
            quiz.StartQuiz();
            yield return null;
            quiz.enabled = false;
            Assert.IsNull(quiz.Round);
            Assert.AreEqual(AppPhase.Ready, appState.State.Current);
        }

    }
}
