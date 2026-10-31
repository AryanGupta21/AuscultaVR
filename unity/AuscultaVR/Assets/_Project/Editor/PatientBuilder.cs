using System.Collections.Generic;
using System.Linq;
using AuscultaVR.Anatomy;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Builds the patient prefab: the Rocketbox avatar posed seated and baked to a static mesh, with
    /// rib cage and lungs fitted inside the chest. The anatomy comes from other bodies and is scaled
    /// to fit, so it is an educational approximation. Zones are found by raycasting the baked skin.
    /// Patient space: metres, floor at y = 0, facing +Z, patient's left is -X.
    /// </summary>
    static class PatientBuilder
    {
        const string ThirdParty = "Assets/_Project/Art/ThirdParty";
        const string AvatarPath = ThirdParty + "/Rocketbox/Male_Adult_01.fbx";
        const string LungPath = ThirdParty + "/HRA/VH_M_Lung.glb";
        const string BonesPath = ThirdParty + "/BodyParts3D/";

        public const float SeatHeight = 0.5f;
        const float PelvisAboveSeat = 0.09f;
        const float PelvisZ = -0.06f;
        // The rib cage fills this share of the chest measured at the skin.
        const float RibFitToSkin = 0.88f;
        const float LungFitToRibs = 0.88f;
        const float ApexBelowRibTop = 0.015f;

        static readonly string[] BoneMeshes = { "RibCage", "Sternum", "Clavicles", "Scapulae", "ThoracicSpine" };

        public struct Result
        {
            public GameObject Prefab;
            public Vector3 ChestCentre;
        }

        struct ZoneSpot
        {
            public string PositionId;
            public Vector3 RayOrigin;
            public Vector3 RayDirection;
            public float Radius;
            public float MarkerScale;
        }

        /// <summary>Body frame measured from the posed skin, used to fit anatomy and place zones.</summary>
        struct ChestFrame
        {
            public float TopY;
            public float CentreX, CentreZ;
            public float Width, Depth;
        }

        public static Result Build(ClipLibrarySO library, Materials materials, int bodyLayer, int zoneLayer, List<string> problems)
        {
            var root = new GameObject("PatientModel");
            var external = new GameObject("ExternalBody");
            external.transform.SetParent(root.transform, false);

            var bodyMesh = TrainerContentBuilder.SaveMesh(BakeSeatedBody(out float clavicleY));
            var body = new GameObject("Skin") { layer = bodyLayer };
            body.transform.SetParent(external.transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
            var bodyRenderer = body.AddComponent<MeshRenderer>();
            bodyRenderer.sharedMaterials = new[] { materials.SkinBody, materials.SkinHead, materials.Hair };
            var collider = body.AddComponent<MeshCollider>();
            collider.sharedMesh = bodyMesh;
            Physics.SyncTransforms();

            var frame = MeasureChest(collider, clavicleY);

            var skeleton = new GameObject("SkeletalSystem").transform;
            skeleton.SetParent(root.transform, false);
            var bounds = new Dictionary<string, Bounds>();
            var bones = BoneMeshes.Select(n => BonePart(n, skeleton, materials.Bone, bounds)).ToArray();
            var ribs = bounds["RibCage"];
            var ribScale = new Vector3(frame.Width * RibFitToSkin / ribs.size.x, 1f, frame.Depth * RibFitToSkin / ribs.size.z);
            ribScale.y = (ribScale.x + ribScale.z) * 0.5f;
            skeleton.localScale = ribScale;
            skeleton.localPosition = new Vector3(frame.CentreX - ribs.center.x * ribScale.x,
                frame.TopY - ribs.max.y * ribScale.y, frame.CentreZ - ribs.center.z * ribScale.z);

            var ribsWorld = new Bounds(skeleton.TransformPoint(ribs.center), Vector3.Scale(ribs.size, ribScale));
            var respiratory = BuildRespiratory(root.transform, ribsWorld, materials);

            var chestCentre = new Vector3(frame.CentreX, ribsWorld.center.y, frame.CentreZ);
            var zonesRoot = new GameObject("Zones").transform;
            zonesRoot.SetParent(root.transform, false);
            foreach (var spot in Spots(frame))
            {
                if (!library.TryGetZone(spot.PositionId, out var zone))
                    problems.Add($"Clip library has no zone '{spot.PositionId}'.");
                else if (!collider.Raycast(new Ray(spot.RayOrigin, spot.RayDirection), out var hit, 2f))
                    problems.Add($"Zone '{spot.PositionId}': ray missed the body.");
                else
                    BuildZone(spot, zone, hit, zonesRoot, collider, materials.Marker, zoneLayer);
            }

            var result = new Result { ChestCentre = chestCentre };
            if (problems.Count == 0)
                result.Prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/_Project/Prefabs/Patient.prefab");
            Object.DestroyImmediate(root);
            return result;
        }

        /// <summary>The renderers of each anatomical structure, by the ids used in AnatomyMappingSO.</summary>
        public static AnatomyVisualController.Structure[] Structures(GameObject patient)
        {
            var parts = patient.transform.Find("RespiratorySystem").GetComponentsInChildren<Renderer>(true);
            return parts.Select(r => new AnatomyVisualController.Structure { id = r.name, renderers = new[] { r } }).ToArray();
        }

        public static Renderer[] Skeleton(GameObject patient) =>
            patient.transform.Find("SkeletalSystem").GetComponentsInChildren<Renderer>(true);

        public static Renderer[] Respiratory(GameObject patient) =>
            patient.transform.Find("RespiratorySystem").GetComponentsInChildren<Renderer>(true);

        /// <summary>
        /// Listening points as a share of the measured chest, not fixed numbers. ICBHI gives only
        /// side and surface, so each is one conventional point (dataset-and-audio.md §4).
        /// </summary>
        static IEnumerable<ZoneSpot> Spots(ChestFrame f)
        {
            float x = f.Width * 0.27f;
            float back = f.CentreZ - 0.6f, front = f.CentreZ + 0.6f;
            float lateralZ = f.CentreZ - f.Depth * 0.12f;
            yield return new ZoneSpot { PositionId = "trachea", RayOrigin = new Vector3(f.CentreX, f.TopY + 0.045f, front), RayDirection = Vector3.back, Radius = 0.03f, MarkerScale = 0.55f };
            yield return new ZoneSpot { PositionId = "anterior-left", RayOrigin = new Vector3(f.CentreX - x, f.TopY - 0.10f, front), RayDirection = Vector3.back, Radius = 0.06f, MarkerScale = 1f };
            yield return new ZoneSpot { PositionId = "anterior-right", RayOrigin = new Vector3(f.CentreX + x, f.TopY - 0.10f, front), RayDirection = Vector3.back, Radius = 0.06f, MarkerScale = 1f };
            yield return new ZoneSpot { PositionId = "posterior-left", RayOrigin = new Vector3(f.CentreX - x, f.TopY - 0.14f, back), RayDirection = Vector3.forward, Radius = 0.06f, MarkerScale = 1f };
            yield return new ZoneSpot { PositionId = "posterior-right", RayOrigin = new Vector3(f.CentreX + x, f.TopY - 0.14f, back), RayDirection = Vector3.forward, Radius = 0.06f, MarkerScale = 1f };
            yield return new ZoneSpot { PositionId = "lateral-left", RayOrigin = new Vector3(-0.6f, f.TopY - 0.24f, lateralZ), RayDirection = Vector3.right, Radius = 0.05f, MarkerScale = 0.9f };
            yield return new ZoneSpot { PositionId = "lateral-right", RayOrigin = new Vector3(0.6f, f.TopY - 0.24f, lateralZ), RayDirection = Vector3.left, Radius = 0.05f, MarkerScale = 0.9f };
        }

        static void BuildZone(ZoneSpot spot, AuscultationZoneSO zone, RaycastHit hit, Transform parent,
            MeshCollider body, Material material, int layer)
        {
            var go = new GameObject("Zone_" + spot.PositionId) { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(hit.point, StethoscopeMouseDriver.SurfaceRotation(hit.normal, Vector3.up));
            var collider = go.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = spot.Radius;

            var ring = new GameObject("Marker") { layer = layer };
            ring.transform.SetParent(go.transform, false);
            ring.AddComponent<MeshFilter>().sharedMesh = TrainerContentBuilder.SaveMesh(ConformingRing(spot, go.transform, body));
            var renderer = ring.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            go.AddComponent<ZoneTrigger>().Configure(zone, renderer);
        }

        static Mesh ConformingRing(ZoneSpot spot, Transform zone, MeshCollider body)
        {
            const int sides = 48;
            const float inner = 0.036f, outer = 0.04f, lift = 0.0025f;
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            for (int i = 0; i < sides; i++)
            {
                float t = i * Mathf.PI * 2f / sides;
                var direction = new Vector3(Mathf.Cos(t), Mathf.Sin(t), 0f);
                foreach (float radius in new[] { inner * spot.MarkerScale, outer * spot.MarkerScale })
                {
                    var from = zone.TransformPoint(direction * radius + Vector3.back * 0.1f);
                    var point = zone.TransformPoint(direction * radius);
                    var normal = -zone.forward;
                    if (body.Raycast(new Ray(from, zone.forward), out var hit, 0.3f))
                    {
                        normal = hit.normal;
                        point = hit.point;
                    }
                    points.Add(zone.InverseTransformPoint(point + normal * lift));
                    normals.Add(zone.InverseTransformDirection(normal));
                }
            }
            return ProceduralMeshes.RingMesh(points, normals, "Marker_" + spot.PositionId);
        }

        static GameObject BonePart(string partName, Transform parent, Material material, Dictionary<string, Bounds> bounds)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(BonesPath + partName + ".obj");
            var filters = source.GetComponentsInChildren<MeshFilter>();
            var mesh = filters[0].sharedMesh;
            bounds[partName] = mesh.bounds;
            var go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.enabled = false;
            return go;
        }

        /// <summary>Merges the HRA segments into lobes and airway, then fits the lobes inside the ribs.</summary>
        static Transform BuildRespiratory(Transform parent, Bounds ribs, Materials materials)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(LungPath);
            var system = new GameObject("RespiratorySystem").transform;
            system.SetParent(parent, false);
            var rightLung = new GameObject("RightLung").transform;
            var leftLung = new GameObject("LeftLung").transform;
            rightLung.SetParent(system, false);
            leftLung.SetParent(system, false);

            var all = source.GetComponentsInChildren<Transform>(true);
            var lobes = new[]
            {
                Part(all, "VH_M_lungs_R_upper_lobe", "right_upper", rightLung, materials.Lung),
                Part(all, "VH_M_lungs_R_middle_lobe", "right_middle", rightLung, materials.Lung),
                Part(all, "VH_M_lungs_R_lower_lobe", "right_lower", rightLung, materials.Lung),
                Part(all, "VH_M_lungs_L_upper_lobe", "left_upper", leftLung, materials.Lung),
                Part(all, "VH_M_lungs_L_lower_lobe", "left_lower", leftLung, materials.Lung),
            };
            Part(all, "VH_M_trachea", "trachea", system, materials.Airway, "VH_M_carina");
            Part(all, "VH_M_left_main_bronchus", "main_bronchi", system, materials.Airway, "VH_M_right_main_bronchus",
                "VH_M_lobar_bronchus_L", "VH_M_lobar_bronchi_R");

            var lobeBounds = lobes[0].sharedMesh.bounds;
            foreach (var lobe in lobes) lobeBounds.Encapsulate(lobe.sharedMesh.bounds);
            // Uniform, so the lungs keep their shape: the rib cage reaches lower than the lungs do.
            float scale = Mathf.Min(ribs.size.x * LungFitToRibs / lobeBounds.size.x, ribs.size.z * LungFitToRibs / lobeBounds.size.z);
            system.localScale = Vector3.one * scale;
            var centre = new Vector3(ribs.center.x, ribs.max.y - ApexBelowRibTop - lobeBounds.extents.y * scale, ribs.center.z);
            system.localPosition = centre - lobeBounds.center * scale;
            return system;
        }

        static MeshFilter Part(Transform[] all, string nodeName, string partName, Transform parent, Material material, params string[] extraNodes)
        {
            var combine = new List<CombineInstance>();
            foreach (var name in new[] { nodeName }.Concat(extraNodes))
                foreach (var node in all.Where(t => t.name == name))
                    foreach (var filter in node.GetComponentsInChildren<MeshFilter>(true))
                        combine.Add(new CombineInstance { mesh = filter.sharedMesh });

            var mesh = new Mesh { name = "Anatomy_" + partName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), true, false);
            mesh.RecalculateBounds();

            var go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            var result = go.AddComponent<MeshFilter>();
            result.sharedMesh = TrainerContentBuilder.SaveMesh(mesh);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.enabled = false;
            return result;
        }

        /// <summary>Measures the chest at armpit height from the skin, sideways under the arms.</summary>
        static ChestFrame MeasureChest(MeshCollider body, float clavicleY)
        {
            float y = clavicleY - 0.17f;
            float front = Hit(body, new Vector3(0f, y, 1f), Vector3.back).z;
            float back = Hit(body, new Vector3(0f, y, -1f), Vector3.forward).z;
            float centreZ = (front + back) * 0.5f;
            float side = Mathf.Abs(Hit(body, new Vector3(0.21f, y, centreZ), Vector3.left, true).x);
            return new ChestFrame
            {
                TopY = clavicleY,
                CentreX = 0f,
                CentreZ = centreZ,
                Width = side * 2f,
                Depth = front - back,
            };
        }

        // Inward rays start inside the arm gap; a ray from inside the torso goes back out through the side.
        static Vector3 Hit(MeshCollider body, Vector3 origin, Vector3 direction, bool fromCentre = false)
        {
            if (fromCentre)
            {
                var start = new Vector3(0.21f, origin.y, origin.z);
                if (body.Raycast(new Ray(start, Vector3.left), out var side, 0.2f)) return side.point;
                return new Vector3(0.17f, origin.y, origin.z);
            }
            if (body.Raycast(new Ray(origin, direction), out var hit, 2f)) return hit.point;
            return origin;
        }

        /// <summary>Poses the avatar by aiming bones at target directions, then bakes it.</summary>
        static Mesh BakeSeatedBody(out float clavicleY)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPath);
            var model = Object.Instantiate(source);
            var map = model.GetComponentsInChildren<Transform>().GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            Transform B(string n) => map["Bip01 " + n];

            var pelvis = map["Bip01"];
            pelvis.position = new Vector3(0f, SeatHeight + PelvisAboveSeat, PelvisZ);

            foreach (var side in new[] { ("L", -1f), ("R", 1f) })
            {
                string s = side.Item1;
                float x = side.Item2;
                var footRotation = B(s + " Foot").rotation;
                Aim(B(s + " Thigh"), B(s + " Calf"), new Vector3(0.10f * x, -0.03f, 1f));
                Aim(B(s + " Calf"), B(s + " Foot"), new Vector3(0.02f * x, -1f, -0.08f));
                B(s + " Foot").rotation = footRotation;

                Aim(B(s + " UpperArm"), B(s + " Forearm"), new Vector3(0.20f * x, -0.80f, 0.42f));
                Aim(B(s + " Forearm"), B(s + " Hand"), new Vector3(-0.22f * x, -0.34f, 0.92f));
                var hand = B(s + " Hand");
                var finger = hand.GetComponentsInChildren<Transform>().First(t => t.name.Contains("Finger2"));
                Aim(hand, finger, new Vector3(-0.1f * x, -0.5f, 1f));
            }

            clavicleY = (B("L Clavicle").position.y + B("R Clavicle").position.y) * 0.5f;

            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = new Mesh { name = "PatientBody" };
            skin.BakeMesh(mesh, true);

            // BakeMesh is in the renderer's space; move it to patient space.
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            var transform = skin.transform.localToWorldMatrix;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = transform.MultiplyPoint3x4(vertices[i]);
                normals[i] = transform.MultiplyVector(normals[i]).normalized;
                if (tangents.Length > i)
                {
                    var t = transform.MultiplyVector(tangents[i]).normalized;
                    tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w);
                }
            }
            mesh.vertices = vertices;
            mesh.normals = normals;
            if (tangents.Length > 0) mesh.tangents = tangents;
            mesh.RecalculateBounds();
            Object.DestroyImmediate(model);
            return mesh;
        }

        static void Aim(Transform bone, Transform child, Vector3 direction)
        {
            bone.rotation = Quaternion.FromToRotation(child.position - bone.position, direction.normalized) * bone.rotation;
        }
    }
}
