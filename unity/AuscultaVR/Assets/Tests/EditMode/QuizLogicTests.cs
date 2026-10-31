using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Data;
using AuscultaVR.Quiz;
using NUnit.Framework;
using UnityEngine;

namespace AuscultaVR.Tests
{
    public class QuizLogicTests
    {
        readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in created) Object.DestroyImmediate(item);
            created.Clear();
        }

        AuscultationZoneSO Zone(string id)
        {
            var zone = ScriptableObject.CreateInstance<AuscultationZoneSO>();
            created.Add(zone);
            zone.ApplyImport(id, id, "Xx", new List<string>());
            return zone;
        }

        ClipEntry Clip(string id, ClipLabel label, AuscultationZoneSO zone, string subject)
        {
            var clip = ScriptableObject.CreateInstance<ClipEntry>();
            created.Add(clip);
            clip.ApplyImport(new ClipEntry.ImportData { ClipId = id, Label = label, Zone = zone, SubjectId = subject, DurationS = 1f }, new List<string>());
            return clip;
        }

        /// <summary>Pool shaped like the real one: 2 clips per position × label, distinct subjects.</summary>
        List<ClipEntry> Pool(int positions = 7)
        {
            var pool = new List<ClipEntry>();
            int subject = 0;
            for (int p = 0; p < positions; p++)
            {
                var zone = Zone("p" + p);
                for (int l = 0; l < 4; l++)
                {
                    for (int n = 0; n < 2; n++)
                    {
                        subject++;
                        pool.Add(Clip($"c{subject}", (ClipLabel)l, zone, subject.ToString()));
                    }
                }
            }
            return pool;
        }

        static ClipSelectionSettings Seed(int seed) => new ClipSelectionSettings { useFixedSeed = true, seed = seed };

        QuizRound Round(params ClipLabel[] labels)
        {
            var zone = Zone("z");
            var clips = labels.Select((l, i) => Clip("c" + i, l, zone, i.ToString())).ToList();
            return new QuizRound(clips, 3);
        }

        [Test]
        public void ScoreCountsTotalsAndPerLabel()
        {
            var score = new ScoreKeeper();
            Assert.IsTrue(score.Record(ClipLabel.Wheeze, ClipLabel.Wheeze));
            Assert.IsFalse(score.Record(ClipLabel.Wheeze, ClipLabel.Both));
            Assert.IsFalse(score.Record(ClipLabel.Normal, ClipLabel.Crackle));

            Assert.AreEqual(3, score.Total);
            Assert.AreEqual(1, score.Correct);
            Assert.AreEqual(2, score.TotalFor(ClipLabel.Wheeze));
            Assert.AreEqual(1, score.CorrectFor(ClipLabel.Wheeze));
            Assert.AreEqual(0, score.TotalFor(ClipLabel.Crackle), "counted by truth, not by the chosen answer");
        }

        [Test]
        public void CanAnswerWithoutListening()
        {
            var round = Round(ClipLabel.Normal);
            Assert.IsTrue(round.CanAnswer);
            Assert.IsTrue(round.Submit(ClipLabel.Normal));
            Assert.AreEqual(1, round.Score.Correct);
            Assert.AreEqual(0, round.PlaysUsed);
        }

        [Test]
        public void RepeatedSubmitDoesNotChangeScore()
        {
            var round = Round(ClipLabel.Normal, ClipLabel.Crackle);
            Assert.IsTrue(round.Submit(ClipLabel.Crackle));
            Assert.IsFalse(round.Submit(ClipLabel.Normal));
            Assert.AreEqual(1, round.Score.Total);
            Assert.AreEqual(0, round.Score.Correct);
            Assert.AreEqual(ClipLabel.Crackle, round.LastChosen);
        }

        [Test]
        public void NextNeedsAnAnswerAndAdvancesOnce()
        {
            var round = Round(ClipLabel.Normal, ClipLabel.Crackle);
            Assert.IsFalse(round.Next());
            round.Submit(ClipLabel.Normal);
            Assert.IsTrue(round.Next());
            Assert.IsFalse(round.Next(), "a double click must not skip a question");
            Assert.AreEqual(1, round.Index);
            Assert.AreEqual(0, round.PlaysUsed, "plays reset for each question");
        }

        [Test]
        public void RoundFinishesAfterLastQuestion()
        {
            var round = Round(ClipLabel.Normal, ClipLabel.Crackle);
            foreach (var answer in new[] { ClipLabel.Normal, ClipLabel.Wheeze })
            {
                round.Submit(answer);
                round.Next();
            }
            Assert.AreEqual(QuizState.Finished, round.State);
            Assert.IsNull(round.Current);
            Assert.AreEqual(1, round.Score.Correct);
            Assert.IsFalse(round.Submit(ClipLabel.Normal));
        }

        [Test]
        public void PlaysStopAtTheLimit()
        {
            var round = Round(ClipLabel.Normal);
            for (int i = 0; i < 5; i++) round.RegisterPlayStarted();
            Assert.AreEqual(3, round.PlaysUsed);
            Assert.IsFalse(round.CanPlay);
            Assert.IsTrue(round.CanAnswer, "a learner out of plays can still answer");
        }

        [Test]
        public void EmptyRoundIsFinished()
        {
            var round = new QuizRound(new List<ClipEntry>(), 3);
            Assert.AreEqual(QuizState.Finished, round.State);
        }

        [TestCase(12, 3, 3, 3, 3)]
        [TestCase(14, 4, 4, 3, 3)]
        public void BuilderBalancesLabels(int count, params int[] expectedSorted)
        {
            var plan = QuizBuilder.Build(Pool(), new QuizSettings { questionCount = count }, Seed(3));
            Assert.AreEqual(count, plan.Clips.Count);
            Assert.IsEmpty(plan.Warnings);
            var counts = plan.Clips.GroupBy(c => c.Label).Select(g => g.Count()).OrderByDescending(n => n).ToArray();
            CollectionAssert.AreEqual(expectedSorted, counts);
        }

        [Test]
        public void BuilderIsReproducibleWithASeed()
        {
            var pool = Pool();
            var settings = new QuizSettings();
            var first = QuizBuilder.Build(pool, settings, Seed(5)).Clips;
            var second = QuizBuilder.Build(pool, settings, Seed(5)).Clips;
            var other = QuizBuilder.Build(pool, settings, Seed(6)).Clips;
            CollectionAssert.AreEqual(first, second);
            CollectionAssert.AreNotEqual(first, other);
        }

        [Test]
        public void BuilderDoesNotRepeatClipsOrSubjects()
        {
            var clips = QuizBuilder.Build(Pool(), new QuizSettings(), Seed(1)).Clips;
            CollectionAssert.AllItemsAreUnique(clips);
            CollectionAssert.AllItemsAreUnique(clips.Select(c => c.SubjectId).ToList());
        }

        [Test]
        public void BuilderSpreadsPositions()
        {
            var clips = QuizBuilder.Build(Pool(), new QuizSettings(), Seed(1)).Clips;
            var perPosition = clips.GroupBy(c => c.PositionId).Select(g => g.Count()).ToList();
            Assert.AreEqual(7, perPosition.Count);
            Assert.LessOrEqual(perPosition.Max() - perPosition.Min(), 1);
        }

        [Test]
        public void BuilderRepeatsSubjectOnlyWhenItMust()
        {
            var zone = Zone("z");
            var pool = new List<ClipEntry>
            {
                Clip("a", ClipLabel.Normal, zone, "1"),
                Clip("b", ClipLabel.Normal, zone, "1"),
            };
            var plan = QuizBuilder.Build(pool, new QuizSettings { questionCount = 2, balanceByLabel = false }, Seed(1));
            Assert.AreEqual(2, plan.Clips.Count);
        }

        [Test]
        public void ShortPoolGivesShorterRoundAndAWarning()
        {
            var zone = Zone("z");
            var pool = new List<ClipEntry> { Clip("a", ClipLabel.Normal, zone, "1"), Clip("b", ClipLabel.Crackle, zone, "2") };
            var plan = QuizBuilder.Build(pool, new QuizSettings { questionCount = 8 }, Seed(1));
            Assert.AreEqual(2, plan.Clips.Count);
            Assert.AreEqual(4, plan.Warnings.Count, "every label fell short of its 2");
        }

        [Test]
        public void EmptyPoolGivesNoQuestions()
        {
            var plan = QuizBuilder.Build(new List<ClipEntry>(), new QuizSettings(), Seed(1));
            Assert.IsEmpty(plan.Clips);
            Assert.IsNotEmpty(plan.Warnings);
        }
    }
}
