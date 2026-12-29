using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace JDG.Acceptance.EditMode
{
    /// <summary>
    /// F53.2: no object of the enabled scenes of the build holds a component whose script no longer exists.
    /// One test covers the four scenes together.
    /// </summary>
    [TestFixture]
    public class SceneMissingScriptAcceptanceTests
    {
        private const int ExpectedEnabledScenes = 4;

        [SetUp]
        public void SetUp()
        {
            // Opening a scene logs for what it holds; the criterion here is the missing scripts, not the log.
            LogAssert.ignoreFailingMessages = true;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
        }

        [Test]
        public void test_f53_2_EnabledScenes_HaveNoMissingScript()
        {
            var failures = new List<string>();

            var enabled = new List<string>();
            foreach (var buildScene in EditorBuildSettings.scenes)
            {
                if (buildScene.enabled) enabled.Add(buildScene.path);
            }
            if (enabled.Count != ExpectedEnabledScenes)
            {
                failures.Add($"build settings: {enabled.Count} enabled scenes, expected {ExpectedEnabledScenes}");
            }

            foreach (var scenePath in enabled)
            {
                var fullPath = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", scenePath));
                if (!File.Exists(fullPath))
                {
                    failures.Add($"{scenePath}: scene not found ({fullPath})");
                    continue;
                }

                var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                try
                {
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                        {
                            var missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject);
                            if (missing > 0)
                            {
                                failures.Add($"{scenePath}: {PathOf(transform)}: {missing} missing script(s)");
                            }
                        }
                    }
                }
                finally
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }

            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        private static string PathOf(Transform transform)
        {
            var path = transform.name;
            for (var parent = transform.parent; parent != null; parent = parent.parent)
            {
                path = parent.name + "/" + path;
            }
            return path;
        }
    }
}
