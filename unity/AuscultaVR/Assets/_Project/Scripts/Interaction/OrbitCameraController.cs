using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AuscultaVR.Interaction
{
    /// <summary>
    /// Desktop "head": orbits the camera around a target with the mouse and jumps to preset views.
    /// The AudioListener should sit on this camera so spatial audio follows the view.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class OrbitCameraController : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("Point the camera orbits and looks at, e.g. the patient's chest.")]
        [SerializeField] Transform target;

        [Header("Input")]
        [SerializeField] InputActionReference orbit;
        [SerializeField] InputActionReference zoom;
        [SerializeField] InputActionReference viewFront;
        [SerializeField] InputActionReference viewBack;
        [SerializeField] InputActionReference viewLeft;
        [SerializeField] InputActionReference viewRight;
        [SerializeField] InputActionReference viewFull;
        [SerializeField] InputActionReference resetView;

        [Header("Start view")]
        [SerializeField] float startYaw = 338f;
        [SerializeField] float startPitch = 7f;
        [SerializeField] float startDistance = 1.85f;

        [Header("Limits")]
        [SerializeField] float minPitch = -10f;
        [SerializeField] float maxPitch = 80f;
        [SerializeField] float minDistance = 0.5f;
        [SerializeField] float maxDistance = 4f;

        [Header("Feel")]
        [Tooltip("Degrees per pixel of mouse movement while orbiting.")]
        [SerializeField] float orbitSensitivity = 0.2f;
        [Tooltip("Metres per unit of scroll.")]
        [SerializeField] float zoomSensitivity = 0.002f;
        [Tooltip("Seconds to settle on the target view; 0 snaps.")]
        [SerializeField, Min(0f)] float smoothTime = 0.2f;

        float yaw, pitch, distance;
        float currentYaw, currentPitch, currentDistance;
        float yawVelocity, pitchVelocity, distanceVelocity;

        Action<InputAction.CallbackContext> onFront, onBack, onLeft, onRight, onFull, onReset;

        public float Yaw => yaw;
        public float Pitch => pitch;
        public float Distance => distance;

        void Awake()
        {
            onFront = _ => SetPreset(ViewPreset.Front);
            onBack = _ => SetPreset(ViewPreset.Back);
            onLeft = _ => SetPreset(ViewPreset.PatientLeft);
            onRight = _ => SetPreset(ViewPreset.PatientRight);
            onFull = _ => SetPreset(ViewPreset.FullPatient);
            onReset = _ => ResetView();
            ResetView();
            Snap();
        }

        void OnEnable()
        {
            if (target == null)
                Debug.LogError("OrbitCameraController: no target assigned.", this);
            Enable(orbit);
            Enable(zoom);
            Subscribe(viewFront, onFront);
            Subscribe(viewBack, onBack);
            Subscribe(viewLeft, onLeft);
            Subscribe(viewRight, onRight);
            Subscribe(viewFull, onFull);
            Subscribe(resetView, onReset);
        }

        void OnDisable()
        {
            Unsubscribe(viewFront, onFront);
            Unsubscribe(viewBack, onBack);
            Unsubscribe(viewLeft, onLeft);
            Unsubscribe(viewRight, onRight);
            Unsubscribe(viewFull, onFull);
            Unsubscribe(resetView, onReset);
        }

        void Update()
        {
            if (orbit != null)
            {
                Vector2 delta = orbit.action.ReadValue<Vector2>();
                yaw += delta.x * orbitSensitivity;
                pitch = OrbitCameraMath.ClampPitch(pitch - delta.y * orbitSensitivity, minPitch, maxPitch);
            }
            if (zoom != null)
            {
                float scroll = zoom.action.ReadValue<float>();
                distance = OrbitCameraMath.ClampDistance(distance - scroll * zoomSensitivity, minDistance, maxDistance);
            }
        }

        void LateUpdate()
        {
            if (target == null)
                return;
            if (smoothTime <= 0f)
            {
                Snap();
            }
            else
            {
                currentYaw = Mathf.SmoothDampAngle(currentYaw, yaw, ref yawVelocity, smoothTime);
                currentPitch = Mathf.SmoothDamp(currentPitch, pitch, ref pitchVelocity, smoothTime);
                currentDistance = Mathf.SmoothDamp(currentDistance, distance, ref distanceVelocity, smoothTime);
            }
            Apply();
        }

        /// <summary>Turns the view to a preset, keeping the current pitch and distance.</summary>
        public void SetPreset(ViewPreset preset)
        {
            yaw = OrbitCameraMath.PresetYaw(preset);
            pitch = OrbitCameraMath.PresetPitch(preset);
            distance = OrbitCameraMath.PresetDistance(preset);
        }

        public void ResetView()
        {
            yaw = OrbitCameraMath.WrapYaw(startYaw);
            pitch = OrbitCameraMath.ClampPitch(startPitch, minPitch, maxPitch);
            distance = OrbitCameraMath.ClampDistance(startDistance, minDistance, maxDistance);
        }

        void Snap()
        {
            currentYaw = yaw;
            currentPitch = pitch;
            currentDistance = distance;
        }

        // Target local frame -> world: position = target + R(target) * offset, then look at the target.
        void Apply()
        {
            Vector3 offset = OrbitCameraMath.LocalOffset(currentYaw, currentPitch, currentDistance);
            transform.position = target.position + target.rotation * offset;
            transform.LookAt(target.position, target.up);
        }

        static void Enable(InputActionReference reference)
        {
            if (reference != null)
                reference.action.Enable();
        }

        static void Subscribe(InputActionReference reference, Action<InputAction.CallbackContext> handler)
        {
            if (reference == null)
                return;
            reference.action.performed += handler;
            reference.action.Enable();
        }

        static void Unsubscribe(InputActionReference reference, Action<InputAction.CallbackContext> handler)
        {
            if (reference != null)
                reference.action.performed -= handler;
        }
    }
}
