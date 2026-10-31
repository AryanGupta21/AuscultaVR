using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AuscultaVR.Editor
{
    /// <summary>Materials shared by the patient and room.</summary>
    sealed class Materials
    {
        public Material SkinBody, SkinHead, Hair, Bone, Lung, Airway, Marker, Pulse;
        public Material Mattress, Paper, Metal, Rubber, Plastic, Floor, Wall, Ceiling, Cabinet, Screen, LampGlow;
    }

    /// <summary>
    /// A plain examination room: floor, walls, ceiling, one cabinet, a wall monitor and an exam
    /// lamp, each generated here with CC0 Poly Haven surfaces. No free couch or room model with a
    /// clear licence was found, so these are procedural.
    /// </summary>
    static class ClinicalRoomBuilder
    {
        const float HalfWidth = 2.6f;
        const float Height = 2.7f;

        public static void Build(Transform parent, Materials m)
        {
            var room = new GameObject("Room").transform;
            room.SetParent(parent, false);

            Slab("Floor", room, new Vector3(0f, -0.05f, 0f), new Vector3(HalfWidth * 2f, 0.1f, HalfWidth * 2f), m.Floor);
            Slab("Ceiling", room, new Vector3(0f, Height + 0.05f, 0f), new Vector3(HalfWidth * 2f, 0.1f, HalfWidth * 2f), m.Ceiling);
            Slab("Wall_Back", room, new Vector3(0f, Height / 2f, -HalfWidth), new Vector3(HalfWidth * 2f, Height, 0.1f), m.Wall);
            Slab("Wall_Front", room, new Vector3(0f, Height / 2f, HalfWidth), new Vector3(HalfWidth * 2f, Height, 0.1f), m.Wall);
            Slab("Wall_Left", room, new Vector3(-HalfWidth, Height / 2f, 0f), new Vector3(0.1f, Height, HalfWidth * 2f), m.Wall);
            Slab("Wall_Right", room, new Vector3(HalfWidth, Height / 2f, 0f), new Vector3(0.1f, Height, HalfWidth * 2f), m.Wall);

            var cabinet = new GameObject("Cabinet").transform;
            cabinet.SetParent(room, false);
            cabinet.localPosition = new Vector3(-1.75f, 0f, -2.25f);
            Box("Body", cabinet, new Vector3(0f, 0.45f, 0f), new Vector3(1.2f, 0.9f, 0.5f), 0.02f, m.Cabinet);
            Box("Top", cabinet, new Vector3(0f, 0.915f, 0.01f), new Vector3(1.24f, 0.03f, 0.54f), 0.01f, m.Metal);
            Box("Door_Left", cabinet, new Vector3(-0.3f, 0.45f, 0.255f), new Vector3(0.57f, 0.82f, 0.015f), 0.005f, m.Plastic);
            Box("Door_Right", cabinet, new Vector3(0.3f, 0.45f, 0.255f), new Vector3(0.57f, 0.82f, 0.015f), 0.005f, m.Plastic);

            var monitor = new GameObject("WallMonitor").transform;
            monitor.SetParent(room, false);
            monitor.localPosition = new Vector3(1.4f, 1.55f, -2.5f);
            Box("Frame", monitor, Vector3.zero, new Vector3(0.75f, 0.46f, 0.05f), 0.012f, m.Plastic);
            Box("Screen", monitor, new Vector3(0f, 0f, 0.022f), new Vector3(0.7f, 0.41f, 0.012f), 0.003f, m.Screen);

            var lamp = new GameObject("ExamLamp").transform;
            lamp.SetParent(room, false);
            lamp.localPosition = new Vector3(0f, Height, 0f);
            Box("Mount", lamp, new Vector3(1.1f, -0.03f, -1.2f), new Vector3(0.24f, 0.06f, 0.24f), 0.015f, m.Metal);
            var arm = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arm.name = "Arm";
            Object.DestroyImmediate(arm.GetComponent<Collider>());
            arm.transform.SetParent(lamp, false);
            arm.transform.localPosition = new Vector3(1.1f, -0.25f, -1.2f);
            arm.transform.localScale = new Vector3(0.03f, 0.2f, 0.03f);
            arm.GetComponent<MeshRenderer>().sharedMaterial = m.Metal;
            Box("Head", lamp, new Vector3(1.1f, -0.47f, -1.2f), new Vector3(0.42f, 0.05f, 0.42f), 0.02f, m.Metal);
            Box("Glow", lamp, new Vector3(1.1f, -0.5f, -1.2f), new Vector3(0.34f, 0.01f, 0.34f), 0.004f, m.LampGlow);
        }

        public static void Lights(Transform parent)
        {
            var key = new GameObject("CeilingLight_Key").AddComponent<Light>();
            key.transform.SetParent(parent, false);
            key.type = LightType.Spot;
            key.transform.SetPositionAndRotation(new Vector3(0.6f, 2.55f, 1.0f), Quaternion.LookRotation(new Vector3(-0.3f, -1f, -0.5f)));
            key.spotAngle = 100f;
            key.innerSpotAngle = 60f;
            key.range = 6f;
            key.intensity = 11f;
            key.color = new Color(1f, 0.97f, 0.93f);
            key.shadows = LightShadows.Soft;

            var fill = new GameObject("CeilingLight_Fill").AddComponent<Light>();
            fill.transform.SetParent(parent, false);
            fill.type = LightType.Point;
            fill.transform.localPosition = new Vector3(-0.8f, 2.3f, -1.1f);
            fill.range = 5f;
            fill.intensity = 5f;
            fill.color = new Color(0.95f, 0.97f, 1f);

            var probe = new GameObject("RoomReflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(parent, false);
            probe.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            probe.size = new Vector3(HalfWidth * 2f, Height, HalfWidth * 2f);
            probe.boxProjection = true;
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 128;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.64f, 0.66f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.46f, 0.46f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.29f, 0.28f);
            RenderSettings.fog = false;
        }

        /// <summary>Gentle tonemapping only; no bloom or other effects.</summary>
        public static void Volume(Transform parent, string profilePath)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var tonemapping = profile.Add<Tonemapping>(true);
                tonemapping.mode.Override(TonemappingMode.Neutral);
                AssetDatabase.CreateAsset(profile, profilePath);
                foreach (var component in profile.components)
                    AssetDatabase.AddObjectToAsset(component, profile);
            }
            var go = new GameObject("PostProcessing");
            go.transform.SetParent(parent, false);
            var volume = go.AddComponent<UnityEngine.Rendering.Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        static void Slab(string slabName, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = slabName;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        static void Box(string boxName, Transform parent, Vector3 position, Vector3 size, float radius, Material material)
        {
            var go = new GameObject(boxName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            string key = $"Box_{size.x:F2}x{size.y:F2}x{size.z:F2}_{radius:F3}".Replace('.', '_');
            go.AddComponent<MeshFilter>().sharedMesh = TrainerContentBuilder.SaveMesh(ProceduralMeshes.RoundedBox(size, radius, key, 6));
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
