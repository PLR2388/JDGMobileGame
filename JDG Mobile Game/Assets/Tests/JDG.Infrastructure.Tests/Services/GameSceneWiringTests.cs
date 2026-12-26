using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// The game loop hides the next-phase button while a choice window is open (the target of an attack, the
    /// protector of Patate), and a long press on a card of the board shows it large. The scenes must give the
    /// loop that button and that image, or the turn passes during a choice and the long press shows nothing.
    /// </summary>
    [TestFixture]
    public class GameSceneWiringTests
    {
        [Test]
        public void GameLoopOfTheGameScene_HoldsTheNextPhaseButton()
        {
            WithFieldOfTheLoop("Assets/Scenes/Game.unity", "GameLoop", "nextPhaseButton", button =>
            {
                Assert.IsNotNull(button, "GameLoop.nextPhaseButton is not assigned in Game.unity");
                Assert.AreEqual("NextActionButton", button.name);
            });
        }

        [TestCase("Assets/Scenes/Game.unity", "GameLoop")]
        [TestCase("Assets/Scenes/TutoPlayerGame.unity", "TutoPlayerGameLoop")]
        public void TheLoopOfAScene_HoldsTheLargeCardImage(string scenePath, string loop)
        {
            WithFieldOfTheLoop(scenePath, loop, "bigImageCard", value =>
            {
                var image = value as GameObject;
                Assert.IsNotNull(image, $"{loop}.bigImageCard is not assigned in {scenePath}: a long press shows nothing");
                Assert.IsNotNull(image.GetComponent<UnityEngine.UI.Image>(), "the large card has no Image to draw the card on");
            });
        }

        // The check runs while the scene is open: closing it destroys what the field points to
        private static void WithFieldOfTheLoop(string scenePath, string loop, string field, System.Action<Object> check)
        {
            LogAssert.ignoreFailingMessages = true; // opening a scene logs for what it holds
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (behaviour == null || behaviour.GetType().Name != loop) continue;
                        check(new SerializedObject(behaviour).FindProperty(field).objectReferenceValue);
                        return;
                    }
                }

                Assert.Fail($"no {loop} in {scenePath}");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                LogAssert.ignoreFailingMessages = false;
            }
        }
    }
}
