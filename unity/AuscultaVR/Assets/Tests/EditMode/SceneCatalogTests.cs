using System.IO;
using System.Linq;
using AuscultaVR.Core;
using NUnit.Framework;
using UnityEditor;

namespace AuscultaVR.Tests
{
    public class SceneCatalogTests
    {
        static SceneCatalogSO LoadCatalog()
        {
            var guids = AssetDatabase.FindAssets("t:" + nameof(SceneCatalogSO));
            Assert.AreEqual(1, guids.Length, "expected exactly one SceneCatalog asset");
            return AssetDatabase.LoadAssetAtPath<SceneCatalogSO>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        static string[] EnabledBuildScenes()
        {
            return EditorBuildSettings.scenes.Where(s => s.enabled)
                .Select(s => Path.GetFileNameWithoutExtension(s.path)).ToArray();
        }

        [Test]
        public void EveryCatalogSceneIsInBuildSettings()
        {
            var build = EnabledBuildScenes();
            foreach (var scene in LoadCatalog().AllScenes)
                CollectionAssert.Contains(build, scene, $"scene '{scene}' is missing from File > Build Profiles");
        }

        [Test]
        public void BootstrapIsFirstBuildScene()
        {
            var build = EnabledBuildScenes();
            Assert.IsNotEmpty(build);
            Assert.AreEqual(LoadCatalog().BootstrapScene, build[0]);
        }
    }
}
