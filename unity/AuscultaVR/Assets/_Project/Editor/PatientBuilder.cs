using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AuscultaVR.Anatomy;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Builds the patient prefab: the MakeHuman body posed seated and baked to a static mesh, with
    /// rib cage and lungs fitted inside the chest. The anatomy comes from other bodies and is scaled
    /// to fit, so it is an educational approximation. Zones are found by raycasting the baked skin.
    /// Patient space: metres, floor at y = 0, facing +Z, patient's left is -X.
    /// </summary>
    static class PatientBuilder
    {
        const string ThirdParty = "Assets/_Project/Art/ThirdParty";
        const string AvatarPath = ThirdParty + "/MakeHuman/PatientBody.glb";
        const string GownPath = "Assets/_Project/Art/Patient/Gown.glb";
        const string LungPath = ThirdParty + "/HRA/VH_M_Lung.glb";
        const string BonesPath = ThirdParty + "/BodyParts3D/";

        public const float SeatHeight = 0.5f;
        const float PelvisAboveSeat = 0.09f;
        const float PelvisZ = -0.06f;
        const float CushionSink = 0.006f;
        // In the model's rest pose, only the arms lie further from the centre line than this.
        const float ArmRestX = 0.2f;
        // Relaxed pose: where the wrist rests, as a share of the thigh and metres above its bone.
        const float HandAlongThigh = 0.74f;
        const float HandAboveThigh = 0.135f;
        // Inside the gap between chest and arm, where a sideways ray meets only the chest.
        const float ChestRayStart = 0.19f;
        // Below the arm, on the ribs: higher up a sideways ray stops at the upper arm.
        const float LateralBelowTop = 0.28f;
        // The rig's clavicle bone runs this far below the collarbone seen on the skin.
        const float ClavicleBoneBelowSkin = 0.04f;
        // The rib cage fills this share of the chest measured at the skin.
        const float RibFitToSkin = 0.88f;
        // Shoulder blades and spine lie close under a slim back, so depth fits tighter than width.
        const float SkeletonDepthFit = 0.8f;
        // Lungs per axis, as shares of the rib cage: real lungs stop above the costal margin.
        static readonly Vector3 LungFitToRibs = new Vector3(0.86f, 0.74f, 0.84f);
        const float ApexBelowRibTop = 0.015f;
        // Moved back so the forward-leaning top of the trachea stays inside this patient's neck.
        const float AirwayBack = 0.022f;

        static readonly string[] BoneMeshes = { "RibCage", "Sternum", "Clavicles", "Scapulae", "ThoracicSpine" };

        public struct Result
        {
            public GameObject Prefab;
            public Vector3 ChestCentre;
            public float ChestHalfWidth;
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

            var baked = BakeSeatedBody(materials.PatientSurfaces, null, out var surfaces, out float clavicleY);
            var bodyMesh = TrainerContentBuilder.SaveMesh(baked);
            var body = new GameObject("Skin") { layer = bodyLayer };
            body.transform.SetParent(external.transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
            var bodyRenderer = body.AddComponent<MeshRenderer>();
            bodyRenderer.sharedMaterials = surfaces;
            var collider = body.AddComponent<MeshCollider>();
            collider.sharedMesh = bodyMesh;
            Physics.SyncTransforms();

            var frame = MeasureChest(collider, clavicleY);

            var skeleton = new GameObject("SkeletalSystem").transform;
            skeleton.SetParent(root.transform, false);
            var bounds = new Dictionary<string, Bounds>();
            var bones = BoneMeshes.Select(n => BonePart(n, skeleton, materials.Bone, bounds)).ToArray();
            var ribs = bounds["RibCage"];
            // Depth is fitted to the whole skeleton: the shoulder blades sit behind the ribs.
            var whole = ribs;
            foreach (var part in bounds.Values) whole.Encapsulate(part);
            var ribScale = new Vector3(frame.Width * RibFitToSkin / ribs.size.x, 1f, frame.Depth * SkeletonDepthFit / whole.size.z);
            ribScale.y = (ribScale.x + ribScale.z) * 0.5f;
            skeleton.localScale = ribScale;
            skeleton.localPosition = new Vector3(frame.CentreX - ribs.center.x * ribScale.x,
                frame.TopY - ribs.max.y * ribScale.y, frame.CentreZ - whole.center.z * ribScale.z);

            var ribsWorld = new Bounds(skeleton.TransformPoint(ribs.center), Vector3.Scale(ribs.size, ribScale));
            var respiratory = BuildRespiratory(root.transform, ribsWorld, materials);

            var chestCentre = new Vector3(frame.CentreX, ribsWorld.center.y, frame.CentreZ);
            var zonesRoot = new GameObject("Zones").transform;
            zonesRoot.SetParent(root.transform, false);
            foreach (var spot in Spots(frame))
            {
                if (!library.TryGetZone(spot.PositionId, out var zone))
                {
                    problems.Add($"Clip library has no zone '{spot.PositionId}'.");
                    continue;
                }
                if (!collider.Raycast(new Ray(spot.RayOrigin, spot.RayDirection), out var hit, 2f))
                {
                    problems.Add($"Zone '{spot.PositionId}': ray missed the body.");
                    continue;
                }
                if (Mathf.Abs(hit.point.x - frame.CentreX) > frame.Width * 0.5f + 0.03f)
                {
                    problems.Add($"Zone '{spot.PositionId}': landed outside the chest, probably on an arm.");
                    continue;
                }
                BuildZone(spot, zone, hit, zonesRoot, collider, materials.Marker, zoneLayer);
            }

            BuildGown(root.transform, materials.Gown, bodyLayer);

            var result = new Result { ChestCentre = chestCentre, ChestHalfWidth = frame.Width * 0.5f };
            if (problems.Count == 0)
                result.Prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/_Project/Prefabs/Patient.prefab");
            Object.DestroyImmediate(root);
            return result;
        }

        /// <summary>The gown is draped in Blender on this seated body (tools/drape_gown.py), so it is static here.</summary>
        static void BuildGown(Transform parent, Material material, int bodyLayer)
        {
            var clothing = new GameObject("Clothing").transform;
            clothing.SetParent(parent, false);
            var mesh = AssetDatabase.LoadAssetAtPath<GameObject>(GownPath).GetComponentInChildren<MeshFilter>().sharedMesh;
            // The weave detail is a normal map, which needs tangents the imported drape lacks.
            if (mesh.tangents.Length == 0)
            {
                mesh = Object.Instantiate(mesh);
                mesh.name = "GownDrape";
                mesh.RecalculateTangents();
                mesh = TrainerContentBuilder.SaveMesh(mesh);
            }
            var gown = new GameObject("Gown") { layer = bodyLayer };
            gown.transform.SetParent(clothing, false);
            gown.AddComponent<MeshFilter>().sharedMesh = mesh;
            gown.AddComponent<MeshRenderer>().sharedMaterial = material;
            gown.AddComponent<MeshCollider>().sharedMesh = mesh;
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
            float lateralZ = f.CentreZ - f.Depth * 0.3f;
            yield return new ZoneSpot { PositionId = "trachea", RayOrigin = new Vector3(f.CentreX, f.TopY + 0.01f, front), RayDirection = Vector3.back, Radius = 0.03f, MarkerScale = 0.75f };
            yield return new ZoneSpot { PositionId = "anterior-left", RayOrigin = new Vector3(f.CentreX - x, f.TopY - 0.10f, front), RayDirection = Vector3.back, Radius = 0.06f, MarkerScale = 1f };
            yield return new ZoneSpot { PositionId = "anterior-right", RayOrigin = new Vector3(f.CentreX + x, f.TopY - 0.10f, front), RayDirection = Vector3.back, Radius = 0.06f, MarkerScale = 1f };
            yield return new ZoneSpot { PositionId = "posterior-left", RayOrigin = new Vector3(f.CentreX - x, f.TopY - 0.14f, back), RayDirection = Vector3.forward, Radius = 0.06f, MarkerScale = 1f };
            yield return new ZoneSpot { PositionId = "posterior-right", RayOrigin = new Vector3(f.CentreX + x, f.TopY - 0.14f, back), RayDirection = Vector3.forward, Radius = 0.06f, MarkerScale = 1f };
            yield return new ZoneSpot { PositionId = "lateral-left", RayOrigin = new Vector3(-0.6f, f.TopY - LateralBelowTop, lateralZ), RayDirection = Vector3.right, Radius = 0.05f, MarkerScale = 0.9f };
            yield return new ZoneSpot { PositionId = "lateral-right", RayOrigin = new Vector3(0.6f, f.TopY - LateralBelowTop, lateralZ), RayDirection = Vector3.left, Radius = 0.05f, MarkerScale = 0.9f };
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
            const float inner = 0.0205f, outer = 0.022f, lift = 0.0015f;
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
            // The skin's shadow is whole, so it would otherwise leave everything inside in the dark.
            renderer.receiveShadows = false;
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
            // Per axis: the model comes from a deeper chest than this slim patient's, so a single scale
            // set by depth left the lungs half the width of the ribs.
            var scale = Vector3.Scale(ribs.size, new Vector3(LungFitToRibs.x / lobeBounds.size.x, LungFitToRibs.y / lobeBounds.size.y, LungFitToRibs.z / lobeBounds.size.z));
            system.localScale = scale;
            var centre = new Vector3(ribs.center.x, ribs.max.y - ApexBelowRibTop - lobeBounds.extents.y * scale.y, ribs.center.z - AirwayBack);
            system.localPosition = centre - Vector3.Scale(lobeBounds.center, scale);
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
            // The skin's shadow is whole, so it would otherwise leave everything inside in the dark.
            renderer.receiveShadows = false;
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
            float side = Mathf.Abs(Hit(body, new Vector3(ChestRayStart, y, centreZ), Vector3.left, true).x);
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
                var start = new Vector3(ChestRayStart, origin.y, origin.z);
                if (body.Raycast(new Ray(start, Vector3.left), out var side, 0.2f)) return side.point;
                return new Vector3(0.17f, origin.y, origin.z);
            }
            if (body.Raycast(new Ray(origin, direction), out var hit, 2f)) return hit.point;
            return origin;
        }

        /// <summary>Poses the body by aiming bones at target directions, then bakes every surface into one mesh.</summary>
        static Mesh BakeSeatedBody(Dictionary<string, Material> surfaces, List<Vector3> restPositions, out Material[] slots, out float clavicleY)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPath);
            var model = Object.Instantiate(source);
            var map = model.GetComponentsInChildren<Transform>().GroupBy(t => LogicalBone(t.name)).ToDictionary(g => g.Key, g => g.First());
            Transform B(string n) => map.TryGetValue(n, out var bone) ? bone : null;

            B("Hip").position = new Vector3(0f, SeatHeight + PelvisAboveSeat, PelvisZ);

            foreach (var side in new[] { ("L", -1f), ("R", 1f) })
            {
                string s = side.Item1;
                float x = side.Item2;
                var footRotation = B(s + "_Foot").rotation;
                Aim(B(s + "_Thigh"), B(s + "_Calf"), new Vector3(0.10f * x, -0.03f, 1f));
                Aim(B(s + "_Calf"), B(s + "_Foot"), new Vector3(0.02f * x, -1f, -0.08f));

                B(s + "_Foot").rotation = Quaternion.AngleAxis(16f, Vector3.right) * footRotation;
            }
            RelaxUpperBody(B);

            clavicleY = (B("L_Clavicle").position.y + B("R_Clavicle").position.y) * 0.5f + ClavicleBoneBelowSkin;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new Dictionary<Material, List<int>>();
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!surfaces.TryGetValue(skin.sharedMaterial.name, out var surface)) continue;
                var part = new Mesh();
                skin.BakeMesh(part, false);
                // Baked without the renderer's scale, so only its position and rotation are applied.
                var transform = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                int first = vertices.Count;
                vertices.AddRange(part.vertices.Select(v => transform.MultiplyPoint3x4(v)));
                restPositions?.AddRange(skin.sharedMesh.vertices);
                normals.AddRange(part.normals.Select(n => transform.MultiplyVector(n).normalized));
                uvs.AddRange(part.uv);
                if (!triangles.TryGetValue(surface, out var list)) triangles[surface] = list = new List<int>();
                list.AddRange(part.triangles.Select(i => first + i));
                Object.DestroyImmediate(part);
            }
            Object.DestroyImmediate(model);

            // Settle the lowest seat point just into the cushion, so he neither floats nor sinks.
            float lowest = float.MaxValue;
            foreach (var v in vertices)
                if (Mathf.Abs(v.x) < 0.22f && v.z < 0.15f && v.y < 0.8f)
                    lowest = Mathf.Min(lowest, v.y);
            var settle = Vector3.up * (SeatHeight - CushionSink - lowest);
            clavicleY += settle.y;

            var mesh = new Mesh { name = "PatientBody", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices.Select(v => v + settle).ToList());
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            slots = triangles.Keys.ToArray();
            mesh.subMeshCount = slots.Length;
            for (int i = 0; i < slots.Length; i++)
                mesh.SetTriangles(triangles[slots[i]], i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>
        /// Writes the seated body for the Blender gown drape: Unity coordinates, skin and shorts, without the
        /// arms, so the cloth falls under the hands and onto the thighs.
        /// </summary>
        public static void WriteGownCollider(Dictionary<string, Material> surfaces, string path)
        {
            var rest = new List<Vector3>();
            var mesh = BakeSeatedBody(surfaces, rest, out var slots, out _);
            var vertices = mesh.vertices;
            var text = new System.Text.StringBuilder();
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var v in vertices)
                text.AppendLine(string.Format(invariant, "v {0} {1} {2}", v.x, v.y, v.z));
            for (int slot = 0; slot < slots.Length; slot++)
            {
                if (slots[slot] != surfaces["Human.body"] && slots[slot] != surfaces["Human.male_casualsuit04"]) continue;
                var triangles = mesh.GetTriangles(slot);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    if (Mathf.Abs(rest[a].x) > ArmRestX || Mathf.Abs(rest[b].x) > ArmRestX || Mathf.Abs(rest[c].x) > ArmRestX) continue;
                    text.AppendLine($"f {a + 1} {b + 1} {c + 1}");
                }
            }
            System.IO.File.WriteAllText(path, text.ToString());
            Object.DestroyImmediate(mesh);
        }

        /// <summary>Slight slump, lowered shoulders, and hands resting on the thighs with curled fingers.</summary>
        static void RelaxUpperBody(System.Func<string, Transform> B)
        {
            Turn(B("Waist"), Vector3.right, 1.5f);
            Turn(B("Spine02"), Vector3.right, 3f);
            Turn(B("NeckTwist01"), Vector3.right, -3f);
            Turn(B("Head"), Vector3.right, -2f);
            Turn(B("Head"), Vector3.up, -4f);

            foreach (var side in new[] { ("L", -1f), ("R", 1f) })
            {
                string s = side.Item1;
                float x = side.Item2;
                Turn(B(s + "_Clavicle"), Vector3.forward, -x * 5f);

                var thigh = B(s + "_Thigh").position;
                var knee = B(s + "_Calf").position;
                var wrist = Vector3.Lerp(thigh, knee, HandAlongThigh) + Vector3.up * HandAboveThigh + Vector3.right * x * 0.015f;
                var pole = new Vector3(0.85f * x, -0.15f, -0.2f);
                Reach(B(s + "_Upperarm"), B(s + "_Forearm"), B(s + "_Hand"), wrist, pole);

                var hand = B(s + "_Hand");
                Aim(hand, B(s + "_Mid1"), new Vector3(-0.10f * x, -0.06f, 1f));
                var axis = (B(s + "_Mid1").position - hand.position).normalized;
                var palmWidth = Vector3.ProjectOnPlane(B(s + "_Index1").position - B(s + "_Pinky1").position, axis);
                var thumbInward = Vector3.Cross(Vector3.up, axis) * -x;
                float roll = Vector3.SignedAngle(palmWidth, thumbInward, axis);
                hand.rotation = Quaternion.AngleAxis(roll, axis) * hand.rotation;
                // The rig has no twist bones, so the forearm takes half the roll to spare the wrist.
                var forearm = (hand.position - B(s + "_Forearm").position).normalized;
                var handRotation = hand.rotation;
                Turn(B(s + "_Forearm"), forearm, roll * 0.5f);
                hand.rotation = handRotation;

                var curlAxis = Vector3.Cross(Vector3.up, axis).normalized;
                foreach (var finger in new[] { "Index", "Mid", "Ring", "Pinky" })
                {
                    Turn(B($"{s}_{finger}1"), curlAxis, 14f);
                    Turn(B($"{s}_{finger}2"), curlAxis, 20f);
                    Turn(B($"{s}_{finger}3"), curlAxis, 14f);
                }
            }
        }

        /// <summary>Maps the MakeHuman game-engine rig onto the names the pose code uses.</summary>
        static string LogicalBone(string bone)
        {
            switch (bone)
            {
                case "pelvis": return "Hip";
                case "spine_01": return "Waist";
                case "spine_03": return "Spine02";
                case "neck_01": return "NeckTwist01";
                case "head": return "Head";
            }
            var finger = Regex.Match(bone, "^(index|middle|ring|pinky)_0([123])_([lr])$");
            if (finger.Success)
            {
                string name = finger.Groups[1].Value == "middle" ? "Mid" : char.ToUpperInvariant(finger.Groups[1].Value[0]) + finger.Groups[1].Value.Substring(1);
                return $"{finger.Groups[3].Value.ToUpperInvariant()}_{name}{finger.Groups[2].Value}";
            }
            var limb = Regex.Match(bone, "^(thigh|calf|foot|clavicle|upperarm|lowerarm|hand)_([lr])$");
            if (!limb.Success) return bone;
            string part = limb.Groups[1].Value == "lowerarm" ? "Forearm" : char.ToUpperInvariant(limb.Groups[1].Value[0]) + limb.Groups[1].Value.Substring(1);
            return $"{limb.Groups[2].Value.ToUpperInvariant()}_{part}";
        }

        static void Turn(Transform bone, Vector3 axis, float degrees)
        {
            bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }

        /// <summary>Two-bone reach: places the wrist, with the elbow bent toward the pole direction.</summary>
        static void Reach(Transform upper, Transform fore, Transform hand, Vector3 wrist, Vector3 pole)
        {
            float a = Vector3.Distance(upper.position, fore.position);
            float b = Vector3.Distance(fore.position, hand.position);
            var toWrist = wrist - upper.position;
            float d = Mathf.Min(toWrist.magnitude, a + b - 0.002f);
            var direction = toWrist.normalized;
            float along = (a * a - b * b + d * d) / (2f * d);
            float height = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            var elbow = upper.position + direction * along + Vector3.ProjectOnPlane(pole, direction).normalized * height;
            Aim(upper, fore, elbow - upper.position);
            Aim(fore, hand, wrist - fore.position);
        }

        static void Aim(Transform bone, Transform child, Vector3 direction)
        {
            bone.rotation = Quaternion.FromToRotation(child.position - bone.position, direction.normalized) * bone.rotation;
        }
    }
}
