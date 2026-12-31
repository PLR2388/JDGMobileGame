using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// F62: the label of the board names the player whose turn it is. Plays a game as a player does (menu, then the
    /// next-phase button) and reads the label that RoundDisplayManager shows. The game's types are reached by name.
    /// </summary>
    [TestFixture]
    public class TurnLabelAcceptanceTests
    {
        private const string PlayerOne = "Joueur 1";
        private const string PlayerTwo = "Joueur 2";
        private const int MaxPressesPerTurn = 4;
        private const float SceneTimeoutSeconds = 30f;
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private sealed class Turn
        {
            public bool Ended;
        }

        [TearDown]
        public void PutRealTimeBack() => Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on

        /// <summary>F62.R1 (guard): the label reads "Joueur 1" once a game has started.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f62_1_GameStart_LabelNamesPlayerOne()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (failures.Count == 0) CheckLabel(failures, "game start", PlayerOne);

            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }

        /// <summary>F62.R2 to R5: the label names the player who plays, through the first turn of each player.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f62_1_EndOfEachTurn_LabelNamesThePlayerWhoPlays()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (failures.Count == 0)
            {
                if (Manager() == null) failures.Add("Game: no RoundDisplayManager");
                else if (NextRoundButton() == null) failures.Add("Game: no button calls NextRound");
            }

            if (failures.Count == 0)
            {
                CheckLabel(failures, "game start", PlayerOne);

                var first = new Turn();
                yield return PlayTurn(first, failures, "turn 1 of player one", PlayerOne, "start of turn 1 of player two", PlayerTwo);
                if (first.Ended)
                {
                    var second = new Turn();
                    yield return PlayTurn(second, failures, "turn 1 of player two", PlayerTwo, "start of turn 2 of player one", PlayerOne);
                }
            }

            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }

        /// <summary>
        /// Presses the next-phase button until the turn ends, at most MaxPressesPerTurn times. The draw phase text is
        /// never on screen after a press: the press that ends a turn deals the next player's card in the same call and
        /// leaves the first phase of the new turn. So a turn has ended when the phase text is back to the one it
        /// showed at the start of the turn (read before the first press). After a press that does not end the turn
        /// the label must name the player who plays; after the press that ends it, the next player.
        /// </summary>
        private static IEnumerator PlayTurn(Turn turn, List<string> failures, string name, string playing, string nextMoment, string next)
        {
            var startOfTurn = TextOf("roundText");
            for (var press = 1; press <= MaxPressesPerTurn; press++)
            {
                var button = NextRoundButton();
                if (button == null)
                {
                    failures.Add("Game: no button calls NextRound");
                    yield break;
                }

                button.onClick.Invoke();
                yield return new WaitForSeconds(1f);

                if (TextOf("roundText") == startOfTurn)
                {
                    turn.Ended = true;
                    CheckLabel(failures, nextMoment, next);
                    yield break;
                }

                CheckLabel(failures, $"{name}, press {press}", playing);
            }

            failures.Add($"{name}: did not end after {MaxPressesPerTurn} presses");
        }

        private static void CheckLabel(List<string> failures, string moment, string expected)
        {
            var found = TextOf("playerText");
            if (found != expected) failures.Add($"{moment}: label reads \"{found}\", expected \"{expected}\"");
        }

        /// <summary>From _preload through the menu to a two-player random game, then waits until the cards are dealt.</summary>
        private static IEnumerator EnterGame(List<string> failures)
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);  // goes to the menu by itself
                yield return WaitForScene("MainScreen");
                yield return Click("Jouer");
                yield return Click("Deux joueurs");
                UnityEngine.Random.InitState(20261216);  // the same random decks at each run
                yield return Click("Aléatoire");
                yield return WaitForScene("Game");
                yield return new WaitForSeconds(3f);

                if (SceneManager.GetActiveScene().name != "Game") failures.Add("Game: scene did not load");
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            if (SceneManager.GetActiveScene().name == name)
            {
                for (var frame = 0; frame < 30; frame++) yield return null;
            }
        }

        /// <summary>Clicks the button that shows this label, as a tap does; does nothing when there is none.</summary>
        private static IEnumerator Click(string label)
        {
            var button = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                    .Any(graphic => Flat((graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() ?? "") == Flat(label)));
            if (button == null) yield break;
            button.onClick.Invoke();
            yield return new WaitForSeconds(1f);
        }

        /// <summary>The active button of the scene whose onClick calls NextRound; null when there is none.</summary>
        private static Button NextRoundButton() =>
            UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && Enumerable
                    .Range(0, each.onClick.GetPersistentEventCount())
                    .Any(index => each.onClick.GetPersistentMethodName(index) == "NextRound"));

        private static UnityEngine.Object Manager()
        {
            var type = FindType("RoundDisplayManager");
            return type == null ? null : UnityEngine.Object.FindObjectsByType(type, FindObjectsSortMode.None).FirstOrDefault();
        }

        /// <summary>The text of a private label of RoundDisplayManager (playerText, roundText); empty when there is none.</summary>
        private static string TextOf(string field)
        {
            var manager = Manager();
            var label = manager == null ? null : manager.GetType().GetField(field, AnyInstance)?.GetValue(manager);
            return (label?.GetType().GetProperty("text")?.GetValue(label) as string)?.Trim() ?? "";
        }

        /// <summary>Composed form, every kind of space (non-breaking ones too) read as a plain one.</summary>
        private static string Flat(string text) =>
            new string(text.Normalize(System.Text.NormalizationForm.FormC).Select(letter => char.IsWhiteSpace(letter) ? ' ' : letter).ToArray());

        private static Type FindType(string name)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException error)
                {
                    types = error.Types.Where(type => type != null).ToArray();
                }

                var found = types.FirstOrDefault(type => type.FullName == name || type.Name == name);
                if (found != null) return found;
            }

            return null;
        }
    }
}
