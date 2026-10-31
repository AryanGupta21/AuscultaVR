using AuscultaVR.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AuscultaVR.UI
{
    /// <summary>Compact controls reminder. Lists only what works now, so anatomy never shows in a session.</summary>
    public sealed class ControlGuide : MonoBehaviour
    {
        const string Always = "<b>Left mouse</b>  Stethoscope     <b>Right mouse</b>  Orbit     <b>Scroll</b>  Zoom     <b>1-5</b>  Views     <b>R</b>  Reset";
        const string FreeOnly = "     <b>Z</b>  Landmarks     <b>N</b>  New patient     <b>A</b>  Anatomy";

        [SerializeField] TrainerController trainer;
        [SerializeField] Text text;

        bool shown;
        bool first = true;

        /// <summary>The text on screen.</summary>
        public string Current => text != null ? text.text : "";

        void Update()
        {
            bool free = trainer != null && trainer.IsFreeListening;
            if (!first && free == shown) return;
            first = false;
            shown = free;
            if (text != null) text.text = free ? Always + FreeOnly : Always;
        }

        internal void Configure(TrainerController trainerController, Text guide)
        {
            trainer = trainerController;
            text = guide;
        }
    }
}
