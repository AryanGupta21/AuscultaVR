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
        const string SlimScenePath = "Assets/_Project/Scenes/Evaluation/SlimPatientEvaluation.unity";
        const string Folder = "Assets/_Project/Art/Evaluation";
        const string CandidateATextures = "Assets/_Project/Art/ThirdParty/Sketchfab/Textures/";
        const string SlimTextures = "Assets/_Project/Art/ThirdParty/MakeHuman/Textures/";
        const string SlimBody = "Assets/_Project/Art/ThirdParty/MakeHuman/PatientBody.glb";
        const string VolumePath = "Assets/_Project/ScriptableObjects/ClinicalVolume.asset";
        const float SkinSmoothness = 0.34f;
        const float DetailStrength = 0.65f;

        [MenuItem("AuscultaVR/Build Patient Evaluation Scene")]
        public static void Build()
        {
            BuildScene(ScenePath, materials => new Dictionary<string, Material>(materials.PatientSurfaces)
            {
                ["Std_Skin_Body"] = Skin(materials.PatientSurfaces["Std_Skin_Body"], CandidateATextures, "Std_Skin_Body_color.png"),
                ["Std_Skin_Head"] = Skin(materials.PatientSurfaces["Std_Skin_Head"], CandidateATextures, "Std_Skin_Head_color.png"),
                ["Std_Skin_Arm"] = Skin(materials.PatientSurfaces["Std_Skin_Arm"], CandidateATextures, "Std_Skin_Arm_color.png"),
                ["Std_Skin_Leg"] = Skin(materials.PatientSurfaces["Std_Skin_Leg"], CandidateATextures, "Std_Skin_Leg_color.png"),
            }, "PatientBodyEvaluation", null);
        }

        [MenuItem("AuscultaVR/Build Slim Patient Evaluation Scene")]
        public static void BuildSlim()
        {
            var body = new PatientBuilder.BodySource { Path = SlimBody, LogicalName = SlimBoneName };
            BuildScene(SlimScenePath, SlimSurfaces, "SlimPatientBodyEvaluation", body);
        }

        static Dictionary<string, Material> SlimSurfaces(Materials materials)
        {
            var source = materials.PatientSurfaces["Std_Skin_Body"];
            var skin = Skin(source, SlimTextures, "middleage_lightskinned_male_diffuse2.png", "SlimSkin");
            skin.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(SlimTextures + "middleage_lightskinned_male_diffuse2.png"));
            var trousers = SlimLit("SlimTrousers", "male_casualsuit04_diffuse.png", 0.2f);
            return new Dictionary<string, Material>
            {
                ["Human.body"] = skin, ["Human.nipple"] = skin, ["Human.lips"] = skin, ["Human.fingernails"] = skin,
                ["Human.toenails"] = skin, ["Human.ears"] = skin, ["Human.genitals"] = skin,
                ["Human.high-poly"] = TrainerContentBuilder.CutoutMaterial("SlimEyes", SlimTextures + "brown_eye.png"),
                ["Human.teeth_base"] = SlimLit("SlimTeeth", "teeth.png", 0.5f),
                ["Human.tongue01"] = SlimLit("SlimTongue", "tongue01_diffuse.png", 0.4f),
                ["Human.male_casualsuit04"] = trousers,
                ["Human.short04"] = TrainerContentBuilder.CutoutMaterial("SlimHair", SlimTextures + "short04_diffuse.png"),
                ["Human.eyebrow001"] = TrainerContentBuilder.CutoutMaterial("SlimBrows", SlimTextures + "eyebrow001.png"),
                ["Human.eyelashes01"] = TrainerContentBuilder.CutoutMaterial("SlimLashes", SlimTextures + "eyelashes01.png"),
            };
        }

        static Material SlimLit(string materialName, string texture, float smoothness)
        {
            var material = TrainerContentBuilder.LitMaterial(materialName, Color.white, smoothness);
            material.SetTexture("_BaseMap", TrainerContentBuilder.Texture(SlimTextures + texture));
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Maps the MakeHuman game-engine rig onto the names the pose code uses.</summary>
        static string SlimBoneName(string bone)
        {
            switch (bone)
            {
                case "pelvis": return "Hip";
                case "spine_01": return "Waist";
                case "spine_03": return "Spine02";
                case "neck_01": return "NeckTwist01";
                case "head": return "Head";
            }
            var finger = System.Text.RegularExpressions.Regex.Match(bone, "^(index|middle|ring|pinky)_0([123])_([lr])$");
            if (finger.Success)
            {
                string name = finger.Groups[1].Value == "middle" ? "Mid" : char.ToUpperInvariant(finger.Groups[1].Value[0]) + finger.Groups[1].Value.Substring(1);
                return $"{finger.Groups[3].Value.ToUpperInvariant()}_{name}{finger.Groups[2].Value}";
            }
            var limb = System.Text.RegularExpressions.Regex.Match(bone, "^(thigh|calf|foot|clavicle|upperarm|lowerarm|hand)_([lr])$");
            if (!limb.Success) return bone;
            string part = limb.Groups[1].Value == "lowerarm" ? "Forearm" : char.ToUpperInvariant(limb.Groups[1].Value[0]) + limb.Groups[1].Value.Substring(1);
            return $"{limb.Groups[2].Value.ToUpperInvariant()}_{part}";
        }

        static void BuildScene(string scenePath, System.Func<Materials, Dictionary<string, Material>> surfacesFor, string meshName, PatientBuilder.BodySource source)
        {
            if (EditorApplication.isPlaying) return;
            TrainerContentBuilder.EnsureFolder(Path.GetDirectoryName(scenePath).Replace('\\', '/'));
            TrainerContentBuilder.EnsureFolder(Folder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var materials = TrainerContentBuilder.CreateMaterials();
            var surfaces = surfacesFor(materials);

            var content = new GameObject("EvaluationRoom");
            PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/ExamCouch.prefab"), content.transform);
            ClinicalRoomBuilder.Build(content.transform, materials);
            ClinicalRoomBuilder.Lights(content.transform);
            ClinicalRoomBuilder.Volume(content.transform, VolumePath);

            var mesh = PatientBuilder.BakeRelaxedBody(meshName, surfaces, out var slots, source);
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

            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
        }

        /// <summary>A copy of the production skin, so the evaluation cannot alter what the Trainer uses.</summary>
        static Material Skin(Material source, string textures, string colorTexture, string materialName = null)
        {
            string path = $"{Folder}/Evaluation_{materialName ?? source.name}.mat";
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
            material.SetTexture("_BumpMap", DetailNormals(textures, colorTexture));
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
        static Texture2D DetailNormals(string textures, string colorTexture)
        {
            string output = $"{Folder}/{Path.GetFileNameWithoutExtension(colorTexture)}_detail_normal.png";
            if (!File.Exists(output))
            {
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
