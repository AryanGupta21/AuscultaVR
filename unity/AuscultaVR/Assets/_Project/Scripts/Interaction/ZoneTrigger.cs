using AuscultaVR.Data;
using UnityEngine;

namespace AuscultaVR.Interaction
{
    /// <summary>A trigger volume on the patient's skin for one auscultation position.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class ZoneTrigger : MonoBehaviour
    {
        [SerializeField] AuscultationZoneSO zone;
        [Tooltip("Optional ring drawn on the skin.")]
        [SerializeField] Renderer marker;

        public AuscultationZoneSO Zone => zone;
        public Renderer Marker => marker;

        /// <summary>Where the sound of this zone comes from.</summary>
        public Vector3 SoundPosition => transform.position;

        public void SetMarkerVisible(bool visible)
        {
            if (marker != null) marker.enabled = visible;
        }

        internal void Configure(AuscultationZoneSO zoneAsset, Renderer markerRenderer)
        {
            zone = zoneAsset;
            marker = markerRenderer;
        }
    }
}
