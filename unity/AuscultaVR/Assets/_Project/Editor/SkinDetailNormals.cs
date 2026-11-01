using System.IO;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>Normal maps estimated from a colour texture, for a body that ships without any.</summary>
    static class SkinDetailNormals
    {
        const string Folder = "Assets/_Project/Art/Patient";
        const float DetailStrength = 0.65f;

        /// <summary>
        /// The model has no skin normal maps, so fine surface detail is estimated from the colour
        /// texture's high frequencies. This is a shading aid, not measured skin relief.
        /// </summary>
        public static Texture2D For(string textures, string colorTexture)
        {
            string output = $"{Folder}/{Path.GetFileNameWithoutExtension(colorTexture)}_detail_normal.png";
            if (!File.Exists(output))
            {
                TrainerContentBuilder.EnsureFolder(Folder);
                const int size = 2048;
                var fine = Read(textures + colorTexture, size);
                var coarse = Read(textures + colorTexture, 128);
                var heights = new float[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float detail = fine.GetPixel(x, y).grayscale - coarse.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size).grayscale;
                        heights[y * size + x] = Mathf.Clamp(detail, -0.06f, 0.06f);
                    }

                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float dx = heights[y * size + Mathf.Min(x + 1, size - 1)] - heights[y * size + Mathf.Max(x - 1, 0)];
                        float dy = heights[Mathf.Min(y + 1, size - 1) * size + x] - heights[Mathf.Max(y - 1, 0) * size + x];
                        var n = new Vector3(-dx * DetailStrength * 4f, -dy * DetailStrength * 4f, 1f).normalized * 0.5f + Vector3.one * 0.5f;
                        pixels[y * size + x] = new Color(n.x, n.y, n.z, 1f);
                    }
                var normal = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                normal.SetPixels32(pixels);
                File.WriteAllBytes(output, normal.EncodeToPNG());
                Object.DestroyImmediate(normal);
                Object.DestroyImmediate(fine);
                Object.DestroyImmediate(coarse);
                AssetDatabase.ImportAsset(output);
            }
            return TrainerContentBuilder.Texture(output, true);
        }

        static Texture2D Read(string texturePath, int size)
        {
            var source = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            var target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, target);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var result = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            result.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            result.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            return result;
        }
    }
}
