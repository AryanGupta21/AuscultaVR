using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Audio;
using AuscultaVR.Data;
using NUnit.Framework;
using UnityEngine;

namespace AuscultaVR.Tests
{
    public class SeededClipSelectorTests
    {
        readonly List<ClipEntry> pool = new List<ClipEntry>();

        [SetUp]
        public void SetUp()
        {
            pool.Clear();
            for (int i = 0; i < 8; i++)
                pool.Add(ScriptableObject.CreateInstance<ClipEntry>());
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var clip in pool) Object.DestroyImmediate(clip);
        }

        static ClipSelectionSettings Settings(ClipSelectionMode mode, int seed = 7)
        {
            return new ClipSelectionSettings { mode = mode, useFixedSeed = true, seed = seed, avoidImmediateRepeat = true };
        }

        List<ClipEntry> Draw(IClipSelector selector, string key, int count)
        {
            var drawn = new List<ClipEntry>();
            for (int i = 0; i < count; i++) drawn.Add(selector.Next(key, pool));
            return drawn;
        }

        [TestCase(ClipSelectionMode.Random)]
        [TestCase(ClipSelectionMode.ShuffledNoRepeat)]
        public void SameSeedGivesSameOrder(ClipSelectionMode mode)
        {
            var first = Draw(new SeededClipSelector(Settings(mode)), "zone", 30);
            var second = Draw(new SeededClipSelector(Settings(mode)), "zone", 30);
            CollectionAssert.AreEqual(first, second);
        }

        [Test]
        public void DifferentSeedsGiveDifferentOrders()
        {
            var first = Draw(new SeededClipSelector(Settings(ClipSelectionMode.ShuffledNoRepeat, 1)), "zone", 8);
            var second = Draw(new SeededClipSelector(Settings(ClipSelectionMode.ShuffledNoRepeat, 2)), "zone", 8);
            CollectionAssert.AreNotEqual(first, second);
        }

        [Test]
        public void ShuffledPlaysEveryClipBeforeRepeating()
        {
            var selector = new SeededClipSelector(Settings(ClipSelectionMode.ShuffledNoRepeat));
            CollectionAssert.AreEquivalent(pool, Draw(selector, "zone", 8));
            CollectionAssert.AreEquivalent(pool, Draw(selector, "zone", 8));
        }

        [TestCase(ClipSelectionMode.Random)]
        [TestCase(ClipSelectionMode.ShuffledNoRepeat)]
        public void NoImmediateRepeat(ClipSelectionMode mode)
        {
            var drawn = Draw(new SeededClipSelector(Settings(mode)), "zone", 200);
            for (int i = 1; i < drawn.Count; i++)
                Assert.AreNotSame(drawn[i - 1], drawn[i], $"repeat at {i}");
        }

        [Test]
        public void ZoneOrderDoesNotDependOnOtherZones()
        {
            var alone = new SeededClipSelector(Settings(ClipSelectionMode.Random));
            var mixed = new SeededClipSelector(Settings(ClipSelectionMode.Random));
            var expected = Draw(alone, "a", 10);
            var actual = new List<ClipEntry>();
            for (int i = 0; i < 10; i++)
            {
                mixed.Next("b", pool);
                actual.Add(mixed.Next("a", pool));
            }
            CollectionAssert.AreEqual(expected, actual);
        }

        [Test]
        public void EmptyPoolGivesNull()
        {
            var selector = new SeededClipSelector(Settings(ClipSelectionMode.ShuffledNoRepeat));
            Assert.IsNull(selector.Next("zone", new List<ClipEntry>()));
            Assert.IsNull(selector.Next("zone", null));
        }

        [Test]
        public void SingleClipPoolKeepsWorking()
        {
            var one = new List<ClipEntry> { pool[0] };
            var selector = new SeededClipSelector(Settings(ClipSelectionMode.ShuffledNoRepeat));
            Assert.AreSame(pool[0], selector.Next("zone", one));
            Assert.AreSame(pool[0], selector.Next("zone", one));
        }

        [Test]
        public void SmallerPoolIsReshuffled()
        {
            var selector = new SeededClipSelector(Settings(ClipSelectionMode.ShuffledNoRepeat));
            Draw(selector, "zone", 3);
            var smaller = pool.Take(2).ToList();
            CollectionAssert.Contains(smaller, selector.Next("zone", smaller));
        }
    }
}
