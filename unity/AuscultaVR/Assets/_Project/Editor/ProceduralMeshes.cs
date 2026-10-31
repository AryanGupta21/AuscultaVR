using System.Collections.Generic;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Generates the patient, couch and stethoscope meshes. The body is lofted through elliptical
    /// cross-sections and the limbs are swept along splines, so nothing is imported from outside.
    /// Patient space: metres, floor at y = 0, facing +Z, patient's right is +X.
    /// </summary>
    static class ProceduralMeshes
    {
        const int RingSides = 40;
        const int TubeSides = 16;
        const int SamplesPerSegment = 5;
        const float BodySquareness = 2.3f;

        // Cross-sections from pelvis to crown: height, half width, half depth, forward offset.
        static readonly Vector4[] BodySections =
        {
            new Vector4(0.56f, 0.150f, 0.105f, 0f),
            new Vector4(0.60f, 0.170f, 0.122f, -0.005f),
            new Vector4(0.67f, 0.160f, 0.112f, 0f),
            new Vector4(0.74f, 0.148f, 0.102f, 0.005f),
            new Vector4(0.82f, 0.155f, 0.108f, 0.008f),
            new Vector4(0.90f, 0.170f, 0.118f, 0.010f),
            new Vector4(0.97f, 0.182f, 0.120f, 0.008f),
            new Vector4(1.02f, 0.190f, 0.108f, 0f),
            new Vector4(1.06f, 0.165f, 0.085f, -0.008f),
            new Vector4(1.09f, 0.100f, 0.065f, -0.010f),
            new Vector4(1.115f, 0.058f, 0.056f, -0.008f),
            new Vector4(1.15f, 0.050f, 0.052f, 0f),
            new Vector4(1.19f, 0.052f, 0.056f, 0.008f),
            new Vector4(1.22f, 0.074f, 0.086f, 0.015f),
            new Vector4(1.27f, 0.084f, 0.098f, 0.020f),
            new Vector4(1.32f, 0.082f, 0.095f, 0.016f),
            new Vector4(1.355f, 0.060f, 0.070f, 0.012f),
            new Vector4(1.375f, 0.024f, 0.030f, 0.010f),
        };

        public static Mesh Body()
        {
            var rings = new List<Vector3[]>();
            int last = BodySections.Length - 1;
            for (int i = 0; i < last; i++)
            {
                for (int s = 0; s < SamplesPerSegment; s++)
                    rings.Add(Section(Spline(BodySections, i, s / (float)SamplesPerSegment)));
            }
            rings.Add(Section(BodySections[last]));
            return Loft(rings, "PatientBody");
        }

        static Vector3[] Section(Vector4 s)
        {
            var ring = new Vector3[RingSides];
            float power = 2f / BodySquareness;
            for (int i = 0; i < RingSides; i++)
            {
                float t = i * Mathf.PI * 2f / RingSides;
                float c = Mathf.Cos(t), sn = Mathf.Sin(t);
                ring[i] = new Vector3(s.y * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), power), s.x,
                    s.z * Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), power) + s.w);
            }
            return ring;
        }

        /// <summary>Both arms, with the hands resting on the thighs, clear of the side of the chest.</summary>
        public static Mesh Arms()
        {
            var right = new[]
            {
                new Vector3(0.185f, 1.00f, -0.005f), new Vector3(0.235f, 0.92f, 0.07f), new Vector3(0.275f, 0.82f, 0.16f),
                new Vector3(0.235f, 0.76f, 0.26f), new Vector3(0.175f, 0.715f, 0.36f), new Vector3(0.155f, 0.70f, 0.44f),
            };
            float[] radii = { 0.052f, 0.048f, 0.040f, 0.036f, 0.028f, 0.030f };
            return Combine("PatientArms", Tube(right, radii), Tube(MirrorX(right), radii));
        }

        public static Mesh Legs()
        {
            var right = new[]
            {
                new Vector3(0.085f, 0.635f, 0.0f), new Vector3(0.095f, 0.63f, 0.22f), new Vector3(0.105f, 0.615f, 0.44f),
                new Vector3(0.105f, 0.40f, 0.47f), new Vector3(0.105f, 0.12f, 0.47f),
            };
            float[] radii = { 0.085f, 0.082f, 0.058f, 0.052f, 0.038f };
            var foot = new[] { new Vector3(0.105f, 0.055f, 0.44f), new Vector3(0.11f, 0.05f, 0.54f), new Vector3(0.115f, 0.045f, 0.65f) };
            float[] footRadii = { 0.05f, 0.05f, 0.04f };
            return Combine("PatientLegs", Tube(right, radii), Tube(MirrorX(right), radii),
                Tube(foot, footRadii), Tube(MirrorX(foot), footRadii));
        }

        public static Mesh StethoscopeTube()
        {
            var path = new[]
            {
                new Vector3(0f, 0f, -0.03f), new Vector3(0f, 0.03f, -0.06f), new Vector3(0.03f, 0.10f, -0.09f),
                new Vector3(0.09f, 0.16f, -0.10f), new Vector3(0.12f, 0.24f, -0.08f),
            };
            float[] radii = { 0.0045f, 0.0045f, 0.0045f, 0.0045f, 0.0045f };
            var mesh = Tube(path, radii);
            mesh.name = "StethoscopeTube";
            return mesh;
        }

        /// <summary>Box with rounded edges, centred on the origin.</summary>
        public static Mesh RoundedBox(Vector3 size, float radius, string meshName, int cells = 12)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            var half = size * 0.5f;
            var inner = half - Vector3.one * radius;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };

            foreach (var n in axes)
            {
                foreach (float sign in new[] { 1f, -1f })
                {
                    var face = n * sign;
                    var u = axes[(System.Array.IndexOf(axes, n) + 1) % 3];
                    var v = Vector3.Cross(face, u);
                    int start = vertices.Count;
                    for (int y = 0; y <= cells; y++)
                    {
                        for (int x = 0; x <= cells; x++)
                        {
                            var p = face + u * (x * 2f / cells - 1f) + v * (y * 2f / cells - 1f);
                            var onBox = Vector3.Scale(p, half);
                            var core = new Vector3(Mathf.Clamp(onBox.x, -inner.x, inner.x),
                                Mathf.Clamp(onBox.y, -inner.y, inner.y), Mathf.Clamp(onBox.z, -inner.z, inner.z));
                            var normal = (onBox - core).normalized;
                            vertices.Add(core + normal * radius);
                            normals.Add(normal);
                        }
                    }
                    for (int y = 0; y < cells; y++)
                    {
                        for (int x = 0; x < cells; x++)
                        {
                            int a = start + y * (cells + 1) + x;
                            int b = a + 1, c = a + cells + 1, d = c + 1;
                            triangles.AddRange(new[] { a, c, d, a, d, b });
                        }
                    }
                }
            }

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Flat ring in the XY plane, facing -Z.</summary>
        public static Mesh Ring(float innerRadius, float outerRadius, string meshName)
        {
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            const int sides = 48;
            for (int i = 0; i < sides; i++)
            {
                float t = i * Mathf.PI * 2f / sides;
                var dir = new Vector3(Mathf.Cos(t), Mathf.Sin(t), 0f);
                points.Add(dir * innerRadius);
                points.Add(dir * outerRadius);
                normals.Add(Vector3.back);
                normals.Add(Vector3.back);
            }
            return RingMesh(points, normals, meshName);
        }

        /// <summary>Builds a closed band from pairs of inner and outer points.</summary>
        public static Mesh RingMesh(List<Vector3> pairedPoints, List<Vector3> normals, string meshName)
        {
            int sides = pairedPoints.Count / 2;
            var triangles = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                int a = i * 2, b = a + 1;
                int c = (i + 1) % sides * 2, d = c + 1;
                triangles.AddRange(new[] { a, c, d, a, d, b });
                triangles.AddRange(new[] { a, d, c, a, b, d });
            }
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(pairedPoints);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Vector3[] MirrorX(Vector3[] points)
        {
            var mirrored = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
                mirrored[i] = new Vector3(-points[i].x, points[i].y, points[i].z);
            return mirrored;
        }

        static Mesh Combine(string meshName, params Mesh[] parts)
        {
            var combine = new CombineInstance[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                combine[i].mesh = parts[i];
            var mesh = new Mesh { name = meshName };
            mesh.CombineMeshes(combine, true, false);
            mesh.RecalculateBounds();
            foreach (var part in parts)
                Object.DestroyImmediate(part);
            return mesh;
        }

        /// <summary>Sweeps a circle along a spline, with rounded ends.</summary>
        static Mesh Tube(Vector3[] path, float[] radii)
        {
            var centres = new List<Vector3>();
            var sizes = new List<float>();
            int last = path.Length - 1;
            for (int i = 0; i < last; i++)
            {
                for (int s = 0; s < SamplesPerSegment; s++)
                {
                    float t = s / (float)SamplesPerSegment;
                    centres.Add(Spline(path, i, t));
                    sizes.Add(Mathf.Lerp(radii[i], radii[i + 1], t));
                }
            }
            centres.Add(path[last]);
            sizes.Add(radii[last]);

            var rings = new List<Vector3[]>();
            var u = Vector3.Cross(centres[1] - centres[0], Vector3.right).normalized;
            if (u == Vector3.zero) u = Vector3.up;

            AddEnd(rings, centres[0], (centres[0] - centres[1]).normalized, sizes[0], ref u, true);
            for (int i = 0; i < centres.Count; i++)
            {
                var tangent = (centres[Mathf.Min(i + 1, centres.Count - 1)] - centres[Mathf.Max(i - 1, 0)]).normalized;
                u = Vector3.ProjectOnPlane(u, tangent).normalized;
                rings.Add(Circle(centres[i], tangent, u, sizes[i]));
            }
            int end = centres.Count - 1;
            AddEnd(rings, centres[end], (centres[end] - centres[end - 1]).normalized, sizes[end], ref u, false);
            return Loft(rings, "Tube");
        }

        static void AddEnd(List<Vector3[]> rings, Vector3 centre, Vector3 outward, float radius, ref Vector3 u, bool start)
        {
            const int steps = 4;
            for (int k = 1; k <= steps; k++)
            {
                int step = start ? steps + 1 - k : k;
                float angle = step * Mathf.PI * 0.5f / (steps + 1);
                var tangent = start ? -outward : outward;
                rings.Add(Circle(centre + outward * (Mathf.Sin(angle) * radius), tangent, u, Mathf.Cos(angle) * radius));
            }
        }

        static Vector3[] Circle(Vector3 centre, Vector3 tangent, Vector3 u, float radius)
        {
            var v = Vector3.Cross(u, tangent);
            var ring = new Vector3[TubeSides];
            for (int i = 0; i < TubeSides; i++)
            {
                float t = i * Mathf.PI * 2f / TubeSides;
                ring[i] = centre + (u * Mathf.Cos(t) + v * Mathf.Sin(t)) * radius;
            }
            return ring;
        }

        /// <summary>Joins rings of equal size into a closed surface, outward-facing.</summary>
        static Mesh Loft(List<Vector3[]> rings, string meshName)
        {
            int sides = rings[0].Length;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var ring in rings)
                vertices.AddRange(ring);

            for (int j = 0; j < rings.Count - 1; j++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    int a = j * sides + i, b = j * sides + next;
                    int c = (j + 1) * sides + i, d = (j + 1) * sides + next;
                    triangles.AddRange(new[] { a, c, d, a, d, b });
                }
            }

            int bottom = vertices.Count;
            vertices.Add(Average(rings[0]));
            int top = vertices.Count;
            vertices.Add(Average(rings[rings.Count - 1]));
            int topStart = (rings.Count - 1) * sides;
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                triangles.AddRange(new[] { bottom, i, next });
                triangles.AddRange(new[] { top, topStart + next, topStart + i });
            }

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Vector3 Average(Vector3[] points)
        {
            var sum = Vector3.zero;
            foreach (var p in points) sum += p;
            return sum / points.Length;
        }

        static Vector4 Spline(Vector4[] keys, int i, float t)
        {
            return CatmullRom(keys[Mathf.Max(i - 1, 0)], keys[i], keys[i + 1], keys[Mathf.Min(i + 2, keys.Length - 1)], t);
        }

        static Vector3 Spline(Vector3[] keys, int i, float t)
        {
            return CatmullRom(keys[Mathf.Max(i - 1, 0)], keys[i], keys[i + 1], keys[Mathf.Min(i + 2, keys.Length - 1)], t);
        }

        static Vector4 CatmullRom(Vector4 p0, Vector4 p1, Vector4 p2, Vector4 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }
    }
}
