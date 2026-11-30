using System;
using AuscultaVR.Core;
using AuscultaVR.Data;
using AuscultaVR.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AuscultaVR.Anatomy
{
    /// <summary>What the anatomy exploration mode shows.</summary>
    public enum AnatomyView
    {
        /// <summary>Patient as normal; a local reveal follows the stethoscope.</summary>
        Body,
        RibCage,
        Respiratory,
        Combined,
    }

    /// <summary>
    /// The anatomical reveal, layers and highlights. They exist only in free listening: while a
    /// quiz or session runs, everything is forced off, so training and tests are unaffected.
    /// </summary>
    public sealed class AnatomyVisualController : MonoBehaviour
    {
        [Serializable]
        public sealed class Structure
        {
            public string id;
            public Renderer[] renderers = Array.Empty<Renderer>();
        }

        static readonly int RevealSphere = Shader.PropertyToID("_RevealSphere");
        static readonly int RevealAmount = Shader.PropertyToID("_RevealAmount");
        static readonly int RevealSoftness = Shader.PropertyToID("_RevealSoftness");
        static readonly int RevealOpacity = Shader.PropertyToID("_RevealOpacity");
        static readonly int RevealBoneFade = Shader.PropertyToID("_RevealBoneFade");
        static readonly int RevealHalfWidth = Shader.PropertyToID("_RevealHalfWidth");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] TrainerController trainer;
        [SerializeField] StethoscopeMouseDriver stethoscope;
        [SerializeField] AnatomyMappingSO mapping;
        [SerializeField] Renderer[] skeleton = Array.Empty<Renderer>();
        [SerializeField] Renderer[] respiratory = Array.Empty<Renderer>();
        [SerializeField] Structure[] structures = Array.Empty<Structure>();
        [SerializeField] Transform chestCentre;
        [SerializeField] InputActionReference cycleView;
        [SerializeField] Text caption;

        [Header("Reveal")]
        [SerializeField, Min(0.01f)] float radius = 0.17f;
        [SerializeField, Min(0.05f)] float wholeChestRadius = 0.22f;
        [SerializeField, Range(0.05f, 1f)] float softness = 0.34f;
        [Tooltip("Half the chest's width; skin beyond it stays whole, so the reveal does not open the arms.")]
        [SerializeField, Min(0.01f)] float chestHalfWidth = 0.17f;
        [Tooltip("How far the skin opens at the centre. The dark chest cavity shows behind it.")]
        [SerializeField, Range(0f, 1f)] float maxOpacity = 1f;
        [Tooltip("How far the ribs thin around the stethoscope, so the lungs show.")]
        [SerializeField, Range(0f, 1f)] float boneFade = 0.7f;
        [Tooltip("How far the ribs thin in the combined view, so they and the lungs both read.")]
        [SerializeField, Range(0f, 1f)] float combinedBoneFade = 0.5f;
        [Tooltip("Seconds to open or close.")]
        [SerializeField, Min(0.01f)] float fadeSeconds = 0.3f;
        [Tooltip("Seconds for the reveal to catch up with the stethoscope.")]
        [SerializeField, Min(0f)] float followSeconds = 0.06f;
        [SerializeField] Color highlightTint = new Color(0.38f, 0.62f, 0.86f);

        MaterialPropertyBlock block;
        Vector3 revealPosition;
        Vector3 revealVelocity;
        float amount;
        AnatomyMappingSO.Entry highlighted;
        Action<InputAction.CallbackContext> onCycle;

        public AnatomyView View { get; private set; } = AnatomyView.Body;
        public float Amount => amount;

        /// <summary>True when the anatomy may be shown at all.</summary>
        public bool Allowed => trainer != null && trainer.IsFreeListening;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            onCycle = _ => CycleView();
            SetInternalsVisible(false);
            Apply();
        }

        void OnEnable()
        {
            if (trainer != null)
            {
                trainer.ContactStarted += OnContactStarted;
                trainer.ContactEnded += OnContactEnded;
            }
            if (cycleView != null)
            {
                cycleView.action.performed += onCycle;
                cycleView.action.Enable();
            }
        }

        void OnDisable()
        {
            if (trainer != null)
            {
                trainer.ContactStarted -= OnContactStarted;
                trainer.ContactEnded -= OnContactEnded;
            }
            if (cycleView != null) cycleView.action.performed -= onCycle;
            ClearHighlight();
            amount = 0f;
            Apply();
        }

        /// <summary>Moves to the next view. Ignored outside free listening.</summary>
        public void CycleView()
        {
            if (Allowed)
                View = (AnatomyView)(((int)View + 1) % Enum.GetValues(typeof(AnatomyView)).Length);
        }

        void Update()
        {
            if (!Allowed)
            {
                View = AnatomyView.Body;
                ClearHighlight();
            }

            bool whole = View != AnatomyView.Body;
            bool placed = Allowed && stethoscope != null && stethoscope.IsPlaced;
            float target = Allowed && (whole || placed) ? 1f : 0f;
            amount = Mathf.MoveTowards(amount, target, Time.unscaledDeltaTime / fadeSeconds);

            var goal = whole && chestCentre != null ? chestCentre.position
                : stethoscope != null ? stethoscope.transform.position : revealPosition;
            revealPosition = amount <= 0f
                ? goal
                : Vector3.SmoothDamp(revealPosition, goal, ref revealVelocity, followSeconds, Mathf.Infinity, Time.unscaledDeltaTime);

            SetInternalsVisible(amount > 0f);
            Apply();
        }

        void Apply()
        {
            bool whole = View != AnatomyView.Body;
            Shader.SetGlobalFloat(RevealHalfWidth, chestHalfWidth);
            Shader.SetGlobalVector(RevealSphere, new Vector4(revealPosition.x, revealPosition.y, revealPosition.z, whole ? wholeChestRadius : radius));
            Shader.SetGlobalFloat(RevealAmount, amount);
            Shader.SetGlobalFloat(RevealSoftness, softness);
            Shader.SetGlobalFloat(RevealOpacity, maxOpacity);
            Shader.SetGlobalFloat(RevealBoneFade, View == AnatomyView.Combined ? combinedBoneFade : whole ? 0f : boneFade);
        }

        void SetInternalsVisible(bool visible)
        {
            bool bones = visible && View != AnatomyView.Respiratory;
            bool lungs = visible && View != AnatomyView.RibCage;
            foreach (var part in skeleton)
                if (part != null) part.enabled = bones;
            foreach (var part in respiratory)
                if (part != null) part.enabled = lungs;
        }

        void OnContactStarted(AuscultationZoneSO zone, ClipEntry clip)
        {
            ClearHighlight();
            if (!Allowed || mapping == null || !mapping.TryGet(zone, out var entry)) return;
            highlighted = entry;
            SetHighlight(entry, true);
            if (caption != null) caption.text = entry.regionName + "  (approximate location)";
        }

        void OnContactEnded(AuscultationZoneSO zone) => ClearHighlight();

        void ClearHighlight()
        {
            if (highlighted != null) SetHighlight(highlighted, false);
            highlighted = null;
            if (caption != null) caption.text = "";
        }

        void SetHighlight(AnatomyMappingSO.Entry entry, bool on)
        {
            foreach (var id in entry.structures)
            {
                foreach (var structure in structures)
                {
                    if (structure.id != id) continue;
                    foreach (var part in structure.renderers)
                    {
                        // Renderers may already be gone while the scene unloads.
                        if (part == null) continue;
                        block.Clear();
                        block.SetColor(BaseColor, highlightTint);
                        part.SetPropertyBlock(on ? block : null);
                    }
                }
            }
        }

        internal void Configure(TrainerController trainerController, StethoscopeMouseDriver driver, AnatomyMappingSO anatomy,
            Renderer[] bones, Renderer[] airway, Structure[] parts, Transform chest, float halfWidth, InputActionReference cycle, Text captionText)
        {
            chestHalfWidth = halfWidth;
            trainer = trainerController;
            stethoscope = driver;
            mapping = anatomy;
            skeleton = bones;
            respiratory = airway;
            structures = parts;
            chestCentre = chest;
            cycleView = cycle;
            caption = captionText;
        }
    }
}
