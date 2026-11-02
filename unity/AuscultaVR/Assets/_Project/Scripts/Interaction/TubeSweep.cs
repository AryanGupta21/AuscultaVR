using UnityEngine;

namespace AuscultaVR.Interaction
{
    /// <summary>Sweeps a circle along a cubic curve into arrays that a mesh can reuse without allocating.</summary>
    public static class TubeSweep
    {
        /// <summary>A cubic Bezier curve from A to D.</summary>
        public struct Curve
        {
            public Vector3 A, B, C, D;

            public Vector3 At(float t)
            {
                float s = 1f - t;
                return s * s * s * A + 3f * s * s * t * B + 3f * s * t * t * C + t * t * t * D;
            }
        }

        /// <summary>Fills centres with samples of the curve, then rings of vertices and normals around them.</summary>
        public static void Fill(Curve curve, Vector3[] centres, float radius, int sides, Vector3[] vertices, Vector3[] normals)
        {
            int last = centres.Length - 1;
            for (int i = 0; i <= last; i++)
                centres[i] = curve.At(i / (float)last);

            // Carried along the curve rather than recomputed, so the rings do not twist.
            var u = Vector3.Cross(centres[1] - centres[0], Vector3.right);
            if (u.sqrMagnitude < 1e-10f) u = Vector3.Cross(centres[1] - centres[0], Vector3.up);
            u.Normalize();
            for (int i = 0; i <= last; i++)
            {
                var tangent = (centres[Mathf.Min(i + 1, last)] - centres[Mathf.Max(i - 1, 0)]).normalized;
                u = Vector3.ProjectOnPlane(u, tangent).normalized;
                var v = Vector3.Cross(u, tangent);
                for (int side = 0; side < sides; side++)
                {
                    float angle = side * Mathf.PI * 2f / sides;
                    var normal = u * Mathf.Cos(angle) + v * Mathf.Sin(angle);
                    vertices[i * sides + side] = centres[i] + normal * radius;
                    normals[i * sides + side] = normal;
                }
            }
        }

        /// <summary>Triangle indices joining the rings, facing outward.</summary>
        public static int[] Triangles(int rings, int sides)
        {
            var triangles = new int[(rings - 1) * sides * 6];
            int n = 0;
            for (int j = 0; j < rings - 1; j++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    int a = j * sides + i, b = j * sides + next;
                    int c = (j + 1) * sides + i, d = (j + 1) * sides + next;
                    triangles[n++] = a; triangles[n++] = c; triangles[n++] = d;
                    triangles[n++] = a; triangles[n++] = d; triangles[n++] = b;
                }
            }
            return triangles;
        }
    }
}
