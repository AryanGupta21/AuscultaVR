using System.Collections.Generic;
using UnityEngine;

namespace AuscultaVR.Core
{
    /// <summary>
    /// Names of the application's scenes, kept in one asset so code never hard-codes them.
    /// An EditMode test checks every name against the build settings.
    /// </summary>
    [CreateAssetMenu(menuName = "AuscultaVR/Scene Catalog", fileName = "SceneCatalog")]
    public sealed class SceneCatalogSO : ScriptableObject
    {
        [SerializeField] string bootstrapScene = "Bootstrap";
        [SerializeField] string menuScene = "Menu";
        [SerializeField] string trainerScene = "Trainer";
        [SerializeField] string audioOnlyScene = "AudioOnlyBaseline";

        public string BootstrapScene => bootstrapScene;
        public string MenuScene => menuScene;
        public string TrainerScene => trainerScene;
        public string AudioOnlyScene => audioOnlyScene;

        public IEnumerable<string> AllScenes
        {
            get
            {
                yield return bootstrapScene;
                yield return menuScene;
                yield return trainerScene;
                yield return audioOnlyScene;
            }
        }
    }
}
