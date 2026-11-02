using UnityEngine;

namespace AuscultaVR.Interaction
{
    /// <summary>
    /// Sweeps the tubing along a curve from the chest-piece stem. On the body it hangs in a slack arc
    /// to a point below the view, as if to the clinician's ears; at rest it lies coiled beside the headset.
    /// The curve is drawn, not simulated, so it can pass through the body only if its shape allows.
    /// </summary>
    public sealed class StethoscopeTubing : MonoBehaviour
    {
        const int Segments = 36;
        const int Sides = 10;

        [SerializeField] StethoscopeMouseDriver driver;
        [SerializeField] Camera viewCamera;
        [SerializeField] MeshFilter tube;
        [SerializeField] GameObject headset;
        [SerializeField] Transform contactShadow;
        [SerializeField, Min(0.001f)] float radius = 0.0045f;
        [Tooltip("Where the tubing leaves the stem, in stethoscope space.")]
        [SerializeField] Vector3 start = new Vector3(0f, -0.04f, -0.012f);
        [Tooltip("Where the headset lies at rest, in stethoscope space.")]
        [SerializeField] Vector3 restYoke = new Vector3(0.21f, -0.16f, -0.0185f);
        [Tooltip("Off-screen end of the tubing while in use: right, up and forward of the camera.")]
        [SerializeField] Vector3 worn = new Vector3(-0.3f, -0.5f, 0.12f);
        [Tooltip("How far the tubing runs out from the skin and down before it turns.")]
        [SerializeField] float leaveDistance = 0.11f;
        [SerializeField] float slack = 0.12f;
        [Tooltip("Sideways bow, so the hanging tubing reads as soft rather than as a rod.")]
        [SerializeField] float bow = 0.2f;
        [Tooltip("Metres above the floor the curve stays, which keeps it clear of the patient's lap.")]
        [SerializeField] float lowestHeight = 0.8f;
        [Tooltip("Seconds the slack in the tubing takes to catch up with the chest-piece.")]
        [SerializeField, Min(0f)] float settleSeconds = 0.09f;

        readonly Vector3[] centres = new Vector3[Segments + 1];
        readonly Vector3[] vertices = new Vector3[(Segments + 1) * Sides];
        readonly Vector3[] normals = new Vector3[(Segments + 1) * Sides];
        Mesh mesh;
        bool wasPlaced;
        Vector3 lagged;
        Vector3 laggedVelocity;

        /// <summary>The first and last points of the tubing as last drawn, in world space.</summary>
        public Vector3 FirstPoint => tube.transform.TransformPoint(centres[0]);
        public Vector3 LastPoint => tube.transform.TransformPoint(centres[Segments]);

        void Awake()
        {
            if (tube == null) return;
            mesh = new Mesh { name = "StethoscopeTubeLive" };
            mesh.MarkDynamic();
            TubeSweep.Fill(RestCurve(), centres, radius, Sides, vertices, normals);
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = TubeSweep.Triangles(Segments + 1, Sides);
            mesh.RecalculateBounds();
            tube.sharedMesh = mesh;
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        void LateUpdate()
        {
            if (driver == null || mesh == null || viewCamera == null) return;
            bool placed = driver.IsPlaced;
            if (placed != wasPlaced)
            {
                if (headset != null) headset.SetActive(!placed);
                if (contactShadow != null) contactShadow.gameObject.SetActive(placed);
            }

            if (placed)
            {
                var curve = WornCurve(!wasPlaced);
                TubeSweep.Fill(curve, centres, radius, Sides, vertices, normals);
            }
            else if (wasPlaced)
            {
                TubeSweep.Fill(RestCurve(), centres, radius, Sides, vertices, normals);
            }
            if (placed || wasPlaced)
            {
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.RecalculateBounds();
            }
            wasPlaced = placed;
        }

        TubeSweep.Curve RestCurve()
        {
            return new TubeSweep.Curve
            {
                A = start,
                B = new Vector3(0f, -0.2f, -0.0185f),
                C = new Vector3(restYoke.x + 0.02f, -0.42f, restYoke.z),
                D = restYoke + new Vector3(0f, -0.03f, 0f),
            };
        }

        // Control points are worked out in world space, where down is down, then brought into the mesh's space.
        TubeSweep.Curve WornCurve(bool snap)
        {
            var head = viewCamera.transform;
            var from = transform.TransformPoint(start);
            var outward = (-transform.up * 0.75f - transform.forward * 0.65f).normalized;
            var leave = AboveLap(from + outward * leaveDistance + Vector3.down * slack * 0.4f);
            if (snap || settleSeconds <= 0f)
            {
                lagged = leave;
                laggedVelocity = Vector3.zero;
            }
            else
            {
                lagged = Vector3.SmoothDamp(lagged, leave, ref laggedVelocity, settleSeconds, Mathf.Infinity, Time.unscaledDeltaTime);
            }
            var end = AboveLap(head.position + head.right * worn.x + head.up * worn.y + head.forward * worn.z);
            var space = tube.transform;
            return new TubeSweep.Curve
            {
                A = space.InverseTransformPoint(from),
                B = space.InverseTransformPoint(lagged),
                C = space.InverseTransformPoint(AboveLap(end + Vector3.down * slack + head.right * bow)),
                D = space.InverseTransformPoint(end),
            };
        }

        Vector3 AboveLap(Vector3 point)
        {
            point.y = Mathf.Max(point.y, lowestHeight);
            return point;
        }

        internal void Configure(StethoscopeMouseDriver stethoscope, Camera cam, MeshFilter tubeFilter, GameObject headsetObject, Transform shadow)
        {
            driver = stethoscope;
            viewCamera = cam;
            tube = tubeFilter;
            headset = headsetObject;
            contactShadow = shadow;
            if (headset != null) headset.transform.localPosition = restYoke;
            if (contactShadow != null) contactShadow.gameObject.SetActive(false);
        }

        /// <summary>The tubing as it lies at rest, so the saved prefab shows it outside Play mode.</summary>
        internal Mesh BuildRestMesh(string meshName)
        {
            TubeSweep.Fill(RestCurve(), centres, radius, Sides, vertices, normals);
            var rest = new Mesh { name = meshName, vertices = vertices, normals = normals, triangles = TubeSweep.Triangles(Segments + 1, Sides) };
            rest.RecalculateBounds();
            return rest;
        }
    }
}
