using AuscultaVR.Core;
using NUnit.Framework;

namespace AuscultaVR.Tests
{
    public class AppStateTests
    {
        [Test]
        public void StartsInBoot()
        {
            Assert.AreEqual(AppPhase.Boot, new AppState().Current);
        }

        [Test]
        public void FollowsValidPath()
        {
            var state = new AppState();
            Assert.IsTrue(state.TryTransitionTo(AppPhase.Ready));
            Assert.IsTrue(state.TryTransitionTo(AppPhase.Training));
            Assert.IsTrue(state.TryTransitionTo(AppPhase.Assessment));
            Assert.IsTrue(state.TryTransitionTo(AppPhase.Results));
            Assert.IsTrue(state.TryTransitionTo(AppPhase.Ready));
            Assert.AreEqual(AppPhase.Ready, state.Current);
        }

        [TestCase(AppPhase.Training)]
        [TestCase(AppPhase.Assessment)]
        [TestCase(AppPhase.Results)]
        [TestCase(AppPhase.Boot)]
        public void BootOnlyGoesToReady(AppPhase next)
        {
            var state = new AppState();
            Assert.IsFalse(state.TryTransitionTo(next));
            Assert.AreEqual(AppPhase.Boot, state.Current);
        }

        [Test]
        public void CannotSkipFromReadyToResults()
        {
            var state = new AppState();
            state.TryTransitionTo(AppPhase.Ready);
            Assert.IsFalse(state.CanTransitionTo(AppPhase.Results));
            Assert.IsFalse(state.TryTransitionTo(AppPhase.Results));
            Assert.AreEqual(AppPhase.Ready, state.Current);
        }

        [Test]
        public void ChangedFiresOnlyOnSuccess()
        {
            var state = new AppState();
            int calls = 0;
            AppPhase from = AppPhase.Results, to = AppPhase.Results;
            state.Changed += (p, c) => { calls++; from = p; to = c; };

            state.TryTransitionTo(AppPhase.Results); // invalid
            Assert.AreEqual(0, calls);

            state.TryTransitionTo(AppPhase.Ready);
            Assert.AreEqual(1, calls);
            Assert.AreEqual(AppPhase.Boot, from);
            Assert.AreEqual(AppPhase.Ready, to);
        }

        [Test]
        public void StateAssetResetStartsFresh()
        {
            var asset = UnityEngine.ScriptableObject.CreateInstance<AppStateSO>();
            try
            {
                asset.State.TryTransitionTo(AppPhase.Ready);
                asset.ResetState();
                Assert.AreEqual(AppPhase.Boot, asset.State.Current);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }
    }
}
