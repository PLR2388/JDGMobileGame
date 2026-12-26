using System;
using System.Collections;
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
            if (SceneManager.GetActiveScene().name == "MainScreen" && Cards().Length > 0) ButtonCalling("Back").onClick.Invoke();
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
        public IEnumerator test_ChosenDecks_AreShuffled_BeforeTheGame()
        {
            yield return EnterDeckChoice();
            var choice = Object.FindFirstObjectByType(FindType("Menu.CardChoice"));
            var decks = choice.GetType()
                .GetField("_deckManagementService", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(choice);
            string Title(object card) => (string)card.GetType().GetProperty("Title").GetValue(card);
            string[] Dealt(string deck) =>
                ((IEnumerable)decks.GetType().GetProperty(deck).GetValue(decks)).Cast<object>().Select(Title).ToArray();
            string[] ChooseThirty()
            {
                var cards = Cards().Where(card => !IsCollector(card)).Take(30).ToArray();
                foreach (var card in cards) Tap(card);
                return cards.Select(card =>
                {
                    var display = card.GetComponent(FindType("CardDisplay"));
                    return Title(display.GetType().GetProperty("Card").GetValue(display));
                }).ToArray();
            }

            UnityEngine.Random.InitState(20261225);
            var chosenOne = ChooseThirty();
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            var dealtOne = Dealt("Player1DeckCards");
            yield return Frames(3);
            var chosenTwo = ChooseThirty();
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            var dealtTwo = Dealt("Player2DeckCards");  // at once: the game then draws from it
            yield return WaitForScene("Game");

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
