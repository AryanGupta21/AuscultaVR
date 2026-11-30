using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Desktop render settings for the trainer: finer spot-light shadows, HDR grading and softer,
    /// tighter ambient occlusion. Applied on every build so the settings live in code, not by hand.
    /// </summary>
    static class RenderQuality
    {
        const string PipelinePath = "Assets/Settings/PC_RPAsset.asset";
        const string RendererPath = "Assets/Settings/PC_Renderer.asset";

        public static void Apply()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline != null)
            {
                var so = new SerializedObject(pipeline);
                // The key light is a spot, so its shadow comes from the additional-light atlas.
                Set(so, "m_AdditionalLightsShadowmapResolution", 4096);
                Set(so, "m_AdditionalLightsShadowResolutionTierHigh", 2048);
                Set(so, "m_AdditionalLightsShadowResolutionTierMedium", 1024);
                // HDR grading keeps the lamp panels and skin highlights from clipping before tonemapping.
                Set(so, "m_ColorGradingMode", (int)ColorGradingMode.HighDynamicRange);
                Set(so, "m_ColorGradingLutSize", 32);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pipeline);
            }

            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            var occlusion = rendererData != null ? rendererData.rendererFeatures.FirstOrDefault(f => f != null && f.name == "ScreenSpaceAmbientOcclusion") : null;
            if (occlusion != null)
            {
                var so = new SerializedObject(occlusion);
                // Contact shadow where arm meets torso and gown meets couch, without a dark halo.
                Set(so, "m_Settings.Intensity", 0.6f);
                Set(so, "m_Settings.Radius", 0.18f);
                Set(so, "m_Settings.DirectLightingStrength", 0.2f);
                Set(so, "m_Settings.Samples", 0);      // High
                Set(so, "m_Settings.BlurQuality", 0);  // High
                Set(so, "m_Settings.Downsample", false);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(occlusion);
            }
        }

        /// <summary>
        /// Gentle grading: filmic tonemapping, a slightly cool clinical white, a soft glow on the
        /// lamp panels and a faint vignette. No depth of field or grain, so text and landmarks stay sharp.
        /// </summary>
        public static void Grade(VolumeProfile profile)
        {
            var tonemapping = Get<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            var colour = Get<ColorAdjustments>(profile);
            colour.postExposure.Override(0.15f);
            colour.contrast.Override(8f);
            colour.saturation.Override(-4f);

            var balance = Get<WhiteBalance>(profile);
            balance.temperature.Override(-4f);
            balance.tint.Override(0f);

            var bloom = Get<Bloom>(profile);
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.18f);
            bloom.scatter.Override(0.6f);
            bloom.highQualityFiltering.Override(true);

            var vignette = Get<Vignette>(profile);
            vignette.intensity.Override(0.16f);
            vignette.smoothness.Override(0.45f);

            foreach (var component in profile.components.Where(c => !AssetDatabase.Contains(c)))
                AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
        }

        static T Get<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet<T>(out var component))
                component = profile.Add<T>(true);
            component.active = true;
            return component;
        }

        static void Set(SerializedObject so, string path, int value)
        {
            var property = so.FindProperty(path);
            if (property == null) { Debug.LogWarning("RenderQuality: no property " + path); return; }
            // Underlying value, not index: some of these enums, such as shadow resolution, are 256 to 8192.
            property.intValue = value;
        }

        static void Set(SerializedObject so, string path, float value)
        {
            var property = so.FindProperty(path);
            if (property == null) { Debug.LogWarning("RenderQuality: no property " + path); return; }
            property.floatValue = value;
        }

        static void Set(SerializedObject so, string path, bool value)
        {
            var property = so.FindProperty(path);
            if (property == null) { Debug.LogWarning("RenderQuality: no property " + path); return; }
            property.boolValue = value;
        }
    }
}
