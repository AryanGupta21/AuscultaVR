using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>
    /// Bakes the clinician's right hand from the patient's body model, with the fingers curled onto the
    /// chest-piece. Stethoscope space: +Z into the skin, +Y up on screen, +X to the viewer's right.
    /// </summary>
    static class ClinicianHandBuilder
    {
        const string BodyPath = "Assets/_Project/Art/ThirdParty/MakeHuman/PatientBody.glb";
        // Reaches back past the wrist, under the cuff.
        const float CutBehindWrist = 0.025f;
        // Fingers point up and to the viewer's left, so the arm comes from the lower right.
        const float FingerAngle = 22f;
        // The wrist rises away from the skin by this much.
        const float Tilt = 24f;
        const float FingertipsBehindChestPiece = 0.023f;
        const float SkinClearance = 0.004f;

        static readonly (string Finger, float[] Curl)[] Grip =
        {
            ("index", new[] { 24f, 34f, 20f }), ("middle", new[] { 24f, 34f, 20f }),
            ("ring", new[] { 30f, 40f, 24f }), ("pinky", new[] { 34f, 44f, 26f }),
        };

        public static Mesh Build(out Vector3 wrist)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(BodyPath);
            var model = Object.Instantiate(source);
            model.transform.localScale = Vector3.one;
            var bones = model.GetComponentsInChildren<Transform>().GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            var hand = bones["hand_r"];

            var fingers = (bones["middle_01_r"].position - hand.position).normalized;
            var across = Vector3.ProjectOnPlane(bones["index_01_r"].position - bones["pinky_01_r"].position, fingers).normalized;
            var palm = Vector3.Cross(fingers, across);
            if (Vector3.Dot(palm, Vector3.down) < 0f) palm = -palm;
            var curlAxis = Vector3.Cross(fingers, palm);
            if (Vector3.Dot(Quaternion.AngleAxis(10f, curlAxis) * fingers, palm) < 0f) curlAxis = -curlAxis;

            foreach (var (finger, curl) in Grip)
                for (int joint = 0; joint < curl.Length; joint++)
                {
                    var bone = bones[$"{finger}_0{joint + 1}_r"];
                    bone.rotation = Quaternion.AngleAxis(curl[joint], curlAxis) * bone.rotation;
                }
            var thumb = bones["thumb_01_r"];
            thumb.rotation = Quaternion.AngleAxis(16f, curlAxis) * thumb.rotation;

            var fingertips = (bones["index_03_r"].position + bones["middle_03_r"].position) * 0.5f;
            var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.sharedMaterial.name == "Human.body");
            var baked = new Mesh();
            skin.BakeMesh(baked, false);
            var toWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);

            // From the model's rest pose into stethoscope space.
            float angle = FingerAngle * Mathf.Deg2Rad;
            var fingersThere = new Vector3(-Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            var turn = Quaternion.AngleAxis(Tilt, Vector3.Cross(fingersThere, Vector3.forward).normalized)
                       * Quaternion.LookRotation(Vector3.forward, fingersThere) * Quaternion.Inverse(Quaternion.LookRotation(palm, fingers));
            if (Vector3.Dot(turn * fingers, Vector3.forward) < 0f)
                turn = Quaternion.AngleAxis(-2f * Tilt, Vector3.Cross(fingersThere, Vector3.forward).normalized) * turn;

            var keep = new List<int>();
            var positions = baked.vertices.Select(v => toWorld.MultiplyPoint3x4(v)).ToArray();
            var triangles = baked.GetTriangles(0);
            bool Kept(Vector3 p) => Vector3.Dot(p - hand.position, fingers) > -CutBehindWrist && p.x > hand.position.x - 0.2f;
            for (int i = 0; i < triangles.Length; i += 3)
                if (Kept(positions[triangles[i]]) && Kept(positions[triangles[i + 1]]) && Kept(positions[triangles[i + 2]]))
                    keep.AddRange(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
            var used = keep.Distinct().ToList();
            var index = new Dictionary<int, int>();
            for (int i = 0; i < used.Count; i++) index[used[i]] = i;

            var moved = used.Select(i => turn * (positions[i] - fingertips)).ToList();
            float deepest = moved.Max(p => p.z);
            float back = Mathf.Min(-FingertipsBehindChestPiece, -SkinClearance - deepest);
            var offset = Vector3.forward * back;
            var normals = baked.normals;
            var uvs = baked.uv;

            var mesh = new Mesh { name = "ClinicianHand" };
            mesh.SetVertices(moved.Select(p => p + offset).ToList());
            mesh.SetNormals(used.Select(i => turn * toWorld.MultiplyVector(normals[i]).normalized).ToList());
            mesh.SetUVs(0, used.Select(i => uvs[i]).ToList());
            mesh.SetTriangles(keep.Select(i => index[i]).ToList(), 0);
            mesh.RecalculateBounds();

            wrist = turn * (hand.position - fingertips) + offset;
            Object.DestroyImmediate(baked);
            Object.DestroyImmediate(model);
            return mesh;
        }
    }
}
