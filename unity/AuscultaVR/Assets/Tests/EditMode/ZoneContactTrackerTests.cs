using System.Collections.Generic;
using AuscultaVR.Interaction;
using NUnit.Framework;

namespace AuscultaVR.Tests
{
    public class ZoneContactTrackerTests
    {
        const string A = "a", B = "b";

        ZoneContactTracker<string> tracker;
        List<string> log;

        [SetUp]
        public void SetUp()
        {
            tracker = new ZoneContactTracker<string>(0.2f, 0.5f);
            log = new List<string>();
            tracker.ContactStarted += z => log.Add("start " + z);
            tracker.ContactEnded += z => log.Add("end " + z);
        }

        [Test]
        public void ZoneActivatesOnlyAfterSettleTime()
        {
            tracker.Enter(A, 0f);
            tracker.Tick(0.19f);
            Assert.IsNull(tracker.Active);
            tracker.Tick(0.2f);
            Assert.AreEqual(A, tracker.Active);
            CollectionAssert.AreEqual(new[] { "start a" }, log);
        }

        [Test]
        public void StayingInAZoneStartsOnce()
        {
            tracker.Enter(A, 0f);
            for (float t = 0f; t < 3f; t += 0.1f) tracker.Tick(t);
            CollectionAssert.AreEqual(new[] { "start a" }, log);
        }

        [Test]
        public void SweepingThroughAZoneTriggersNothing()
        {
            tracker.Enter(A, 0f);
            tracker.Tick(0.1f);
            tracker.Exit(A, 0.15f);
            tracker.Tick(1f);
            Assert.IsEmpty(log);
        }

        [Test]
        public void LeavingEndsContactAtOnce()
        {
            tracker.Enter(A, 0f);
            tracker.Tick(0.3f);
            tracker.Exit(A, 0.4f);
            Assert.IsNull(tracker.Active);
            CollectionAssert.AreEqual(new[] { "start a", "end a" }, log);
        }

        [Test]
        public void MovingBetweenZonesEndsOldAndSettlesOnNew()
        {
            tracker.Enter(A, 0f);
            tracker.Tick(0.3f);
            tracker.Exit(A, 1f);
            tracker.Enter(B, 1f);
            tracker.Tick(1.1f);
            Assert.IsNull(tracker.Active);
            tracker.Tick(1.2f);
            CollectionAssert.AreEqual(new[] { "start a", "end a", "start b" }, log);
        }

        [Test]
        public void ReturningWithinGraceSkipsSettle()
        {
            tracker.Enter(A, 0f);
            tracker.Tick(0.3f);
            tracker.Exit(A, 1f);
            tracker.Enter(A, 1.4f);
            Assert.AreEqual(A, tracker.Active);
        }

        [Test]
        public void ReturningAfterGraceSettlesAgain()
        {
            tracker.Enter(A, 0f);
            tracker.Tick(0.3f);
            tracker.Exit(A, 1f);
            tracker.Enter(A, 1.6f);
            Assert.IsNull(tracker.Active);
            tracker.Tick(1.85f);
            Assert.AreEqual(A, tracker.Active);
        }

        [Test]
        public void MostRecentZoneWinsAnOverlap()
        {
            tracker.Enter(A, 0f);
            tracker.Tick(0.3f);
            tracker.Enter(B, 0.4f);
            Assert.AreEqual(A, tracker.Active);
            tracker.Tick(0.6f);
            Assert.AreEqual(B, tracker.Active);
            CollectionAssert.AreEqual(new[] { "start a", "end a", "start b" }, log);
        }

        [Test]
        public void LeavingNewerZoneReturnsToOlderOne()
        {
            tracker.Enter(A, 0f);
            tracker.Tick(0.3f);
            tracker.Enter(B, 0.4f);
            tracker.Tick(0.6f);
            tracker.Exit(B, 1f);
            tracker.Tick(1.2f);
            Assert.AreEqual(A, tracker.Active);
        }

        [Test]
        public void RepeatedEnterAndUnknownExitAreIgnored()
        {
            tracker.Enter(A, 0f);
            tracker.Enter(A, 0.1f);
            tracker.Exit(B, 0.15f);
            tracker.Tick(0.2f);
            Assert.AreEqual(A, tracker.Active, "the second Enter must not restart the settle time");
        }
    }
}
