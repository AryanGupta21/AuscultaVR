using UnityEngine;
using UnityEngine.InputSystem;

namespace AuscultaVR.Interaction
{
    /// <summary>
    /// Desktop stand-in for grabbing: while the place action is held, the chest-piece sits on the
    /// body under the cursor with its +Z axis pointing into the skin. Otherwise it returns to rest.
    /// </summary>
    public sealed class StethoscopeMouseDriver : MonoBehaviour
    {
        [SerializeField] Camera viewCamera;
        [SerializeField] InputActionReference place;
        [SerializeField] InputActionReference point;
        [Tooltip("Layers the chest-piece can be placed on.")]
        [SerializeField] LayerMask bodyLayers;
        [Tooltip("Where the stethoscope lies when not in use.")]
        [SerializeField] Transform rest;
        [SerializeField, Min(0f)] float maxRayDistance = 10f;
        [Tooltip("Optional panel; a press that starts over it does not place the stethoscope.")]
        [SerializeField] RectTransform uiBlocker;
        [Tooltip("Seconds to settle on a new point on the skin.")]
        [SerializeField, Min(0f)] float followSeconds = 0.035f;

        bool pressBlocked;
        bool wasPressed;
        Vector3 followVelocity;

        /// <summary>True while the chest-piece is on the body.</summary>
        public bool IsPlaced { get; private set; }

        /// <summary>True while the pointer is over the body with nothing pressed.</summary>
        public bool IsHovering { get; private set; }

        /// <summary>The point on the body under the pointer.</summary>
        public Vector3 HoverPoint { get; private set; }

        void OnEnable()
        {
            if (viewCamera == null || place == null || point == null || rest == null)
            {
                Debug.LogError("StethoscopeMouseDriver: camera, input actions and rest point must be assigned.", this);
                enabled = false;
                return;
            }
            place.action.Enable();
            point.action.Enable();
        }

        void Update()
        {
            bool wasPlaced = IsPlaced;
            IsPlaced = false;
            IsHovering = false;
            var pointer = point.action.ReadValue<Vector2>();
            bool pressed = place.action.IsPressed();
            if (pressed && !wasPressed)
                pressBlocked = uiBlocker != null && uiBlocker.gameObject.activeInHierarchy
                               && RectTransformUtility.RectangleContainsScreenPoint(uiBlocker, pointer);
            wasPressed = pressed;

            if (pressed && !pressBlocked)
            {
                var ray = viewCamera.ScreenPointToRay(pointer);
                IsPlaced = Physics.Raycast(ray, out var hit, maxRayDistance, bodyLayers, QueryTriggerInteraction.Ignore);
                if (IsPlaced)
                {
                    var rotation = SurfaceRotation(hit.normal, viewCamera.transform.up);
                    if (wasPlaced)
                    {
                        // The surface normal jumps between triangles, so ease both to avoid jitter.
                        float blend = followSeconds > 0f ? 1f - Mathf.Exp(-Time.unscaledDeltaTime / followSeconds) : 1f;
                        var position = Vector3.SmoothDamp(transform.position, hit.point, ref followVelocity, followSeconds, Mathf.Infinity, Time.unscaledDeltaTime);
                        transform.SetPositionAndRotation(position, Quaternion.Slerp(transform.rotation, rotation, blend));
                    }
                    else
                    {
                        followVelocity = Vector3.zero;
                        transform.SetPositionAndRotation(hit.point, rotation);
                    }
                    return;
                }
            }
            else if (!pressed)
            {
                var ray = viewCamera.ScreenPointToRay(pointer);
                if (Physics.Raycast(ray, out var hover, maxRayDistance, bodyLayers, QueryTriggerInteraction.Ignore))
                {
                    IsHovering = true;
                    HoverPoint = hover.point;
                }
            }
            transform.SetPositionAndRotation(rest.position, rest.rotation);
        }

        /// <summary>Rotation that points +Z into a surface with the given normal.</summary>
        public static Quaternion SurfaceRotation(Vector3 normal, Vector3 up)
        {
            return Quaternion.LookRotation(-normal, up);
        }

        internal void Configure(Camera cam, InputActionReference placeAction, InputActionReference pointAction,
            LayerMask layers, Transform restPoint, RectTransform blocker)
        {
            uiBlocker = blocker;
            viewCamera = cam;
            place = placeAction;
            point = pointAction;
            bodyLayers = layers;
            rest = restPoint;
        }
    }
}
