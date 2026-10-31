using AuscultaVR.Data;
using AuscultaVR.Interaction;

namespace AuscultaVR.Core
{
    /// <summary>What a contact should do while something other than free listening is in charge.</summary>
    public struct ListeningDecision
    {
        /// <summary>The clip to play, or null for silence.</summary>
        public ClipEntry Clip;
        public bool Loop;
        /// <summary>Shown on the contact label when <see cref="Clip"/> is null.</summary>
        public string Message;
    }

    /// <summary>The quiz, as seen by whatever presents the sound.</summary>
    public interface IListeningOverride
    {
        /// <summary>Decides what touching a zone does.</summary>
        ListeningDecision Decide(ZoneTrigger zone);

        /// <summary>Starts a play of the current clip; returns null if none is allowed. Counts the play.</summary>
        ClipEntry RequestPlay();

        /// <summary>Session volume, 0 to 1.</summary>
        float Volume { get; }
    }

    /// <summary>
    /// How a quiz reaches the learner. The 3D trainer and the audio-only baseline each implement
    /// this, so both conditions share the same quiz rules.
    /// </summary>
    public interface IQuizStage
    {
        void Begin(IListeningOverride quiz);
        void ShowQuestion(ClipEntry clip);

        /// <summary>Re-applies the rules after the question state changed, e.g. stops sound after Submit.</summary>
        void Refresh();

        void End();
    }
}
