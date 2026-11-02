using System.Collections.Generic;
using System.IO;
using System.Linq;
using AuscultaVR.Audio;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Builds the free-listening panels around the patient. The lung picture is rendered from the
    /// patient's own lobe meshes, one image per structure, so the selected region can be tinted.
    /// </summary>
    static class DashboardBuilder
    {
        const string Folder = "Assets/_Project/Art/UI";
        const int LungImageSize = 320;
        const int IconSize = 64;
        const int TemporaryLayer = 31;
        const float Width = 286f, Margin = 14f, Gap = 6f;
        const float CommonHeight = 122f, SoundHeight = 98f, LungHeight = 162f;

        static readonly Color LobeColor = new Color(0.74f, 0.43f, 0.47f);
        static readonly Color AirwayColor = new Color(0.78f, 0.74f, 0.70f);
        static readonly Color Muted = new Color(0.68f, 0.75f, 0.80f);

        static readonly Vector2[][] Cube =
        {
            new[] { V(.5f, .9f), V(.86f, .7f), V(.86f, .3f), V(.5f, .1f), V(.14f, .3f), V(.14f, .7f), V(.5f, .9f) },
            new[] { V(.14f, .7f), V(.5f, .5f), V(.86f, .7f) },
            new[] { V(.5f, .5f), V(.5f, .1f) },
        };

        static readonly Vector2[][] Wave =
        {
            new[] { V(.08f, .5f), V(.22f, .5f), V(.3f, .78f), V(.42f, .18f), V(.54f, .9f), V(.66f, .28f), V(.74f, .62f), V(.8f, .5f), V(.92f, .5f) },
        };

        static readonly Vector2[][] Target =
        {
            Enumerable.Range(0, 33).Select(i => V(.5f + .38f * Mathf.Cos(i / 32f * Mathf.PI * 2f), .5f + .38f * Mathf.Sin(i / 32f * Mathf.PI * 2f))).ToArray(),
            new[] { V(.5f, .96f), V(.5f, .72f) }, new[] { V(.5f, .28f), V(.5f, .04f) },
            new[] { V(.04f, .5f), V(.28f, .5f) }, new[] { V(.72f, .5f), V(.96f, .5f) },
            new[] { V(.47f, .5f), V(.53f, .5f) },
        };

        static readonly Vector2[][] Bars =
        {
            new[] { V(.2f, .12f), V(.2f, .45f) }, new[] { V(.5f, .12f), V(.5f, .68f) },
            new[] { V(.8f, .12f), V(.8f, .9f) }, new[] { V(.06f, .06f), V(.94f, .06f) },
        };

        static readonly (string Title, string Text, Color Accent, Vector2[][] Lines)[] Features =
        {
            ("Interactive 3D Patient", "Examine from every side", new Color(0.30f, 0.60f, 0.90f), Cube),
            ("Real Lung Sounds", "Recorded clinical audio", new Color(0.50f, 0.50f, 0.88f), Wave),
            ("Learn by Location", "Seven listening points", new Color(0.26f, 0.72f, 0.56f), Target),
            ("Track and Compare", "Scored practice rounds", new Color(0.86f, 0.62f, 0.26f), Bars),
        };

        public static void Build(Transform hud, Transform view, TrainerController trainer, ZoneAudioPlayer player, AnatomyMappingSO mapping,
            GameObject patient, RawImage wave)
        {
            TrainerContentBuilder.EnsureFolder(Folder);
            var common = Card("CommonSoundsPanel", hud, Margin, CommonHeight);
            var sound = Card("CurrentSoundPanel", hud, Margin + CommonHeight + Gap, SoundHeight);
            var lung = Card("LungAnatomyPanel", hud, Margin + CommonHeight + SoundHeight + Gap * 2f, LungHeight);

            var layers = BuildLung(lung, patient, out var region);

            Label(sound, "Title", "Current Sound", 8f, 10f, 180f, 18f, 13, FontStyle.Bold, Color.white);
            var state = Label(sound, "State", "Ready", 180f, 10f, 94f, 18f, 11, FontStyle.Normal, Muted);
            state.alignment = TextAnchor.MiddleRight;
            var location = Label(sound, "Location", "", 12f, 30f, 262f, 16f, 11, FontStyle.Normal, Muted);
            var waveRect = wave.rectTransform;
            waveRect.SetParent(sound, false);
            Place(waveRect, 12f, 48f, 210f, 40f);
            var time = Label(sound, "Elapsed", "", 224f, 58f, 52f, 18f, 10, FontStyle.Normal, Muted);
            time.alignment = TextAnchor.MiddleRight;

            Label(common, "Title", "Common Lung Sounds", 8f, 8f, 262f, 18f, 13, FontStyle.Bold, Color.white);
            var demos = new[] { "Normal", "Crackles", "Wheezes", "Rhonchi" }.Select((name, i) => Demonstration(common, name, i)).ToArray();

            var bar = FeatureBar(view);
            var dashboard = hud.gameObject.AddComponent<MedicalDashboard>();
            dashboard.Configure(trainer, player, mapping, new[] { lung.gameObject, sound.gameObject, common.gameObject, bar },
                lung, layers, region, location, state, time, demos);
        }

        /// <summary>No licensed demonstration clips are installed, and study clips must not be used here.</summary>
        static Button Demonstration(RectTransform parent, string name, int row)
        {
            var button = TrainerContentBuilder.PanelButton("Demo_" + name, parent, name + "  ·  clip not installed");
            button.interactable = false;
            Place((RectTransform)button.transform, 12f, 28f + row * 22f, 262f, 20f);
            var text = button.GetComponentInChildren<Text>();
            text.fontSize = 11;
            text.color = Muted;
            return button;
        }

        static GameObject FeatureBar(Transform view)
        {
            var bar = new GameObject("FeatureBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bar.transform.SetParent(view, false);
            var rect = bar.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.offsetMin = new Vector2(Margin, Margin);
            rect.offsetMax = new Vector2(-Margin, Margin + 52f);
            var layout = bar.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = Gap;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;

            foreach (var feature in Features)
            {
                var card = new GameObject(feature.Title, typeof(RectTransform), typeof(Image));
                card.transform.SetParent(bar.transform, false);
                Style(card.GetComponent<Image>());
                var cardRect = card.GetComponent<RectTransform>();
                var icon = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
                icon.transform.SetParent(card.transform, false);
                var image = icon.GetComponent<RawImage>();
                image.texture = Icon(feature.Title, feature.Lines);
                image.color = feature.Accent;
                image.raycastTarget = false;
                Place(image.rectTransform, 10f, 10f, 32f, 32f);
                Label(cardRect, "Title", feature.Title, 48f, 9f, 170f, 17f, 12, FontStyle.Bold, Color.white);
                Label(cardRect, "Text", feature.Text, 48f, 26f, 170f, 16f, 10, FontStyle.Normal, Muted);
            }
            return bar;
        }

        static MedicalDashboard.LungLayer[] BuildLung(RectTransform parent, GameObject patient, out Text region)
        {
            Label(parent, "Title", "Lung Anatomy", 8f, 8f, 262f, 18f, 13, FontStyle.Bold, Color.white);
            var textures = RenderLungs(patient);
            var layers = new List<MedicalDashboard.LungLayer>();
            foreach (var pair in textures)
            {
                var go = new GameObject(pair.Key, typeof(RectTransform), typeof(RawImage));
                go.transform.SetParent(parent, false);
                var image = go.GetComponent<RawImage>();
                image.texture = pair.Value;
                image.raycastTarget = false;
                Place(image.rectTransform, 83f, 24f, 120f, 120f);
                var color = pair.Key.StartsWith("left") || pair.Key.StartsWith("right") ? LobeColor : AirwayColor;
                image.color = color;
                layers.Add(new MedicalDashboard.LungLayer { id = pair.Key, image = image, color = color });
            }

            // The patient's right is on the viewer's left, as on any front-on anatomy picture.
            foreach (var (text, x, y, right) in new[]
            {
                ("Right upper", 12f, 40f, false), ("Right middle", 12f, 78f, false), ("Right lower", 12f, 116f, false),
                ("Left upper", 204f, 52f, true), ("Left lower", 204f, 104f, true),
            })
            {
                var label = Label(parent, text, text, x, y, 70f, 14f, 10, FontStyle.Normal, Muted);
                label.alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            }
            region = Label(parent, "Region", "", 8f, 144f, 270f, 14f, 10, FontStyle.Normal, new Color(0.45f, 0.84f, 0.92f));
            region.alignment = TextAnchor.MiddleCenter;
            return layers.ToArray();
        }

        /// <summary>Renders each structure alone, front on, on a transparent background.</summary>
        static Dictionary<string, Texture2D> RenderLungs(GameObject patient)
        {
            var structures = PatientBuilder.Structures(patient).SelectMany(s => s.renderers.Select(r => (s.id, r))).ToList();
            var bounds = structures[0].r.bounds;
            foreach (var part in structures) bounds.Encapsulate(part.r.bounds);

            var white = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = Color.white };
            var cameraObject = new GameObject("LungRenderCamera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * 1.04f;
            camera.aspect = 1f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << TemporaryLayer;
            camera.allowHDR = camera.allowMSAA = false;
            camera.transform.SetPositionAndRotation(bounds.center + Vector3.forward * 2f, Quaternion.Euler(0f, 180f, 0f));
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 5f;

            var target = new RenderTexture(LungImageSize, LungImageSize, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            var result = new Dictionary<string, Texture2D>();
            foreach (var (id, renderer) in structures)
            {
                int layer = renderer.gameObject.layer;
                var material = renderer.sharedMaterial;
                bool enabled = renderer.enabled;
                renderer.gameObject.layer = TemporaryLayer;
                renderer.sharedMaterial = white;
                renderer.enabled = true;
                camera.Render();
                renderer.enabled = enabled;
                renderer.sharedMaterial = material;
                renderer.gameObject.layer = layer;

                RenderTexture.active = target;
                var image = new Texture2D(LungImageSize, LungImageSize, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, LungImageSize, LungImageSize), 0, 0);
                image.Apply();
                RenderTexture.active = null;
                result[id] = Save($"Lung_{id}.png", image);
            }
            camera.targetTexture = null;
            Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(white);
            return result;
        }

        static Texture2D Icon(string title, Vector2[][] lines)
        {
            var pixels = new Color32[IconSize * IconSize];
            for (int y = 0; y < IconSize; y++)
                for (int x = 0; x < IconSize; x++)
                {
                    var p = new Vector2((x + 0.5f) / IconSize, (y + 0.5f) / IconSize);
                    float nearest = 1f;
                    foreach (var line in lines)
                        for (int i = 0; i + 1 < line.Length; i++)
                            nearest = Mathf.Min(nearest, Distance(p, line[i], line[i + 1]));
                    float alpha = Mathf.Clamp01((0.045f - nearest) * IconSize / 1.5f);
                    pixels[y * IconSize + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            var image = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false);
            image.SetPixels32(pixels);
            image.Apply();
            return Save("Icon_" + title.Replace(" ", "") + ".png", image);
        }

        static float Distance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            return Vector2.Distance(p, a + ab * t);
        }

        static Texture2D Save(string fileName, Texture2D image)
        {
            string path = $"{Folder}/{fileName}";
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.mipmapEnabled || !importer.alphaIsTransparency)
            {
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static RectTransform Card(string cardName, Transform parent, float bottom, float height)
        {
            var go = new GameObject(cardName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-Margin, bottom);
            rect.sizeDelta = new Vector2(Width, height);
            Style(go.GetComponent<Image>());
            return rect;
        }

        static void Style(Image image)
        {
            image.sprite = TrainerContentBuilder.RoundedSprite();
            image.type = Image.Type.Sliced;
            image.color = new Color(TrainerContentBuilder.UiPanel.r, TrainerContentBuilder.UiPanel.g, TrainerContentBuilder.UiPanel.b, 0.98f);
            image.raycastTarget = false;
        }

        /// <summary>Places a child by its top-left corner, in the units of a 1280x720 layout.</summary>
        static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        static Text Label(RectTransform parent, string labelName, string content, float x, float y, float width, float height, int size, FontStyle style, Color color)
        {
            var text = TrainerContentBuilder.PanelText(labelName, parent, size, style, 0f);
            text.text = content;
            text.color = color;
            text.alignment = TextAnchor.MiddleLeft;
            Place(text.rectTransform, x, y, width, height);
            return text;
        }

        static Vector2 V(float x, float y) => new Vector2(x, y);
    }
}
