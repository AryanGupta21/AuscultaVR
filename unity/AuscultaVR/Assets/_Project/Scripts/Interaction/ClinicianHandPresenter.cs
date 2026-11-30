using UnityEngine;

namespace AuscultaVR.Interaction
{
    /// <summary>
    /// Shows the clinician's hand while the chest-piece is on the body. The hand is fixed to the
    /// chest-piece; the sleeve runs from the wrist down and out of the view, so its far end is never seen and it does not cover the chest.
    /// </summary>
    public sealed class ClinicianHandPresenter : MonoBehaviour
    {
        [SerializeField] StethoscopeMouseDriver driver;
        [SerializeField] Camera viewCamera;
        [SerializeField] GameObject hand;
        [SerializeField] Transform arm;
        [SerializeField] Transform wrist;
        [Tooltip("Direction the arm runs from the wrist: to the viewer's right, up, and toward the viewer.")]
        [SerializeField] Vector3 armDirection = new Vector3(0.62f, -1.25f, 1f);

        public bool IsShown => hand != null && hand.activeSelf;

        void LateUpdate()
        {
            if (driver == null || hand == null || arm == null || wrist == null || viewCamera == null) return;
            bool show = driver.IsPlaced;
            if (hand.activeSelf != show)
            {
                hand.SetActive(show);
                arm.gameObject.SetActive(show);
            }
            if (!show) return;

            var view = viewCamera.transform;
            var flatForward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
            var direction = view.right * armDirection.x + Vector3.up * armDirection.y - flatForward * armDirection.z;
            arm.SetPositionAndRotation(wrist.position, Quaternion.LookRotation(direction, view.up));
        }

        internal void Configure(StethoscopeMouseDriver stethoscope, Camera cam, GameObject handObject, Transform armRoot, Transform wristPoint)
        {
            driver = stethoscope;
            viewCamera = cam;
            hand = handObject;
            arm = armRoot;
            wrist = wristPoint;
        }
    }
}
