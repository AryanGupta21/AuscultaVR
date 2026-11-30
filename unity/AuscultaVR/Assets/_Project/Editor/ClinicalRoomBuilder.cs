using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AuscultaVR.Editor
{
    /// <summary>Materials shared by the patient and room.</summary>
    sealed class Materials
    {
        public Material Gown, ClinicianSkin, Coat, Bone, Lung, Airway, Marker, Pulse, ContactShadow;
        public Material Upholstery, Paper, Metal, Steel, Rubber, Plastic, DiaphragmFilm, Floor, Wall, Ceiling, Cabinet, Screen, LampGlow;
        public Material Panel, Skirting, Warning, Glass;
        /// <summary>Patient materials by the name each surface has in the model file.</summary>
        public Dictionary<string, Material> PatientSurfaces;
    }

    /// <summary>
    /// A respiratory examination room: an equipment rail with oxygen outlet, a wall-mounted patient
    /// monitor (off: no invented vital signs), storage cabinet, exam lamp, door and ceiling panels,
    /// generated here with CC0 Poly Haven surfaces. No free model with a clear licence was found.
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
            Skirting(room, m);
            CeilingPanels(room, m);

            EquipmentRail(room, m);
            Monitor(room, m);
            Cabinet(room, m);
            Door(room, m);
            Lamp(room, m);
        }

        static void Skirting(Transform room, Materials m)
        {
            const float height = 0.1f, depth = 0.015f;
            float inner = HalfWidth - 0.05f;
            Slab("Skirt_Back", room, new Vector3(0f, height / 2f, -inner + depth / 2f), new Vector3(inner * 2f, height, depth), m.Skirting);
            Slab("Skirt_Front", room, new Vector3(0f, height / 2f, inner - depth / 2f), new Vector3(inner * 2f, height, depth), m.Skirting);
            Slab("Skirt_Left", room, new Vector3(-inner + depth / 2f, height / 2f, 0f), new Vector3(depth, height, inner * 2f), m.Skirting);
            Slab("Skirt_Right", room, new Vector3(inner - depth / 2f, height / 2f, 0f), new Vector3(depth, height, inner * 2f), m.Skirting);
        }

        static void CeilingPanels(Transform room, Materials m)
        {
            foreach (var x in new[] { -1.1f, 1.1f })
                foreach (var z in new[] { -1.0f, 1.0f })
                    Slab("CeilingPanel", room, new Vector3(x, Height - 0.008f, z), new Vector3(1.15f, 0.016f, 0.58f), m.LampGlow);
        }

        /// <summary>Medical rail behind the couch: oxygen outlet and flowmeter, suction jar, sharps bin.</summary>
        static void EquipmentRail(Transform room, Materials m)
        {
            var rail = new GameObject("EquipmentRail").transform;
            rail.SetParent(room, false);
            rail.localPosition = new Vector3(-0.1f, 1.42f, -2.5f);
            Box("Panel", rail, new Vector3(0f, 0f, 0f), new Vector3(2.5f, 0.3f, 0.04f), 0.01f, m.Panel);
            Box("RailBar", rail, new Vector3(0f, -0.2f, 0.02f), new Vector3(2.5f, 0.03f, 0.02f), 0.006f, m.Metal);
            Box("OxygenOutlet", rail, new Vector3(-0.7f, 0.02f, 0.03f), new Vector3(0.13f, 0.13f, 0.02f), 0.006f, m.Plastic);
            Box("OxygenPort", rail, new Vector3(-0.7f, 0.02f, 0.045f), new Vector3(0.05f, 0.05f, 0.015f), 0.006f, m.Metal);
            Box("Flowmeter", rail, new Vector3(-0.42f, -0.06f, 0.05f), new Vector3(0.06f, 0.24f, 0.05f), 0.012f, m.Glass);
            Box("FlowmeterCap", rail, new Vector3(-0.42f, 0.08f, 0.05f), new Vector3(0.07f, 0.04f, 0.055f), 0.008f, m.Metal);
            Box("SuctionJar", rail, new Vector3(0.1f, -0.36f, 0.06f), new Vector3(0.12f, 0.2f, 0.12f), 0.03f, m.Glass);
            Box("SuctionMount", rail, new Vector3(0.1f, -0.23f, 0.05f), new Vector3(0.09f, 0.05f, 0.09f), 0.01f, m.Metal);
            Box("SharpsBin", rail, new Vector3(0.75f, -0.36f, 0.08f), new Vector3(0.2f, 0.26f, 0.13f), 0.015f, m.Warning);
            Box("Dispenser", rail, new Vector3(1.05f, -0.36f, 0.06f), new Vector3(0.1f, 0.22f, 0.09f), 0.015f, m.Plastic);
        }

        static void Monitor(Transform room, Materials m)
        {
            var monitor = new GameObject("PatientMonitor").transform;
            monitor.SetParent(room, false);
            monitor.localPosition = new Vector3(1.75f, 1.62f, -2.42f);
            Box("WallMount", monitor, new Vector3(0f, 0f, -0.07f), new Vector3(0.14f, 0.14f, 0.1f), 0.01f, m.Metal);
            Box("Case", monitor, Vector3.zero, new Vector3(0.48f, 0.36f, 0.09f), 0.025f, m.Plastic);
            Box("Display", monitor, new Vector3(-0.03f, 0.005f, 0.046f), new Vector3(0.36f, 0.28f, 0.006f), 0.004f, m.Screen);
            for (int i = 0; i < 4; i++)
                Box("Button" + i, monitor, new Vector3(0.195f, 0.09f - i * 0.06f, 0.046f), new Vector3(0.035f, 0.035f, 0.008f), 0.003f, m.Panel);
        }

        static void Cabinet(Transform room, Materials m)
        {
            var cabinet = new GameObject("Cabinet").transform;
            cabinet.SetParent(room, false);
            cabinet.localPosition = new Vector3(-2.25f, 0f, 0.9f);
            cabinet.localRotation = Quaternion.Euler(0f, 90f, 0f);
            Box("Body", cabinet, new Vector3(0f, 0.45f, 0f), new Vector3(1.3f, 0.9f, 0.5f), 0.015f, m.Cabinet);
            Box("Top", cabinet, new Vector3(0f, 0.915f, 0.01f), new Vector3(1.34f, 0.03f, 0.54f), 0.008f, m.Panel);
            foreach (var x in new[] { -0.325f, 0.325f })
            {
                Box("Door", cabinet, new Vector3(x, 0.47f, 0.253f), new Vector3(0.63f, 0.78f, 0.014f), 0.004f, m.Plastic);
                Box("Handle", cabinet, new Vector3(x + (x < 0f ? 0.27f : -0.27f), 0.62f, 0.268f), new Vector3(0.012f, 0.14f, 0.015f), 0.004f, m.Metal);
            }
            Box("WallUnit", cabinet, new Vector3(0f, 1.8f, -0.08f), new Vector3(1.3f, 0.62f, 0.32f), 0.012f, m.Cabinet);
            foreach (var x in new[] { -0.325f, 0.325f })
                Box("GlassDoor", cabinet, new Vector3(x, 1.8f, 0.085f), new Vector3(0.63f, 0.56f, 0.012f), 0.004f, m.Glass);
        }

        static void Door(Transform room, Materials m)
        {
            var door = new GameObject("Door").transform;
            door.SetParent(room, false);
            door.localPosition = new Vector3(2.53f, 0f, -1.1f);
            door.localRotation = Quaternion.Euler(0f, -90f, 0f);
            Box("Frame", door, new Vector3(0f, 1.05f, 0f), new Vector3(1.08f, 2.14f, 0.05f), 0.008f, m.Panel);
            Box("Leaf", door, new Vector3(0f, 1.03f, 0.018f), new Vector3(0.96f, 2.06f, 0.03f), 0.008f, m.Cabinet);
            Box("Vision", door, new Vector3(0f, 1.5f, 0.035f), new Vector3(0.2f, 0.6f, 0.01f), 0.004f, m.Glass);
            Box("Handle", door, new Vector3(0.38f, 1.02f, 0.05f), new Vector3(0.13f, 0.02f, 0.02f), 0.006f, m.Metal);
        }

        static void Lamp(Transform room, Materials m)
        {
            var lamp = new GameObject("ExamLamp").transform;
            lamp.SetParent(room, false);
            lamp.localPosition = new Vector3(0.95f, Height, -1.3f);
            Box("Mount", lamp, new Vector3(0f, -0.03f, 0f), new Vector3(0.2f, 0.06f, 0.2f), 0.012f, m.Plastic);
            var arm = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arm.name = "Arm";
            Object.DestroyImmediate(arm.GetComponent<Collider>());
            arm.transform.SetParent(lamp, false);
            arm.transform.localPosition = new Vector3(0f, -0.32f, 0f);
            arm.transform.localScale = new Vector3(0.025f, 0.26f, 0.025f);
            arm.GetComponent<MeshRenderer>().sharedMaterial = m.Metal;
            Box("Head", lamp, new Vector3(0f, -0.61f, 0f), new Vector3(0.36f, 0.05f, 0.36f), 0.022f, m.Plastic);
            Box("Glow", lamp, new Vector3(0f, -0.64f, 0f), new Vector3(0.28f, 0.008f, 0.28f), 0.003f, m.LampGlow);
        }

        /// <summary>
        /// Clinical lighting built from realtime lights: a broad soft key from the ceiling panel in
        /// front of the patient, a cool fill from the far side, a rim from behind that separates the
        /// body from the wall, and a faint warm bounce from the floor. Only the key casts shadows.
        /// </summary>
        public static void Lights(Transform parent)
        {
            var key = Spot(parent, "CeilingLight_Key", new Vector3(0.35f, 2.6f, 1.1f), new Vector3(0f, 1.0f, -0.05f), 105f, 55f, 5.2f,
                new Color(1f, 0.96f, 0.9f));
            key.shadows = LightShadows.Soft;
            key.shadowResolution = UnityEngine.Rendering.LightShadowResolution.VeryHigh;
            key.shadowStrength = 0.85f;
            key.shadowBias = 0.02f;
            key.shadowNormalBias = 0.25f;
            key.shadowNearPlane = 0.2f;

            var fill = new GameObject("CeilingLight_Fill").AddComponent<Light>();
            fill.transform.SetParent(parent, false);
            fill.type = LightType.Point;
            fill.transform.localPosition = new Vector3(-1.3f, 1.9f, 1.4f);
            fill.range = 5f;
            fill.intensity = 1.8f;
            fill.color = new Color(0.9f, 0.95f, 1f);

            Spot(parent, "RimLight", new Vector3(-0.5f, 2.3f, -1.6f), new Vector3(0f, 1.15f, 0f), 70f, 35f, 3.2f, new Color(0.95f, 0.97f, 1f));

            var bounce = new GameObject("FloorBounce").AddComponent<Light>();
            bounce.transform.SetParent(parent, false);
            bounce.type = LightType.Point;
            bounce.transform.localPosition = new Vector3(0.2f, 0.35f, 0.9f);
            bounce.range = 2.2f;
            bounce.intensity = 0.35f;
            bounce.color = new Color(1f, 0.92f, 0.84f);

            var probe = new GameObject("RoomReflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(parent, false);
            probe.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            probe.size = new Vector3(HalfWidth * 2f, Height, HalfWidth * 2f);
            probe.boxProjection = true;
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 256;
            probe.hdr = true;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.65f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.52f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.35f, 0.34f);
            RenderSettings.fog = false;
        }

        static Light Spot(Transform parent, string lightName, Vector3 position, Vector3 target, float angle, float inner, float intensity, Color colour)
        {
            var light = new GameObject(lightName).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.type = LightType.Spot;
            light.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            light.spotAngle = angle;
            light.innerSpotAngle = inner;
            light.range = 6f;
            light.intensity = intensity;
            light.color = colour;
            return light;
        }

        /// <summary>The grading profile, refreshed on every build.</summary>
        public static void Volume(Transform parent, string profilePath)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }
            RenderQuality.Grade(profile);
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
