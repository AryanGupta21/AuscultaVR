using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AuscultaVR.Core
{
    /// <summary>Loads scenes by name with clear errors for missing or unregistered scenes.</summary>
    public static class SceneLoader
    {
        /// <summary>
        /// Starts loading <paramref name="sceneName"/>, replacing the current scenes.
        /// Returns null and logs an error if the scene cannot be loaded.
        /// </summary>
        public static AsyncOperation Load(string sceneName, Action onLoaded = null)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                Debug.LogError("SceneLoader: scene name is empty.");
                return null;
            }
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"SceneLoader: scene '{sceneName}' is not in the build settings.");
                return null;
            }

            var operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (operation != null && onLoaded != null)
                operation.completed += _ => onLoaded();
            return operation;
        }
    }
}
