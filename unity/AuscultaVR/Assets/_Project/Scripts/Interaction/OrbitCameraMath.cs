using UnityEngine;

namespace AuscultaVR.Interaction
{
    /// <summary>Fixed viewpoints, named from the patient's point of view.</summary>
    public enum ViewPreset
    {
        Front,
        Back,
        PatientLeft,
        PatientRight,
        FullPatient
    }

    /// <summary>
    /// Pure maths for the orbit camera (viewing pipeline): spherical coordinates (yaw, pitch,
    /// distance) around a target, expressed in the target's local frame.
    /// Yaw 0 places the camera in front of the target (+Z local); yaw 90 on its right (+X local).
    /// </summary>
    public static class OrbitCameraMath
    {
        /// <summary>Converts spherical coordinates to a local-space offset from the target.</summary>
        public static Vector3 LocalOffset(float yawDegrees, float pitchDegrees, float distance)
        {
            float yaw = yawDegrees * Mathf.Deg2Rad;
            float pitch = pitchDegrees * Mathf.Deg2Rad;
            float horizontal = Mathf.Cos(pitch) * distance;
            return new Vector3(Mathf.Sin(yaw) * horizontal, Mathf.Sin(pitch) * distance, Mathf.Cos(yaw) * horizontal);
        }

        public static float WrapYaw(float yawDegrees) => Mathf.Repeat(yawDegrees, 360f);

        public static float ClampPitch(float pitchDegrees, float min, float max) => Mathf.Clamp(pitchDegrees, min, max);

        public static float ClampDistance(float distance, float min, float max) => Mathf.Clamp(distance, min, max);

        /// <summary>Yaw (degrees) for a preset view. The patient's right is the target's +X.</summary>
        public static float PresetYaw(ViewPreset preset)
        {
            switch (preset)
            {
                case ViewPreset.Back: return 180f;
                case ViewPreset.PatientRight: return 90f;
                case ViewPreset.PatientLeft: return 270f;
                case ViewPreset.FullPatient: return 340f;
                default: return 0f;
            }
        }

        /// <summary>Pitch (degrees) for a preset view: an examiner standing and looking down a little.</summary>
        public static float PresetPitch(ViewPreset preset)
        {
            return preset == ViewPreset.FullPatient ? 12f : 10f;
        }

        /// <summary>Distance (metres) for a preset view: close on the chest, further for the whole patient.</summary>
        public static float PresetDistance(ViewPreset preset)
        {
            switch (preset)
            {
                case ViewPreset.FullPatient: return 2.4f;
                case ViewPreset.PatientLeft:
                case ViewPreset.PatientRight: return 1.3f;
                default: return 1.35f;
            }
        }
    }
}
