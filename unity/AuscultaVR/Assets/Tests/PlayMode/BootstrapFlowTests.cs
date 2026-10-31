using System.Collections;
using AuscultaVR.Core;
using AuscultaVR.Interaction;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AuscultaVR.Tests
{
    public class BootstrapFlowTests
    {
        const float TimeoutSeconds = 10f;

        static T LoadSingleAsset<T>() where T : Object
        {
#if UNITY_EDITOR
            var guids = UnityEditor.AssetDatabase.FindAssets("t:" + typeof(T).Name);
            Assert.AreEqual(1, guids.Length, $"expected exactly one {typeof(T).Name} asset");
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
#else
            Assert.Ignore("needs the Editor asset database");
            return null;
#endif
        }

        [UnityTest]
        public IEnumerator BootstrapLoadsTrainerAndReachesReady()
        {
            var catalog = LoadSingleAsset<SceneCatalogSO>();
            var appState = LoadSingleAsset<AppStateSO>();

            SceneManager.LoadScene(catalog.BootstrapScene, LoadSceneMode.Single);

            float start = Time.realtimeSinceStartup;
            while ((SceneManager.GetActiveScene().name != catalog.TrainerScene || appState.State.Current != AppPhase.Ready)
                   && Time.realtimeSinceStartup - start < TimeoutSeconds)
                yield return null;

            Assert.AreEqual(catalog.TrainerScene, SceneManager.GetActiveScene().name);
            Assert.AreEqual(AppPhase.Ready, appState.State.Current);
        }

        [UnityTest]
        public IEnumerator TrainerHasOneListenerOnTheOrbitCamera()
        {
            var catalog = LoadSingleAsset<SceneCatalogSO>();
            SceneManager.LoadScene(catalog.TrainerScene, LoadSceneMode.Single);
            yield return null;

            var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
            Assert.AreEqual(1, listeners.Length, "exactly one AudioListener expected");
            Assert.IsNotNull(listeners[0].GetComponent<OrbitCameraController>(), "the listener must be on the orbit camera");
        }
    }
}
