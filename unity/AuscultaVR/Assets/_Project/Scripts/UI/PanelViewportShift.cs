using UnityEngine;

namespace AuscultaVR.UI
{
    /// <summary>
    /// Keeps the 3D view centred in the space left of the side panel, at any window size, by
    /// shifting the projection. Mouse rays use the same matrix, so placement stays accurate.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class PanelViewportShift : MonoBehaviour
    {
        [SerializeField] Camera viewCamera;
        [Tooltip("The panel whose width is kept clear.")]
        [SerializeField] RectTransform panel;

        readonly Vector3[] corners = new Vector3[4];
        Vector2Int size;
        float width;

        void LateUpdate()
        {
            if (viewCamera == null || panel == null) return;
            panel.GetWorldCorners(corners);
            float panelWidth = Screen.width - corners[0].x;
            var current = new Vector2Int(Screen.width, Screen.height);
            if (current == size && Mathf.Approximately(panelWidth, width)) return;
            size = current;
            width = panelWidth;

            viewCamera.ResetProjectionMatrix();
            var projection = viewCamera.projectionMatrix;
            projection[0, 2] = panelWidth / Screen.width;
            viewCamera.projectionMatrix = projection;
        }

        void OnDisable()
        {
            if (viewCamera != null) viewCamera.ResetProjectionMatrix();
        }

        internal void Configure(Camera cam, RectTransform quizPanel)
        {
            viewCamera = cam;
            panel = quizPanel;
        }
    }
}
