using System.Collections;
using System.Collections.Generic;
using AuscultaVR.Audio;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AuscultaVR.Tests
{
    /// <summary>Runs contact, selection and playback together with real physics on synthetic clips.</summary>
    public class TrainerRigTests
    {
        const float SettleWait = 0.35f;

        sealed class CountingFeedback : MonoBehaviour, IContactFeedback
        {
            public int Pulses;
            public void Pulse(float seconds, float strength) => Pulses++;
        }

        readonly List<Object> created = new List<Object>();
        readonly Vector3 away = new Vector3(0f, 50f, 0f);

        GameObject root;
        ClipLibrarySO library;
        SessionConfig config;
        AuscultationZoneSO assetA, assetB, emptyAsset;
        ZoneTrigger zoneA, zoneB, emptyZone;
        ClipEntry clipA1, clipA2, clipB;
        StethoscopeTip tip;
        ZoneAudioPlayer player;
        TrainerController controller;
        CountingFeedback feedback;
        List<ClipEntry> started;
        int ended;

        T Track<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }

        AuscultationZoneSO MakeZone(string id)
        {
            var zone = Track(ScriptableObject.CreateInstance<AuscultationZoneSO>());
            zone.ApplyImport(id, id, "Xx", new List<string>());
            return zone;
        }

        ClipEntry MakeClip(string id, AuscultationZoneSO zone)
        {
            var entry = Track(ScriptableObject.CreateInstance<ClipEntry>());
            entry.ApplyImport(new ClipEntry.ImportData
            {
                ClipId = id,
                Zone = zone,
                AudioClip = Track(AudioClip.Create(id, 16000, 1, 16000, false)),
                DurationS = 1f,
            }, new List<string>());
            return entry;
        }

        ZoneTrigger MakeTrigger(AuscultationZoneSO zone, Vector3 position)
        {
            var go = new GameObject(zone.PositionId) { layer = LayerMask.NameToLayer("AuscultationZone") };
            go.transform.SetParent(root.transform);
            go.transform.position = position;
            go.AddComponent<SphereCollider>().isTrigger = true;
            var trigger = go.AddComponent<ZoneTrigger>();
            trigger.Configure(zone, null);
            return trigger;
        }

        [SetUp]
        public void SetUp()
        {
            root = Track(new GameObject("Rig"));
            root.SetActive(false);
            root.AddComponent<AudioListener>();

            assetA = MakeZone("a");
            assetB = MakeZone("b");
            emptyAsset = MakeZone("empty");
            clipA1 = MakeClip("a1", assetA);
            clipA2 = MakeClip("a2", assetA);
            clipB = MakeClip("b1", assetB);
            library = Track(ScriptableObject.CreateInstance<ClipLibrarySO>());
            library.ApplyImport(new List<AuscultationZoneSO> { assetA, assetB, emptyAsset }, new List<ClipEntry> { clipA1, clipA2, clipB });
            config = Track(ScriptableObject.CreateInstance<SessionConfig>());
            config.SetForTests("rig", library);
            config.Selection.useFixedSeed = true;

            zoneA = MakeTrigger(assetA, new Vector3(0f, 0f, 5f));
            zoneB = MakeTrigger(assetB, new Vector3(3f, 0f, 5f));
            emptyZone = MakeTrigger(emptyAsset, new Vector3(-3f, 0f, 5f));

            var tipObject = new GameObject("Tip") { layer = LayerMask.NameToLayer("StethoscopeTip") };
            tipObject.transform.SetParent(root.transform);
            tipObject.transform.position = away;
            tipObject.AddComponent<SphereCollider>().isTrigger = true;
            tipObject.AddComponent<Rigidbody>().isKinematic = true;
            tip = tipObject.AddComponent<StethoscopeTip>();

            player = root.AddComponent<ZoneAudioPlayer>();
            feedback = root.AddComponent<CountingFeedback>();
            controller = root.AddComponent<TrainerController>();
            controller.Configure(config, tip, player, null, root, new[] { zoneA, zoneB, emptyZone }, null, null);

            started = new List<ClipEntry>();
            ended = 0;
            root.SetActive(true);
            controller.ContactStarted += (_, clip) => started.Add(clip);
            controller.ContactEnded += _ => ended++;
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

        IEnumerator Touch(ZoneTrigger zone)
        {
            yield return MoveTip(zone.transform.position);
            yield return new WaitForSecondsRealtime(SettleWait);
        }

        [UnityTest]
        public IEnumerator ZoneClipPlaysFromTheZoneAfterSettling()
        {
            yield return MoveTip(zoneB.transform.position);
            Assert.IsNull(player.ActiveSource, "must wait for the settle time");

            yield return new WaitForSecondsRealtime(SettleWait);

            var source = player.ActiveSource;
            Assert.IsNotNull(source);
            Assert.IsTrue(source.isPlaying);
            Assert.AreSame(clipB.AudioClip, source.clip);
            Assert.AreEqual(zoneB.transform.position, source.transform.position);
            Assert.AreEqual(1f, source.spatialBlend);
            Assert.IsTrue(source.loop);
            Assert.Greater(source.volume, 0.9f, "fade-in should have finished");
            CollectionAssert.AreEqual(new[] { clipB }, started);
        }

        [UnityTest]
        public IEnumerator LoopingClipKeepsPlayingWhileInContact()
        {
            yield return Touch(zoneB);
            yield return new WaitForSecondsRealtime(1.3f);

            Assert.IsNotNull(player.ActiveSource, "one second clip must loop");
            Assert.IsTrue(player.ActiveSource.isPlaying);
            Assert.Greater(player.ActiveSource.volume, 0.9f);
        }

        [UnityTest]
        public IEnumerator LeavingFadesTheClipOut()
        {
            yield return Touch(zoneB);
            yield return MoveTip(away);
            Assert.IsNull(player.ActiveSource);
            Assert.AreEqual(1, ended);

            yield return new WaitForSecondsRealtime(0.35f);
            Assert.AreEqual(0, player.AudibleSourceCount);
        }

        [UnityTest]
        public IEnumerator MovingToAnotherZoneSwitchesClip()
        {
            yield return Touch(zoneB);
            yield return Touch(zoneA);

            Assert.AreEqual(zoneA.transform.position, player.ActiveSource.transform.position);
            Assert.AreEqual(assetA, started[1].Zone);
            Assert.AreEqual(1, ended);

            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(1, player.AudibleSourceCount, "the old clip must have faded out");
        }

        [UnityTest]
        public IEnumerator RapidTransitionsAreSafe()
        {
            for (int i = 0; i < 15; i++)
            {
                tip.transform.position = (i % 3 == 0 ? zoneA : i % 3 == 1 ? zoneB : emptyZone).transform.position;
                yield return new WaitForFixedUpdate();
            }
            yield return MoveTip(away);
            yield return new WaitForSecondsRealtime(SettleWait);

            Assert.IsEmpty(started, "nothing should settle during a sweep");
            Assert.AreEqual(0, player.AudibleSourceCount);
            Assert.IsNull(controller.ActiveZone);
        }

        [UnityTest]
        public IEnumerator RapidSwitchesBetweenSettledZonesLeaveOneClip()
        {
            for (int i = 0; i < 6; i++)
                yield return Touch(i % 2 == 0 ? zoneA : zoneB);

            Assert.LessOrEqual(player.AudibleSourceCount, 2);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(1, player.AudibleSourceCount);
        }

        [UnityTest]
        public IEnumerator ZoneWithoutClipsPlaysNothing()
        {
            yield return Touch(emptyZone);

            Assert.AreSame(emptyZone, controller.ActiveZone);
            Assert.IsNull(player.ActiveSource);
            Assert.AreEqual(0, player.AudibleSourceCount);
            Assert.IsEmpty(started);
            yield return MoveTip(away);
            Assert.IsNull(controller.ActiveZone);
        }

        [UnityTest]
        public IEnumerator ZoneKeepsItsClipUntilNewPatient()
        {
            yield return Touch(zoneA);
            yield return MoveTip(away);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Touch(zoneA);
            Assert.AreSame(started[0], started[1], "re-touching a zone repeats its sound");

            controller.NewPatient();
            Assert.AreNotSame(started[0], started[2], "a new patient draws the next clip");
            Assert.AreSame(started[2].AudioClip, player.ActiveSource.clip);
        }

        [UnityTest]
        public IEnumerator ExcludedAndStaleClipsAreNeverPlayed()
        {
            clipA1.SetAuthoredForTests(true, "noisy", "");
            yield return Touch(zoneA);
            for (int i = 0; i < 10; i++)
                controller.NewPatient();
            CollectionAssert.DoesNotContain(started, clipA1);

            clipA2.MarkStale();
            controller.NewPatient();
            Assert.IsNull(player.ActiveSource, "no usable clip is left");
        }

        [UnityTest]
        public IEnumerator FeedbackFiresOncePerContact()
        {
            yield return Touch(zoneB);
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(1, feedback.Pulses, "no repeat while resting on a zone");

            yield return MoveTip(away);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Touch(zoneB);
            Assert.AreEqual(2, feedback.Pulses);
        }

        [UnityTest]
        public IEnumerator DisablingTheTipReleasesContact()
        {
            yield return Touch(zoneB);
            tip.enabled = false;
            yield return null;
            Assert.IsNull(controller.ActiveZone);
            Assert.AreEqual(1, ended);
        }
    }
}
