using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Tileable surface relief generated in code: vinyl grain for the couch, a twill weave for the
    /// coat, a plain weave for the gown, crinkled couch paper and brushed steel. Each is a normal map
    /// written once to Art/Generated and committed, so no third-party texture is needed.
    /// </summary>
    static class SurfaceTextures
    {
        const string Folder = "Assets/_Project/Art/Generated";
        const int Size = 512;

        public static Texture2D Vinyl() => Normal("VinylGrain", 2.2f, (x, y) =>
            0.75f * Cells(x, y, 40, 11) + 0.25f * Fbm(x, y, 16, 3, 5));

        public static Texture2D Twill() => Normal("CoatTwill", 1.6f, (x, y) =>
        {
            float diagonal = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (x + y) * 48f);
            return 0.8f * diagonal + 0.2f * Fbm(x, y, 32, 2, 7);
        });

        public static Texture2D PlainWeave() => Normal("GownWeave", 1.2f, (x, y) =>
        {
            float warp = Mathf.Sin(2f * Mathf.PI * x * 64f), weft = Mathf.Sin(2f * Mathf.PI * y * 64f);
            return 0.5f + 0.25f * warp * Mathf.Sign(weft) + 0.25f * Fbm(x, y, 64, 2, 9);
        });

        public static Texture2D Paper() => Normal("PaperCrinkle", 1.4f, (x, y) =>
            0.7f * Ridged(x, y, 6, 3, 13) + 0.3f * Fbm(x, y, 64, 2, 17));

        public static Texture2D Brushed() => Normal("BrushedSteel", 0.8f, (x, y) =>
            Noise(x * 6f, y * 192f, 6, 192, 19) * 0.6f + Noise(x * 12f, y * 384f, 12, 384, 23) * 0.4f);

        /// <summary>Writes the normal map on first use; delete the file to regenerate it.</summary>
        static Texture2D Normal(string textureName, float strength, Func<float, float, float> height)
        {
            string path = $"{Folder}/{textureName}_normal.png";
            if (!File.Exists(path))
            {
                TrainerContentBuilder.EnsureFolder(Folder);
                var heights = new float[Size * Size];
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                        heights[y * Size + x] = height(x / (float)Size, y / (float)Size);

                var pixels = new Color32[Size * Size];
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        // Wrapped differences, so the map tiles without a seam.
                        float dx = heights[y * Size + (x + 1) % Size] - heights[y * Size + (x + Size - 1) % Size];
                        float dy = heights[(y + 1) % Size * Size + x] - heights[(y + Size - 1) % Size * Size + x];
                        var n = new Vector3(-dx * strength, -dy * strength, 1f).normalized * 0.5f + Vector3.one * 0.5f;
                        pixels[y * Size + x] = new Color(n.x, n.y, n.z, 1f);
                    }
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
                texture.SetPixels32(pixels);
                File.WriteAllBytes(path, texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
            }
            return TrainerContentBuilder.Texture(path, true, Size);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        /// <summary>Value noise that repeats every periodX by periodY lattice cells.</summary>
        static float Noise(float x, float y, int periodX, int periodY, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int Wx(int v) => ((v % periodX) + periodX) % periodX;
            int Wy(int v) => ((v % periodY) + periodY) % periodY;
            float a = Hash(Wx(x0), Wy(y0), seed), b = Hash(Wx(x0 + 1), Wy(y0), seed);
            float c = Hash(Wx(x0), Wy(y0 + 1), seed), d = Hash(Wx(x0 + 1), Wy(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm(float x, float y, int period, int octaves, int seed)
        {
            float sum = 0f, weight = 0.5f, total = 0f;
            for (int o = 0; o < octaves; o++, period *= 2, weight *= 0.5f)
            {
                sum += weight * Noise(x * period, y * period, period, period, seed + o);
                total += weight;
            }
            return sum / total;
        }

        static float Ridged(float x, float y, int period, int octaves, int seed)
        {
            float sum = 0f, weight = 0.5f, total = 0f;
            for (int o = 0; o < octaves; o++, period *= 2, weight *= 0.5f)
            {
                sum += weight * (1f - Mathf.Abs(2f * Noise(x * period, y * period, period, period, seed + o) - 1f));
                total += weight;
            }
            return sum / total;
        }

        /// <summary>Rounded pebbles: distance to the nearest scattered point, one point per cell.</summary>
        static float Cells(float x, float y, int period, int seed)
        {
            float px = x * period, py = y * period;
            int cx = Mathf.FloorToInt(px), cy = Mathf.FloorToInt(py);
            float nearest = 9f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int gx = cx + i, gy = cy + j;
                    int wx = ((gx % period) + period) % period, wy = ((gy % period) + period) % period;
                    float fx = gx + Hash(wx, wy, seed), fy = gy + Hash(wx, wy, seed + 1);
                    nearest = Mathf.Min(nearest, (fx - px) * (fx - px) + (fy - py) * (fy - py));
                }
            return 1f - Mathf.Clamp01(Mathf.Sqrt(nearest));
        }
    }
}
