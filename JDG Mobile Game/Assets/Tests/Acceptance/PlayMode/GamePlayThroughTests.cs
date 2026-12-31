using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// Plays the game as a player does: from the first scene, through the buttons of the menu, into a game.
    /// The tests of the code alone were all green while the hand of a player was empty after the upgrade to Unity 6000.7:
    /// only a game that is really started shows such a fault.
    /// </summary>
    public class GamePlayThroughTests
    {
        private const float SceneTimeoutSeconds = 30f;

        [TearDown]
        public void PutRealTimeBack() => Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on

        [UnityTest, Timeout(180000)]
        public IEnumerator TwoPlayerRandomGame_ShowsTheHandOfPlayerOne()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);  // goes to the menu by itself
                yield return WaitForScene("MainScreen");
                yield return Click("Jouer");
                yield return Click("Deux joueurs");
                Random.InitState(20261216);  // the same random decks at each run
                yield return Click("Aléatoire");
                yield return WaitForScene("Game");
                yield return new WaitForSeconds(3f);  // the cards are dealt
            }
            finally { Time.captureDeltaTime = previousDelta; }

            yield return Click("Cartes en main");

            var cards = Object.FindObjectsByType<ScrollRect>(FindObjectsSortMode.None)
                .Where(list => list.isActiveAndEnabled && list.content != null)
                .Sum(list => list.content.Cast<Transform>().Count(card => card.gameObject.activeSelf));
            Assert.That(cards, Is.EqualTo(6), "player one opens their hand at their first turn: five cards dealt and one drawn");
        }

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(name));
            for (var frame = 0; frame < 30; frame++) yield return null;
        }

        /// <summary>Clicks the button that shows this label, as a tap does.</summary>
        private static IEnumerator Click(string label)
        {
            var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                    .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() == label));
            Assert.That(button, Is.Not.Null, $"no button shows \"{label}\" in the scene {SceneManager.GetActiveScene().name}");
            button.onClick.Invoke();
            yield return new WaitForSeconds(1f);
        }
    }
}
