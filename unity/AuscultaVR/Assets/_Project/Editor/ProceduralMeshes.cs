using System.Collections.Generic;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Generates couch, room and stethoscope meshes: rounded boxes, turned profiles and tubes swept along splines.
    /// </summary>
    static class ProceduralMeshes
    {
        const int TubeSides = 24;
        const int SamplesPerSegment = 5;

        /// <summary>The skin-facing diaphragm: a shallow dome with one pressed ring. +Z is the skin.</summary>
        public static Mesh StethoscopeDiaphragm()
        {
            return Lathe("StethoscopeDiaphragm", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.0085f, -0.0002f), new Vector2(0.0092f, -0.0002f), new Vector2(0.0097f, -0.0007f),
                new Vector2(0.0102f, -0.0003f), new Vector2(0.0175f, -0.0007f), new Vector2(0.0205f, -0.0014f), new Vector2(0.0205f, -0.004f),
            });
        }

        /// <summary>The soft ring that holds the diaphragm to the chest-piece.</summary>
        public static Mesh StethoscopeRetainingRing()
        {
            return Lathe("StethoscopeRetainingRing", new[]
            {
                new Vector2(0.0196f, -0.0015f), new Vector2(0.0222f, -0.0012f), new Vector2(0.0234f, -0.0018f), new Vector2(0.0239f, -0.003f),
                new Vector2(0.0239f, -0.0068f), new Vector2(0.0232f, -0.0078f), new Vector2(0.0218f, -0.0084f),
            });
        }

        /// <summary>The steel head behind the ring, narrowing to a shallow bell.</summary>
        public static Mesh StethoscopeChestPiece()
        {
            return Lathe("StethoscopeChestPiece", new[]
            {
                new Vector2(0.0218f, -0.008f), new Vector2(0.0224f, -0.0098f), new Vector2(0.022f, -0.0122f), new Vector2(0.0196f, -0.0148f),
                new Vector2(0.015f, -0.0166f), new Vector2(0.0108f, -0.0178f), new Vector2(0.0092f, -0.0192f), new Vector2(0.0084f, -0.0204f),
                new Vector2(0.006f, -0.021f), new Vector2(0f, -0.021f),
            });
        }

        /// <summary>Metal stem along +Z, ending in the barb that the tubing pushes onto.</summary>
        public static Mesh StethoscopeStem()
        {
            return Lathe("StethoscopeStem", new[]
            {
                new Vector2(0.0052f, 0f), new Vector2(0.0052f, 0.0115f), new Vector2(0.0063f, 0.013f), new Vector2(0.0063f, 0.0168f),
                new Vector2(0.0052f, 0.018f), new Vector2(0.0038f, 0.0192f), new Vector2(0.0038f, 0.026f), new Vector2(0f, 0.026f),
            });
        }

        /// <summary>Two ear tubes rising from the yoke at the origin along +Y.</summary>
        public static Mesh StethoscopeEarTubes()
        {
            float[] radii = { 0.0028f, 0.0024f, 0.0022f, 0.0022f, 0.0022f };
            return Combine("StethoscopeEarTubes", Tube(EarTube(-1f), radii), Tube(EarTube(1f), radii));
        }

        /// <summary>Soft ear tips and the yoke sleeve that joins the tubing to the ear tubes.</summary>
        public static Mesh StethoscopeHeadsetRubber()
        {
            var left = EarTube(-1f);
            var right = EarTube(1f);
            var tipRadii = new[] { 0.0035f, 0.0062f, 0.0048f };
            return Combine("StethoscopeHeadsetRubber",
                Tube(new[] { new Vector3(0f, -0.034f, 0f), new Vector3(0f, -0.012f, 0f), new Vector3(0f, 0.014f, 0f) }, new[] { 0.0054f, 0.0058f, 0.0048f }),
                Tube(new[] { left[4], left[4] + new Vector3(0.006f, 0.006f, 0f), left[4] + new Vector3(0.011f, 0.012f, 0f) }, tipRadii),
                Tube(new[] { right[4], right[4] + new Vector3(-0.006f, 0.006f, 0f), right[4] + new Vector3(-0.011f, 0.012f, 0f) }, tipRadii));
        }

        static Vector3[] EarTube(float side)
        {
            return new[]
            {
                new Vector3(0f, 0.008f, 0f), new Vector3(side * 0.018f, 0.05f, 0f), new Vector3(side * 0.058f, 0.13f, 0f),
                new Vector3(side * 0.072f, 0.2f, 0f), new Vector3(side * 0.05f, 0.245f, 0f),
            };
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
            var radii = new[] { 0.034f, 0.036f, 0.0345f, 0.038f, 0.036f, 0.04f, 0.038f, 0.043f, 0.046f, 0.048f };
            var mesh = Tube(path, radii, SleeveFolds, 14);
            mesh.name = "CoatSleeve";
            return mesh;
        }

        /// <summary>
        /// Fabric bunched above the cuff: soft rings that lean round the arm, fading out by the
        /// elbow, with long shallow creases beyond. Shape only; no cloth is simulated.
        /// </summary>
        static float SleeveFolds(float metres, float angle)
        {
            float bunched = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.42f, metres));
            float ring = Mathf.Sin(metres * 2f * Mathf.PI / 0.05f + 1.3f * Mathf.Sin(angle + metres * 9f));
            float folds = Mathf.Pow(Mathf.Max(0f, ring), 2f) * 0.09f * bunched;
            float creases = 0.025f * Mathf.Sin(angle * 3f + metres * 7f) + 0.015f * Mathf.Sin(angle * 5f - metres * 13f);
            return folds + creases;
        }

        /// <summary>The turned-back cuff at the wrist.</summary>
        public static Mesh Cuff()
        {
            var mesh = Tube(new[] { Vector3.zero, new Vector3(0f, 0f, 0.022f), new Vector3(0f, 0f, 0.045f) }, new[] { 0.036f, 0.0375f, 0.039f });
            mesh.name = "CoatCuff";
            return mesh;
        }

        /// <summary>Box with rounded edges, centred on the origin.</summary>
        public static Mesh RoundedBox(Vector3 size, float radius, string meshName, int cells = 12)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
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
                            var vertex = core + normal * radius;
                            vertices.Add(vertex);
                            normals.Add(normal);
                            // Metres along the face, so a texture keeps the same scale on every part.
                            uvs.Add(new Vector2(Vector3.Dot(vertex, u), Vector3.Dot(vertex, v)));
                        }
                    }
                    for (int y = 0; y < cells; y++)
                    {
                        for (int x = 0; x < cells; x++)
                        {
                            int a = start + y * (cells + 1) + x;
                            int b = a + 1, c = a + cells + 1, d = c + 1;
                            triangles.AddRange(new[] { a, d, c, a, b, d });
                        }
                    }
                }
            }

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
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

        /// <summary>Turns a (radius, z) outline around the Z axis, listed along the axis in either direction.</summary>
        static Mesh Lathe(string meshName, Vector2[] profile)
        {
            const int sides = 48;
            var rings = new List<Vector3[]>();
            foreach (var point in profile)
            {
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float t = i * Mathf.PI * 2f / sides;
                    ring[i] = new Vector3(Mathf.Cos(t) * point.x, Mathf.Sin(t) * point.x, point.y);
                }
                rings.Add(ring);
            }
            // Loft's winding faces outward for rings stepping toward -Z; flip for the other sense.
            return Loft(rings, meshName, profile[profile.Length - 1].y > profile[0].y);
        }

        /// <summary>Sweeps a circle along a spline, with rounded ends.</summary>
        static Mesh Tube(Vector3[] path, float[] radii) => Tube(path, radii, null, SamplesPerSegment);

        /// <summary>
        /// As above; wrinkle, given metres from the start and the angle round the tube, returns a
        /// fraction to add to the radius.
        /// </summary>
        static Mesh Tube(Vector3[] path, float[] radii, System.Func<float, float, float> wrinkle, int samplesPerSegment)
        {
            var centres = new List<Vector3>();
            var sizes = new List<float>();
            int last = path.Length - 1;
            for (int i = 0; i < last; i++)
            {
                for (int s = 0; s < samplesPerSegment; s++)
                {
                    float t = s / (float)samplesPerSegment;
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
            float along = 0f;
            for (int i = 0; i < centres.Count; i++)
            {
                if (i > 0) along += Vector3.Distance(centres[i], centres[i - 1]);
                var tangent = (centres[Mathf.Min(i + 1, centres.Count - 1)] - centres[Mathf.Max(i - 1, 0)]).normalized;
                u = Vector3.ProjectOnPlane(u, tangent).normalized;
                float at = along;
                rings.Add(Circle(centres[i], tangent, u, sizes[i], wrinkle == null ? null : (System.Func<float, float>)(angle => wrinkle(at, angle))));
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

        static Vector3[] Circle(Vector3 centre, Vector3 tangent, Vector3 u, float radius, System.Func<float, float> wrinkle = null)
        {
            var v = Vector3.Cross(u, tangent);
            var ring = new Vector3[TubeSides];
            for (int i = 0; i < TubeSides; i++)
            {
                float t = i * Mathf.PI * 2f / TubeSides;
                float r = wrinkle == null ? radius : radius * (1f + wrinkle(t));
                ring[i] = centre + (u * Mathf.Cos(t) + v * Mathf.Sin(t)) * r;
            }
            return ring;
        }

        /// <summary>
        /// Joins rings of equal size into a closed surface, outward-facing. Each ring repeats its first
        /// point at the end, so U can run 0 to 1 around without a stretched strip; V runs along the
        /// length in units of the mean circumference, so a texture keeps its proportions.
        /// </summary>
        static Mesh Loft(List<Vector3[]> rings, string meshName, bool flip = false)
        {
            int sides = rings[0].Length, columns = sides + 1;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float circumference = 0f;
            foreach (var ring in rings)
                for (int i = 0; i < sides; i++)
                    circumference += Vector3.Distance(ring[i], ring[(i + 1) % sides]);
            circumference = Mathf.Max(circumference / rings.Count, 1e-4f);

            float along = 0f;
            for (int j = 0; j < rings.Count; j++)
            {
                if (j > 0) along += Vector3.Distance(Average(rings[j]), Average(rings[j - 1]));
                for (int i = 0; i <= sides; i++)
                {
                    vertices.Add(rings[j][i % sides]);
                    uvs.Add(new Vector2(i / (float)sides, along / circumference));
                }
            }

            for (int j = 0; j < rings.Count - 1; j++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int a = j * columns + i, b = a + 1;
                    int c = a + columns, d = c + 1;
                    triangles.AddRange(new[] { a, c, d, a, d, b });
                }
            }

            int bottom = vertices.Count;
            vertices.Add(Average(rings[0]));
            uvs.Add(new Vector2(0.5f, 0f));
            int top = vertices.Count;
            vertices.Add(Average(rings[rings.Count - 1]));
            uvs.Add(new Vector2(0.5f, along / circumference));
            int topStart = (rings.Count - 1) * columns;
            for (int i = 0; i < sides; i++)
            {
                triangles.AddRange(new[] { bottom, i, i + 1 });
                triangles.AddRange(new[] { top, topStart + i + 1, topStart + i });
            }

            if (flip) triangles.Reverse();
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            // The seam's duplicate points would otherwise shade as a visible line.
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            for (int j = 0; j < rings.Count; j++)
            {
                int first = j * columns, last = first + sides;
                var n = (normals[first] + normals[last]).normalized;
                normals[first] = normals[last] = n;
                var t = (Vector3)(tangents[first] + tangents[last]);
                t = Vector3.ProjectOnPlane(t, n).normalized;
                tangents[first] = tangents[last] = new Vector4(t.x, t.y, t.z, tangents[first].w);
            }
            mesh.normals = normals;
            mesh.tangents = tangents;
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
