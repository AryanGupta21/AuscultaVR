using System;
using System.Collections.Generic;
using UnityEngine;

namespace AuscultaVR.Interaction
{
    /// <summary>
    /// The contact point of the stethoscope. Reports zones it touches and knows nothing about how
    /// it is moved, so an XR grab can replace the mouse driver later. Needs a kinematic Rigidbody
    /// and a trigger collider on the StethoscopeTip layer.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class StethoscopeTip : MonoBehaviour
    {
        readonly List<ZoneTrigger> touching = new List<ZoneTrigger>();

        public event Action<ZoneTrigger> ZoneEntered;
        public event Action<ZoneTrigger> ZoneExited;

        void OnTriggerEnter(Collider other)
        {
            if (!other.TryGetComponent(out ZoneTrigger zone) || touching.Contains(zone)) return;
            touching.Add(zone);
            ZoneEntered?.Invoke(zone);
        }

        void OnTriggerExit(Collider other)
        {
            if (other.TryGetComponent(out ZoneTrigger zone) && touching.Remove(zone))
                ZoneExited?.Invoke(zone);
        }

        // Physics sends no exit for a disabled collider, so release the zones here.
        void OnDisable()
        {
            for (int i = touching.Count - 1; i >= 0; i--)
                ZoneExited?.Invoke(touching[i]);
            touching.Clear();
        }
    }
}
