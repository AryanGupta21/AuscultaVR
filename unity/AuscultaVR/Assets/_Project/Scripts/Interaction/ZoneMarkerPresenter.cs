using System.Collections.Generic;
using AuscultaVR.Core;
using AuscultaVR.Data;
using UnityEngine;

namespace AuscultaVR.Interaction
{
    /// <summary>
    /// Colours the listening landmarks by state. Hover and visited feedback appear only in free
    /// listening; in a session the single target keeps its plain default state.
    /// </summary>
    public sealed class ZoneMarkerPresenter : MonoBehaviour
    {
        public enum MarkerState { Default, Hover, Contact, Active, Completed }

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] TrainerController trainer;
        [SerializeField] StethoscopeMouseDriver stethoscope;
        [SerializeField] ZoneTrigger[] zones = System.Array.Empty<ZoneTrigger>();

        [SerializeField] Color defaultColor = new Color(0.86f, 0.93f, 0.96f, 0.42f);
        [SerializeField] Color hoverColor = new Color(0.86f, 0.95f, 0.98f, 0.85f);
        [SerializeField] Color contactColor = new Color(0.55f, 0.85f, 0.92f, 0.95f);
        [SerializeField] Color activeColor = new Color(0.30f, 0.72f, 0.85f, 1f);
        [SerializeField] Color completedColor = new Color(0.50f, 0.78f, 0.64f, 0.7f);

        readonly HashSet<AuscultationZoneSO> visited = new HashSet<AuscultationZoneSO>();
        MaterialPropertyBlock block;

        void Awake() => block = new MaterialPropertyBlock();

        void OnEnable()
        {
            if (trainer != null) trainer.ContactStarted += OnContactStarted;
        }

        void OnDisable()
        {
            if (trainer != null) trainer.ContactStarted -= OnContactStarted;
        }

        void OnContactStarted(AuscultationZoneSO zone, ClipEntry clip)
        {
            if (trainer.IsFreeListening) visited.Add(zone);
        }

        /// <summary>The state a zone is shown in.</summary>
        public MarkerState StateOf(ZoneTrigger zone)
        {
            if (trainer == null || !trainer.IsFreeListening) return MarkerState.Default;
            if (trainer.ActiveZone == zone) return MarkerState.Active;
            if (stethoscope != null)
            {
                float radius = zone.GetComponent<SphereCollider>().radius;
                if (stethoscope.IsPlaced && Vector3.Distance(stethoscope.transform.position, zone.transform.position) <= radius)
                    return MarkerState.Contact;
                if (stethoscope.IsHovering && Vector3.Distance(stethoscope.HoverPoint, zone.transform.position) <= radius)
                    return MarkerState.Hover;
            }
            return visited.Contains(zone.Zone) ? MarkerState.Completed : MarkerState.Default;
        }

        void Update()
        {
            foreach (var zone in zones)
            {
                if (zone == null || zone.Marker == null) continue;
                block.Clear();
                block.SetColor(BaseColor, ColorOf(StateOf(zone)));
                zone.Marker.SetPropertyBlock(block);
            }
        }

        Color ColorOf(MarkerState state)
        {
            switch (state)
            {
                case MarkerState.Hover: return hoverColor;
                case MarkerState.Contact: return contactColor;
                case MarkerState.Active: return activeColor;
                case MarkerState.Completed: return completedColor;
                default: return defaultColor;
            }
        }

        internal void Configure(TrainerController trainerController, StethoscopeMouseDriver driver, ZoneTrigger[] triggers)
        {
            trainer = trainerController;
            stethoscope = driver;
            zones = triggers;
        }
    }
}
