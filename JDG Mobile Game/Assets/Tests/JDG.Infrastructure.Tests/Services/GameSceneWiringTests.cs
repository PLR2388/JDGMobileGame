using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// The game loop hides the next-phase button while a choice window is open (the target of an attack, the
    /// protector of Patate). The scene must give it that button, or the turn can pass during the choice.
    /// </summary>
    [TestFixture]
    public class GameSceneWiringTests
    {
        [Test]
        public void GameLoopOfTheGameScene_HoldsTheNextPhaseButton()
        {
            LogAssert.ignoreFailingMessages = true; // opening a scene logs for what it holds
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Game.unity", OpenSceneMode.Additive);
            try
            {
                Object button = null;
                var found = false;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (behaviour == null || behaviour.GetType().Name != "GameLoop") continue;
                        found = true;
                        button = new SerializedObject(behaviour).FindProperty("nextPhaseButton").objectReferenceValue;
                    }
                }

                Assert.IsTrue(found, "no GameLoop in Game.unity");
                Assert.IsNotNull(button, "GameLoop.nextPhaseButton is not assigned in Game.unity");
                Assert.AreEqual("NextActionButton", button.name);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                LogAssert.ignoreFailingMessages = false;
            }
        }
    }
}
