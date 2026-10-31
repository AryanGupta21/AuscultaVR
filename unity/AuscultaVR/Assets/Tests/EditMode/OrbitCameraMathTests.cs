using AuscultaVR.Interaction;
using NUnit.Framework;
using UnityEngine;

namespace AuscultaVR.Tests
{
    public class OrbitCameraMathTests
    {
        const float Eps = 1e-4f;

        static void AssertVector(Vector3 expected, Vector3 actual)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(Eps), $"expected {expected}, got {actual}");
        }

        [Test]
        public void YawZeroIsInFront() => AssertVector(new Vector3(0, 0, 2), OrbitCameraMath.LocalOffset(0, 0, 2));

        [Test]
        public void Yaw90IsOnTargetsRight() => AssertVector(new Vector3(2, 0, 0), OrbitCameraMath.LocalOffset(90, 0, 2));

        [Test]
        public void Yaw180IsBehind() => AssertVector(new Vector3(0, 0, -2), OrbitCameraMath.LocalOffset(180, 0, 2));

        [Test]
        public void Pitch90IsAbove() => AssertVector(new Vector3(0, 2, 0), OrbitCameraMath.LocalOffset(0, 90, 2));

        [Test]
        public void OffsetLengthEqualsDistance()
        {
            Assert.AreEqual(1.7f, OrbitCameraMath.LocalOffset(37, 23, 1.7f).magnitude, Eps);
        }

        [Test]
        public void ClampsPitchAndDistance()
        {
            Assert.AreEqual(80f, OrbitCameraMath.ClampPitch(120f, -10f, 80f));
            Assert.AreEqual(-10f, OrbitCameraMath.ClampPitch(-45f, -10f, 80f));
            Assert.AreEqual(0.5f, OrbitCameraMath.ClampDistance(0.1f, 0.5f, 4f));
            Assert.AreEqual(4f, OrbitCameraMath.ClampDistance(9f, 0.5f, 4f));
        }

        [Test]
        public void WrapsYaw()
        {
            Assert.AreEqual(270f, OrbitCameraMath.WrapYaw(-90f), Eps);
            Assert.AreEqual(10f, OrbitCameraMath.WrapYaw(370f), Eps);
        }

        [TestCase(ViewPreset.Front, 0f)]
        [TestCase(ViewPreset.PatientRight, 90f)]
        [TestCase(ViewPreset.Back, 180f)]
        [TestCase(ViewPreset.PatientLeft, 270f)]
        public void PresetYaws(ViewPreset preset, float yaw)
        {
            Assert.AreEqual(yaw, OrbitCameraMath.PresetYaw(preset));
        }
    }
}
