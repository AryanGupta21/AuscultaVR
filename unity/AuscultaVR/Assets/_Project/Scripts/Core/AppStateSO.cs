using System;
using UnityEngine;

namespace AuscultaVR.Core
{
    /// <summary>
    /// Shared handle to the runtime <see cref="AppState"/>. Scenes reference this asset instead of
    /// looking up a singleton. The state itself is not serialized and is replaced by
    /// <see cref="ResetState"/> at boot, so nothing leaks between Play sessions.
    /// </summary>
    [CreateAssetMenu(menuName = "AuscultaVR/App State", fileName = "AppState")]
    public sealed class AppStateSO : ScriptableObject
    {
        [NonSerialized] AppState state;

        public AppState State => state ??= new AppState();

        /// <summary>Starts a fresh state in <see cref="AppPhase.Boot"/>. Existing subscribers are dropped.</summary>
        public void ResetState()
        {
            state = new AppState();
        }

        /// <summary>Requests a transition and logs a warning if it is not allowed.</summary>
        public bool Request(AppPhase next)
        {
            if (State.TryTransitionTo(next))
                return true;
            Debug.LogWarning($"AppState: transition {State.Current} -> {next} is not allowed.", this);
            return false;
        }
    }
}
