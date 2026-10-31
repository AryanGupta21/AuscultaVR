using UnityEngine;

namespace AuscultaVR.Core
{
    /// <summary>
    /// Entry point in the Bootstrap scene: resets the application state, loads the trainer scene,
    /// then moves the state to <see cref="AppPhase.Ready"/>.
    /// </summary>
    public sealed class AppBootstrap : MonoBehaviour
    {
        [SerializeField] AppStateSO appState;
        [SerializeField] SceneCatalogSO sceneCatalog;

        void Start()
        {
            if (appState == null || sceneCatalog == null)
            {
                Debug.LogError("AppBootstrap: assign both App State and Scene Catalog.", this);
                return;
            }

            appState.ResetState();
            var stateAsset = appState;
            SceneLoader.Load(sceneCatalog.TrainerScene, () => stateAsset.Request(AppPhase.Ready));
        }
    }
}
