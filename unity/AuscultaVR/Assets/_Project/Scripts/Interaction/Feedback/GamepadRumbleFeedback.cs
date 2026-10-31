using UnityEngine;
using UnityEngine.InputSystem;

namespace AuscultaVR.Interaction
{
    /// <summary>Short rumble on a connected gamepad; does nothing when there is none.</summary>
    public sealed class GamepadRumbleFeedback : MonoBehaviour, IContactFeedback
    {
        Gamepad pad;
        float stopAt;

        void Awake() => enabled = false;

        public void Pulse(float seconds, float strength)
        {
            pad = Gamepad.current;
            if (pad == null || seconds <= 0f) return;
            pad.SetMotorSpeeds(strength, strength);
            stopAt = Time.unscaledTime + seconds;
            enabled = true;
        }

        void Update()
        {
            if (Time.unscaledTime >= stopAt) enabled = false;
        }

        void OnDisable()
        {
            if (pad != null) pad.ResetHaptics();
            pad = null;
        }
    }
}
