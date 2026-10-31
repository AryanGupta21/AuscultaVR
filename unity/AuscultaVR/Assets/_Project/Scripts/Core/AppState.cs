using System;
using System.Collections.Generic;

namespace AuscultaVR.Core
{
    /// <summary>Top-level phases of the application.</summary>
    public enum AppPhase
    {
        Boot,
        Ready,
        Training,
        Assessment,
        Results
    }

    /// <summary>
    /// Small state machine for the application phase. Pure C# so it can be unit-tested;
    /// <see cref="AppStateSO"/> shares one instance between scenes.
    /// </summary>
    public sealed class AppState
    {
        static readonly Dictionary<AppPhase, AppPhase[]> Allowed = new Dictionary<AppPhase, AppPhase[]>
        {
            { AppPhase.Boot, new[] { AppPhase.Ready } },
            { AppPhase.Ready, new[] { AppPhase.Training, AppPhase.Assessment } },
            { AppPhase.Training, new[] { AppPhase.Ready, AppPhase.Assessment, AppPhase.Results } },
            { AppPhase.Assessment, new[] { AppPhase.Ready, AppPhase.Results } },
            { AppPhase.Results, new[] { AppPhase.Ready } },
        };

        /// <summary>Raised after a successful transition with (previous, current).</summary>
        public event Action<AppPhase, AppPhase> Changed;

        public AppPhase Current { get; private set; } = AppPhase.Boot;

        public bool CanTransitionTo(AppPhase next)
        {
            return Allowed.TryGetValue(Current, out var targets) && Array.IndexOf(targets, next) >= 0;
        }

        /// <summary>Moves to <paramref name="next"/> if allowed. Invalid requests leave the state unchanged.</summary>
        public bool TryTransitionTo(AppPhase next)
        {
            if (!CanTransitionTo(next))
                return false;
            var previous = Current;
            Current = next;
            Changed?.Invoke(previous, next);
            return true;
        }
    }
}
