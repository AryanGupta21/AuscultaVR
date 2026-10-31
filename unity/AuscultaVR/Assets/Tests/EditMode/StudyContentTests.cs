using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Tests
{
    /// <summary>Checks the study's real assets: comparable conditions and no subject leakage.</summary>
    public class StudyContentTests
    {
        const string Folder = "Assets/_Project/ScriptableObjects/SessionConfigs/";

        static SessionConfig Config(string assetName)
        {
            var config = AssetDatabase.LoadAssetAtPath<SessionConfig>(Folder + assetName + ".asset");
            Assert.IsNotNull(config, assetName);
            return config;
        }

        static ClipPoolSO Pool(string id)
        {
            var pool = AssetDatabase.LoadAssetAtPath<ClipPoolSO>($"Assets/_Project/ScriptableObjects/Pools/Pool_{id}.asset");
            Assert.IsNotNull(pool, id);
            return pool;
        }

        [Test]
        public void PoolsShareNoSubject()
        {
            var a = Pool("training").SubjectIds;
            var b = Pool("test_a").SubjectIds;
            var c = Pool("test_b").SubjectIds;
            Assert.IsEmpty(a.Intersect(b));
            Assert.IsEmpty(a.Intersect(c));
            Assert.IsEmpty(b.Intersect(c));
        }

        [TestCase("Training_Positioned3D", "training", true)]
        [TestCase("Training_AudioOnly", "training", true)]
        [TestCase("PreTest_A", "test_a", false)]
        [TestCase("PreTest_B", "test_b", false)]
        [TestCase("PostTest_A", "test_a", false)]
        [TestCase("PostTest_B", "test_b", false)]
        public void SessionUsesItsPoolAndFeedbackRule(string assetName, string pool, bool feedback)
        {
            var config = Config(assetName);
            Assert.AreEqual(pool, config.Pool.PoolId);
            Assert.AreEqual(feedback, config.Quiz.showFeedback);
            Assert.IsEmpty(config.Validate());
            Assert.IsTrue(config.Clips.All(c => config.Pool.Contains(c)));
            Assert.IsNotEmpty(config.DisplayName);
        }

        [TestCase("Training_Positioned3D")]
        [TestCase("Training_AudioOnly")]
        [TestCase("PreTest_A")]
        [TestCase("PreTest_B")]
        [TestCase("PostTest_A")]
        [TestCase("PostTest_B")]
        public void PoolCanFillABalancedRound(string assetName)
        {
            var config = Config(assetName);
            int share = Mathf.CeilToInt(config.Quiz.questionCount / 4f);
            foreach (ClipLabel label in System.Enum.GetValues(typeof(ClipLabel)))
                Assert.GreaterOrEqual(config.Clips.Count(c => c.Label == label), share, label.ToString());
        }

        [Test]
        public void TestsAreAudioOnlyForEveryone()
        {
            foreach (var name in new[] { "PreTest_A", "PreTest_B", "PostTest_A", "PostTest_B" })
                Assert.AreEqual(StudyCondition.AudioOnly, Config(name).Condition, name);
        }

        [Test]
        public void TrainingConditionsDifferOnlyInPresentation()
        {
            var positioned = Config("Training_Positioned3D");
            var audio = Config("Training_AudioOnly");
            Assert.AreEqual(StudyCondition.Positioned3D, positioned.Condition);
            Assert.AreEqual(StudyCondition.AudioOnly, audio.Condition);
            Assert.AreSame(positioned.Pool, audio.Pool);
            Assert.AreEqual(JsonUtility.ToJson(positioned.Quiz), JsonUtility.ToJson(audio.Quiz));
            Assert.AreEqual(JsonUtility.ToJson(positioned.Selection), JsonUtility.ToJson(audio.Selection));
            Assert.AreEqual(JsonUtility.ToJson(positioned.Playback), JsonUtility.ToJson(audio.Playback));
        }

        [Test]
        public void TestSetsMatchBetweenPreAndPost()
        {
            Assert.AreEqual(JsonUtility.ToJson(Config("PreTest_A").Quiz), JsonUtility.ToJson(Config("PostTest_B").Quiz));
        }
    }
}
