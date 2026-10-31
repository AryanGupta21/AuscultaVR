namespace AuscultaVR.Interaction
{
    /// <summary>A short signal that the stethoscope made contact. XR controller haptics would be another implementation.</summary>
    public interface IContactFeedback
    {
        /// <param name="seconds">How long the signal lasts.</param>
        /// <param name="strength">0 to 1.</param>
        void Pulse(float seconds, float strength);
    }
}
