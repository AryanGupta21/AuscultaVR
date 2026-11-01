using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Builds a scene for reviewing a patient candidate under the clinical room's lights, apart from
    /// the Trainer. It changes no production prefab or scene, and is not in the build settings.
    /// </summary>
    static class PatientEvaluationBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/Evaluation/PatientEvaluation.unity";
        const string Folder = "Assets/_Project/Art/Evaluation";
        const string Textures = "Assets/_Project/Art/ThirdParty/Sketchfab/Textures/";
        const string VolumePath = "Assets/_Project/ScriptableObjects/ClinicalVolume.asset";
        const float SkinSmoothness = 0.34f;
        const float DetailStrength = 0.65f;

        [MenuItem("AuscultaVR/Build Patient Evaluation Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) return;
            TrainerContentBuilder.EnsureFolder(Path.GetDirectoryName(ScenePath).Replace('\\', '/'));
            TrainerContentBuilder.EnsureFolder(Folder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var materials = TrainerContentBuilder.CreateMaterials();
            var surfaces = new Dictionary<string, Material>(materials.PatientSurfaces)
            {
                ["Std_Skin_Body"] = Skin(materials.PatientSurfaces["Std_Skin_Body"], "Std_Skin_Body_color.png"),
                ["Std_Skin_Head"] = Skin(materials.PatientSurfaces["Std_Skin_Head"], "Std_Skin_Head_color.png"),
                ["Std_Skin_Arm"] = Skin(materials.PatientSurfaces["Std_Skin_Arm"], "Std_Skin_Arm_color.png"),
                ["Std_Skin_Leg"] = Skin(materials.PatientSurfaces["Std_Skin_Leg"], "Std_Skin_Leg_color.png"),
            };

            var content = new GameObject("EvaluationRoom");
            PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/ExamCouch.prefab"), content.transform);
            ClinicalRoomBuilder.Build(content.transform, materials);
            ClinicalRoomBuilder.Lights(content.transform);
            ClinicalRoomBuilder.Volume(content.transform, VolumePath);

            var mesh = PatientBuilder.BakeRelaxedBody(surfaces, out var slots);
            var body = new GameObject("CandidatePatient");
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            body.AddComponent<MeshRenderer>().sharedMaterials = slots;

            var view = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = view.AddComponent<Camera>();
            camera.fieldOfView = 41f;
            camera.nearClipPlane = 0.05f;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.renderShadows = true;
            view.transform.SetPositionAndRotation(new Vector3(-0.55f, 1.2f, 1.5f), Quaternion.Euler(9f, 160f, 0f));

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
        }

        /// <summary>A copy of the production skin, so the evaluation cannot alter what the Trainer uses.</summary>
        static Material Skin(Material source, string colorTexture)
        {
            string path = $"{Folder}/Evaluation_{source.name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(source);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.CopyPropertiesFromMaterial(source);
            }
            material.SetTexture("_BumpMap", DetailNormals(colorTexture));
            material.SetFloat("_BumpScale", 1f);
            material.SetFloat("_Smoothness", SkinSmoothness);
            material.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// The model has no skin normal maps, so fine surface detail is estimated from the colour
        /// texture's high frequencies. This is a shading aid, not measured skin relief.
        /// </summary>
        static Texture2D DetailNormals(string colorTexture)
        {
            string output = $"{Folder}/{Path.GetFileNameWithoutExtension(colorTexture)}_detail_normal.png";
            if (!File.Exists(output))
            {
                const int size = 2048;
                var fine = Read(colorTexture, size);
                var coarse = Read(colorTexture, 128);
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

        static Texture2D Read(string colorTexture, int size)
        {
            var source = AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + colorTexture);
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
