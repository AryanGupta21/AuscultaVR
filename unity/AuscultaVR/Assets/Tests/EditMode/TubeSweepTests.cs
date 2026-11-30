using AuscultaVR.Interaction;
using NUnit.Framework;
using UnityEngine;

namespace AuscultaVR.Tests
{
    public class TubeSweepTests
    {
        static readonly TubeSweep.Curve Curve = new TubeSweep.Curve
        {
            A = Vector3.zero, B = new Vector3(0f, -0.2f, 0.1f), C = new Vector3(0.3f, -0.4f, 0f), D = new Vector3(0.4f, 0f, 0.2f),
        };

        [Test]
        public void CurveRunsFromFirstToLastPoint()
        {
            Assert.That(Vector3.Distance(Curve.A, Curve.At(0f)), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(Curve.D, Curve.At(1f)), Is.LessThan(1e-5f));
        }

        [Test]
        public void RingsSitAtTheRadiusAroundTheCurve()
        {
            const int rings = 9, sides = 6;
            const float radius = 0.005f;
            var centres = new Vector3[rings];
            var vertices = new Vector3[rings * sides];
            var normals = new Vector3[rings * sides];
            TubeSweep.Fill(Curve, centres, radius, sides, vertices, normals);
            for (int i = 0; i < vertices.Length; i++)
            {
                Assert.That(Vector3.Distance(vertices[i], centres[i / sides]), Is.EqualTo(radius).Within(1e-5f));
                Assert.That(normals[i].magnitude, Is.EqualTo(1f).Within(1e-5f));
            }
        }

        [Test]
        public void TrianglesFaceOutward()
        {
            const int rings = 9, sides = 6;
            var centres = new Vector3[rings];
            var vertices = new Vector3[rings * sides];
            var normals = new Vector3[rings * sides];
            TubeSweep.Fill(Curve, centres, 0.005f, sides, vertices, normals);
            var triangles = TubeSweep.Triangles(rings, sides);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                var face = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                Assert.That(Vector3.Dot(face, normals[a] + normals[b] + normals[c]), Is.GreaterThan(0f));
            }
        }
    }
}
