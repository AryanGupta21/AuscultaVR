using AuscultaVR.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AuscultaVR.UI
{
    /// <summary>Compact controls reminder. Lists only what works now, so anatomy never shows in a session.</summary>
    public sealed class ControlGuide : MonoBehaviour
    {
        const string Always = "<b>Left mouse</b>   Stethoscope\n<b>Right drag</b>   Orbit\n<b>Scroll</b>   Zoom\n<b>1-5</b>   Views\n<b>R</b>   Reset view\n<b>Esc</b>   Pause";
        const string FreeOnly = "\n<b>A</b>   Anatomy\n<b>Z</b>   Landmarks\n<b>N</b>   New patient";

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
