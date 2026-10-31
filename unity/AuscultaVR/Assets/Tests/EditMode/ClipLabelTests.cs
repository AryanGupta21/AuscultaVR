using System;
using AuscultaVR.Data;
using NUnit.Framework;

namespace AuscultaVR.Tests
{
    public class ClipLabelTests
    {
        [Test]
        public void EveryLabelRoundTrips()
        {
            foreach (ClipLabel label in Enum.GetValues(typeof(ClipLabel)))
            {
                Assert.IsTrue(ClipLabels.TryParse(ClipLabels.ToId(label), out var parsed));
                Assert.AreEqual(label, parsed);
            }
        }

        [Test]
        public void IdsMatchManifestOrder()
        {
            CollectionAssert.AreEqual(new[] { "normal", "crackle", "wheeze", "both" }, ClipLabels.AllIds);
        }

        [TestCase("Normal")]
        [TestCase("crackles")]
        [TestCase("")]
        [TestCase(null)]
        public void UnknownStringsAreRejected(string id)
        {
            Assert.IsFalse(ClipLabels.TryParse(id, out _));
        }
    }
}
