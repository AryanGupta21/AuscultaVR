using System.Collections.Generic;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Generates couch, room and stethoscope meshes: rounded boxes and tubes swept along splines.
    /// </summary>
    static class ProceduralMeshes
    {
        const int TubeSides = 12;
        const int SamplesPerSegment = 5;

        /// <summary>Tubing that leaves the chest-piece and hangs down under its own weight.</summary>
        public static Mesh StethoscopeTube()
        {
            var path = new[]
            {
                new Vector3(0f, -0.018f, -0.012f), new Vector3(-0.012f, -0.065f, -0.03f), new Vector3(-0.01f, -0.13f, -0.075f),
                new Vector3(0.03f, -0.22f, -0.115f), new Vector3(0.05f, -0.31f, -0.13f),
            };
            float[] radii = { 0.0045f, 0.0045f, 0.0045f, 0.0045f, 0.0045f };
            var mesh = Tube(path, radii);
            mesh.name = "StethoscopeTube";
            return mesh;
        }

        /// <summary>A coat sleeve along +Z, bent at the elbow and creased, long enough to leave any view.</summary>
        public static Mesh Sleeve()
        {
            var path = new[]
            {
                Vector3.zero, new Vector3(0.002f, 0f, 0.07f), new Vector3(0.006f, 0f, 0.13f), new Vector3(0.012f, -0.002f, 0.19f),
                new Vector3(0.02f, -0.004f, 0.25f), new Vector3(0.032f, -0.008f, 0.32f), new Vector3(0.06f, -0.016f, 0.44f),
                new Vector3(0.11f, -0.03f, 0.62f), new Vector3(0.3f, -0.08f, 1.5f), new Vector3(0.7f, -0.2f, 4f),
            };
            var radii = new[] { 0.04f, 0.0425f, 0.0405f, 0.0445f, 0.042f, 0.0465f, 0.0445f, 0.05f, 0.054f, 0.056f };
            var mesh = Tube(path, radii);
            mesh.name = "CoatSleeve";
            return mesh;
        }

        /// <summary>The turned-back cuff at the wrist.</summary>
        public static Mesh Cuff()
        {
            var mesh = Tube(new[] { Vector3.zero, new Vector3(0f, 0f, 0.022f), new Vector3(0f, 0f, 0.045f) }, new[] { 0.042f, 0.044f, 0.046f });
            mesh.name = "CoatCuff";
            return mesh;
        }

        /// <summary>The two metal ear tubes and tips, joined to the end of the tubing.</summary>
        public static Mesh StethoscopeEarTubes()
        {
            var left = new[] { new Vector3(0.05f, -0.31f, -0.13f), new Vector3(0.02f, -0.37f, -0.13f), new Vector3(-0.01f, -0.44f, -0.13f), new Vector3(0.01f, -0.47f, -0.13f) };
            var right = new[] { new Vector3(0.05f, -0.31f, -0.13f), new Vector3(0.08f, -0.37f, -0.13f), new Vector3(0.11f, -0.44f, -0.13f), new Vector3(0.09f, -0.47f, -0.13f) };
            float[] radii = { 0.0035f, 0.0025f, 0.0025f, 0.005f };
            return Combine("StethoscopeEarTubes", Tube(left, radii), Tube(right, radii));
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
