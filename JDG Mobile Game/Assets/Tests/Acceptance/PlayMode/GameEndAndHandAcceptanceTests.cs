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
    /// In the real Game scene: the end of a game names the winner before the menu comes back, and a hand opens
    /// at its first card. The game types are reached by reflection.
    /// </summary>
    [TestFixture]
    public class GameEndAndHandAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private object _container;
        private SceneLoaderSpy _loader;

        /// <summary>Stands for the scene loader of the game loop: counts instead of leaving the board.</summary>
        public class SceneLoaderSpy : DispatchProxy
        {
            public int MainScreenLoads;

            protected override object Invoke(MethodInfo targetMethod, object[] args)
            {
                if (targetMethod.Name == "LoadMainScreen") MainScreenLoads++;
                return null;
            }
        }

        [SetUp]
        public void SetUp() => LogAssert.ignoreFailingMessages = true;  // the scenes log errors of their own at start

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_PlayerAtZeroLife_NamesTheOtherPlayer_AndLeavesOnlyOnOk()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            InvocationMenu().SetActive(true);  // the player had touched a card

            yield return Die("Player1");

            yield return AssertGameOverBox("Joueur 2 a gagné !");
            // Back, and a second death notice, change nothing
            Invoke(Find("GameLoop"), "OnBackPressed", Activator.CreateInstance(FindType("JDG.Domain.Events.BackButtonPressedEvent")));
            Invoke(Find("GameLoop"), "HandlePlayerDeath");
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "a second window opened over the end of the game");

            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_EmptyPile_TheTurnIsPlayed_ThenThePlayerWithTheMostLifeWins()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            var opponent = Invoke(Resolve("ICardCollectionService"), "GetOpponentPlayerCards");
            ((IList)opponent.GetType().GetField("Deck").GetValue(opponent)).Clear();
            Invoke(Status("Player1"), "ChangePv", -0.5f);

            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item2 == "Player2");
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(("Choose", "Player2"), PhaseAndPlayer(), "the duel ended before the turn was played");
            Assert.AreEqual(0, OpenWindowCount());

            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Attack", "Player2"));
            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "GameOver");
            Assert.AreEqual(("GameOver", "Player2"), PhaseAndPlayer(), "the turn passed behind the end of the game");
            yield return AssertGameOverBox("Joueur 2 a gagné !", "Phase d'attaque");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_EmptyPile_TheDuelEndsOnceTheLastQuestionOfTheTurnIsAnswered_SameLifeIsADraw()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            DeckOfTheCurrentPlayer().Clear();
            LayConvocationAuLycee();
            Invoke(Status("Player2"), "ChangePv", -0.5f);

            NextPhaseButton().onClick.Invoke();
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(("End", "Player1"), PhaseAndPlayer(), "the duel ended before the answer");
            Assert.AreEqual(1, OpenWindowCount(), "Convocation au lycée asks alone");
            ((Component)OpenWindows().Single()).GetComponentsInChildren<Button>().Single(button => button.name == "PositiveButton").onClick.Invoke();

            yield return AssertGameOverBox("Égalité !"); // the half star paid counts
            Assert.AreEqual(("GameOver", "Player1"), PhaseAndPlayer());
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ACardBackOnTheEmptyPile_DelaysTheEndOfTheDuel()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            var deck = DeckOfTheCurrentPlayer();
            var last = deck[0];
            deck.Clear();
            deck.Add(last);

            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            Assert.AreEqual(0, deck.Count, "setup: the card is not drawn");
            Assert.AreEqual(0, OpenWindowCount());

            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "GameOver");
            yield return AssertGameOverBox("Égalité !", "Phase d'attaque");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_PlayerAtZeroLife_GoesBackToTheMenu_WithItsPhaseStillNamed()
        {
            yield return EnterMainScreen();
            Invoke(Find("SceneLoader"), "GoToTutorial");
            yield return WaitForGame("TutoPlayerGame");
            SpyOnTheSceneLoader();

            yield return Die("Player2");

            Assert.AreEqual(1, _loader.MainScreenLoads, "the tutorial did not leave for the menu");
            Assert.AreEqual("Phase de pose", PhaseLabel(), "the phase label while the scene leaves");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_BothPlayersAtZeroLife_IsADraw()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();

            SetHealthToZero("Player1");
            yield return Die("Player2");

            yield return AssertGameOverBox("Égalité !");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_EffectCardThatTakesTheLastLifePoints_EndsTheDuel()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            var two = Status("Player2");
            Invoke(two, "ChangePv", -29f);  // Torture Ninja takes one life point for each card of the opponent's hand
            var opponent = Invoke(Resolve("ICardCollectionService"), "GetOpponentPlayerCards");
            Assert.Greater(((IList)opponent.GetType().GetField("HandCards").GetValue(opponent)).Count, 0, "setup: player two holds no card");

            PlayEffectCard("Torture Ninja", "Player1");
            yield return null;
            Assert.LessOrEqual((float)Invoke(two, "GetCurrentHealth"), 0f, "setup: Torture Ninja did not take the last life point");

            yield return AssertGameOverBox("Joueur 1 a gagné !");
            Assert.AreEqual("GameOver", PhaseAndPlayer().Item1, "the turn went on behind the end of the game");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_LastLifePointsPaidInAWindow_EndTheDuelAtTheNextPress()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            SetHealthToZero("Player1");  // as a window does: no card is played, no attack is carried out

            NextPhaseButton().onClick.Invoke();

            yield return AssertGameOverBox("Joueur 2 a gagné !");
            Assert.AreEqual(("GameOver", "Player1"), PhaseAndPlayer(), "the phase passed behind the end of the game");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_LifePaidInAWindow_EndsTheDuel_WhenThatWindowCloses()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            LayConvocationAuLycee();
            Invoke(Status("Player1"), "ChangePv", -29.5f);
            NextPhaseButton().onClick.Invoke();
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(1, OpenWindowCount(), "setup: Convocation au lycée asked nothing");
            Assert.AreNotEqual("GameOver", PhaseAndPlayer().Item1, "the duel ended before the answer");

            ((Component)OpenWindows().Single()).GetComponentsInChildren<Button>().Single(button => button.name == "PositiveButton").onClick.Invoke();
            Assert.AreEqual(0f, (float)Invoke(Status("Player1"), "GetCurrentHealth"), "setup: the half star was not paid");

            yield return AssertGameOverBox("Joueur 2 a gagné !");
            Assert.AreEqual("GameOver", PhaseAndPlayer().Item1, "the turn goes on behind the end of the game");
            yield return PressOk();
        }

        // Player one's deck drawn in the menu with this seed holds the card, and the invocation it needs on the board; the opening
        // hand of player two holds no Contre card to answer it. A card more or less in the list of the menu changes every deck:
        // the seeds are then to be looked for again
        private static readonly Dictionary<string, (int Seed, string Needs)> CardsOfTheMenu = new Dictionary<string, (int, string)>
        {
            { "Cap'tain Iglou", (17, null) },                           // in the opening hand
            { "L'homme-banane", (17, "Babs") },                         // a condition
            { "Dictateur Sympa", (172, "Le Pyro-Barbare") },            // a sacrifice of 3 stars
            { "Demi-pizza", (45, "Jacques Chirac en 3D") },             // an effect card, a sacrifice of 3 stars
            { "Cassette VHS", (1, "Cap'tain Iglou") },                  // an equipment
            { "Forêt des elfes sylvains", (23, null) }                  // a field card
        };

        /// <summary>
        /// The cards of a real duel are made by the card factory of the menu, which knows nothing of the Game scene: a card
        /// that needs a service of that scene cannot be put down, and no test that makes its cards in the scene sees it.
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_Hand_PutsDownACardOfTheDeckBuiltInTheMenu(
            [Values("Cap'tain Iglou", "L'homme-banane", "Dictateur Sympa", "Demi-pizza", "Cassette VHS", "Forêt des elfes sylvains")] string title)
        {
            var (seed, needs) = CardsOfTheMenu[title];
            yield return EnterTwoPlayerGame(seed);
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            _deck = DeckOfTheCurrentPlayer();

            if (needs != null) yield return PutDownFromTheHand(needs);
            yield return PutDownFromTheHand(title);
        }

        /// <summary>A card of the hand (or of the pile, first moved to the hand) is touched, then "Poser la carte" is pressed.</summary>
        private IEnumerator PutDownFromTheHand(string title)
        {
            var cards = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            var hand = (IList)cards.GetType().GetField("HandCards").GetValue(cards);
            bool Is(object each) => (string)each.GetType().GetProperty("Title").GetValue(each) == title;
            var card = hand.Cast<object>().FirstOrDefault(Is);
            if (card == null)
            {
                card = _deck.Cast<object>().First(Is);
                _deck.Remove(card);
                hand.Add(card);
            }

            var errors = new List<string>();
            void Listen(string message, string stack, LogType type)
            {
                if (type == LogType.Exception || message.Contains("Exception")) errors.Add(message + "\n" + stack);
            }

            Application.logMessageReceived += Listen;
            try
            {
                HandButton().onClick.Invoke();
                yield return null;
                var menu = Find("InGameMenuScript");
                var eventType = FindType("JDG.Domain.Events.InGameCardClickedEvent");
                var clicked = Activator.CreateInstance(eventType);
                eventType.GetField("Card").SetValue(clicked, card);
                PublishOnTheBus(eventType, clicked);
                yield return null;
                var put = (Button)Get(menu, "InGameMenuScript", "putCardButton");
                Assert.IsTrue(put.isActiveAndEnabled && put.interactable, $"{title}: \"Poser la carte\" is off");
                put.onClick.Invoke();
                for (var frame = 0; frame < 5; frame++) yield return null;

                // An equipment asks for its invocation, a field card for its side
                var kind = card.GetType().GetProperty("Type").GetValue(card).ToString();
                if (kind == "Equipment" || kind == "Field") yield return AnswerTheWindow(kind == "Equipment");
            }
            finally { Application.logMessageReceived -= Listen; }

            CollectionAssert.IsEmpty(errors, title);
            Assert.IsTrue(OnTheBoardOf(cards).Contains(card), $"{title} is not on the board");
            CollectionAssert.DoesNotContain(hand, card);
            if (((GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "handScreen")).activeSelf) HandButton().onClick.Invoke();
            yield return null;
        }

        private static List<object> OnTheBoardOf(object cards)
        {
            object Zone(string name) => cards.GetType().GetProperty(name)?.GetValue(cards) ?? cards.GetType().GetField(name)?.GetValue(cards);
            var invocations = ((IEnumerable)Zone("InvocationCards")).Cast<object>().ToList();
            return invocations.Concat(invocations.Select(each => each.GetType().GetProperty("EquipmentCard").GetValue(each)))
                .Concat(((IEnumerable)Zone("EffectCards")).Cast<object>()).Append(Zone("FieldCard")).ToList();
        }

        private static IEnumerator AnswerTheWindow(bool withItsFirstCard)
        {
            var window = (Component)OpenWindows().Single();
            if (withItsFirstCard)
            {
                var slot = window.GetComponentsInChildren(FindType("CardDisplay")).First().gameObject;
                ExecuteEvents.Execute<IPointerClickHandler>(slot, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                yield return null;
            }

            window.GetComponentsInChildren<Button>().First(button => button.name is "OkButton" or "PositiveButton").onClick.Invoke();
            for (var frame = 0; frame < 5; frame++) yield return null;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Hand_OpensAtItsFirstCard_AfterTheOtherPlayerScrolledTheirs()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            GiveCards("Player1");

            HandButton().onClick.Invoke();
            yield return new WaitForSeconds(1f);
            var hand = (GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "handScreen");
            var list = hand.GetComponent<ScrollRect>();
            list.horizontalNormalizedPosition = 1f;
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(FirstCardIsInView(list), "setup: the hand of player one is not scrolled away from its start");
            HandButton().onClick.Invoke();
            yield return null;

            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            GiveCards("Player2");
            HandButton().onClick.Invoke();
            yield return new WaitForSeconds(1f);

            Assert.IsTrue(FirstCardIsInView(list), "the hand of player two opened already scrolled");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_FaceDownPile_AnswersNoTouch_WhereAnInvocationOfTheBoardDoes()
        {
            yield return EnterBoardWithTouches();
            var invocation = MoveFromDeckToBoard();
            var hidden = CardOfDeck("Invocation");
            _deck.Remove(hidden);
            _deck.Add(hidden);  // the last card of the deck lies on top of its pile
            yield return LayTheCards();
            var pile = CardOnTheBoard(hidden);
            Assert.IsTrue((bool)pile.GetType().GetProperty("IsFaceHidden").GetValue(pile), "setup: the deck is not face down");

            Tap(CardOnTheBoard(invocation).transform.position);
            Assert.IsTrue(InvocationMenu().activeSelf, "setup: the tap does not reach the board");
            InvocationMenu().SetActive(false);
            LongPress(CardOnTheBoard(invocation).transform.position);
            Assert.IsTrue(BigCard().activeSelf, "a long press on an invocation does not enlarge it");
            BigCard().SetActive(false);

            Tap(pile.transform.position);
            Assert.IsFalse(InvocationMenu().activeSelf, "a tap on the deck opened the menu of a hidden invocation");
            LongPress(pile.transform.position);
            Assert.IsFalse(BigCard().activeSelf, "a long press on the deck showed its hidden card");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_AnInvocationWithoutItsBonusEffect_IsGreyOnTheBoard_AndItsBigPictureSaysSo()
        {
            yield return EnterBoardWithTouches();
            var invocation = MoveFromDeckToBoard();
            yield return LayTheCards();
            var card = CardOnTheBoard(invocation);
            Color Drawn() => card.GetComponent<MeshRenderer>().material.color;
            string[] Said() => BigCard().GetComponentsInChildren(FindType("TMPro.TextMeshProUGUI"))
                .Select(text => (string)text.GetType().GetProperty("text").GetValue(text)).ToArray();
            yield return null;
            Assert.AreEqual(Color.white, Drawn());
            LongPress(card.transform.position);
            Assert.IsTrue(BigCard().activeSelf, "setup: no big picture");
            CollectionAssert.IsEmpty(Said());

            var mark = invocation.GetType().GetProperty("ArrivedBySpecialSummon");
            mark.SetValue(invocation, true);
            yield return null;
            Assert.Less(Drawn().grayscale, 0.7f, "drawn as any other invocation");
            BigCard().SetActive(false);
            LongPress(card.transform.position);
            CollectionAssert.AreEqual(new[] { "Sans effet bonus" }, Said());

            mark.SetValue(invocation, false);
            yield return null;
            Assert.AreEqual(Color.white, Drawn());
            BigCard().SetActive(false);
            LongPress(card.transform.position);
            CollectionAssert.IsEmpty(Said());
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ACombinedInvocation_ItsBigPictureSaysWithWhich_AndTheSumOfTheStars()
        {
            const string longest = "Koaloutre-Ornithambas Lapinzord nain de Californie"; // of all the titles
            yield return EnterBoardWithTouches();
            var (invocation, other) = (MoveFromDeckToBoard(), MoveFromDeckToBoard());
            yield return LayTheCards();
            void SetOn(object card, string name, object value) => card.GetType().GetProperty(name).SetValue(card, value);
            other.GetType().GetField("BaseCard").SetValue(other, Resources.Load("Cards/" + longest));
            SetOn(invocation, "CombinedWith", other);
            SetOn(other, "CombinedWith", invocation);
            SetOn(invocation, "Attack", 4.5f);
            SetOn(invocation, "Defense", 7f);

            foreach (var isSummoned in new[] { false, true })
            {
                SetOn(invocation, "ArrivedBySpecialSummon", isSummoned);
                BigCard().SetActive(false);
                LongPress(CardOnTheBoard(invocation).transform.position);
                yield return null;

                var note = BigCard().GetComponentsInChildren(FindType("TMPro.TextMeshProUGUI")).Single();
                Assert.AreEqual($"Combinée avec {longest}\nATQ 4,5 / DEF 7" + (isSummoned ? "\nSans effet bonus" : ""),
                    note.GetType().GetProperty("text").GetValue(note));
                var written = ((Bounds)note.GetType().GetProperty("textBounds").GetValue(note)).size;
                var band = ((RectTransform)note.transform.parent).rect;
                Assert.LessOrEqual(written.x, band.width, "the text is wider than its band");
                Assert.LessOrEqual(written.y, band.height, "the text is taller than its band");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_TapWhereAnEquipmentCoversItsInvocation_ReachesTheInvocation()
        {
            yield return EnterBoardWithTouches();
            var invocation = MoveFromDeckToBoard();
            var equipment = CardOfDeck("Equipment");
            _deck.Remove(equipment);
            Invoke(invocation, "SetEquipmentCard", equipment);
            yield return LayTheCards();
            var card = CardOnTheBoard(invocation).transform;
            var worn = CardOnTheBoard(equipment).transform;
            Assert.AreEqual(card.position.x, worn.position.x, 0.01f, "setup: the equipment is not in the column of its invocation");
            // Both lie at the same height, where a raycast returns any of the two: here the equipment is the first one it meets
            worn.position += Vector3.up * 0.05f;
            Physics.SyncTransforms();

            Tap((card.position + worn.position) / 2f);
            Assert.IsTrue(InvocationMenu().activeSelf, "the tap reached the equipment, not the invocation");
            Assert.AreSame(invocation, FindType("JDG.Application.Services.ICombatService").GetProperty("Attacker")
                .GetValue(Resolve("JDG.Application.Services.ICombatService")), "another card than the one touched can attack");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_LongPressOnTheHand_DoesNotEnlargeTheCardOfTheBoardBehindIt()
        {
            yield return EnterBoardWithTouches();
            var invocation = MoveFromDeckToBoard();
            yield return LayTheCards();
            HandButton().onClick.Invoke();
            yield return null;
            var hand = (GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "handScreen");
            Assert.IsTrue(hand.activeInHierarchy, "setup: the hand did not open");
            var card = CardOnTheBoard(invocation).transform;
            PutUnder(card, hand);

            LongPress(card.position);
            Assert.IsFalse(BigCard().activeSelf, "the long press went through the hand");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tap_OnTheHandOrBehindAWindow_OpensNoMenuOfTheBoard()
        {
            yield return EnterBoardWithTouches();
            var invocation = MoveFromDeckToBoard();
            yield return LayTheCards();
            var card = CardOnTheBoard(invocation).transform;
            var place = card.position;
            Tap(place);
            Assert.IsTrue(InvocationMenu().activeSelf, "setup: the tap does not reach the board");

            HandButton().onClick.Invoke();
            yield return null;
            PutUnder(card, (GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "handScreen"));
            Tap(card.position);
            Assert.IsFalse(InvocationMenu().activeSelf, "the tap went through the hand");
            HandButton().onClick.Invoke();
            yield return null;

            Invoke(Find("GameLoop"), "OnBackPressed", Activator.CreateInstance(FindType("JDG.Domain.Events.BackButtonPressedEvent")));
            yield return null;
            var window = ((Component)OpenWindows().Single()).gameObject;
            PutUnder(card, window.transform.GetChild(0).gameObject);
            Tap(card.position);
            Assert.IsFalse(InvocationMenu().activeSelf, "the tap went through the window");
            MoveTo(card, place);
            Tap(place);
            Assert.IsFalse(InvocationMenu().activeSelf, "the board answered while a window waits for an answer");

            window.GetComponentsInChildren<Button>().Single(button => button.name == "NegativeButton").onClick.Invoke();
            yield return null;
            Tap(place);
            Assert.IsTrue(InvocationMenu().activeSelf, "the board does not answer once the window is closed");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tap_OnAnEmptyPartOfTheBoard_ClosesTheAttackMenu_OneOnTheMenuDoesNot()
        {
            yield return EnterBoardWithTouches();
            // player one does not attack on the first turn: the attack is player two's
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            _deck = DeckOfTheCurrentPlayer();
            var invocation = MoveFromDeckToBoard();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Attack", "Player2"));
            yield return LayTheCards();
            var card = CardOnTheBoard(invocation).transform.position;
            Tap(card);
            yield return null;
            var attack = ButtonNamed("AttackButton");
            Assert.IsTrue(attack.isActiveAndEnabled, "setup: the attack menu did not open");

            InvocationMenu().transform.position = new Vector3(Screen.width / 2f, Screen.height / 2f);  // it opens where the mouse of the test is
            yield return null;
            PutTheFingerOn(attack.transform.position);
            PublishTouch("OnTouch", "TouchStartedEvent");
            Assert.IsTrue(attack.isActiveAndEnabled, "the finger that comes down on \"Attaquer\" closes its menu before the click");

            PutTheFingerOn(EmptyPlaceOfTheBoard());
            PublishTouch("OnTouch", "TouchStartedEvent");
            Assert.IsFalse(attack.isActiveAndEnabled, "\"Attaquer\" stayed after a tap beside the cards");

            Tap(card);
            Assert.IsTrue(attack.isActiveAndEnabled, "the card does not open its menu again");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tap_OnACardOfTheBoard_ClosesTheMenuOfTheHand_ButNotTheDetailOfACard()
        {
            yield return EnterBoardWithTouches();
            var invocation = MoveFromDeckToBoard();
            yield return LayTheCards();
            var place = CardOnTheBoard(invocation).transform.position;
            var menu = Find("InGameMenuScript");
            var handMenu = (GameObject)Get(menu, "InGameMenuScript", "miniMenuCard");
            FindType("InGameMenuScript").GetField("CurrentSelectedCard", AnyInstance).SetValue(menu, CardOfDeck("Equipment"));
            handMenu.SetActive(true);
            handMenu.transform.position = new Vector3(-10000f, 0f);  // away from the finger
            yield return null;

            Tap(place);
            Assert.IsTrue(InvocationMenu().activeSelf, "setup: the tap does not reach the board");
            Assert.IsFalse(handMenu.activeSelf, "the menu of the hand and the one of the board are open together");
            InvocationMenu().SetActive(false);

            Invoke(menu, "DetailCardClick");
            handMenu.SetActive(true);
            handMenu.transform.position = new Vector3(-10000f, 0f);
            ((GameObject)Get(menu, "InGameMenuScript", "detailCardPanel")).transform.position = new Vector3(-10000f, 0f);
            yield return null;
            Tap(place);
            Assert.IsTrue(handMenu.activeSelf, "a tap beside the detail of a card took its \"Retour\" away");
            Assert.IsFalse(InvocationMenu().activeSelf, "the board answers behind the detail of a card");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_BigPicture_FollowsTheFingerToAnotherCard()
        {
            yield return EnterBoardWithTouches();
            var first = MoveFromDeckToBoard();
            var second = MoveFromDeckToBoard();
            yield return LayTheCards();
            LongPress(CardOnTheBoard(first).transform.position);
            yield return null;
            yield return null;  // the picture is drawn: it can catch a touch
            Assert.IsTrue(BigCard().activeSelf, "setup: the long press shows no picture");
            var picture = BigCard().GetComponent<Image>();
            var shown = picture.material;
            PutUnder(CardOnTheBoard(second).transform, BigCard());

            LongPress(CardOnTheBoard(second).transform.position);
            Assert.AreNotSame(shown, picture.material, "the picture stays on the first card under a finger that is on another one");
            LongPress(CardOnTheBoard(first).transform.position);
            Assert.AreSame(shown, picture.material, "the picture does not come back with the finger");
        }

        /// <summary>Moves a card of the board behind the middle of an item of the interface.</summary>
        private static void PutUnder(Transform card, GameObject item)
        {
            var rect = (RectTransform)item.transform;
            var middle = Camera.main.ScreenPointToRay(RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)));
            new Plane(Vector3.up, card.position).Raycast(middle, out var distance);
            MoveTo(card, middle.GetPoint(distance));
        }

        private static void MoveTo(Transform card, Vector3 place)
        {
            card.position = place;
            Physics.SyncTransforms();
        }

        /// <summary>A point of the screen where the board shows, with neither a card nor an item of the interface.</summary>
        private Vector2 EmptyPlaceOfTheBoard()
        {
            var raycasts = Get(Find("GameLoop"), "GameLoop", "_raycastService");
            var isOverUI = FindType("RaycastService").GetMethod("IsOverUI");
            for (var x = -50; x <= 50; x += 5)
            for (var z = -45; z <= 45; z += 5)
            {
                var point = Camera.main.WorldToScreenPoint(new Vector3(x, 0f, z));
                PutTheFingerOn(point);
                if (!(bool)isOverUI.Invoke(null, new object[] { point }) && Invoke(raycasts, "GetTouchedCard") == null) return point;
            }
            throw new InvalidOperationException("setup: no empty place on the board");
        }

        /// <summary>Stands for the input of the touches: the finger is on a point of the screen.</summary>
        public class FingerSpy : DispatchProxy
        {
            public object Position;

            protected override object Invoke(MethodInfo targetMethod, object[] args) =>
                targetMethod.Name == "GetCurrentTouchPosition" ? Position : targetMethod.Name == "get_IsTouching" ? true : (object)null;
        }

        private FingerSpy _finger;
        private IList _deck;

        private IEnumerator EnterBoardWithTouches()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return EnterTwoPlayerGame();
                yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
                var finger = typeof(DispatchProxy).GetMethod("Create")
                    .MakeGenericMethod(FindType("JDG.Application.Services.IInputService"), typeof(FingerSpy))
                    .Invoke(null, null);
                _finger = (FingerSpy)finger;
                var raycasts = Get(Find("GameLoop"), "GameLoop", "_raycastService");
                FindType("RaycastService").GetField("_inputService", AnyInstance).SetValue(raycasts, finger);
                _deck = DeckOfTheCurrentPlayer();
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private IList DeckOfTheCurrentPlayer()
        {
            var cards = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            return (IList)cards.GetType().GetField("Deck").GetValue(cards);
        }

        private object CardOfDeck(string type) => _deck.Cast<object>().First(card =>
            card.GetType().GetProperty("Type").GetValue(card).ToString() == type);

        private object MoveFromDeckToBoard()
        {
            var invocation = CardOfDeck("Invocation");
            _deck.Remove(invocation);
            var cards = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            ((IList)cards.GetType().GetField("InvocationCards").GetValue(cards)).Add(invocation);
            return invocation;
        }

        private static IEnumerator LayTheCards()
        {
            Invoke(Find("CardLocation"), "UpdateCardLocation");
            Physics.SyncTransforms();
            yield return null;
        }

        private static Component CardOnTheBoard(object card) =>
            Object.FindObjectsByType(FindType("PhysicalCardDisplay"), FindObjectsSortMode.None).Cast<Component>()
                .Single(each => ReferenceEquals(each.GetType().GetProperty("Card").GetValue(each), card));

        private void Tap(Vector3 place) => Touch(place, "OnTouch", "TouchStartedEvent");

        private void LongPress(Vector3 place)
        {
            Tap(place);  // the finger comes down first
            Touch(place, "OnLongTouch", "LongTouchEvent");
        }

        private void Touch(Vector3 place, string handler, string eventName)
        {
            PutTheFingerOn(Camera.main.WorldToScreenPoint(place));
            PublishTouch(handler, eventName);
        }

        private void PutTheFingerOn(Vector2 point) =>
            _finger.Position = Activator.CreateInstance(FindType("JDG.Domain.ValueObjects.Vector2"), point.x, point.y);

        private static void PublishTouch(string handler, string eventName) =>
            Invoke(Find("GameLoop"), handler, Activator.CreateInstance(FindType("JDG.Domain.Events." + eventName)));

        private static GameObject InvocationMenu() =>
            (GameObject)Get(Find("InvocationMenuManager"), "InvocationMenuManager", "invocationMenu");

        private static GameObject BigCard() => (GameObject)Get(Find("GameLoop"), "GameLoop", "bigImageCard");

        private void GiveCards(string owner)
        {
            var cards = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            var hand = (IList)cards.GetType().GetField("HandCards").GetValue(cards);
            while (hand.Count < 8)
            {
                hand.Add(Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateEffectCard",
                    Asset("Musique de Mega Drive"), Owner(owner)));
            }
        }

        /// <summary>The middle of the card: how large a card is drawn depends on the screen of the run.</summary>
        private static bool FirstCardIsInView(ScrollRect list)
        {
            var card = (RectTransform)list.content.GetChild(0);
            var viewport = list.viewport != null ? list.viewport : (RectTransform)list.transform;
            var middle = viewport.InverseTransformPoint(card.TransformPoint(card.rect.center)).x;
            return middle >= viewport.rect.xMin && middle <= viewport.rect.xMax;
        }

        /// <summary>On the board of player one, whose turn it is: it asks for half a star at the end of the turn of its owner.</summary>
        private void LayConvocationAuLycee()
        {
            var cards = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            var effects = cards.GetType().GetProperty("EffectCards")?.GetValue(cards) ?? cards.GetType().GetField("EffectCards").GetValue(cards);
            ((IList)effects).Add(Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateEffectCard",
                Asset("Convocation au lycée"), Owner("Player1")));
        }

        private void SpyOnTheSceneLoader()
        {
            var loader = typeof(DispatchProxy).GetMethod("Create")
                .MakeGenericMethod(FindType("JDG.Application.Services.ISceneLoaderService"), typeof(SceneLoaderSpy))
                .Invoke(null, null);
            _loader = (SceneLoaderSpy)loader;
            FindType("GameLoop").GetField("_sceneLoaderService", AnyInstance).SetValue(Find("GameLoop"), loader);
        }

        private static Object Status(string owner) =>
            Object.FindObjectsByType(FindType("PlayerStatus"), FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(each => (bool)Get(each, "PlayerStatus", "isP1") == (owner == "Player1"));

        private static void SetHealthToZero(string owner) => Invoke(Status(owner), "ChangePv", -30f);

        /// <summary>Publishes what the hand publishes when an effect card is put down.</summary>
        private void PlayEffectCard(string name, string owner)
        {
            var eventType = FindType("JDG.Domain.Events.EffectCardPlayRequestedEvent");
            var request = Activator.CreateInstance(eventType);
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateEffectCard", Asset(name), Owner(owner));
            // A card is played from the hand of the player whose turn it is
            var mine = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            ((IList)mine.GetType().GetField("HandCards").GetValue(mine)).Add(card);
            eventType.GetField("EffectCard").SetValue(request, card);
            eventType.GetField("Owner").SetValue(request, Owner(owner));
            PublishOnTheBus(eventType, request);
        }

        private void PublishOnTheBus(Type eventType, object message) =>
            FindType("JDG.Application.IEventBus").GetMethods().First(method => method.Name == "Publish")
                .MakeGenericMethod(eventType).Invoke(Resolve("JDG.Application.IEventBus"), new[] { message });

        private IEnumerator Die(string owner)
        {
            SetHealthToZero(owner);
            Invoke(Find("GameLoop"), "HandlePlayerDeath");
            yield return null;
        }

        private static string PhaseLabel()
        {
            var label = Get(Find("RoundDisplayManager"), "RoundDisplayManager", "roundText");
            return (string)label.GetType().GetProperty("text").GetValue(label);
        }

        /// <summary>The window takes the touch of the button, and the button does nothing even when it is pressed.</summary>
        private void AssertDoesNotAnswer(Button button)
        {
            var touch = new PointerEventData(EventSystem.current) { position = button.transform.position };
            var touched = new List<RaycastResult>();
            EventSystem.current.RaycastAll(touch, touched);
            Assert.IsNotNull(touched.First().gameObject.GetComponentInParent(FindType("OpenDialogWindow")), $"a touch reaches {button.name} through the window");

            var before = PhaseAndPlayer();
            button.onClick.Invoke();
            Assert.AreEqual(before, PhaseAndPlayer(), $"{button.name} passes the phase of a game that is over");
            Assert.IsFalse(((GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "handScreen")).activeSelf, $"{button.name} opens the hand of a game that is over");
        }

        private IEnumerator AssertGameOverBox(string message, string phase = "Phase de pose")
        {
            yield return new WaitForSeconds(2f);  // the board used to leave after about a second
            Assert.AreEqual(0, _loader.MainScreenLoads, "the main screen was asked before anybody read the result");
            Assert.AreEqual(1, OpenWindowCount(), "no window names the winner");
            var texts = ((Component)OpenWindows().Single()).GetComponentsInChildren<Graphic>()
                .Select(graphic => graphic.GetType().GetProperty("text")?.GetValue(graphic) as string).ToList();
            CollectionAssert.Contains(texts, "Fin de la partie");
            CollectionAssert.Contains(texts, message);
            Assert.IsFalse(InvocationMenu().activeSelf, "the menu of a card stays behind the end of the game");
            Assert.AreEqual(phase, PhaseLabel(), "the label does not name the phase the game ended in");
            AssertDoesNotAnswer(NextPhaseButton());
            AssertDoesNotAnswer(HandButton());
        }

        private IEnumerator PressOk()
        {
            ((Component)OpenWindows().Single()).GetComponentsInChildren<Button>().Single().onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, _loader.MainScreenLoads, "Ok did not ask for the main screen exactly once");
        }

        private static Object[] OpenWindows() =>
            Object.FindObjectsByType(FindType("OpenDialogWindow"), FindObjectsSortMode.None);

        private static int OpenWindowCount() => OpenWindows().Length;

        private const int DeckSeed = 20261216;

        private IEnumerator EnterTwoPlayerGame(int seed = DeckSeed)
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return EnterMainScreen();
                foreach (var label in new[] { "Jouer", "Deux joueurs" }) yield return Click(label);
                UnityEngine.Random.InitState(seed);
                yield return Click("Aléatoire");
                yield return WaitForGame("Game");
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private IEnumerator PressNextPhaseUntil(Func<bool> reached)
        {
            for (var press = 0; press < 8 && !reached(); press++)
            {
                NextPhaseButton().onClick.Invoke();
                yield return new WaitForSeconds(1f);
            }
            Assert.IsTrue(reached(), $"setup: stopped at {PhaseAndPlayer()}");
        }

        private static IEnumerator EnterMainScreen()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);  // goes to the menu by itself
                yield return WaitForScene("MainScreen");
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private IEnumerator WaitForGame(string scene)
        {
            yield return WaitForScene(scene);
            yield return new WaitForSeconds(3f);  // the cards are dealt
            _container = FindType("GameSceneScope").GetProperty("Container").GetValue(Find("GameSceneScope"));
        }

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(name, SceneManager.GetActiveScene().name, "setup: scene did not load");
            for (var frame = 0; frame < 30; frame++) yield return null;
        }

        private static IEnumerator Click(string label)
        {
            var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(each =>
                each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                    .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() == label));
            Assert.IsNotNull(button, $"setup: no button '{label}'");
            button.onClick.Invoke();
            yield return new WaitForSeconds(1f);
        }

        private static Button HandButton() => ButtonNamed("InHandButton");

        private static Button NextPhaseButton() => ButtonNamed("NextActionButton");

        private static Button ButtonNamed(string name) =>
            Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(button => button.name == name);

        private (string, string) PhaseAndPlayer()
        {
            var type = FindType("JDG.Infrastructure.Services.GameStateService");
            var state = Resolve(type.FullName);
            return (type.GetProperty("CurrentPhase").GetValue(state).ToString(),
                type.GetProperty("CurrentPlayer").GetValue(state).ToString());
        }

        private static object Owner(string name) => Enum.Parse(FindType("JDG.Domain.CardOwner"), name);

        private static Object Asset(string name) => Resources.LoadAll<ScriptableObject>("Cards").First(card =>
            card.name.Normalize(System.Text.NormalizationForm.FormC) == name.Normalize(System.Text.NormalizationForm.FormC));

        private static Object Find(string typeName)
        {
            var found = Object.FindFirstObjectByType(FindType(typeName), FindObjectsInactive.Include);
            Assert.IsNotNull(found, $"setup: no {typeName} in the scene");
            return found;
        }

        private object Resolve(string typeName)
        {
            var type = FindType(typeName);
            var resolve = _container.GetType().GetInterfaces().Concat(new[] { _container.GetType() })
                .SelectMany(each => each.GetMethods(AnyInstance))
                .FirstOrDefault(method => method.Name.EndsWith("Resolve", StringComparison.Ordinal)
                    && method.GetParameters().Length > 0 && method.GetParameters()[0].ParameterType == typeof(Type)
                    && method.GetParameters().Skip(1).All(parameter => parameter.IsOptional));
            if (resolve != null)
            {
                return resolve.Invoke(_container, resolve.GetParameters()
                    .Select(parameter => parameter.IsOptional ? Type.Missing : type).ToArray());
            }

            var extension = FindType("VContainer.ObjectResolverExtensions").GetMethods()
                .First(method => method.Name == "Resolve" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1);
            return extension.MakeGenericMethod(type).Invoke(null, new[] { _container });
        }

        private static object Get(object target, string declaringType, string field) =>
            FindType(declaringType).GetField(field, AnyInstance).GetValue(target);

        /// <summary>Calls the method as the object's own type declares or inherits it, private ones included.</summary>
        private static object Invoke(object target, string name, params object[] arguments)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var method = type.GetMethods(AnyInstance | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(each => each.Name == name && each.GetParameters().Length == arguments.Length);
                if (method != null) return method.Invoke(target, arguments);
            }

            throw new MissingMethodException(target.GetType().Name, name);
        }

        private static Type FindType(string name)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(assembly =>
                {
                    try { return assembly.GetTypes(); }
                    catch (ReflectionTypeLoadException error) { return error.Types.Where(each => each != null).ToArray(); }
                })
                .FirstOrDefault(each => each.FullName == name || each.Name == name);
            Assert.IsNotNull(type, $"setup: no type {name}");
            return type;
        }
    }
}
