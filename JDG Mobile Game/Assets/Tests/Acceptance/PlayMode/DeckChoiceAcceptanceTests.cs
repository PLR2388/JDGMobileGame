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
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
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
            FindType("DisplayCards").GetProperty("CardToHighlight").SetValue(null, null);
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ChosenCard_IsMarkedByMoreThanItsHue()
        {
            yield return EnterDeckChoice();
            foreach (var card in new[] { Cards().First(IsCollector), Cards().First(each => !IsCollector(each)) })
            {
                Assert.IsFalse(IsMarked(card), "a card that is not chosen is marked");
                Tap(card);
                Assert.IsTrue(IsMarked(card), $"the chosen card is only green (collector: {IsCollector(card)})");
                Assert.AreEqual(Color.green, card.GetComponent<Image>().color, "the chosen card is not green");
                Assert.IsFalse(Mark(card).GetComponentsInChildren<Graphic>().Any(each => each.raycastTarget), "the mark keeps the touches from the card");
                Tap(card);
                Assert.IsFalse(IsMarked(card), "the card is still marked once put back");
                Tap(card);
            }
            ButtonCalling("CheckPlayerCards").onClick.Invoke();  // refused: the warning leaves the choice as it is
            yield return null;
            yield return CloseWarning();
            Assert.AreEqual(2, Cards().Count(IsMarked));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_OrderNumber_AndMark_LeaveTheCardWithItsWindow([Values("OkButton", "NegativeButton")] string closedBy)
        {
            yield return EnterRandomGame();
            var cards = Deck(0).Take(2).ToArray();
            yield return OpenOrderWindow(cards);
            foreach (var card in Cards()) Tap(card);
            CollectionAssert.AreEqual(new[] { "1", "2" }, Cards().Select(Number), "setup: the cards are not numbered");
            Assert.IsTrue(Cards().All(IsMarked), "a numbered card is not marked");
            yield return CloseOrderWindow(closedBy);

            yield return OpenOrderWindow(cards);
            CollectionAssert.AreEqual(new[] { "", "" }, Cards().Select(Number), "the numbers of the window before are still shown");
            Assert.IsFalse(Cards().Any(IsMarked), "the cards of the window before are still marked");
            Assert.IsFalse(Cards().Any(card => card.GetComponent<Image>().color == Color.green), "the cards of the window before are still green");
            yield return CloseOrderWindow("NegativeButton");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_OrderNumber_IsNotGivenToTheSameCardOfTheOtherPlayer()
        {
            yield return EnterRandomGame();
            var mine = Deck(0).First(card => Deck(1).Any(other => Title(other) == Title(card)));
            var theirs = Deck(1).First(card => Title(card) == Title(mine));
            yield return OpenOrderWindow(mine, theirs);

            Tap(Cards()[0]);
            CollectionAssert.AreEqual(new[] { "1", "" }, Cards().Select(Number));
            Assert.AreEqual(1, Cards().Count(IsMarked), "marked cards");
            Assert.AreEqual(1, Cards().Count(card => card.GetComponent<Image>().color == Color.green), "green cards");
            yield return CloseOrderWindow("NegativeButton");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_PulsedTarget_ShowsThatItIsChosen()
        {
            yield return EnterRandomGame();
            var cards = Deck(0).Take(2).ToArray();
            FindType("DisplayCards").GetProperty("CardToHighlight").SetValue(null, Title(cards[0]));
            yield return OpenOrderWindow(cards);
            var target = Cards()[0];
            var image = target.GetComponent<Image>();
            IEnumerator Watch(List<(Color colour, bool marked)> seen)
            {
                for (var until = Time.time + 1.2f; Time.time < until;)
                {
                    yield return null;
                    seen.Add((image.color, IsMarked(target)));
                }
            }

            var (before, chosen, after) = (new List<(Color colour, bool marked)>(), new List<(Color colour, bool marked)>(), new List<(Color colour, bool marked)>());
            yield return Watch(before);
            Assert.AreEqual(2, before.Select(each => each.colour).Distinct().Count(), "setup: the target does not pulse");
            Assert.IsFalse(before.Any(each => each.marked), "the target looks chosen while it pulses");
            Tap(target);
            yield return Watch(chosen);
            Assert.IsTrue(chosen.All(each => each.marked && each.colour == Color.green), "the chosen target does not look chosen");
            Tap(target);
            yield return Watch(after);
            Assert.AreEqual(2, after.Select(each => each.colour).Distinct().Count(), "the target does not pulse once put back");
            Assert.IsFalse(after.Any(each => each.marked), "the target looks chosen once put back");
            yield return CloseOrderWindow("NegativeButton");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ListOfTheOtherPlayer_OpensAtItsFirstCard_EvenRightAfterASwipe([Values("CheckPlayerCards", "Back")] string button)
        {
            yield return EnterDeckChoice();
            foreach (var card in Cards().Where(card => !IsCollector(card)).Take(30)) Tap(card);
            if (button == "Back")
            {
                ButtonCalling("CheckPlayerCards").onClick.Invoke();
                yield return Frames(3);
            }

            var list = Cards()[0].GetComponentInParent<ScrollRect>();
            list.horizontalNormalizedPosition = 0.503f;
            yield return null;
            list.velocity = new Vector2(-2000f, 0f);
            ExecuteEvents.Execute(list.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.endDragHandler);
            yield return null;
            ButtonCalling(button).onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.AreEqual(0f, list.horizontalNormalizedPosition, 0.001f, "the swipe of one player moves the list of the other");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ListOfCards_LooksTheSame_OnEveryScreen()
        {
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (800, 480), (2340, 1080), (2400, 1080), (2560, 1600) })
            {
                yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
                yield return WaitForScene("MainScreen");
                using var screen = new ScreenPicture(width, height);
                yield return null;
                yield return Click("Jouer", "Deux joueurs", "Choix des cartes");
                var first = Corners((RectTransform)Cards()[0].transform);
                var second = Corners((RectTransform)Cards()[1].transform);
                var view = Corners((RectTransform)Cards()[0].GetComponentInParent<ScrollRect>().transform);
                var size = first[2] - first[0];
                Debug.Log($"[list] {width}x{height}: card {size.x:0}x{size.y:0}, one card every {second[0].x - first[0].x:0}, view {view[2].x - view[0].x:0}x{view[2].y - view[0].y:0}");
                var share = size.x / (second[0].x - first[0].x);
                if (Mathf.Abs(share - 0.459f) > 0.01f) wrong.Add($"{width}x{height}: a card takes {share:P0} of its place, 46 % at 2400x1080");
                if (Mathf.Abs(size.x / size.y - 300f / 415f) > 0.005f) wrong.Add($"{width}x{height}: a card is {size.x / size.y:0.000} wide for 1 high, its scan 0.723");
                if (first[0].y < view[0].y || first[2].y > view[2].y) wrong.Add($"{width}x{height}: the cards are cut");
                ButtonCalling("Back").onClick.Invoke();
                yield return null;
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_WindowOfCards_LooksTheSame_OnEveryScreen_EachTimeItOpens()
        {
            yield return EnterRandomGame();
            var shown = Deck(0).Take(2).ToArray();
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (2340, 1080), (800, 480), (2560, 1600), (2340, 1080) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                yield return OpenOrderWindow(shown);
                var window = Corners((RectTransform)Window().transform.GetChild(0));
                if (window[0].x < 0f || window[0].y < 0f || window[2].x > width || window[2].y > height) wrong.Add($"{width}x{height}: the window is out of the screen");
                foreach (var card in Cards().Select(card => Corners((RectTransform)card.transform)))
                {
                    var share = (card[2].x - card[0].x) / (window[2].x - window[0].x);
                    if (Mathf.Abs(share - 0.2435f) > 0.005f) wrong.Add($"{width}x{height}: a card takes {share:P1} of the window, 24.4 % at 2340x1080");
                    var shape = (card[2].x - card[0].x) / (card[2].y - card[0].y);
                    if (Mathf.Abs(shape - 300f / 415f) > 0.005f) wrong.Add($"{width}x{height}: a card is {shape:0.000} wide for 1 high, its scan 0.723");
                    if (card[0].y < window[0].y || card[2].y > window[2].y) wrong.Add($"{width}x{height}: a card is out of the window");
                }
                yield return CloseOrderWindow("NegativeButton");
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_WindowOfCards_HasOneBackground_WhateverTheNumberOfItsCards()
        {
            yield return EnterRandomGame();
            foreach (var count in new[] { 1, 2, 3, 5 })
            {
                yield return OpenOrderWindow(Deck(0).Take(count).ToArray());
                var panel = Window().GetComponentInChildren<ScrollRect>();
                var backgrounds = panel.GetComponentsInChildren<Image>()
                    .Where(image => image.enabled && image.GetComponentInParent(FindType("OnHover")) == null && image.GetComponentInParent<Scrollbar>() == null);
                CollectionAssert.AreEqual(new[] { panel.name }, backgrounds.Select(image => image.name).ToArray(), $"backgrounds behind {count} cards");
                yield return CloseOrderWindow("NegativeButton");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_WindowOfCards_OpensAtItsFirstCard_WithAScrollBarOnlyWhenItScrolls()
        {
            yield return EnterRandomGame();
            using var screen = new ScreenPicture(2340, 1080);
            yield return null;
            foreach (var count in new[] { 1, 3, 4, 5 })
            {
                yield return OpenOrderWindow(Deck(0).Take(count).ToArray());
                yield return Frames(2);
                var panel = Window().GetComponentInChildren<ScrollRect>();
                var bar = panel.horizontalScrollbar;
                var first = Corners((RectTransform)Cards()[0].transform);
                Assert.GreaterOrEqual(first[0].x, Corners((RectTransform)panel.transform)[0].x - 1f, $"the first of {count} cards is cut");
                Assert.AreEqual(count > 3, bar.gameObject.activeInHierarchy, $"the scroll bar under {count} cards");
                if (count <= 3) Assert.AreEqual(0f, panel.content.anchoredPosition.x, 0.01f, $"{count} cards are not in the middle");
                else
                {
                    Assert.Less(bar.size, 1f, "the handle fills its bar");
                    Assert.IsTrue(bar.GetComponentsInChildren<Image>().All(image => !image.maskable), "the panel cuts its bar off");
                    var (place, window) = (Corners((RectTransform)bar.transform), Corners((RectTransform)panel.transform.parent));
                    Assert.IsTrue(place[0].x > window[0].x && place[2].x < window[2].x, "the bar is wider than the window");
                    Assert.LessOrEqual(place[2].y, first[0].y, "the bar covers the cards");
                    foreach (var button in Window().GetComponentsInChildren<Button>())
                        Assert.GreaterOrEqual(place[0].y, Corners((RectTransform)button.transform)[2].y, $"the bar covers {button.name}");
                }
                yield return CloseOrderWindow("NegativeButton");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ListOfCards_OpensAtItsFirstCard_EachTime()
        {
            yield return EnterDeckChoice();
            var list = Cards()[0].GetComponentInParent<ScrollRect>();
            var place = Cards()[0].transform.position.x;
            Assert.AreEqual(0f, list.horizontalNormalizedPosition, 0.001f, "the first opening");

            foreach (var at in new[] { 1f, 0.503f })
            {
                list.horizontalNormalizedPosition = at;
                yield return null;
                list.velocity = new Vector2(-2000f, 0f);
                ExecuteEvents.Execute(list.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.endDragHandler);
                yield return null;
                ButtonCalling("Back").onClick.Invoke();
                yield return null;
                yield return Click("Choix des cartes");
                Assert.AreEqual(0f, list.horizontalNormalizedPosition, 0.001f, $"the list opens where it was left, at {at}");
                Assert.AreEqual(place, Cards()[0].transform.position.x, 1f, "the first card is not where the first opening shows it");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_SlidersOfTheOptions_HaveAHandle_ThatCoversTheirEnds()
        {
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            yield return Click("Options");
            var sliders = Object.FindObjectsByType<Slider>(FindObjectsSortMode.None);
            Assert.AreEqual(2, sliders.Length, "setup: the sliders of the options");
            foreach (var slider in sliders)
            {
                var chosen = slider.value;
                Assert.IsNotNull(slider.handleRect, $"{slider.name} has no handle");
                Assert.AreSame(slider.handleRect.GetComponent<Image>(), slider.targetGraphic, $"{slider.name}: the handle does not answer the finger");
                var track = Corners((RectTransform)slider.transform.Find("Background"));
                foreach (var value in new[] { 0f, 1f })
                {
                    slider.value = value;
                    yield return null;
                    Assert.AreEqual(value, slider.value);
                    var handle = Corners(slider.handleRect);
                    var fill = Corners(slider.fillRect);
                    var end = value == 0f ? track[0].x : track[2].x;
                    Assert.IsTrue(handle[0].x <= end && end <= handle[2].x, $"{slider.name} at {value}: the end of the track is beside the handle");
                    Assert.IsTrue(handle[0].x <= fill[2].x && fill[2].x <= handle[2].x, $"{slider.name} at {value}: the end of the black part is beside the handle");
                    Assert.AreEqual(handle[2].x - handle[0].x, handle[2].y - handle[0].y, 1.5f, $"{slider.name}: the handle is not round");
                }
                slider.value = chosen;  // the options outlive the scene
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Menus_FitInTheScreen_LongOnesToo()
        {
            yield return EnterDeckChoice();
            var photo = Object.FindObjectsByType<Image>(FindObjectsSortMode.None)
                .Single(image => image.name == "Background" && image.transform.parent.GetComponent<Canvas>() != null);
            var choice = photo.GetComponentsInChildren<Transform>(true).Single(each => each.name == "ChoiceMenu");
            var shown = photo.GetComponentsInChildren<Button>(true).Where(button => button.gameObject.activeSelf).Cast<Component>()
                .Concat(photo.GetComponentsInChildren<Text>(true).Where(text => text.GetComponentInParent<Button>(true) == null && !text.transform.IsChildOf(choice)))
                .Append(choice.GetComponentsInChildren<Text>().Single(text => text.text.StartsWith("Choix des cartes du joueur", StringComparison.Ordinal)))
                .ToArray();
            Assert.Greater(shown.Length, 20, "setup: the buttons and the labels of the menus");
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (800, 480), (1920, 1080), (2340, 1080), (2400, 1080), (2520, 1080) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return Frames(2);
                foreach (var each in shown)
                {
                    var corners = Corners((RectTransform)each.transform);
                    if (corners[0].y < 0f || corners[2].y > height)
                        wrong.Add($"{width}x{height}: {each.transform.parent.name}/{each.name} goes from {corners[0].y:0} to {corners[2].y:0}");
                }
                ButtonCalling("CheckPlayerCards").onClick.Invoke();
                yield return null;
                var window = Corners((RectTransform)Window().transform.GetChild(0));
                if (Mathf.Abs((window[2].x - window[0].x) / width - 0.419f) > 0.01f) wrong.Add($"{width}x{height}: the warning is {window[2].x - window[0].x:0} wide, 42 % of the screen at 2340x1080");
                yield return CloseWarning();
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_LabelsOfTheMenus_CanBeReadOverThePhoto()
        {
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            var photo = Object.FindObjectsByType<Image>(FindObjectsSortMode.None)
                .Single(image => image.name == "Background" && image.transform.parent.GetComponent<Canvas>() != null);
            var labels = photo.GetComponentsInChildren<Text>(true).Where(text => text.GetComponentInParent<Button>(true) == null).ToArray();
            Assert.Greater(labels.Length, 10, "setup: labels of the menus");
            CollectionAssert.IsEmpty(labels.Where(text => text.color != Color.black).Select(text => text.name), "labels that are not black");

            using var screen = new ScreenPicture(2340, 1080);
            foreach (var graphic in photo.GetComponentsInChildren<Graphic>(true)) graphic.enabled = graphic == photo;
            yield return null;
            var picture = screen.Take();
            var lowest = ScreenPicture.LowestContrast(picture, new Rect(0, 0, picture.width, picture.height), Color.black);
            Object.Destroy(picture);
            Assert.GreaterOrEqual(lowest, 4.5f, "black on the darkest part of the photo");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_DeckToTest_LeavesTheMenuItsCards()
        {
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            var decks = Decks();
            int[] Offered() => new[] { "Deck1AllCards", "Deck2AllCards" }
                .Select(list => ((ICollection)decks.GetType().GetProperty(list).GetValue(decks)).Count).ToArray();
            decks.GetType().GetMethod("ResetDeckPools").Invoke(decks, null);  // they outlive the scenes: as at the start of the game
            var before = Offered();

            var choice = Object.FindFirstObjectByType(FindType("Menu.CardChoice"), FindObjectsInactive.Include);
            choice.GetType().GetMethod("DeckToTest").Invoke(choice, null);
            var after = Offered();
            yield return WaitForScene("Game");
            CollectionAssert.AreEqual(before, after, "the cards of the test decks left the menu");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_PlayerTwo_StartsWithTheSameList_AndNoCardSelected()
        {
            yield return EnterDeckChoice();
            var shown = Cards().Length;
            var decks = Decks();
            Assert.AreEqual(((ICollection)decks.GetType().GetProperty("Deck1AllCards").GetValue(decks)).Count, shown, "a card of the game is not on offer");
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
            var begun = SelectedTitles();
            Assert.AreEqual(4, begun.Length, "setup: player two did not select 4 cards");

            ButtonCalling("Back").onClick.Invoke();
            yield return Frames(3);
            CollectionAssert.AreEqual(chosen, SelectedTitles(), "player one does not find the cards chosen");
            Assert.IsTrue(Cards().All(card => IsSelected(card) == (card.GetComponent<Image>().color == Color.green)),
                "the green cards are not the chosen ones");
            Assert.IsTrue(Cards().All(card => IsSelected(card) == IsMarked(card)), "the marked cards are not the chosen ones");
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
            CollectionAssert.AreEqual(begun, SelectedTitles(), "player two does not find the cards already chosen");

            var others = Cards().Where(card => !IsCollector(card)).Skip(40).Take(27).ToArray();
            foreach (var card in others) Tap(card);
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "the cards player two had chosen are not counted");
            Assert.AreEqual(30, SelectedCount(), "the 31st card stayed selected");
            yield return CloseWarning();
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
            foreach (var card in Cards().Take(3)) Tap(card);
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
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return Frames(3);
            Assert.AreEqual(0, SelectedCount(), "the cards player two had chosen before the choice was left are still chosen");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_WarningOfMissingCards_AgreesWithTheirNumber()
        {
            yield return EnterDeckChoice();
            var cards = Cards().Where(card => !IsCollector(card)).Take(29).ToArray();
            foreach (var card in cards.Take(28)) Tap(card);
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return null;
            CollectionAssert.Contains(WindowTexts(), "Tu dois avoir 30 cartes !\n2 cartes restantes à choisir !");
            yield return CloseWarning();

            Tap(cards[28]);
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return null;
            CollectionAssert.Contains(WindowTexts(), "Tu dois avoir 30 cartes !\n1 carte restante à choisir !");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_BackKey_DoesWhatRetourDoes_OnEachScreenOfTheMenus(
            [Values("Crédit", "Options", "Jouer", "Jouer > Un joueur", "Jouer > Deux joueurs")] string way)
        {
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            var first = ScreenShown();
            PressBackKey();
            yield return null;
            Assert.AreEqual(first, ScreenShown(), "the Back key left the first screen, which has no \"Retour\"");

            var labels = way.Split(new[] { " > " }, StringSplitOptions.None).Select(label => Label(label)).ToArray();
            yield return Click(labels.Take(labels.Length - 1).ToArray());
            var before = ScreenShown();
            yield return Click(labels.Last());
            Assert.AreNotEqual(before, ScreenShown(), "setup: the screen did not open");

            PressBackKey();
            yield return null;
            Assert.AreEqual(before, ScreenShown(), "the Back key did not go back one screen");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_BackKey_DoesWhatRetourDoes_AtBothStepsOfTheChoice_AndNothingBehindAWarning()
        {
            yield return EnterDeckChoice();
            var cards = Cards().Where(card => !IsCollector(card)).Take(30).ToArray();
            Tap(cards[0]);
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "setup: the warning did not open");
            PressBackKey();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "the Back key closed the warning, or opened another one");
            Assert.AreEqual(1, SelectedCount(), "the Back key acted behind the warning");
            yield return CloseWarning();

            foreach (var card in cards.Skip(1)) Tap(card);
            var chosen = SelectedTitles();
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return Frames(3);
            Assert.AreEqual(0, SelectedCount(), "setup: player two did not start to choose");
            PressBackKey();
            yield return Frames(3);
            CollectionAssert.AreEqual(chosen, SelectedTitles(), "the Back key of player two does not bring back the cards of player one");

            PressBackKey();
            yield return null;
            Assert.AreEqual("TwoPlayerScreen", ScreenShown(), "the Back key of player one did not leave the choice");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Menus_LoadWithoutAWarningOfTheirScope()
        {
            var written = new List<string>();
            void Write(string message, string stack, LogType type)
            {
                if (type != LogType.Log && message.StartsWith("MainScreenScope", StringComparison.Ordinal)) written.Add(message);
            }
            UnityEngine.Application.logMessageReceived += Write;
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            UnityEngine.Application.logMessageReceived -= Write;
            CollectionAssert.IsEmpty(written);
        }

        /// <summary>What the Back key of Android does; a test cannot press the key itself.</summary>
        private static void PressBackKey()
        {
            var type = FindType("Menu.MenuBackKey");
            Assert.IsNotNull(type, "nothing in the menus listens to the Back key");
            type.GetMethod("GoBack").Invoke(Object.FindObjectsByType(type, FindObjectsSortMode.None).Single(), null);
        }

        /// <summary>The name of the screen of the menus that is shown.</summary>
        private static string ScreenShown() => string.Join(", ", new[]
            {
                "StartScreen", "CreditScreen", "OptionScreen", "GameModeScreen", "OnePlayerScreen", "TwoPlayerScreen", "ChoiceMenu"
            }.Where(screen => Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(each => each.name == screen && each.parent != null && each.parent.name == "Background")));

        /// <summary>The credits are found by the start of their name: singular or plural is not what this checks.</summary>
        private static string Label(string label) => label != "Crédit" ? label : Object.FindObjectsByType<Graphic>(FindObjectsSortMode.None)
            .Select(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim())
            .First(text => text != null && text.StartsWith(label, StringComparison.Ordinal));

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
            Time.captureDeltaTime = 1f / 30f;  // no part of this test is about time; TearDown puts it back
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
        public IEnumerator test_Commencer_StaysOnPlayerTwo_UntilTheBoardAppears_AndStartsOneGame()
        {
            yield return EnterDeckChoice();
            void ChooseThirty()
            {
                foreach (var card in Cards().Where(card => !IsCollector(card)).Take(30).ToArray()) Tap(card);
            }
            ChooseThirty();
            ButtonCalling("CheckPlayerCards").onClick.Invoke();
            yield return Frames(3);
            ChooseThirty();
            var start = ButtonCalling("CheckPlayerCards");
            var back = ButtonCalling("Back");
            var list = Cards()[0].GetComponentInParent<ScrollRect>();
            var before = string.Join("|", ScreenTexts());
            StringAssert.Contains("Choix des cartes du joueur 2", before, "setup: player two does not choose");
            StringAssert.Contains("Commencer", before, "setup: player two does not choose");
            var firstCard = ShownTitle(Cards()[0]);
            var games = CountTheGamesThatStart();

            start.onClick.Invoke();
            var dealt = DealtTitles("Player2DeckCards");
            start.onClick.Invoke();
            back.onClick.Invoke();
            Tap(Cards()[0]);
            Assert.AreEqual(0, SelectedCount(), "a card is chosen while the board loads");
            CollectionAssert.AreEqual(dealt, DealtTitles("Player2DeckCards"), "the second press dealt again");
            var shown = new HashSet<string>();
            for (var until = Time.realtimeSinceStartup + SceneTimeoutSeconds; list != null && Time.realtimeSinceStartup < until;)
            {
                shown.Add(string.Join("|", ScreenTexts()));
                Assert.AreEqual(0, OpenWindowCount(), "the second press opened a warning");
                Assert.AreEqual(firstCard, ShownTitle(Cards()[0]), "the list of player one is shown");
                yield return null;
            }

            CollectionAssert.AreEqual(new[] { before }, shown, "the screen of player one is shown before the board");
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(1, games.Count, "the game started twice");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Aleatoire_PressedTwice_StartsOneGame_WithItsFirstDecks()
        {
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            yield return Click("Jouer", "Deux joueurs");
            var random = ButtonCalling("RandomDeck");
            var games = CountTheGamesThatStart();

            random.onClick.Invoke();
            var (one, two) = (DealtTitles("Player1DeckCards"), DealtTitles("Player2DeckCards"));
            random.onClick.Invoke();
            CollectionAssert.AreEqual(one, DealtTitles("Player1DeckCards"), "the second press dealt again");
            CollectionAssert.AreEqual(two, DealtTitles("Player2DeckCards"), "the second press dealt again");
            yield return WaitForScene("Game");
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(1, games.Count, "the game started twice");
        }

        private List<string> CountTheGamesThatStart()
        {
            var games = new List<string>();
            void Count(Scene scene, LoadSceneMode mode)
            {
                if (scene.name == "Game") games.Add(scene.name);
            }
            SceneManager.sceneLoaded += Count;
            _cleanUp.Add(() => SceneManager.sceneLoaded -= Count);
            return games;
        }

        private readonly List<Action> _cleanUp = new List<Action>();

        [TearDown]
        public void StopCounting()
        {
            _cleanUp.ForEach(action => action());
            _cleanUp.Clear();
        }

        private static string[] ScreenTexts() => Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .Where(button => button.isActiveAndEnabled).SelectMany(button => button.GetComponentsInChildren<Graphic>())
            .Concat(Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
            .Where(graphic => graphic.GetComponentInParent(FindType("OnHover")) == null)
            .Select(graphic => graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)
            .Where(text => !string.IsNullOrEmpty(text)).Distinct().OrderBy(text => text, StringComparer.Ordinal).ToArray();

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ModeHistoire_ShowsItsSentenceInAWindowOfTheGame()
        {
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForScene("MainScreen");
            yield return Click("Jouer", "Un joueur");
            var screen = ScreenShown();

            ButtonCalling("OnClickStory").onClick.Invoke();
            ButtonCalling("OnClickStory").onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "the sentence is not in one window of the game");
            CollectionAssert.Contains(WindowTexts(), "Information");
            CollectionAssert.Contains(WindowTexts(), "Si tu as des idées pour l'histoire, je t'invite à me contacter\xa0!");
            yield return CloseWarning();
            Assert.AreEqual(0, OpenWindowCount(), "Ok did not close the window");
            Assert.AreEqual(screen, ScreenShown(), "the menu behind the window changed");
        }

        /// <summary>At a low frame rate the list may not move at all under a quick finger: only the release tells it.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_QuickFlick_MovesTheListByACard_AndAShortSlowDragComesBack()
        {
            yield return EnterDeckChoice();
            var list = Cards()[0].GetComponentInParent<ScrollRect>();
            var pitch = Cards()[1].transform.position.x - Cards()[0].transform.position.x;  // in pixels, as the finger
            IEnumerator Swipe(float share, float seconds)
            {
                var finger = new PointerEventData(EventSystem.current) { pressPosition = list.transform.position, position = list.transform.position };
                ExecuteEvents.Execute(list.gameObject, finger, ExecuteEvents.initializePotentialDrag);
                yield return new WaitForSecondsRealtime(seconds);
                finger.position += new Vector2(share * pitch, 0f);
                ExecuteEvents.Execute(list.gameObject, finger, ExecuteEvents.beginDragHandler);
                ExecuteEvents.Execute(list.gameObject, finger, ExecuteEvents.endDragHandler);
                yield return new WaitForSecondsRealtime(0.5f);
            }
            float CardsPassed() => (Corners((RectTransform)list.transform)[0].x - Corners(list.content)[0].x) / pitch;
            var start = CardsPassed();

            yield return Swipe(-0.35f, 0f);
            Assert.AreEqual(start + 1f, CardsPassed(), 0.05f, "a quick flick to the left is lost");
            yield return Swipe(-0.2f, 0f);
            Assert.AreEqual(start + 2f, CardsPassed(), 0.05f, "a second quick flick is lost");
            yield return Swipe(0.35f, 0f);
            Assert.AreEqual(start + 1f, CardsPassed(), 0.05f, "a quick flick to the right is lost");
            yield return Swipe(-0.25f, 0.8f);
            Assert.AreEqual(start + 1f, CardsPassed(), 0.05f, "a short slow drag does not come back");
            yield return Swipe(-0.03f, 0f);
            Assert.AreEqual(start + 1f, CardsPassed(), 0.05f, "a tap that slips moves the list");

            // between two frames the finger goes down, moves and leaves: no drag is ever told
            IEnumerator FlickWithoutADrag(float share)
            {
                var finger = new PointerEventData(EventSystem.current)
                    { pressPosition = list.transform.position, position = list.transform.position, pointerDrag = list.gameObject };
                ExecuteEvents.Execute(list.gameObject, finger, ExecuteEvents.initializePotentialDrag);
                yield return null;
                finger.position += new Vector2(share * pitch, 0f);
                finger.pointerDrag = null;
                yield return new WaitForSecondsRealtime(0.5f);
            }
            yield return FlickWithoutADrag(-0.35f);
            Assert.AreEqual(start + 2f, CardsPassed(), 0.05f, "a flick to the left without a drag is lost");
            yield return FlickWithoutADrag(0.35f);
            Assert.AreEqual(start + 1f, CardsPassed(), 0.05f, "a flick to the right without a drag is lost");
            yield return FlickWithoutADrag(-0.03f);
            Assert.AreEqual(start + 1f, CardsPassed(), 0.05f, "a tap moves the list");
        }

        /// <summary>A flick between two frames ends on the card it began on, as a tap does.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardUnderAQuickFlick_IsNotChosen()
        {
            yield return EnterDeckChoice();
            var card = Cards().First(each => !IsCollector(each));
            void Lift(float away) => ExecuteEvents.Execute(card.gameObject,
                new PointerEventData(EventSystem.current) { pressPosition = Vector2.zero, position = new Vector2(away, 0f) }, ExecuteEvents.pointerClickHandler);

            Lift(80f);
            Assert.IsFalse(IsSelected(card), "the flick chose the card");
            Lift(5f);
            Assert.IsTrue(IsSelected(card), "a tap does not choose the card any more");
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
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return SceneManager.LoadSceneAsync(from, LoadSceneMode.Single);
                yield return WaitForScene("MainScreen");
                yield return Click("Jouer", "Deux joueurs", "Choix des cartes");
                Assert.Greater(Cards().Length, 30, "setup: the list of cards is not shown");
            }
            finally { Time.captureDeltaTime = previousDelta; }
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
            yield return OpenOrderWindow(Deck(0).Take(2).ToArray());
            var shown = Cards();
            Assert.AreEqual(2, shown.Length, "setup: the window does not show its two cards");
            foreach (var card in shown) Tap(card);
            yield return CloseOrderWindow("OkButton");
        }

        private static IEnumerator EnterRandomGame()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
                yield return WaitForScene("MainScreen");
                yield return Click("Jouer", "Deux joueurs");
                UnityEngine.Random.InitState(20261226);
                yield return Click("Aléatoire");
                yield return WaitForScene("Game");
                yield return new WaitForSeconds(3f);  // the cards are dealt
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        /// <summary>The cards one of the two players of the game has not drawn yet.</summary>
        private static object[] Deck(int player)
        {
            var side = Object.FindObjectsByType(FindType("PlayerCards"), FindObjectsSortMode.None)
                .Single(each => (bool)each.GetType().GetProperty("IsPlayerOne").GetValue(each) == (player == 0));
            return ((IEnumerable)side.GetType().GetField("Deck").GetValue(side)).Cast<object>().ToArray();
        }

        private static IEnumerator OpenOrderWindow(params object[] shown)
        {
            var side = Object.FindFirstObjectByType(FindType("PlayerCards"));
            var cards = (IList)Activator.CreateInstance(side.GetType().GetField("Deck").FieldType);
            foreach (var card in shown) cards.Add(card);
            var config = FindType("CardSelectorConfig").GetConstructors().Single()
                .Invoke(new object[] { "Test", cards, true, false, true, null, null, null, null, null, 2, true });
            var canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .First(each => each.isRootCanvas && each.renderMode != RenderMode.WorldSpace).transform;
            var selector = Object.FindFirstObjectByType(FindType("CardSelector"));
            selector.GetType().GetMethod("CreateCardSelection").Invoke(selector, new object[] { canvas, config });
            yield return Frames(2);
        }

        private static IEnumerator CloseOrderWindow(string button)
        {
            Window().GetComponentsInChildren<Button>().Single(each => each.name == button).onClick.Invoke();
            yield return Frames(2);
            Assert.AreEqual(0, OpenWindowCount(), "setup: the window did not close");
        }

        /// <summary>The order number a card shows, nothing when it shows none.</summary>
        private static string Number(Component card) => string.Concat(card.GetComponentsInChildren<Text>().Select(text => text.text));

        private static Transform Mark(Component card) => card.transform.Find("Chosen");

        private static bool IsMarked(Component card)
        {
            var mark = Mark(card);
            return mark != null && mark.gameObject.activeInHierarchy;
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
