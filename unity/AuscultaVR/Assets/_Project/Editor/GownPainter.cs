using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Repaints the avatar's shirt as a hospital gown and its shorts as scrub trousers. The avatar
    /// has one surface with clothes painted on, so the gown is painted too: every texel is mapped
    /// to its 3D position on the seated body, and the openings at the listening points get skin
    /// texture borrowed from the avatar's own thigh, so the listening points sit on skin.
    /// Writes new textures; the Rocketbox originals are untouched.
    /// </summary>
    static class GownPainter
    {
        const string OutputFolder = "Assets/_Project/Art/Patient/";
        public const string ColorPath = OutputFolder + "Gown_body_color.png";
        public const string NormalPath = OutputFolder + "Gown_body_normal.png";

        static readonly Color GownColor = new Color(0.62f, 0.73f, 0.78f);
        static readonly Color GownTrim = new Color(0.42f, 0.53f, 0.60f);
        static readonly Color TrousersColor = new Color(0.20f, 0.28f, 0.37f);
        const float TrimWidth = 0.011f;
        const float EdgeShadowWidth = 0.022f;

        /// <summary>An opening in the gown on one side of the body.</summary>
        public struct Opening
        {
            public enum Facing { Front, Back, Left, Right }
            public Facing Side;
            /// <summary>Front only: a V neckline with its point at Centre.y, widening by Slope per metre up.</summary>
            public float Slope;
            public Vector2 Centre; // x,y for front and back; z,y for the sides
            public Vector2 HalfSize;
        }

        public static void Paint(Mesh mesh, IList<Opening> openings, float centreZ, string colorSource, string normalSource)
        {
            var color = Load(colorSource);
            var normal = Load(normalSource);
            int size = color.width;
            var positions = MapTexelsToBody(mesh, size, out var mapped);

            var colors = color.GetPixels();
            var normals = normal.GetPixels();
            var output = (Color[])colors.Clone();
            var outputNormals = (Color[])normals.Clone();
            var flat = new Color(0.5f, 0.5f, 1f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    if (IsShorts(u, v))
                    {
                        float light = Luminance(colors[i]) / 0.56f;
                        output[i] = TrousersColor * Mathf.Lerp(1f, light, 0.6f);
                        continue;
                    }
                    bool torso = IsTorso(u, v);
                    if (!torso && !IsSleeve(u, v)) continue;

                    var gown = GownAt(mapped[i] ? positions[i] : new Vector3(u, v, 0f));
                    bool collar = IsCollar(u, v);
                    float edge = torso && !collar && mapped[i] ? NearestEdge(positions[i], openings, centreZ) : float.MaxValue;
                    if (edge < 0f)
                    {
                        var skin = SkinAt(colors, size, positions[i]) * ChestShading(positions[i], centreZ);
                        skin.a = 1f;
                        output[i] = skin * Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(-edge / EdgeShadowWidth));
                        outputNormals[i] = flat;
                    }
                    else
                    {
                        output[i] = edge < TrimWidth ? GownTrim : gown;
                    }
                    output[i].a = 1f;
                }
            }

            Directory.CreateDirectory(OutputFolder);
            Save(output, size, ColorPath, false);
            Save(outputNormals, size, NormalPath, true);
            Object.DestroyImmediate(color);
            Object.DestroyImmediate(normal);
        }

        // Regions of the avatar's UV layout, seen in the texture.
        // The collar stays gown-coloured as a neck band; it sits around the neck hole in the UV layout.
        static bool IsCollar(float u, float v) => new Vector2((u - 0.5f) * 1.2f, v - 0.525f).magnitude < 0.082f;

        internal static bool IsTorso(float u, float v) => u > 0.32f && u < 0.68f && v > 0.13f;
        static bool IsSleeve(float u, float v) => (u < 0.32f || u > 0.68f) && v > 0.38f && v < 0.57f;
        static bool IsShorts(float u, float v) => (u < 0.29f || u > 0.71f) && v > 0.75f;

        static float Luminance(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;

        /// <summary>A small woven print, like hospital gown fabric.</summary>
        static Color GownAt(Vector3 p)
        {
            const float spacing = 0.032f;
            float a = Mathf.Repeat((p.x + p.y) / spacing, 1f) - 0.5f;
            float b = Mathf.Repeat((p.x - p.y) / spacing, 1f) - 0.5f;
            float dot = Mathf.Clamp01(1f - Mathf.Sqrt(a * a + b * b) * 7f);
            float weave = 1f + 0.02f * Mathf.Sin(p.y * 900f) + 0.02f * Mathf.Sin((p.x + p.z) * 900f);
            return Color.Lerp(GownColor * weave, new Color(0.84f, 0.89f, 0.91f), dot * 0.5f);
        }

        /// <summary>Real skin from the avatar's thigh, mirrored so the tiling has no seams.</summary>
        static Color SkinAt(Color[] source, int size, Vector3 p)
        {
            float u = 0.04f + 0.17f * Mathf.PingPong(p.x * 3.3f + p.z * 3.3f + 5f, 1f);
            float v = 0.60f + 0.13f * Mathf.PingPong(p.y * 3.3f + 5f, 1f);
            // Averaged, so the borrowed thigh's hair and pores do not read as stripes on the chest.
            var c = Color.clear;
            const int reach = 5;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    c += source[(Mathf.RoundToInt(v * (size - 1)) + dy * reach) * size + Mathf.RoundToInt(u * (size - 1)) + dx * reach];
            c /= 9f;
            c = new Color(c.r * 1.04f, c.g * 1.06f, c.b * 1.08f, 1f);
            return c;
        }

        /// <summary>Soft light and dark so bare skin has form: sternum groove and under-chest shadow.</summary>
        static float ChestShading(Vector3 p, float centreZ)
        {
            if (p.z < centreZ) return 1f - 0.05f * Mathf.Exp(-p.x * p.x / 0.0006f);
            float sternum = 0.07f * Mathf.Exp(-p.x * p.x / 0.0004f);
            float chest = Mathf.Exp(-Mathf.Pow((p.y - 0.985f) / 0.03f, 2f)) * Mathf.Clamp01(Mathf.Abs(p.x) / 0.06f) * 0.08f;
            return 1f - sternum - chest;
        }

        /// <summary>Signed distance to the nearest opening edge in metres: negative is inside.</summary>
        static float NearestEdge(Vector3 p, IList<Opening> openings, float centreZ)
        {
            float best = float.MaxValue;
            foreach (var o in openings)
            {
                Vector2 point;
                switch (o.Side)
                {
                    case Opening.Facing.Front: if (p.z < centreZ) continue; point = new Vector2(p.x, p.y); break;
                    case Opening.Facing.Back: if (p.z > centreZ) continue; point = new Vector2(p.x, p.y); break;
                    case Opening.Facing.Left: if (p.x > -0.06f) continue; point = new Vector2(p.z, p.y); break;
                    default: if (p.x < 0.06f) continue; point = new Vector2(p.z, p.y); break;
                }
                float distance = o.Slope > 0f
                    ? Neckline(point - o.Centre, o.Slope)
                    : RoundedBox(point - o.Centre, o.HalfSize, 0.035f);
                best = Mathf.Min(best, distance);
            }
            return best;
        }

        /// <summary>Distance to a V opening upwards from the origin, softly rounded at the point.</summary>
        static float Neckline(Vector2 p, float slope)
        {
            float slant = Mathf.Sqrt(1f + slope * slope);
            float distance = (Mathf.Abs(p.x) - p.y * slope) / slant;
            return Mathf.Max(distance, -p.y - 0.012f);
        }

        static float RoundedBox(Vector2 p, Vector2 half, float radius)
        {
            var q = new Vector2(Mathf.Abs(p.x) - half.x + radius, Mathf.Abs(p.y) - half.y + radius);
            var outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f));
            return outside.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
        }

        /// <summary>Rasterizes the body triangles in UV space, storing each texel's 3D position.</summary>
        static Vector3[] MapTexelsToBody(Mesh mesh, int size, out bool[] mapped)
        {
            var positions = new Vector3[size * size];
            mapped = new bool[size * size];
            var vertices = mesh.vertices;
            var uvs = mesh.uv;
            var triangles = mesh.GetTriangles(0);

            for (int t = 0; t < triangles.Length; t += 3)
            {
                int i0 = triangles[t], i1 = triangles[t + 1], i2 = triangles[t + 2];
                var a = uvs[i0] * size;
                var b = uvs[i1] * size;
                var c = uvs[i2] * size;
                float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Mathf.Abs(area) < 1e-6f) continue;

                int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x)) - 1, 0, size - 1);
                int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x)) + 1, 0, size - 1);
                int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y)) - 1, 0, size - 1);
                int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y)) + 1, 0, size - 1);
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        float w1 = ((p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y)) / area;
                        float w2 = ((b.x - a.x) * (p.y - a.y) - (p.x - a.x) * (b.y - a.y)) / area;
                        float w0 = 1f - w1 - w2;
                        // A small tolerance fills the seams between triangles.
                        const float slack = -0.02f;
                        if (w0 < slack || w1 < slack || w2 < slack) continue;
                        int index = y * size + x;
                        positions[index] = vertices[i0] * w0 + vertices[i1] * w1 + vertices[i2] * w2;
                        mapped[index] = true;
                    }
                }
            }
            return positions;
        }

        static Texture2D Load(string path)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            texture.LoadImage(File.ReadAllBytes(path));
            return texture;
        }

        static void Save(Color[] pixels, int size, string path, bool normalMap)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            texture.SetPixels(pixels);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normalMap;
            importer.SaveAndReimport();
        }
    }
}
