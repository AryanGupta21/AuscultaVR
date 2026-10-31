using System;
using System.Collections.Generic;

namespace AuscultaVR.Interaction
{
    /// <summary>
    /// Decides which zone the stethoscope is listening to. Plain C# with the time passed in, so the
    /// rules can be tested without physics:
    /// a zone becomes active after the settle time; the most recently entered zone wins an overlap;
    /// leaving the active zone ends contact at once; returning to the zone just left within the
    /// re-entry grace skips the settle time.
    /// </summary>
    public sealed class ZoneContactTracker<TZone> where TZone : class
    {
        readonly float settleSeconds;
        readonly float reentryGraceSeconds;
        readonly List<TZone> touching = new List<TZone>();

        TZone candidate;
        float candidateSince;
        TZone lastEnded;
        float lastEndedAt;

        public ZoneContactTracker(float settleSeconds, float reentryGraceSeconds)
        {
            this.settleSeconds = settleSeconds;
            this.reentryGraceSeconds = reentryGraceSeconds;
        }

        /// <summary>The zone being listened to, or null.</summary>
        public TZone Active { get; private set; }

        public event Action<TZone> ContactStarted;
        public event Action<TZone> ContactEnded;

        public void Enter(TZone zone, float now)
        {
            if (zone == null || touching.Contains(zone)) return;
            touching.Add(zone);
            SetCandidate(zone, now);
            Tick(now);
        }

        public void Exit(TZone zone, float now)
        {
            if (!touching.Remove(zone)) return;
            if (zone == Active) End(now);
            if (zone == candidate)
                SetCandidate(touching.Count > 0 ? touching[touching.Count - 1] : null, now);
            Tick(now);
        }

        /// <summary>Call once per frame.</summary>
        public void Tick(float now)
        {
            if (candidate == null || candidate == Active) return;
            bool settled = now - candidateSince >= settleSeconds;
            bool returning = candidate == lastEnded && now - lastEndedAt <= reentryGraceSeconds;
            if (!settled && !returning) return;

            if (Active != null) End(now);
            Active = candidate;
            ContactStarted?.Invoke(Active);
        }

        void SetCandidate(TZone zone, float now)
        {
            candidate = zone;
            candidateSince = now;
        }

        void End(float now)
        {
            var ended = Active;
            Active = null;
            lastEnded = ended;
            lastEndedAt = now;
            ContactEnded?.Invoke(ended);
        }
    }
}
