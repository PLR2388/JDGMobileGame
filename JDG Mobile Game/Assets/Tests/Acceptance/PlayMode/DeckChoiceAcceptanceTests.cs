using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// In the real MainScreen scene: the two players choose their 30 cards one after the other, and the limits of a
    /// deck warn. Cards are tapped through ExecuteEvents; the game types are reached by reflection.
    /// </summary>
    [TestFixture]
    public class DeckChoiceAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;

        [SetUp]
        public void SetUp() => LogAssert.ignoreFailingMessages = true;  // the scenes log errors of their own at start

        /// <summary>
        /// Leaves the screen as a player does: the selection service outlives the scene, so the next test would
        /// start with the cards of this one.
        /// </summary>
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var window in Object.FindObjectsByType(FindType("OpenDialogWindow"), FindObjectsSortMode.None))
            {
                ((Component)window).GetComponentsInChildren<Button>().First().onClick.Invoke();
            }

            yield return null;
            // from the step of player two, "Retour" first brings back the one of player one
            for (var step = 0; step < 2 && SceneManager.GetActiveScene().name == "MainScreen" && Cards().Length > 0; step++)
            {
                ButtonCalling("Back").onClick.Invoke();
                yield return null;
            }
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_PlayerTwo_StartsWithTheSameList_AndNoCardSelected()
        {
            yield return EnterDeckChoice();
            var shown = Cards().Length;
            foreach (var card in Cards().Where(card => !IsCollector(card)).Take(30)) Tap(card);
            Assert.AreEqual(30, SelectedCount(), "setup: player one did not select 30 cards");

            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return Frames(3);

            Assert.AreEqual(0, OpenWindowCount(), "setup: player one's deck was refused");
            Assert.AreEqual(shown, Cards().Length, "player two's list still holds the cards of player one");
            Assert.AreEqual(0, SelectedCount(), "player two starts with cards already selected");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Retour_FromPlayerTwo_BringsBackTheCardsOfPlayerOne()
        {
            yield return EnterDeckChoice();
            foreach (var card in Cards().Where(IsCollector).Take(5).Concat(Cards().Where(card => !IsCollector(card)).Take(25))) Tap(card);
            var chosen = SelectedTitles();
            Assert.AreEqual(30, chosen.Length, "setup: player one did not select 30 cards");
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return Frames(3);
            foreach (var card in Cards().Where(card => !IsCollector(card)).Skip(24).Take(4)) Tap(card);  // one of them is also player one's
            Assert.AreEqual(4, SelectedCount(), "setup: player two did not select 4 cards");

            ButtonCalling("Back").onClick.Invoke();
            yield return Frames(3);
            CollectionAssert.AreEqual(chosen, SelectedTitles(), "player one does not find the cards chosen");
            Assert.IsTrue(Cards().All(card => IsSelected(card) == (card.GetComponent<Image>().color == Color.green)),
                "the green cards are not the chosen ones");
            Assert.AreEqual(0, OpenWindowCount(), "a warning opened on the way back");

            var free = Cards().First(card => !IsSelected(card) && !IsCollector(card));
            Tap(free);
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "no warning for the 31st card");
            Assert.IsFalse(IsSelected(free), "the 31st card stayed selected");
            yield return CloseWarning();

            Tap(Cards().First(card => IsSelected(card) && !IsCollector(card)));
            Tap(Cards().First(card => !IsSelected(card) && IsCollector(card)));
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "no warning for the 6th collector card");
            Assert.AreEqual(29, SelectedCount(), "the 6th collector card stayed selected");
            yield return CloseWarning();

            Tap(free);
            var changed = SelectedTitles();
            CollectionAssert.AreNotEqual(chosen, changed, "setup: player one did not change a card");
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            var dealtOne = DealtTitles("Player1DeckCards");
            yield return Frames(3);
            Assert.AreEqual(0, OpenWindowCount(), "player one's deck was refused");
            Assert.AreEqual(0, SelectedCount(), "player two starts with cards already selected");

            foreach (var card in Cards().Where(card => !IsCollector(card)).Skip(40).Take(30)) Tap(card);
            var chosenTwo = SelectedTitles();
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            var dealtTwo = DealtTitles("Player2DeckCards");
            yield return WaitForScene("Game");
            Assert.AreEqual(30, dealtTwo.Length, "player two does not play 30 cards");
            CollectionAssert.AreEquivalent(changed, dealtOne, "player one does not play the cards chosen");
            CollectionAssert.AreEquivalent(chosenTwo, dealtTwo, "player two does not play the cards chosen");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Retour_FromPlayerOne_AfterPlayerTwo_LeavesNoCardChosen()
        {
            yield return EnterDeckChoice();
            foreach (var card in Cards().Where(card => !IsCollector(card)).Take(30)) Tap(card);
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return Frames(3);
            ButtonCalling("Back").onClick.Invoke();
            yield return Frames(3);

            ButtonCalling("Back").onClick.Invoke();
            yield return null;
            Assert.AreEqual(0, Cards().Length, "the second Retour did not go back to the menu");
            yield return Click("Choix des cartes");
            Assert.AreEqual(0, SelectedCount(), "the cards of a choice that was left are still chosen");
            foreach (var card in Cards().Where(card => !IsCollector(card)).Take(30)) Tap(card);
            Assert.AreEqual(30, SelectedCount());
            Assert.AreEqual(0, OpenWindowCount(), "the cards of a choice that was left are still counted");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_WarningOfMissingCards_AgreesWithTheirNumber()
        {
            yield return EnterDeckChoice();
            var cards = Cards().Where(card => !IsCollector(card)).Take(29).ToArray();
            foreach (var card in cards.Take(28)) Tap(card);
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return null;
            CollectionAssert.Contains(WindowTexts(), "Tu dois avoir 30 cartes !\n 2 cartes restantes à choisir !");
            yield return CloseWarning();

            Tap(cards[28]);
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return null;
            CollectionAssert.Contains(WindowTexts(), "Tu dois avoir 30 cartes !\n 1 carte restante à choisir !");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ThirtyFirstCard_IsRefusedWithAWarning()
        {
            yield return EnterDeckChoice();
            var cards = Cards().Where(card => !IsCollector(card)).Take(31).ToArray();
            foreach (var card in cards.Take(30)) Tap(card);
            yield return null;
            Assert.AreEqual(0, OpenWindowCount(), "a warning opened before the limit");

            Tap(cards[30]);
            yield return null;

            Assert.AreEqual(1, OpenWindowCount(), "no warning for the 31st card");
            Assert.AreEqual(30, SelectedCount(), "the 31st card stayed selected");
            Assert.IsTrue(IsSelected(cards[0]), "the first card chosen was dropped");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_SixthCollectorCard_IsRefusedWithAWarning()
        {
            yield return EnterDeckChoice();
            var collectors = Cards().Where(IsCollector).Take(6).ToArray();
            Assert.AreEqual(6, collectors.Length, "setup: not enough collector cards");
            foreach (var card in collectors) Tap(card);
            yield return null;

            Assert.AreEqual(1, OpenWindowCount(), "no warning for the 6th collector card");
            Assert.AreEqual(5, SelectedCount(), "the 6th collector card stayed selected");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardsAndButtonsBehindAWarning_WaitForItsAnswer()
        {
            yield return EnterDeckChoice();
            var card = Cards().First(each => !IsCollector(each));
            ButtonCalling("CheckPlayerCards").onClick.Invoke();  // no card chosen: the game warns
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "setup: the warning did not open");

            Tap(card);
            Assert.IsFalse(IsSelected(card), "a card behind the warning was chosen");
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "the button behind the warning opened a second one");
            ButtonCalling("Back").onClick.Invoke();
            yield return null;
            Assert.Greater(Cards().Length, 0, "Retour left the screen behind the warning");

            ((Component)Object.FindFirstObjectByType(FindType("OpenDialogWindow"))).GetComponentsInChildren<Button>()
                .First().onClick.Invoke();
            yield return null;
            Tap(card);
            Assert.IsTrue(IsSelected(card), "the card did not answer once the warning was closed");
            ButtonCalling("Back").onClick.Invoke();
            yield return null;
            Assert.AreEqual(0, Cards().Length, "Retour did not answer once the warning was closed");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Cards_CanBeChosen_AfterAGameThatOrderedCards()
        {
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            yield return Click("Jouer", "Deux joueurs", "Aléatoire");
            yield return WaitForScene("Game");
            yield return new WaitForSeconds(3f);  // the cards are dealt
            yield return OrderTwoCards();

            yield return EnterDeckChoice("MainScreen");  // as the end of a game does
            var card = Cards().First(each => !IsCollector(each));
            Tap(card);

            Assert.IsTrue(IsSelected(card), "the card shows an order number instead of being selected");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_AfterTheTutorial_BothPlayers_GetTheSameListsAndRandomDecksAsBefore()
        {
            var (before, after) = (new List<string>(), new List<string>());
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            var decks = Decks();
            decks.GetType().GetMethod("ResetDeckPools").Invoke(decks, null);  // they outlive the scenes: as at the start of the game
            yield return Click("Jouer", "Deux joueurs", "Choix des cartes");
            yield return ReadBothLists(before);
            yield return PlayRandomDecks(before);

            yield return SceneManager.LoadSceneAsync("MainScreen", LoadSceneMode.Single);  // as the end of a game does
            yield return WaitForScene("MainScreen");
            yield return Click("Jouer", "Un joueur", "Tutoriel");
            yield return WaitForScene("TutoPlayerGame");
            yield return new WaitForSeconds(3f);  // the cards are dealt
            var loop = Object.FindFirstObjectByType(FindType("OnePlayer.TutoPlayerGameLoop"));
            loop.GetType().GetMethod("OnBackPressed", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(loop, new[] { Activator.CreateInstance(FindType("JDG.Domain.Events.BackButtonPressedEvent")) });
            yield return null;
            yield return Click("Oui");
            yield return WaitForScene("MainScreen");

            yield return Click("Jouer", "Deux joueurs", "Choix des cartes");
            yield return ReadBothLists(after);
            yield return PlayRandomDecks(after);
            CollectionAssert.AreEqual(before, after);
        }

        /// <summary>The titles player one can choose among, then those of player two.</summary>
        private static IEnumerator ReadBothLists(List<string> titles)
        {
            titles.AddRange(Cards().Select(card => "list 1: " + ShownTitle(card)));
            foreach (var card in Cards().Where(card => !IsCollector(card)).Take(30)) Tap(card);
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return Frames(3);
            titles.AddRange(Cards().Select(card => "list 2: " + ShownTitle(card)));
        }

        /// <summary>Starts a game with "Aléatoire", always with the same draws, and reads the two decks.</summary>
        private static IEnumerator PlayRandomDecks(List<string> titles)
        {
            yield return SceneManager.LoadSceneAsync("MainScreen", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            yield return Click("Jouer", "Deux joueurs");
            UnityEngine.Random.InitState(20261226);
            ButtonCalling("RandomDeck").onClick.Invoke();
            titles.AddRange(DealtTitles("Player1DeckCards").Select(title => "deck 1: " + title));            titles.AddRange(DealtTitles("Player2DeckCards").Select(title => "deck 2: " + title));
            yield return WaitForScene("Game");
        }

        private static string Title(object card) => (string)card.GetType().GetProperty("Title").GetValue(card);

        private static string ShownTitle(Component card)
        {
            var display = card.GetComponent(FindType("CardDisplay"));
            return Title(display.GetType().GetProperty("Card").GetValue(display));
        }

        private static object Decks()
        {
            var choice = Object.FindFirstObjectByType(FindType("Menu.CardChoice"), FindObjectsInactive.Include);
            return choice.GetType()
                .GetField("_deckManagementService", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(choice);
        }

        private static string[] DealtTitles(string deck)
        {
            var decks = Decks();
            return ((IEnumerable)decks.GetType().GetProperty(deck).GetValue(decks)).Cast<object>().Select(Title).ToArray();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ChosenDecks_AreShuffled_BeforeTheGame()
        {
            yield return EnterDeckChoice();
            string[] ChooseThirty()
            {
                var cards = Cards().Where(card => !IsCollector(card)).Take(30).ToArray();
                foreach (var card in cards) Tap(card);
                return cards.Select(ShownTitle).ToArray();
            }

            UnityEngine.Random.InitState(20261225);
            var chosenOne = ChooseThirty();
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            var dealtOne = DealtTitles("Player1DeckCards");
            yield return Frames(3);
            var chosenTwo = ChooseThirty();
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            var dealtTwo = DealtTitles("Player2DeckCards");            yield return WaitForScene("Game");

            CollectionAssert.AreEquivalent(chosenOne, dealtOne, "player one does not play the cards chosen");
            CollectionAssert.AreEquivalent(chosenTwo, dealtTwo, "player two does not play the cards chosen");
            CollectionAssert.AreNotEqual(chosenOne, dealtOne, "player one's deck is in the order of the list");
            CollectionAssert.AreNotEqual(chosenTwo, dealtTwo, "player two's deck is in the order of the list");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ListOfCards_EndsAtItsLastCard()
        {
            yield return EnterDeckChoice();
            AssertTheListFitsItsCards("player one");

            foreach (var card in Cards().Where(card => !IsCollector(card)).Take(30)) Tap(card);
            Cards()[0].GetComponentInParent<ScrollRect>().horizontalNormalizedPosition = 1f;  // player one stops at the end of the list
            yield return null;
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return Frames(3);
            AssertTheListFitsItsCards("player two");

            // a drag to the very end: the list comes to rest there, not a little before
            var scroll = Cards()[0].GetComponentInParent<ScrollRect>();
            scroll.horizontalNormalizedPosition = 1f;
            ExecuteEvents.Execute(scroll.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.endDragHandler);
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.AreEqual(Corners((RectTransform)scroll.transform)[2].x, Corners(scroll.content)[2].x, 1f, "the list rests before its end");
        }

        /// <summary>The list keeps its left edge, and nothing follows the last one.</summary>
        private static void AssertTheListFitsItsCards(string who)
        {
            var cards = Cards();
            var list = (RectTransform)cards[0].transform.parent;
            var first = Corners((RectTransform)cards[0].transform);
            var last = Corners((RectTransform)cards[cards.Length - 1].transform);
            var cell = first[2].x - first[0].x;

            Assert.AreEqual(-600f, list.anchoredPosition.x - list.pivot.x * list.rect.width, 1f, $"{who}: the list opens shifted");
            Assert.AreEqual(last[2].x, Corners(list)[2].x, cell, $"{who}: the list goes on after its last card");
        }

        private static Vector3[] Corners(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return corners;
        }

        private static IEnumerator EnterDeckChoice(string from = "_preload")  // goes to the menu by itself
        {
            yield return SceneManager.LoadSceneAsync(from, LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            yield return Click("Jouer", "Deux joueurs", "Choix des cartes");
            Assert.Greater(Cards().Length, 30, "setup: the list of cards is not shown");
        }

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(name, SceneManager.GetActiveScene().name, "setup: scene did not load");
            yield return Frames(30);
        }

        private static IEnumerator Click(params string[] labels)
        {
            foreach (var label in labels)
            {
                var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(each =>
                    each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                        .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() == label));
                Assert.IsNotNull(button, $"setup: no button '{label}'");
                button.onClick.Invoke();
                yield return new WaitForSeconds(1f);
            }
        }

        /// <summary>The window of the game that orders cards, with two cards of a deck: both are chosen, then OK.</summary>
        private static IEnumerator OrderTwoCards()
        {
            var side = Object.FindFirstObjectByType(FindType("PlayerCards"));
            var deck = (IList)side.GetType().GetField("Deck").GetValue(side);
            var cards = (IList)Activator.CreateInstance(deck.GetType());
            cards.Add(deck[0]);
            cards.Add(deck[1]);
            var config = FindType("CardSelectorConfig").GetConstructors().Single()
                .Invoke(new object[] { "Test", cards, true, false, false, null, null, null, null, null, 2, true });
            var canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .First(each => each.isRootCanvas && each.renderMode == RenderMode.ScreenSpaceOverlay).transform;
            var selector = Object.FindFirstObjectByType(FindType("CardSelector"));
            selector.GetType().GetMethod("CreateCardSelection").Invoke(selector, new object[] { canvas, config });
            yield return Frames(2);

            var window = (Component)Object.FindFirstObjectByType(FindType("OpenDialogWindow"));
            var shown = window.GetComponentsInChildren(FindType("OnHover"));
            Assert.AreEqual(2, shown.Length, "setup: the window does not show its two cards");
            foreach (var card in shown) Tap(card);
            window.GetComponentsInChildren<Button>().Single().onClick.Invoke();
            yield return Frames(2);
            Assert.AreEqual(0, OpenWindowCount(), "setup: the window did not close");
        }

        private static IEnumerator Frames(int count)
        {
            for (var frame = 0; frame < count; frame++) yield return null;
        }

        /// <summary>The cards of the list, in the order they are shown.</summary>
        private static Component[] Cards() => Object.FindObjectsByType(FindType("OnHover"), FindObjectsSortMode.None)
            .Cast<Component>()
            .OrderBy(card => card.transform.GetSiblingIndex())
            .ToArray();

        private static bool IsCollector(Component hover)
        {
            var display = hover.GetComponent(FindType("CardDisplay"));
            var card = display.GetType().GetProperty("Card").GetValue(display);
            return (bool)card.GetType().GetProperty("Collector").GetValue(card);
        }

        private static bool IsSelected(Component hover) =>
            (bool)hover.GetType().GetProperty("IsSelected").GetValue(hover);

        private static int SelectedCount() => Cards().Count(IsSelected);

        private static string[] SelectedTitles() => Cards().Where(IsSelected).Select(ShownTitle).ToArray();

        private static Component Window() => (Component)Object.FindFirstObjectByType(FindType("OpenDialogWindow"));

        private static string[] WindowTexts() => Window().GetComponentsInChildren<Graphic>()
            .Select(graphic => graphic.GetType().GetProperty("text")?.GetValue(graphic) as string).ToArray();

        private static IEnumerator CloseWarning()
        {
            Window().GetComponentsInChildren<Button>().First().onClick.Invoke();
            yield return null;
        }

        private static void Tap(Component card) => ExecuteEvents.Execute(card.gameObject,
            new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);

        private static Button ButtonCalling(string method) =>
            Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .Single(button => Enumerable.Range(0, button.onClick.GetPersistentEventCount())
                    .Any(index => button.onClick.GetPersistentMethodName(index) == method));

        private static int OpenWindowCount() =>
            Object.FindObjectsByType(FindType("OpenDialogWindow"), FindObjectsSortMode.None).Length;

        private static Type FindType(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name)).FirstOrDefault(type => type != null);
    }
}
