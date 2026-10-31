using UnityEngine;

namespace AuscultaVR.Interaction
{
    /// <summary>Expands a ring around the chest-piece once per contact.</summary>
    public sealed class VisualPulseFeedback : MonoBehaviour, IContactFeedback
    {
        [SerializeField] Transform ring;
        [SerializeField, Min(1f)] float endScale = 1.8f;

        float startTime;
        float duration;

        public bool IsPulsing => ring != null && ring.gameObject.activeSelf;

        void Awake()
        {
            if (ring != null) ring.gameObject.SetActive(false);
            enabled = false;
        }

        public void Pulse(float seconds, float strength)
        {
            if (ring == null || seconds <= 0f) return;
            startTime = Time.unscaledTime;
            duration = seconds;
            ring.localScale = Vector3.one;
            ring.gameObject.SetActive(true);
            enabled = true;
        }

        void Update()
        {
            float t = (Time.unscaledTime - startTime) / duration;
            if (t >= 1f)
            {
                ring.gameObject.SetActive(false);
                enabled = false;
                return;
            }
            ring.localScale = Vector3.one * Mathf.Lerp(1f, endScale, t);
        }

        internal void Configure(Transform pulseRing) => ring = pulseRing;
    }
}
