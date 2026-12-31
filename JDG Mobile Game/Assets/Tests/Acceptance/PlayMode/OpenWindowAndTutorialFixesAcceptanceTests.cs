using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// In the real Game and TutoPlayerGame scenes: an open window holds the board, and the tutorial only lets the
    /// scripted card attack and makes a hand card pulse once. The game types are reached by reflection.
    /// </summary>
    [TestFixture]
    public class OpenWindowAndTutorialFixesAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private object _container;
        private object _equipment;
        private readonly List<Action> _cleanUp = new List<Action>();  // run even when an assertion of a nested coroutine fails, unlike finally

        [SetUp]
        public void SetUp() => LogAssert.ignoreFailingMessages = true;  // the scenes log errors of their own at start

        [TearDown]
        public void TearDown()
        {
            _cleanUp.ForEach(action => action());
            _cleanUp.Clear();
            LogAssert.ignoreFailingMessages = false;
            Time.captureDeltaTime = 0f;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_NextPhaseButton_DoesNotPassThePhase_WhileAWindowIsOpen()
        {
            yield return OpenEquipmentSelector();
            var before = PhaseAndPlayer();

            NextPhaseButton().onClick.Invoke();
            yield return null;
            Assert.AreEqual(before, PhaseAndPlayer(), "the phase passed behind the open window");

            yield return CloseWindow();
            NextPhaseButton().onClick.Invoke();
            yield return null;
            Assert.AreNotEqual(before, PhaseAndPlayer(), "the phase did not pass once the window was closed");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_NextPhaseButton_RefusedByAWindow_AnswersAsSoonAsTheWindowIsClosed()
        {
            yield return OpenEquipmentSelector();
            yield return new WaitForSecondsRealtime(0.6f);  // no press is still held
            var before = PhaseAndPlayer();

            NextPhaseButton().onClick.Invoke();
            ((Component)OpenWindows().Single()).GetComponentsInChildren<Button>().Single(button => button.name == "NegativeButton").onClick.Invoke();
            for (var frame = 0; frame < 3 && AnyWindowOpen(); frame++) yield return null;
            Assert.IsFalse(AnyWindowOpen(), "setup: the window did not close");
            NextPhaseButton().onClick.Invoke();
            Assert.AreNotEqual(before, PhaseAndPlayer(), "the press that a window refused holds the one made after it");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_NextPhaseButton_DoubleTap_PassesOnePhase()
        {
            yield return EnterTwoPlayerGame();
            // player one does not attack on the first turn: the turn of player two has the attack phase
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));

            NextPhaseButton().onClick.Invoke();
            NextPhaseButton().onClick.Invoke();
            yield return null;
            Assert.AreEqual(("Attack", "Player2"), PhaseAndPlayer(), "the double tap passed more than one phase");

            yield return new WaitForSecondsRealtime(0.6f);
            NextPhaseButton().onClick.Invoke();
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(("Choose", "Player1"), PhaseAndPlayer(), "a press after the double tap did not end the turn");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_HandButton_LeavesTheHandOpen_WhileAWindowIsOpen()
        {
            yield return OpenEquipmentSelector();
            var menu = Find("InGameMenuScript");
            var handScreen = (GameObject)Get(menu, "InGameMenuScript", "handScreen");
            Assert.IsTrue(handScreen.activeSelf, "setup: the hand is not open behind the window");

            HandButton().onClick.Invoke();
            yield return null;
            Assert.IsTrue(handScreen.activeSelf, "the hand closed behind the open window");

            yield return CloseWindow();
            HandButton().onClick.Invoke();
            Assert.IsFalse(handScreen.activeSelf, "the hand did not close once the window was closed");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_HandCardClick_ShowsNoMiniMenu_WhileAWindowIsOpen()
        {
            yield return OpenEquipmentSelector();
            var miniMenu = (GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "miniMenuCard");
            Assert.IsFalse(miniMenu.activeSelf, "setup: the mini menu is already shown");

            ClickCard(_equipment);
            yield return null;
            Assert.IsFalse(miniMenu.activeSelf, "the card behind the open window opened its mini menu");

            yield return CloseWindow();
            ClickCard(_equipment);
            yield return null;
            Assert.IsTrue(miniMenu.activeSelf, "the card did not open its mini menu once the window was closed");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_PutCardButton_DoesNotOpenASecondWindow_WhileAWindowIsOpen()
        {
            yield return OpenEquipmentSelector();

            Invoke(Find("InGameMenuScript"), "ClickPutCard");
            yield return null;
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "\"Équiper une invocation\" opened a second selector");

            yield return CloseWindow();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_HandCardClick_ShowsNoMiniMenu_WhileAWindowIsOpen()
        {
            yield return EnterTutorial();
            var menu = Find("TutoInGameMenuScript");
            var miniMenu = (GameObject)Get(menu, "InGameMenuScript", "miniMenuCard");
            // the only card the tutorial lets the player click at its start
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard",
                Asset("Cliché Raciste"), Owner("Player2"));
            HandButton().onClick.Invoke();
            yield return null;
            Assert.IsFalse(miniMenu.activeSelf, "setup: the mini menu is already shown");
            yield return OpenMessageBox();

            ClickCard(card);
            yield return null;
            Assert.IsFalse(miniMenu.activeSelf, "the card behind the open window opened its mini menu");

            yield return CloseMessageBox();
            ClickCard(card);
            yield return null;
            Assert.IsTrue(miniMenu.activeSelf, "the card did not open its mini menu once the window was closed");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_AttackButton_DoesNotOpenASecondWindow_WhileAWindowIsOpen()
        {
            yield return EnterTwoPlayerGame();
            // player one does not attack on the first turn: the attack is player two's
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            var playerTwo = Owner("Player2");
            var attacker = PlaceInvocation("Fantôme De Japonaise", playerTwo);
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Attack", "Player2"));
            Invoke(Find("GameLoop"), "HandleSingleTouch", attacker, playerTwo, true);
            yield return null;
            var attack = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(button => Enumerable.Range(0, button.onClick.GetPersistentEventCount())
                    .Any(index => button.onClick.GetPersistentMethodName(index) == "DisplayAvailableOpponent"));

            attack.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "setup: the opponent selector did not open");

            attack.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "\"Attaquer\" opened a second window over the first");

            yield return CloseWindow();
            attack.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "\"Attaquer\" did not open the selector once the window was closed");
            yield return CloseWindow();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_AttackMenu_IsNotDrawnWithTheTargetWindow_AndComesBackWithATouch([Values("Non", "Oui")] string answer)
        {
            yield return EnterTwoPlayerGame();
            // player one does not attack on the first turn: the attack is player two's
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            var playerTwo = Owner("Player2");
            var attacker = PlaceInvocation("Fantôme De Japonaise", playerTwo);
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Attack", "Player2"));
            Invoke(attacker, "SetRemainedAttackThisTurn", 2);  // it can still attack after "Oui"
            Invoke(Find("GameLoop"), "HandleSingleTouch", attacker, playerTwo, true);
            yield return null;
            Assert.IsTrue(AttackButton().isActiveAndEnabled, "setup: the menu of the attacker did not open");

            Press(AttackButton());
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "setup: the opponent selector did not open");
            Assert.IsFalse(AttackMenu().activeSelf, "\"Attaquer\" is drawn with the target window");

            if (answer == "Oui") Invoke(WindowCards().First(), "OnPointerClick", new object[] { null });
            yield return Click(answer);
            Assert.IsFalse(AnyWindowOpen(), "setup: the window did not close");
            Assert.IsFalse(AttackMenu().activeSelf, "the menu came back by itself");

            Invoke(Find("GameLoop"), "HandleSingleTouch", attacker, playerTwo, true);
            yield return null;
            Assert.IsTrue(AttackButton().isActiveAndEnabled && AttackButton().interactable, "a touch on the card does not bring its menu back");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_AttackMenu_IsNotDrawnWithTheTargetWindow()
        {
            yield return EnterTutorialUpToTheAttack();
            yield return Touch(BoardCard("Tentacules"));
            Press(AttackButton());
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "setup: the target window did not open");
            Assert.IsFalse(AttackMenu().activeSelf, "\"Attaquer\" is drawn with the target window");
            Assert.IsFalse(TentaculesIsLit(), "the card behind the window pulses, not the target");

            yield return PressOk();  // no card chosen: the window waits behind the warning
            Assert.IsFalse(AttackMenu().activeSelf, "the menu came back behind the window");
            yield return CloseTheWarning("Tu dois choisir une carte !");
            ClickWindowCard("Jean-Michel Bruitages");
            yield return PressOk();
            Assert.IsFalse(AnyWindowOpen(), "setup: the attack was not made");
            Assert.IsFalse(AttackMenu().activeSelf, "the menu came back after the attack");
            Assert.IsEmpty(WrongLights());
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_AttackMenuThatIsClosed_LeavesTheAwaitedMovePulsing(
            [Values("Back, then Non", "a tap beside the cards")] string way)
        {
            yield return EnterTutorialUpToTheAttack();
            var tentacules = BoardCard("Tentacules");
            yield return Touch(tentacules);
            Assert.IsTrue(Lit(AttackButton()), "setup: \"Attaquer\" does not pulse");

            if (way == "Back, then Non")
            {
                Publish("BackButtonPressedEvent");
                yield return null;
                Assert.AreEqual(0, OpenWindowCount(), "Back asked to leave the game over the attack menu");
                Assert.IsFalse(AttackMenu().activeSelf, "Back did not close the attack menu");
                Assert.IsTrue(TentaculesIsLit(), "nothing tells the player what to touch once Back closed the menu");
                Publish("BackButtonPressedEvent");
                yield return null;
                Assert.AreEqual(1, OpenWindowCount(), "setup: the pause window did not open");
                yield return Touch(tentacules);
                Assert.IsFalse(AttackMenu().activeSelf, "a touch behind the pause window opened the attack menu");
                Assert.IsTrue(TentaculesIsLit(), "a touch behind the pause window stopped the pulse");
                yield return CloseWindow();
            }
            else yield return Touch(null);
            Assert.IsFalse(AttackMenu().activeSelf, "the attack menu is still open");
            Assert.IsTrue(TentaculesIsLit(), "nothing tells the player what to touch");
            Assert.IsFalse(Lit(AttackButton()), "the button that is hidden pulses");

            yield return Touch(tentacules);
            Assert.IsTrue(AttackButton().isActiveAndEnabled && Lit(AttackButton()), "the menu that is opened again does not pulse");
            Assert.IsFalse(TentaculesIsLit(), "the card pulses with its button");
            yield return AttackIfTheGameLetsIt();
            Assert.IsFalse(Board("GetOpponentPlayerCards").Contains("Jean-Michel Bruitages"), "the attack can no longer be made");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_FistilandQuestion_HasAFrenchTitle()
        {
            yield return EnterTwoPlayerGame();
            Invoke(Resolve("JDG.Application.Services.IDialogService"), "ShowConfirmAsync", "Test");
            yield return null;
            var title = ((Component)OpenWindows().Single()).GetComponentsInChildren<Graphic>().Single(each => each.name == "TitleText");
            Assert.AreEqual("Confirmation", title.GetType().GetProperty("text").GetValue(title));
            yield return CloseWindow();
        }

        private static GameObject AttackMenu() => (GameObject)Get(Find("InvocationMenuManager"), "InvocationMenuManager", "invocationMenu");

        [UnityTest, Timeout(180000)]
        public IEnumerator test_AttackMenu_Closes_WhenItsCardHasAttacked()
        {
            yield return EnterTwoPlayerGame();
            // player one does not attack on the first turn: the attack is player two's
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            var playerTwo = Owner("Player2");
            var attacker = PlaceInvocation("Fantôme De Japonaise", playerTwo);
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Attack", "Player2"));
            Invoke(Find("GameLoop"), "HandleSingleTouch", attacker, playerTwo, true);
            yield return null;
            var menu = (GameObject)Get(Find("InvocationMenuManager"), "InvocationMenuManager", "invocationMenu");
            Assert.IsTrue(menu.activeSelf, "setup: the menu of the attacker did not open");

            var combat = Resolve("JDG.Application.Services.ICombatService");
            var target = ((IEnumerable)Invoke(combat, "BuildValidTargets")).Cast<object>().First();
            combat.GetType().GetProperty("Opponent").SetValue(combat, target);
            Invoke(Find("GameLoop"), "ComputeAttack");
            yield return null;

            Assert.IsFalse(menu.activeSelf, "a greyed \"Attaquer\" stayed over the card that had attacked");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_SpecialActionButton_CarriesOutNothing_WhileAWindowIsOpen()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            // Sangoku's action asks a question when another invocation of its family is on its side
            var playerOne = Owner("Player1");
            PlaceInvocation("Fisti", playerOne);
            var sangoku = PlaceInvocation("Sangoku", playerOne);
            Invoke(Find("GameLoop"), "HandleSingleTouch", sangoku, playerOne, false);
            yield return null;
            var special = ButtonNamed("SpecialButton");
            yield return OpenMessageBox();

            special.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "\"Action spéciale\" acted behind the open window");

            yield return CloseMessageBox();
            special.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "\"Action spéciale\" did not act once the window was closed");
            yield return CloseWindow();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_AttackButton_DoesNotOpenASecondWindow_WhileAWindowIsOpen()
        {
            yield return EnterTutorial();
            // the attack is player two's: the turn is handed over, then Tentacules is put down and touched
            var stateType = FindType("JDG.Infrastructure.Services.GameStateService");
            var state = Resolve(stateType.FullName);
            Invoke(state, "HandleEndTurn");
            Invoke(state, "SetPhase", Enum.Parse(FindType("JDG.Domain.Phase"), "Choose"));
            yield return null;
            var playerTwo = Owner("Player2");
            var tentacules = PlaceInvocation("Tentacules", playerTwo);
            var loop = Find("TutoPlayerGameLoop");
            Invoke(loop, "HandleSingleTouch", tentacules, playerTwo, true);
            yield return OpenMessageBox();

            Invoke(loop, "DisplayAvailableOpponent");
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "\"Attaquer\" opened a second window over the first");

            yield return CloseMessageBox();
            Invoke(loop, "DisplayAvailableOpponent");
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "\"Attaquer\" did not open the selector once the window was closed");
            Object.Destroy(((Component)OpenWindows().Single()).gameObject);
            yield return null;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_WrongTarget_LeavesTheChoiceOpen_UntilJeanMichelIsChosen()
        {
            yield return EnterTutorial();
            var state = Resolve("JDG.Infrastructure.Services.GameStateService");
            var choose = Enum.Parse(FindType("JDG.Domain.Phase"), "Choose");
            var loop = Find("TutoPlayerGameLoop");
            // the cards of the hand: the window shows those of the deck, a copy of them would not be the one attacked
            Invoke(loop, "PlaceCard", "Fisti;Jean-Michel Bruitages");
            // the attack is player two's: the turn is handed over, then Tentacules is put down and touched
            Invoke(state, "HandleEndTurn");
            Invoke(state, "SetPhase", choose);
            yield return null;
            var playerTwo = Owner("Player2");
            var tentacules = PlaceInvocation("Tentacules", playerTwo);
            Invoke(loop, "HandleSingleTouch", tentacules, playerTwo, true);
            Invoke(loop, "DisplayAvailableOpponent");
            yield return null;  // the cards of the window get their state in Start
            Assert.AreEqual(1, OpenWindowCount(), "setup: the opponent selector did not open");
            bool TargetIsOnTheBoard() => ((IEnumerable)Invoke(Resolve("JDG.Application.Services.ICombatService"), "BuildValidTargets"))
                .Cast<object>().Any(card => (string)card.GetType().GetProperty("Title").GetValue(card) == "Jean-Michel Bruitages");

            yield return PressOk();
            yield return CloseTheWarning("Tu dois choisir une carte !");
            Assert.AreEqual(1, OpenWindowCount(), "Ok without a card closed the window");
            Assert.IsNotNull(FindType("DisplayCards").GetProperty("CardToHighlight").GetValue(null), "Ok without a card stopped the pulse");

            ClickWindowCard("Fisti");
            yield return PressOk();
            yield return CloseTheWarning("Choisis Jean-Michel Bruitages !");
            Assert.AreEqual(1, OpenWindowCount(), "the window closed on the wrong target");
            Assert.AreEqual(2, WindowCards().Length, "the window lost its cards");
            Assert.IsTrue(TargetIsOnTheBoard(), "setup: Jean-Michel Bruitages is not a target");

            ClickWindowCard("Jean-Michel Bruitages");
            yield return PressOk();
            Assert.AreEqual(0, OpenWindowCount(), "the window stayed open on the right target");
            Assert.IsFalse(TargetIsOnTheBoard(), "Jean-Michel Bruitages was not attacked");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_HandButton_LeavesTheHandOpen_WhileAWindowIsOpen()
        {
            yield return EnterTutorial();
            var menu = Find("TutoInGameMenuScript");
            var handScreen = (GameObject)Get(menu, "InGameMenuScript", "handScreen");
            HandButton().onClick.Invoke();
            yield return null;
            Assert.IsTrue(handScreen.activeSelf, "setup: the hand did not open");
            yield return OpenMessageBox();

            HandButton().onClick.Invoke();
            yield return null;
            Assert.IsTrue(handScreen.activeSelf, "the hand closed behind the open window");

            yield return CloseMessageBox();
            HandButton().onClick.Invoke();
            Assert.IsFalse(handScreen.activeSelf, "the hand did not close once the window was closed");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_AttackPhase_OnlyTentaculesGetsTheAttackMenu()
        {
            yield return EnterTutorial();
            var loop = Find("TutoPlayerGameLoop");
            var combat = Resolve("JDG.Application.Services.ICombatService");
            var attacker = FindType("JDG.Application.Services.ICombatService").GetProperty("Attacker");
            var attackMenu = (GameObject)Get(Find("InvocationMenuManager"), "InvocationMenuManager", "invocationMenu");
            var playerTwo = Owner("Player2");
            var other = PlaceInvocation("Cliché Raciste", playerTwo);
            var tentacules = PlaceInvocation("Tentacules", playerTwo);
            yield return null;
            attackMenu.SetActive(false);

            Invoke(loop, "HandleSingleTouch", other, playerTwo, true);
            yield return null;
            Assert.IsFalse(attackMenu.activeSelf, "Cliché Raciste got the attack menu");
            Assert.AreNotSame(other, attacker.GetValue(combat), "Cliché Raciste became the attacker");

            Invoke(loop, "HandleSingleTouch", tentacules, playerTwo, true);
            yield return null;
            Assert.IsTrue(attackMenu.activeSelf, "Tentacules got no attack menu");
            Assert.AreSame(tentacules, attacker.GetValue(combat), "Tentacules is not the attacker");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_MusiqueDeMegaDrive_PulsesOnce_AfterTwoDialogueChanges()
        {
            yield return EnterTutorial();
            Invoke(Find("InGameMenuScript"), "ClickHandCard");
            yield return null;
            var hand = Find("TutoHandCardDisplay");
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateEffectCard",
                Asset("Musique de Mega Drive"), Owner("Player2"));
            var cards = (IList)Activator.CreateInstance(
                typeof(ObservableCollection<>).MakeGenericType(FindType("JDG.Infrastructure.Cards.InGameCard")));
            cards.Add(card);
            Invoke(hand, "ClearCreatedCards");
            Invoke(hand, "CreateCards", cards);

            Invoke(hand, "HighlightCardOnDialogChange", 36);
            Invoke(hand, "HighlightCardOnDialogChange", 37);

            var shown = ((List<GameObject>)Get(hand, "HandCardDisplay", "CreatedCards")).Single();
            Assert.AreEqual(1, shown.GetComponents(FindType("HighLightCard")).Length, "Musique de Mega Drive got more than one pulse");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_TurnLabel_NamesThePlayerWhoPlays()
        {
            yield return EnterTutorial();
            var bus = Resolve("JDG.Application.IEventBus");
            var turn = FindType("JDG.Domain.Events.PlayerTurnChangedEvent");
            var publish = bus.GetType().GetMethod("Publish").MakeGenericMethod(turn);
            var label = Get(Find("RoundDisplayManager"), "RoundDisplayManager", "playerText");

            foreach (var (owner, expected) in new[] { ("Player2", "Joueur 2"), ("Player1", "Joueur 1") })
            {
                var change = Activator.CreateInstance(turn);
                turn.GetField("NewPlayer").SetValue(change, Owner(owner));
                publish.Invoke(bus, new[] { change });
                Assert.AreEqual(expected, ((string)label.GetType().GetProperty("text").GetValue(label)).Trim(),
                    $"the label does not name the player whose turn starts ({owner})");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_PulsedHandCard_StaysVisible_AndGetsItsColoursBack()
        {
            yield return EnterTutorial();
            Invoke(Find("InGameMenuScript"), "ClickHandCard");
            yield return null;
            var hand = Find("TutoHandCardDisplay");
            var cards = (IList)Activator.CreateInstance(
                typeof(ObservableCollection<>).MakeGenericType(FindType("JDG.Infrastructure.Cards.InGameCard")));
            cards.Add(Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard",
                Asset("Cliché Raciste"), Owner("Player2")));
            Invoke(hand, "ClearCreatedCards");
            Invoke(hand, "CreateCards", cards);
            var shown = ((List<GameObject>)Get(hand, "HandCardDisplay", "CreatedCards")).Single();
            var highlight = shown.GetComponent(FindType("HighLightCard"));

            // the image that turns green is followed: a card with a drawn face tints its layers, not its root
            Image tinted = null;
            for (var until = Time.time + 1.6f; Time.time < until;)
            {
                yield return null;
                if (tinted == null) tinted = shown.GetComponentsInChildren<Image>().FirstOrDefault(each => each.color == Color.green);
                if (tinted != null) Assert.AreEqual(1f, tinted.color.a, "the pulsed card is not visible");
            }
            Assert.IsNotNull(tinted, "setup: the card did not pulse");

            var requested = FindType("JDG.Domain.Events.HighlightRequestedEvent");
            var stop = Activator.CreateInstance(requested);
            requested.GetField("Element").SetValue(stop, (int)Get(highlight, "HighLightCard", "element"));
            requested.GetField("IsActivated").SetValue(stop, false);
            var bus = Resolve("JDG.Application.IEventBus");
            bus.GetType().GetMethod("Publish").MakeGenericMethod(requested).Invoke(bus, new[] { stop });
            yield return new WaitForSeconds(1.2f);  // past the pulse that was running
            Assert.AreEqual(Color.white, tinted.color, "the card did not get its colours back");
            Assert.IsFalse(shown.GetComponentsInChildren<Image>().Any(each => each.color == Color.green), "the card stayed green");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_LifeDisplay_ReceivesItsLocalizationService()
        {
            yield return EnterTutorial();
            Assert.IsNotNull(Get(Find("HealthUI"), "HealthUI", "_localizationService"));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_PictureThatIsMissing_ShowsNoWhitePanel()
        {
            yield return EnterTutorial();
            var loop = Find("TutoPlayerGameLoop");
            var panel = (GameObject)Get(loop, "TutoPlayerGameLoop", "tutoImage");
            panel.GetComponent<Image>().sprite = null;

            Invoke(loop, "TriggerScenarioAction", 26);  // a line that names a picture
            Assert.IsFalse(panel.activeSelf, "a white panel covers the dialogue");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_PictureOfTheFamilies_LeavesItsTextAndTheBadgesInSight()
        {
            yield return EnterTutorial();
            using var screen = new ScreenPicture(2400, 1080);
            yield return null;
            var loop = Find("TutoPlayerGameLoop");
            var panel = (GameObject)Get(loop, "TutoPlayerGameLoop", "tutoImage");
            var picture = panel.GetComponent<Image>();

            var script = Resources.Load<TextAsset>("Scenarii/tutorial").text;
            string[] Named(string kind) => Regex.Matches(script, $"\"{kind}\"\\s*:\\s*\"([^\"]*)\"").Cast<Match>().Select(match => match.Groups[1].Value).Distinct().ToArray();
            Assert.IsNotNull(picture.sprite, "the panel has no picture");
            CollectionAssert.AreEqual(new[] { picture.sprite.texture.name + ".png" }, Named("image"), "the script names a picture the scene does not have");
            var clips = new[] { "tutoVideo", "contreVideo" }.Select(each => ((GameObject)Get(loop, "TutoPlayerGameLoop", each)).GetComponent<VideoPlayer>().clip).ToArray();
            CollectionAssert.AllItemsAreNotNull(clips, "the scene lacks a video");
            CollectionAssert.AreEqual(clips.Select(clip => System.IO.Path.GetFileName(clip.originalPath)), Named("video"), "the script names a video the scene does not have");

            Invoke(loop, "TriggerScenarioAction", 26);
            yield return null;
            Assert.IsTrue(panel.activeSelf, "the picture is not shown");
            var box = ((Component)Find("DialogueUI")).transform;
            Assert.Less(panel.transform.GetSiblingIndex(), box.GetSiblingIndex(), "the picture is drawn over the text of its line");
            var room = OnScreen(picture);
            var shape = picture.sprite.rect.width / picture.sprite.rect.height;
            Assert.AreEqual(1920f / 1080f, shape, 0.01f, "the picture was given another shape");
            Assert.IsTrue(picture.preserveAspect || Mathf.Abs(room.width / room.height - shape) < 0.01f, "the picture is stretched");
            var size = new Vector2(Mathf.Min(room.width, room.height * shape), Mathf.Min(room.height, room.width / shape));
            var text = OnScreen(box.Find("Image").GetComponent<Image>());
            foreach (var badge in new[] { new Vector2(0.308f, 0.85f), new Vector2(0.875f, 0.895f) })  // « Japon », on each card
            {
                var place = room.center + Vector2.Scale(badge - Vector2.one / 2f, size);
                Assert.Greater(place.y - 0.04f * size.y, text.yMax, "the text covers a badge");
                Assert.IsTrue(new Rect(0f, 0f, 2400f, 1080f).Contains(place), "a badge is out of the screen");
            }
            Invoke(loop, "TriggerScenarioAction", 27);
            Assert.IsFalse(panel.activeSelf, "the picture stays after its lines");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_VideoThatNeverPlays_EndsByItself()
        {
            yield return EnterTutorial();
            var loop = Find("TutoPlayerGameLoop");
            var video = (GameObject)Get(loop, "TutoPlayerGameLoop", "tutoVideo");
            video.GetComponent<VideoPlayer>().clip = null;

            Invoke(loop, "TriggerScenarioAction", 29);  // the line of the video
            Assert.IsTrue(video.activeSelf, "setup: the video was not started");
            yield return new WaitForSeconds(6f);
            Assert.IsFalse(video.activeSelf, "the tutorial waits forever for the end of the video");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Voice_SpeaksOverTheMusic_AtTheVolumeOfTheSoundEffects()
        {
            DropTheSoundOfTheTestBefore();
            yield return EnterTutorial();  // the first line has been spoken
            var voice = (AudioSource)Get(Find("DialogueUI"), "DialogueUI", "audioSource");
            var music = GameSource("musicAudioSource");
            var effects = GameSource("soundEffectAudioSource");

            Assert.AreNotSame(music, voice, "the voice speaks on the source of the music");
            Assert.AreNotSame(effects, voice, "the voice speaks on the source of the sound effects");
            Assert.AreEqual(effects.volume, voice.volume, 0.001f, "the voice is not as loud as the sound effects");
            Assert.IsTrue(music.isPlaying, "the voice stopped the music");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Music_IsSilentUnderTheVideo_AndComesBackAfterIt()
        {
            DropTheSoundOfTheTestBefore();
            yield return EnterTutorial();
            var loop = Find("TutoPlayerGameLoop");
            var video = (GameObject)Get(loop, "TutoPlayerGameLoop", "tutoVideo");
            video.GetComponent<VideoPlayer>().clip = null;  // ends by itself after five seconds
            Invoke(loop, "PlayAttackMusic");
            var music = GameSource("musicAudioSource");
            var fight = music.clip;
            Assert.IsTrue(music.isPlaying, "setup: the music of the attack does not play");

            Invoke(loop, "TriggerScenarioAction", 29);  // the line of the video
            yield return null;
            yield return null;
            Assert.IsTrue(video.activeSelf, "setup: the video was not started");
            Assert.IsFalse(music.isPlaying, "the music plays under the sound of the video");

            yield return new WaitForSeconds(6f);
            Assert.IsFalse(video.activeSelf, "setup: the video did not end");
            Assert.IsTrue(music.isPlaying, "the music did not come back after the video");
            Assert.AreSame(fight, music.clip, "another music came back after the video");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Video_KeepsItsShape_OverABlackScreen()
        {
            yield return EnterTutorial();
            var loop = Find("TutoPlayerGameLoop");
            var video = (GameObject)Get(loop, "TutoPlayerGameLoop", "tutoVideo");

            Invoke(loop, "TriggerScenarioAction", 29);  // the line of the video
            yield return null;
            yield return null;

            var screen = video.GetComponent<RawImage>();
            Assert.IsNull(screen.texture, "the video is stretched over the whole screen");
            Assert.AreEqual(Color.black, screen.color, "the bars beside the video are not black");
            Assert.IsTrue(screen.raycastTarget, "the taps go through to the board");
            var picture = video.transform.GetChild(0).GetComponent<RawImage>();
            Assert.AreSame(video.GetComponent<VideoPlayer>().targetTexture, picture.texture, "the video is not shown");
            var size = picture.rectTransform.rect.size;
            Assert.AreEqual(16f / 9f, size.x / size.y, 0.01f, "the video lost its shape");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator test_Dialogue_LineBeforeAMove_CanBeReadBeforeItHides()
        {
            // lines under one voice: the first goes on by itself, each of the others hides until its move is made
            var (box, ui, dialogue, triggers, Text) = BuildDialogue(0.1f, ("a", "Automatic"), ("b", "PutCard"), ("c", "NextPhase"), ("d", "PutEffectCard"), ("e", "Tap"));
            var group = box.GetComponent<CanvasGroup>();

            try
            {
                box.SetActive(true);
                var start = Time.time;
                while (Text() != "b" && Time.time - start < 5f) yield return null;
                Assert.Less(Time.time - start, 1f, "the line that goes on by itself fell behind the voice");

                yield return new WaitForSeconds(1f);
                Assert.AreEqual(1f, group.alpha, "the last words were gone as soon as they were written");
                Assert.IsFalse(group.blocksRaycasts, "the text that asks for a move keeps the touches from the cards under it");
                yield return new WaitForSeconds(1f);
                Assert.AreEqual(0f, group.alpha, "the dialogue did not hide for the move");

                Invoke(ui, "TriggerReceived", triggers.GetValue(1));
                start = Time.time;
                while (Text() != "c" && Time.time - start < 5f) yield return null;
                Assert.AreEqual("c", Text(), "setup: the move did not bring the next line");
                Invoke(ui, "TriggerReceived", triggers.GetValue(2));  // a quick player: the line has just been written
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual("d", Text(), "a move made while the line can still be read had to wait");

                Invoke(ui, "TriggerReceived", triggers.GetValue(3));
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual("e", Text(), "setup: the move did not bring the last line");
                Assert.IsTrue(group.blocksRaycasts, "a line that asks for no move lets the touches through");
            }
            finally
            {
                Object.Destroy(box);
                Object.Destroy(dialogue);
            }
        }

        /// <summary>An inactive dialogue box out of any scene, its lines under one voice; it starts once it is activated.</summary>
        private static (GameObject box, Component ui, Object dialogue, Array triggers, Func<string> text) BuildDialogue(
            float voiceSeconds, params (string text, string trigger)[] lines)
        {
            var triggerType = FindType("OnePlayer.DialogueBox.NextDialogueTrigger");
            var triggers = Array.CreateInstance(triggerType, lines.Length);
            for (var i = 0; i < lines.Length; i++) triggers.SetValue(Enum.Parse(triggerType, lines[i].trigger), i);
            var dialogue = ScriptableObject.CreateInstance(FindType("DialogueObject"));
            Set(dialogue, "dialogue", lines.Select(line => line.text).ToArray());
            Set(dialogue, "nextDialogueTriggers", triggers);
            Set(dialogue, "audioClips", new[] { AudioClip.Create("voice", (int)(44100 * voiceSeconds), 1, 44100, false) });
            Set(dialogue, "soundDialogueIndex", new[] { 0 });

            var box = new GameObject("dialogue", typeof(RectTransform), typeof(CanvasGroup));
            box.SetActive(false);
            var label = new GameObject("label", typeof(RectTransform)).AddComponent(FindType("TMPro.TextMeshProUGUI"));
            label.transform.SetParent(box.transform, false);
            box.AddComponent(FindType("TypewriterEffect"));
            var ui = box.AddComponent(FindType("DialogueUI"));
            Set(ui, "dialogueBox", box);
            Set(ui, "textLabel", label);
            Set(ui, "testDialogue", dialogue);
            Set(ui, "dialogueCanvasGroup", box.GetComponent<CanvasGroup>());
            return (box, ui, dialogue, triggers, () => (string)label.GetType().GetProperty("text").GetValue(label));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator test_Dialogue_LineThatGoesOnByItself_StaysToBeRead_AndTheNextOneStartsWithTheVoice()
        {
            Time.captureDeltaTime = 1f / 60f;
            // 100 characters in 4 s, the speed a line without a voice has too: the lines start at 0, 1.2 and 3.6 s
            var lines = new[] { new string('a', 30), new string('b', 60), new string('c', 10) };
            var (box, _, dialogue, _, text) = BuildDialogue(4f, (lines[0], "Automatic"), (lines[1], "Automatic"), (lines[2], "Tap"));
            var (started, whole) = (new float[3], new float[3]);

            try
            {
                box.SetActive(true);
                var start = Time.time;
                while (whole[2] == 0f && Time.time - start < 8f)
                {
                    yield return null;
                    var line = text().Length == 0 ? -1 : text()[0] - 'a';
                    if (line < 0) continue;
                    if (started[line] == 0f) started[line] = Time.time - start;
                    if (whole[line] == 0f && text() == lines[line]) whole[line] = Time.time - start;
                }
            }
            finally
            {
                Object.Destroy(box);
                Object.Destroy(dialogue);
            }

            Assert.Greater(whole[2], 0f, "setup: the dialogue did not reach its last line");
            Assert.AreEqual(1.2f, started[1], 0.12f, "the second line left the voice");
            Assert.AreEqual(3.6f, started[2], 0.15f, "the third line left the voice");
            Assert.GreaterOrEqual(started[1] - whole[0], 0.35f, "a short line is gone as soon as it is written");
            Assert.GreaterOrEqual(started[2] - whole[1], 0.75f, "a long line is gone as soon as it is written");
            Assert.AreEqual(0.4f, whole[2] - started[2], 0.1f, "a line that waits for a tap is written at another speed");
        }

        [Test]
        public void test_Tap_IsAFingerThatComesDown_NotOneThatStays()
        {
            var hasNewTouch = FindType("DialogueUI").Assembly.GetType("InputManager").GetMethod("HasNewTouch", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(hasNewTouch, "a finger kept down counts as a tap at every frame");
            bool IsTap(params TouchPhase[] fingers) =>
                (bool)hasNewTouch.Invoke(null, new object[] { fingers.Select(phase => new Touch { phase = phase }).ToArray() });

            Assert.IsFalse(IsTap());
            Assert.IsTrue(IsTap(TouchPhase.Began));
            foreach (var kept in new[] { TouchPhase.Stationary, TouchPhase.Moved, TouchPhase.Ended, TouchPhase.Canceled })
            {
                Assert.IsFalse(IsTap(kept), $"{kept} counts as a tap");
                Assert.IsTrue(IsTap(kept, TouchPhase.Began), $"a second finger does not count beside one that is {kept}");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_HandUnderTheDialogue_AnswersWhileTheLineIsWritten()
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(13);
            yield return null;
            Press(HandButton());
            yield return new WaitForSeconds(0.5f);  // the cards are laid out, the line is still being written
            Assert.IsTrue(HandIsOpen(), "setup: the hand did not open");

            var box = ((GameObject)Get(Find("DialogueUI"), "DialogueUI", "dialogueBox")).transform;
            var canvas = box.GetComponentInParent<Canvas>().rootCanvas;
            var corners = new Vector3[4];
            ((RectTransform)box).GetWorldCorners(corners);
            var touched = new List<GameObject>();
            for (var x = 0.05f; x < 1f; x += 0.1f)
            {
                var point = Vector3.Lerp(Vector3.Lerp(corners[0], corners[1], 0.5f), Vector3.Lerp(corners[3], corners[2], 0.5f), x);
                var finger = new PointerEventData(EventSystem.current)
                {
                    position = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, point)
                };
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(finger, hits);
                touched.AddRange(hits.Select(hit => hit.gameObject));
            }
            var asked = CardsOf("GetCurrentPlayerCards", "HandCards").Select(TitleOf).ToList().IndexOf("Cliché Raciste");
            var card = ((List<GameObject>)Get(Find("TutoHandCardDisplay"), "HandCardDisplay", "CreatedCards"))[asked];
            Assert.IsTrue(TouchedFirst(card.transform.position).IsChildOf(card.transform), "the card does not take its touch");

            Assert.AreEqual(13, Line(), "setup: the line is over");
            Assert.AreEqual(1f, box.GetComponent<CanvasGroup>().alpha, "setup: the text is no longer shown");
            Assert.IsEmpty(touched.Where(hit => hit.transform.IsChildOf(box)).Select(hit => hit.name), "the text takes the touches meant for what is under it");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_MenusOfACard_AreDrawnOverTheText_OnlyWhileItAsksForAMove()
        {
            yield return EnterTutorialWithShortLines();
            var box = ((GameObject)Get(Find("DialogueUI"), "DialogueUI", "dialogueBox")).transform;
            var hand = ((GameObject)Get(Find("TutoInGameMenuScript"), "InGameMenuScript", "handScreen")).transform;
            // one canvas holds them all: the last of its children is drawn over the others
            int Layer(Transform item)
            {
                while (!item.parent.GetComponent<Canvas>()) item = item.parent;
                return item.GetSiblingIndex();
            }
            void AssertOrder(bool menusOverTheText)
            {
                foreach (var button in new[] { ButtonNamed("PutCardButton"), ButtonNamed("DetailCardButton"), AttackButton() })
                    Assert.AreEqual(menusOverTheText, Layer(button.transform) > Layer(box), $"{button.name} drawn over the text at line {Line()}");
                Assert.Greater(Layer(box), Layer(hand), $"the hand covers the text at line {Line()}");
            }

            yield return WalkToLine(12);
            AssertOrder(false);
            var order = box.parent.Cast<Transform>().ToArray();

            yield return WalkToLine(13);
            Press(HandButton());
            yield return null;
            ClickCard(CardsOf("GetCurrentPlayerCards", "HandCards").Single(card => TitleOf(card) == "Cliché Raciste"));
            yield return null;
            Assert.AreEqual(1f, box.GetComponent<CanvasGroup>().alpha, "setup: the text is no longer shown");
            Assert.IsTrue(ButtonNamed("PutCardButton").isActiveAndEnabled, "setup: the menu of the card did not open");
            AssertOrder(true);

            Press(ButtonNamed("PutCardButton"));
            yield return null;
            yield return PressOk();
            yield return null;
            Press(HandButton());
            yield return WalkToLine(14);
            AssertOrder(false);
            CollectionAssert.AreEqual(order, box.parent.Cast<Transform>().Where(order.Contains), "the canvas did not get its order back");

            yield return WalkToLine(16);
            AssertOrder(true);
            Press(NextPhaseButton());
            yield return WalkToLine(17);
            AssertOrder(false);
            yield return WalkToLine(19);
            yield return Touch(BoardCard("Tentacules"));
            Assert.AreEqual(1f, box.GetComponent<CanvasGroup>().alpha, "setup: the text is no longer shown");
            Assert.IsTrue(AttackButton().isActiveAndEnabled, "setup: the attack menu did not open");
            AssertOrder(true);

            yield return AttackIfTheGameLetsIt();
            Press(NextPhaseButton());
            yield return WalkToLine(37);
            AssertOrder(false);
            yield return WalkToLine(38);
            Press(HandButton());
            yield return null;
            ClickCard(CardsOf("GetCurrentPlayerCards", "HandCards").Single(card => TitleOf(card) == "Musique de Mega Drive"));
            yield return null;
            Assert.AreEqual(1f, box.GetComponent<CanvasGroup>().alpha, "setup: the text is no longer shown");
            Assert.IsTrue(ButtonNamed("PutCardButton").isActiveAndEnabled, "setup: the menu of the effect card did not open");
            AssertOrder(true);
            yield return AssertPulsesFromItsBeginning(ButtonNamed("PutCardButton"));  // its first menu was closed during a pulse

            Press(ButtonNamed("PutCardButton"));
            yield return null;
            Press(HandButton());
            yield return WalkToLine(39);
            AssertOrder(false);
            CollectionAssert.AreEqual(order, box.parent.Cast<Transform>().Where(order.Contains), "the canvas did not get its order back");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Text_IsNeverDrawnWithTheDetailOfACard_AndComesBackAsItWas()
        {
            yield return EnterTutorialWithShortLines();
            var (box, drawnTogether) = WatchTheText();
            var group = box.GetComponent<CanvasGroup>();
            yield return WalkToLine(13);
            Press(HandButton());
            yield return null;
            yield return OpenDetail();
            Assert.AreEqual(0f, group.alpha, "the text shows with the detail of the card");
            yield return new WaitForSeconds(4.5f);  // longer than the line is written and read
            Press(ButtonNamed("DetailCardButton"));  // "Retour"
            yield return null;
            Assert.AreEqual(13, Line(), "setup: the line is over");
            Assert.AreEqual(1f, group.alpha, "the line nobody could read does not come back");
            Assert.IsFalse(group.blocksRaycasts, "the text that asks for a move keeps the touches from the cards under it");
            Assert.Less(box.GetSiblingIndex(), ButtonNamed("DetailCardButton").transform.parent.parent.GetSiblingIndex(), "the text came back over the menus");

            yield return new WaitForSeconds(2f);
            Assert.AreEqual(0f, group.alpha, "setup: the text did not hide for the move");
            yield return OpenDetail();
            Press(ButtonNamed("DetailCardButton"));
            yield return null;
            Assert.AreEqual(0f, group.alpha, "a text that was hidden is shown when the detail closes");
            Assert.IsEmpty(drawnTogether.Distinct());

            IEnumerator OpenDetail()
            {
                ClickCard(CardsOf("GetCurrentPlayerCards", "HandCards").Single(card => TitleOf(card) == "Cliché Raciste"));
                yield return null;
                Press(ButtonNamed("DetailCardButton"));
                yield return null;
                Assert.IsTrue(((GameObject)Get(Find("TutoInGameMenuScript"), "InGameMenuScript", "detailCardPanel")).activeSelf, "setup: the detail did not open");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Text_IsNeverDrawnWithTheBigPicture_AndComesBackAsItWas(
            [Values("a line that waits for a tap", "a line that asks for a move")] string line)
        {
            var asksForAMove = line == "a line that asks for a move";
            if (asksForAMove)
            {
                yield return EnterTutorialWithShortLines();
                yield return WalkToLine(13);
            }
            else yield return EnterTutorial();  // the space key is not pressed: it stays at its first line

            var (box, drawnTogether) = WatchTheText();
            var group = box.GetComponent<CanvasGroup>();
            var picture = (GameObject)Get(Find("TutoPlayerGameLoop"), "GameLoop", "bigImageCard");
            var layer = box.GetSiblingIndex();
            Assert.AreEqual(1f, group.alpha, "setup: the text is not shown");
            Assert.AreEqual(!asksForAMove, group.blocksRaycasts, "setup: the line is not the expected one");
            PutAFingerOnTheBoard().Card = CardsOf("GetCurrentPlayerCards", "HandCards").First();
            Publish("TouchStartedEvent");
            Publish("LongTouchEvent");
            yield return null;
            Assert.IsTrue(picture.activeInHierarchy, "setup: the long press shows no picture");
            Assert.AreEqual(0f, group.alpha, "the text shows with the big picture");
            Publish("TouchEndedEvent");
            yield return null;
            Assert.IsFalse(picture.activeInHierarchy, "setup: the picture stayed");
            Assert.AreEqual(1f, group.alpha, "the text did not come back");
            Assert.AreEqual(!asksForAMove, group.blocksRaycasts, "the text does not hold the touches as before");
            Assert.AreEqual(layer, box.GetSiblingIndex(), "the text came back in another layer");
            Assert.IsEmpty(drawnTogether.Distinct());
        }

        /// <summary>Looks at each drawn frame for the text together with what a touch opens.</summary>
        private (Transform box, List<string> drawnTogether) WatchTheText()
        {
            var box = ((GameObject)Get(Find("DialogueUI"), "DialogueUI", "dialogueBox")).transform;
            var opened = new[]
            {
                (GameObject)Get(Find("TutoInGameMenuScript"), "InGameMenuScript", "detailCardPanel"),
                (GameObject)Get(Find("TutoPlayerGameLoop"), "GameLoop", "bigImageCard")
            };
            var drawnTogether = new List<string>();
            void Look() => drawnTogether.AddRange(opened.Where(each => each.activeInHierarchy && box.GetComponent<CanvasGroup>().alpha > 0f)
                .Select(each => "the text was drawn with " + each.name));
            AtEachDrawnFrame(Look);
            return (box, drawnTogether);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_PutCardButton_PulsesAgain_AfterTheDetailWasOpenedAndClosed()
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(13);
            var put = ButtonNamed("PutCardButton");
            void ClickTheCard() => ClickCard(CardsOf("GetCurrentPlayerCards", "HandCards").Single(card => TitleOf(card) == "Cliché Raciste"));
            Press(HandButton());
            yield return null;
            ClickTheCard();
            yield return AssertPulsesFromItsBeginning(put);
            for (var until = Time.time + 1.5f; put.image.color != Color.green && Time.time < until;) yield return null;
            Assert.AreEqual(Color.green, put.image.color, "setup: the detail is not opened during a pulse");

            Press(ButtonNamed("DetailCardButton"));
            yield return null;
            Press(ButtonNamed("DetailCardButton"));  // "Retour"
            yield return null;
            ClickTheCard();
            yield return AssertPulsesFromItsBeginning(put);
        }

        private static IEnumerator AssertPulsesFromItsBeginning(Button button)
        {
            Assert.IsTrue(button.isActiveAndEnabled, $"setup: {button.name} is not shown");
            Assert.AreEqual(Color.white, button.image.color, $"{button.name} comes back lit");
            foreach (var colour in new[] { Color.green, Color.white })
            {
                for (var until = Time.time + 1.5f; button.image.color != colour && Time.time < until;) yield return null;
                Assert.AreEqual(colour, button.image.color, $"{button.name} does not pulse");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardDetail_NeverDrawsTheTextsOfTheScene([Values("Game", "TutoPlayerGame")] string scene)
        {
            var template = new[] { "Titre de la carte", "Short description", "Every Family", "Carte <TYPE>", "Text de la description", "6000", "3000" };
            var fields = new[] { "titleCardText", "shortDescriptionText", "familyText", "cardTypeText", "descriptionText", "attackText", "defenseText" };
            Component description = null;
            var drawn = new List<string>();
            var frames = 0;
            string[] Texts() => fields.Select(field => (Component)Get(description, "UpdateDescription", field))
                .Where(text => text.gameObject.activeInHierarchy)
                .Select(text => (string)text.GetType().GetProperty("text").GetValue(text)).ToArray();
            void FindThePanel(Scene loaded, LoadSceneMode _)
            {
                if (loaded.name == scene) description = (Component)Find("UpdateDescription");
            }
            void Look()
            {
                if (description == null) return;
                frames++;
                if (description.gameObject.activeInHierarchy) drawn.AddRange(Texts().Intersect(template));
            }

            SceneManager.sceneLoaded += FindThePanel;
            _cleanUp.Add(() => SceneManager.sceneLoaded -= FindThePanel);
            AtEachDrawnFrame(Look);

            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            Assert.Greater(frames, 0, "setup: no frame was looked at");
            Assert.IsEmpty(drawn.Distinct(), "drawn when the scene loads");

            var menu = Find(scene == "Game" ? "InGameMenuScript" : "TutoInGameMenuScript");
            var factory = Resolve("JDG.Application.Services.ICardFactory");
            foreach (var (create, name) in new[]
                     {
                         ("CreateInvocationCard", "Cliché Raciste"), ("CreateInvocationCard", "Cliché Raciste"),
                         ("CreateEffectCard", "Musique de Mega Drive"), ("CreateInvocationCard", "Tentacules")
                     })
            {
                Set(menu, "CurrentSelectedCard", Invoke(factory, create, Asset(name), Owner("Player1")));
                Invoke(menu, "DetailCardClick");
                var atOnce = Texts();
                yield return null;
                yield return null;
                CollectionAssert.AreEqual(Texts(), atOnce, $"the first frame of {name} has other texts");
                Assert.AreEqual(TitleOf(Asset(name)), atOnce[0], "the detail names another card");
                Assert.AreEqual(create == "CreateInvocationCard" ? 7 : 4, atOnce.Length, $"setup: texts shown for {name}");
                Invoke(menu, "DetailCardClick");  // "Retour"
                yield return null;
            }
            Assert.IsEmpty(drawn.Distinct());
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Hand_OpensAtItsFirstCard_WhenItIsOpenedAgain()
        {
            yield return EnterTutorial();
            var menu = Find("TutoInGameMenuScript");
            var list = ((GameObject)Get(menu, "InGameMenuScript", "handScreen")).GetComponent<ScrollRect>();
            Invoke(menu, "ClickHandCard");
            yield return new WaitForSeconds(0.5f);
            list.horizontalNormalizedPosition = 1f;
            yield return new WaitForSeconds(0.5f);
            Assert.Greater(list.horizontalNormalizedPosition, 0.5f, "setup: the hand is not scrolled away from its start");

            Invoke(menu, "ClickHandCard");
            yield return null;
            Invoke(menu, "ClickHandCard");
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(0f, list.horizontalNormalizedPosition, 0.01f, "the hand opened where it had been left");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Hand_OpensWithTheCardTheLineAsksFor([Values(0, 13, 38)] int line)
        {
            switch (line)
            {
                case 0:
                    yield return EnterTutorial();
                    break;
                case 13:
                    yield return EnterTutorialWithShortLines();
                    yield return WalkToLine(13);
                    break;
                default:
                    yield return EnterTutorialUpToTheAttack();
                    yield return AttackIfTheGameLetsIt();
                    Press(NextPhaseButton());
                    yield return WalkToLine(38);
                    break;
            }
            using var screen = new ScreenPicture(2400, 1080);
            yield return null;
            yield return null;

            var menu = Find("TutoInGameMenuScript");
            Invoke(menu, "ClickHandCard");
            yield return null;
            yield return null;
            var hand = CardsOf("GetCurrentPlayerCards", "HandCards").Select(TitleOf).ToArray();
            var view = OnScreen(((GameObject)Get(menu, "InGameMenuScript", "handScreen")).transform);
            var cards = ((List<GameObject>)Get(Find("TutoHandCardDisplay"), "HandCardDisplay", "CreatedCards")).Select(card => OnScreen(card.transform)).ToArray();
            Debug.Log($"[hand] line {line}: " + string.Join(", ", hand.Select((title, slot) => FormattableString.Invariant($"{title}@{cards[slot].center.x / 2400f:0.000},{1f - cards[slot].center.y / 1080f:0.000}"))));

            var asked = line == 13 ? "Cliché Raciste" : line == 38 ? "Musique de Mega Drive" : hand[0];
            var place = cards[Array.IndexOf(hand, asked)];
            Assert.IsTrue(place.xMin >= view.xMin && place.xMax <= view.xMax, $"{asked} goes from {place.xMin} to {place.xMax}, the list from {view.xMin} to {view.xMax}");
            var next = cards[1].xMin - cards[0].xMin;
            if (line == 13) Assert.Less(view.xMax - place.xMax, next - place.width, "the list moved further than needed");
            else Assert.AreEqual(0.174f, cards[0].center.x / 2400f, 0.002f, "the hand does not open at its first card");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_ClicheRaciste_PutDown_BringsTentaculesOnce_AndWritesNoWarning()
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(13);
            string[] Titles(string pile) => CardsOf("GetCurrentPlayerCards", pile).Select(TitleOf).ToArray();
            var warnings = WarningsAndErrors();

            yield return PutCardDown("Cliché Raciste");
            CollectionAssert.AreEqual(new[] { "Cliché Raciste" }, Titles("InvocationCards"), "before the answer");
            CollectionAssert.Contains(Titles("Deck"), "Tentacules", "before the answer");
            yield return PressOk();
            yield return null;

            CollectionAssert.AreEqual(new[] { "Cliché Raciste", "Tentacules" }, Titles("InvocationCards"));
            CollectionAssert.DoesNotContain(Titles("Deck"), "Tentacules");
            Assert.IsEmpty(warnings);
        }

        /// <summary>What the game writes from now to the end of the test.</summary>
        private List<string> WarningsAndErrors()
        {
            var written = new List<string>();
            void Note(string message, string _, LogType type) { if (type != LogType.Log) written.Add(message); }
            UnityEngine.Application.logMessageReceived += Note;
            _cleanUp.Add(() => UnityEngine.Application.logMessageReceived -= Note);
            return written;
        }

        private void AtEachDrawnFrame(Canvas.WillRenderCanvases look)
        {
            Canvas.willRenderCanvases += look;
            _cleanUp.Add(() => Canvas.willRenderCanvases -= look);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Decks_HoldThirtyCards_AndDealTheCardsOfTheScript()
        {
            yield return EnterMainScreen();
            var decks = Decks();
            Invoke(decks, "BuildTutorialDecks");
            string[] Deck(string name) => ((IEnumerable)decks.GetType().GetProperty(name).GetValue(decks)).Cast<object>().Select(TitleOf).ToArray();
            var (one, two) = (Deck("Player1DeckCards"), Deck("Player2DeckCards"));

            // cards are drawn from the end
            CollectionAssert.AreEqual(new[] { "Fisti", "Jean-Michel Bruitages", "Le Pyro-Barbare", "Fistiland", "Merde magique en plastique rose", "Le cancer" },
                one.Reverse().Take(6));
            CollectionAssert.AreEqual(new[] { "Cliché Raciste", "Musique de Mega Drive", "L'Elfette" }, two.Reverse().Take(3));
            Assert.AreEqual("Tentacules", two[0], "Tentacules would be drawn before Cliché Raciste calls it");
            CollectionAssert.AllItemsAreUnique(one);
            CollectionAssert.AllItemsAreUnique(two);
            Assert.AreEqual((30, 30), (one.Length, two.Length), "cards in each deck");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator test_Highlight_IsNeverDrawnLit_OnceSwitchedOff_AndPulsesAgainWhenItsObjectComesBack(
            [Values("HighLightButton", "HighLightCard", "HighLightPhysicalCard", "HighLightPlane", "HightLightText")] string type)
        {
            var onTheBoard = type is "HighLightPhysicalCard" or "HighLightPlane";
            var target = onTheBoard ? GameObject.CreatePrimitive(PrimitiveType.Quad) : new GameObject("target", typeof(RectTransform));
            if (type == "HightLightText") target.AddComponent(FindType("TMPro.TextMeshProUGUI"));
            else if (!onTheBoard) target.AddComponent<Image>();
            if (type == "HighLightButton") target.AddComponent<Button>();
            var highlight = target.AddComponent(FindType(type));
            Color Colour() => onTheBoard ? target.GetComponent<MeshRenderer>().material.color : target.GetComponent<Graphic>().color;
            // what it points at is still seen: a zone lets its name and its cards through, a text only changes its colour
            var lit = type == "HighLightPlane" ? new Color(0f, 4f, 0f, 0.25f) : Color.green;
            bool IsLit() => Colour() == lit;
            var drawn = new List<bool>();
            void Look() => drawn.Add(IsLit());
            AtEachDrawnFrame(Look);
            _cleanUp.Add(() => Object.Destroy(target));
            IEnumerator WaitUntilLit(string message)
            {
                drawn.Clear();
                for (var until = Time.time + 3f; !drawn.Contains(true) && Time.time < until;) yield return null;
                CollectionAssert.Contains(drawn, true, message);
            }
            IEnumerator SwitchOffAndLook(string message)
            {
                Set(highlight, "isActivated", false);  // after the updates of the frame, as a line of the dialogue does
                drawn.Clear();
                yield return new WaitForSeconds(1.2f);
                Assert.Greater(drawn.Count, 0, "setup: no frame was looked at");
                CollectionAssert.DoesNotContain(drawn, true, message);
            }

            Time.captureDeltaTime = 1f / 60f;
            Set(highlight, "isActivated", true);
            yield return WaitUntilLit("setup: it does not pulse");
            yield return SwitchOffAndLook("switched off while lit");

            Set(highlight, "isActivated", true);
            yield return new WaitForSeconds(type == "HightLightText" ? 0.7f : 0.2f);
            yield return SwitchOffAndLook("switched off during the wait before it lights up");

            Set(highlight, "isActivated", true);
            yield return WaitUntilLit("setup: it does not pulse again");
            target.SetActive(false);
            yield return null;
            drawn.Clear();
            target.SetActive(true);
            Assert.IsFalse(IsLit(), "it comes back lit");
            yield return new WaitForSeconds(0.3f);
            CollectionAssert.DoesNotContain(drawn, true, "it does not start again from its beginning");
            yield return WaitUntilLit("it does not pulse once its object has come back");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_PulseOfEveryZone_IsPlainlySeen_AndItsNameStaysReadable()
        {
            yield return EnterTutorial();
            using var screen = new ScreenPicture(2400, 1080);
            Camera.main.aspect = 2400f / 1080f;
            Time.captureDeltaTime = 1f / 60f;
            var wrong = new List<string>();
            foreach (var zone in Object.FindObjectsByType(FindType("HighLightPlane"), FindObjectsSortMode.None).Cast<Component>())
            {
                var name = Get(zone, "HighLightPlane", "element").ToString();
                if (name is "Deck" or "Space") continue;  // no name is written there
                var plane = zone.GetComponent<MeshRenderer>();
                Vector2 At(Vector3 corner) => Vector2.Scale(Camera.main.WorldToViewportPoint(corner), new Vector2(2400f, 1080f));
                var (one, other) = (Vector2Int.RoundToInt(At(plane.bounds.min)), Vector2Int.RoundToInt(At(plane.bounds.max)));
                var part = new RectInt();
                part.SetMinMax(Vector2Int.Max(Vector2Int.Min(one, other), Vector2Int.zero), Vector2Int.Min(Vector2Int.Max(one, other), new Vector2Int(2400, 1080)));
                Color[] Look()
                {
                    var picture = screen.Take();
                    var seen = picture.GetPixels(part.x, part.y, part.width, part.height);
                    Object.Destroy(picture);
                    return seen;
                }

                var off = Look();
                Set(zone, "isActivated", true);
                for (var until = Time.time + 3f; plane.material.color.a <= 0f && Time.time < until;) yield return null;
                Assert.Greater(plane.material.color.a, 0f, "setup: it does not pulse, " + name);
                var lit = Look();
                Set(zone, "isActivated", false);
                yield return null;

                // the letters are the lightest part of a zone at rest
                var byLight = Enumerable.Range(0, off.Length).OrderBy(pixel => off[pixel].grayscale).ToArray();
                var letters = byLight.Skip(byLight.Length * 98 / 100).ToArray();
                var ground = byLight.Skip(byLight.Length / 4).Take(byLight.Length / 2).ToArray();
                Vector3 Mean(Color[] seen, int[] pixels) => pixels.Aggregate(Vector3.zero, (sum, pixel) => sum + new Vector3(seen[pixel].r, seen[pixel].g, seen[pixel].b)) * 255f / pixels.Length;
                float Contrast(Color[] seen) => letters.Average(pixel => seen[pixel].grayscale) - ground.Average(pixel => seen[pixel].grayscale);
                var change = Vector3.Distance(Mean(off, ground), Mean(lit, ground));
                var kept = Contrast(lit) / Contrast(off);
                Debug.Log(FormattableString.Invariant($"[pulse] {name}: {part}, {Mean(off, ground)} to {Mean(lit, ground)}, change {change:0}, name {kept:0.00} of {Contrast(off) * 255f:0}"));
                if (change < 25f) wrong.Add($"{name}: its colour only changes by {change:0}");
                if (kept < 0.6f) wrong.Add($"{name}: its name keeps {kept:0.00} of its contrast");
            }
            CollectionAssert.IsEmpty(wrong);
        }

        /// <summary>The zones of the board and the life points: the buttons, Tentacules and the hand follow the moves, see WrongLights.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_EveryLine_LightsWhatItSpeaksOf_AndNothingElse()
        {
            var wanted = new Dictionary<int, string>
            {
                [1] = "Space", [2] = "Deck", [3] = "YellowTrash",
                [4] = "Field", [5] = "Field", [6] = "Field",
                [7] = "Invocations", [8] = "Invocations", [9] = "Effect",
                [33] = "LifePoints", [36] = "LifePoints", [37] = "LifePoints",
                [42] = "YellowTrash"
            };
            Time.captureDeltaTime = 1f / 30f;
            yield return EnterTutorialWithShortLines();
            var lights = new[] { "OnePlayer.HighLightPlane", "HightLightText" }.SelectMany(type =>
                Object.FindObjectsByType(FindType(type), FindObjectsSortMode.None).Select(each => (type, each))).ToArray();
            Assert.AreEqual(7, lights.Length, "setup: the six zones and the life points");
            var finger = PutAFingerOnTheBoard();
            var seen = new SortedDictionary<int, HashSet<string>>();
            var wrongButtons = new HashSet<string>();
            var pictured = new SortedSet<int>();
            var picture = (GameObject)Get(Find("TutoPlayerGameLoop"), "TutoPlayerGameLoop", "tutoImage");
            var nextMove = 0f;

            for (var until = Time.time + 120f; SceneManager.GetActiveScene().name == "TutoPlayerGame" && Time.time < until;)
            {
                wrongButtons.UnionWith(WrongLights());
                if (picture.activeInHierarchy) pictured.Add(Line());
                if (!seen.TryGetValue(Line(), out var atThisLine)) seen[Line()] = atThisLine = new HashSet<string>();
                atThisLine.Add(string.Join("+", lights.Where(light => (bool)Get(light.each, light.type, "isActivated"))
                    .Select(light => Get(light.each, light.type, "element").ToString())));

                if (Time.time >= nextMove && AskedMove() is { } asked && MovesInReach(finger).TryGetValue(asked, out var move))
                {
                    move();
                    nextMove = Time.time + 0.2f;
                }
                yield return null;
            }

            CollectionAssert.AreEqual(Enumerable.Range(0, 46), seen.Keys, "setup: not every line was read");
            Assert.IsEmpty(seen.Where(line => !line.Value.SetEquals(new[] { wanted.GetValueOrDefault(line.Key, "") }))
                .Select(line => $"line {line.Key}: [{string.Join("], then [", line.Value)}], wanted [{wanted.GetValueOrDefault(line.Key, "")}]"));
            Assert.IsEmpty(wrongButtons, "a button pulses at a line that does not wait for it");
            CollectionAssert.AreEqual(new[] { 25, 26 }, pictured, "the lines with the picture of the families");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator test_HighLightButton_SwitchedOffDuringItsPulse_NeverTurnsGreenAgain()
        {
            var button = new GameObject("button", typeof(RectTransform), typeof(Image), typeof(Button));
            var highlight = (MonoBehaviour)button.AddComponent(FindType("HighLightButton"));
            var image = button.GetComponent<Image>();
            var colours = new List<Color>();
            image.RegisterDirtyVerticesCallback(() => colours.Add(image.color));  // a green of one frame is seen too

            try
            {
                Set(highlight, "isActivated", true);
                // waits on the pulse itself: a fixed delay misses it after one slow frame
                for (var waited = 0f; waited < 5f && !colours.Contains(Color.green); waited += Time.unscaledDeltaTime) yield return null;
                CollectionAssert.Contains(colours, Color.green, "an active button does not pulse");

                for (var waited = 0f; waited < 5f && image.color != Color.white; waited += Time.unscaledDeltaTime) yield return null;  // white again, with a new pulse on its way
                Assert.AreEqual(Color.white, image.color, "setup: the button is still green");
                Set(highlight, "isActivated", false);
                colours.Clear();
                yield return new WaitForSeconds(1.2f);
                CollectionAssert.DoesNotContain(colours, Color.green, "the button flashed after its highlight was switched off");
            }
            finally
            {
                Object.Destroy(button);
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_AnyOrderOfTaps_KeepsTheGameInStepWithTheDialogue(
            [Values("follows the green button", "attacks at once", "attacks at once, waits for line 16 to press", "presses after line 16")] string player)
        {
            yield return EnterTutorialWithShortLines();
            yield return PutTheFirstCardsDown();

            var attacksAtOnce = player.StartsWith("attacks at once", StringComparison.Ordinal);
            bool Presses(int line) => player switch
            {
                "attacks at once, waits for line 16 to press" => line == 14 || line >= 16,
                // follows line 16 only when the press of line 14 was not taken
                "presses after line 16" => line == 14 || line >= 17 || (line == 16 && PhaseAndPlayer().Item1 == "Choose"),
                "follows the green button" => line >= 14,
                _ => true
            };
            var wrongLights = new List<string>();
            for (var until = Time.time + 40f; Line() < 20 && Time.time < until;)
            {
                wrongLights.AddRange(WrongLights());
                if (attacksAtOnce || Line() >= 19) yield return AttackIfTheGameLetsIt();
                if (Line() < 20 && Presses(Line())) Press(NextPhaseButton());
                yield return null;
            }

            Assert.AreEqual(20, Line(), "the tutorial is blocked");
            Assert.AreEqual(("Choose", "Player1"), PhaseAndPlayer(), "the turn of the opponent did not start with its first line");
            Assert.IsFalse(Board("GetCurrentPlayerCards").Contains("Jean-Michel Bruitages"), "the attack was skipped");
            Assert.IsEmpty(wrongLights.Distinct(), "a button does not pulse when, and only when, the line waits for it");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_CardThatHasAttacked_GetsNoAttackMenuAgain()
        {
            yield return EnterTutorialUpToTheAttack();
            var tentacules = BoardCard("Tentacules");
            yield return AttackIfTheGameLetsIt();
            Assert.IsFalse(Board("GetCurrentPlayerCards").Contains("Tentacules"), "setup: Tentacules did not attack");

            yield return Touch(tentacules);  // it lies in the yellow bin
            Assert.IsFalse(AttackButton().isActiveAndEnabled, "a card of the bin got the attack menu");
            Assert.IsEmpty(WrongLights());
        }

        /// <summary>The hand of the opponent is random: a Contre card in it asked for an answer nobody gives, and the effect card stayed in the hand.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_ContreCardInTheHandOfTheOpponent_LetsTheEffectCardBePutDown()
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(13);
            var opponent = Invoke(Resolve("ICardCollectionService"), "GetOpponentPlayerCards");
            var slime = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateCard", Asset("Slime"), Owner("Player1"));  // answers any card
            ((IList)opponent.GetType().GetField("HandCards").GetValue(opponent)).Add(slime);

            var asked = Activator.CreateInstance(FindType("JDG.Domain.Events.EffectCardPlayRequestedEvent"));
            asked.GetType().GetField("EffectCard").SetValue(asked,
                CardsOf("GetCurrentPlayerCards", "HandCards").Single(card => TitleOf(card) == "Musique de Mega Drive"));
            Invoke(Find("Cards.EffectCards.EffectFunctions"), "OnEffectCardPlayRequested", asked);
            yield return null;

            CollectionAssert.Contains(CardsOf("GetCurrentPlayerCards", "EffectCards").Select(TitleOf), "Musique de Mega Drive");
        }

        /// <summary>
        /// L'Elfette opens the only window of the tutorial, which answers by itself. The other Contre cards of the two hands, Slime
        /// for the opponent and Claquement de doigts for the player, change nothing.
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_LElfette_IsSentToTheYellowBinByLeCancer_WithoutATouch_ThenTheVideoOfTheContreCards()
        {
            yield return EnterTutorialUpToLElfette();
            string[] Titles(string side, string pile) => CardsOf(side, pile).Select(TitleOf).ToArray();
            void Give(string side, string title, string owner)
            {
                var cards = Invoke(Resolve("ICardCollectionService"), side);
                ((IList)cards.GetType().GetField("HandCards").GetValue(cards)).Add(
                    Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateCard", Asset(title), Owner(owner)));
            }
            CollectionAssert.Contains(Titles("GetOpponentPlayerCards", "HandCards"), "Le cancer", "setup: the opponent did not draw it");
            Give("GetOpponentPlayerCards", "Slime", "Player1");
            Give("GetCurrentPlayerCards", "Claquement de doigts", "Player2");
            Assert.IsTrue(Lit(HandButton()), "the hand does not pulse");

            yield return PutCardDown("L'Elfette");
            var overlay = GameObject.Find("ContreHandoffOverlay");
            Assert.IsNotNull(overlay, "the screen of the Contre cards did not open");
            Assert.IsFalse(HandIsOpen(), "the hand is still open under the screens of the opponent");
            var texts = overlay.GetComponentsInChildren(FindType("TMPro.TextMeshProUGUI"))
                .Select(each => (string)each.GetType().GetProperty("text").GetValue(each)).ToArray();
            CollectionAssert.Contains(texts, "Joueur 1 : une réaction est possible.");

            // Every touch of the screen ends on the shield, before and after the cards are shown
            var pickers = (GameObject)Get(Find("ContreCardPickerPresenter"), "ContreCardPickerPresenter", "panelRoot");
            void NothingIsInReach()
            {
                for (var x = 0.05f; x < 1f; x += 0.1f)
                for (var y = 0.05f; y < 1f; y += 0.1f)
                {
                    var hits = new List<RaycastResult>();
                    EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = new Vector2(x * Screen.width, y * Screen.height) }, hits);
                    Assert.AreEqual("TutoContreShield", hits.FirstOrDefault().gameObject?.name, $"touched at {x:P0}, {y:P0}");
                }
            }
            NothingIsInReach();
            yield return new WaitForSeconds(4f);
            Assert.IsTrue(pickers.activeInHierarchy, "the cards of the opponent are not shown");
            NothingIsInReach();
            Publish("BackButtonPressedEvent");
            Assert.IsFalse(AnyWindowOpen(), "Back opened a window behind the screens of the opponent");

            yield return WaitForLine(42);
            Assert.IsFalse(overlay.activeSelf || pickers.activeSelf || GameObject.Find("TutoContreShield") != null, "a screen of the opponent stayed");
            CollectionAssert.Contains(Titles("GetCurrentPlayerCards", "YellowCards"), "L'Elfette");
            CollectionAssert.DoesNotContain(Titles("GetCurrentPlayerCards", "HandCards"), "L'Elfette");
            CollectionAssert.DoesNotContain(Titles("GetCurrentPlayerCards", "InvocationCards"), "L'Elfette");
            CollectionAssert.Contains(Titles("GetOpponentPlayerCards", "YellowCards"), "Le cancer");
            CollectionAssert.Contains(Titles("GetOpponentPlayerCards", "HandCards"), "Slime", "another card than Le cancer was played");
            Assert.IsTrue(TouchIsDetected(), "the board does not answer any more");
            Assert.IsEmpty(WrongLights());

            yield return WaitForLine(43);
            var loop = Find("TutoPlayerGameLoop");
            Assert.IsTrue(((GameObject)Get(loop, "TutoPlayerGameLoop", "contreVideo")).activeSelf, "the video of the Contre cards does not play");
            Assert.IsFalse(((GameObject)Get(loop, "TutoPlayerGameLoop", "tutoVideo")).activeSelf, "the first video plays again");
            yield return WaitForLine(44);
            yield return WaitForScene("MainScreen");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_EachVideo_IsTheOneOfItsLine_AndLeavesABlackPicture()
        {
            yield return EnterTutorial();
            var loop = Find("TutoPlayerGameLoop");
            foreach (var (line, field, clip) in new[] { (29, "tutoVideo", "tuto"), (43, "contreVideo", "Contre") })
            {
                Invoke(loop, "TriggerScenarioAction", line);
                var video = (GameObject)Get(loop, "TutoPlayerGameLoop", field);
                var player = video.GetComponent<VideoPlayer>();
                Assert.AreEqual(clip, player.clip.name);
                player.playbackSpeed = 4f;  // the end still comes from the player; how long it lasts is no part of this test
                for (var until = Time.realtimeSinceStartup + 40f; video.activeSelf && Time.realtimeSinceStartup < until;) yield return null;
                Assert.IsFalse(video.activeSelf, "the video did not end: " + clip);

                var picture = new Texture2D(1, 1, TextureFormat.RGB24, false);
                RenderTexture.active = player.targetTexture;
                picture.ReadPixels(new Rect(player.targetTexture.width / 2f, player.targetTexture.height / 2f, 1, 1), 0, 0);
                RenderTexture.active = null;
                Assert.AreEqual(Color.black, picture.GetPixel(0, 0), "the next video would start on the last picture of " + clip);
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_EveryLineHasItsTrigger_AndEveryVoiceItsLine()
        {
            yield return EnterTutorial();
            var ui = Find("DialogueUI");
            var dialogue = Get(ui, "DialogueUI", "testDialogue");
            var lines = (string[])Get(dialogue, "DialogueObject", "dialogue");
            var voiced = (int[])Get(dialogue, "DialogueObject", "soundDialogueIndex");
            Assert.AreEqual(lines.Length, ((Array)Get(dialogue, "DialogueObject", "nextDialogueTriggers")).Length);
            Assert.AreEqual(voiced.Length, ((Array)Get(dialogue, "DialogueObject", "audioClips")).Length);
            StringAssert.StartsWith("On a vu tous les types de cartes", lines[voiced.Last()], "the last voice speaks over another line");
            var blueCards = Array.FindIndex(lines, line => line.StartsWith("Les cartes bleues", StringComparison.Ordinal));
            Assert.AreEqual(lines[blueCards].Length + lines[blueCards + 1].Length, FindType("DialogueUI").GetMethod("ComputeLengthText", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new[] { dialogue, voiced, blueCards }),
                "the voice of the effect cards is shared with the lines of L'Elfette, which are written too fast");
        }

        /// <summary>Half of the moves are the asked one, the others any control in reach. A failure lists the moves, to replay the order.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_RandomPlayer_ReachesTheLastLine([NUnit.Framework.Range(1, 40)] int seed)
        {
            Time.captureDeltaTime = 1f / 30f;
            yield return EnterTutorialWithShortLines();
            var random = new System.Random(seed);
            var finger = PutAFingerOnTheBoard();
            var played = new List<string>();
            var wrong = new List<string>();
            var (line, lineSince, nextMove, holdSince, unlitFrames) = (0, Time.time, Time.time, -1f, 0);

            while (SceneManager.GetActiveScene().name == "TutoPlayerGame" && Time.time - lineSince < 90f && wrong.Count == 0)
            {
                wrong.AddRange(WrongLights());
                unlitFrames = TentaculesIsAwaited() && !AnyWindowOpen() && !TentaculesIsLit() && !(AttackButton().isActiveAndEnabled && Lit(AttackButton()))
                    ? unlitFrames + 1 : 0;
                if (unlitFrames > 3) wrong.Add("nothing pulses at line 19");
                if (line < 20 && Line() >= 20)
                {
                    if (PhaseAndPlayer() != ("Choose", "Player1")) wrong.Add($"line 20 starts at {PhaseAndPlayer()}");
                    if (!Board("GetCurrentPlayerCards").SequenceEqual(new[] { "Fisti", "Le Pyro-Barbare" }))
                        wrong.Add("after the attack player one has " + string.Join(", ", Board("GetCurrentPlayerCards")));
                }
                if (Line() != line) (line, lineSince) = (Line(), Time.time);

                if (holdSince >= 0f && Time.time - holdSince >= 0.6f && TouchIsDetected()) Publish("LongTouchEvent");
                if (holdSince >= 0f && Time.time - holdSince >= 0.7f)
                {
                    Publish("TouchEndedEvent");
                    holdSince = -1f;
                }
                if (holdSince < 0f && Time.time >= nextMove)
                {
                    var moves = MovesInReach(finger);
                    if (moves.Count > 1 && random.Next(4) > 0) moves.Remove("back");  // always in reach, it would hide the others
                    var asked = random.Next(2) == 0 ? AskedMove() : null;
                    if (asked == null || !moves.ContainsKey(asked))
                    {
                        // a kind first, or the many cards would hide the buttons
                        var kinds = moves.Keys.GroupBy(move => move.Split(':')[0]).ToArray();
                        var kind = kinds[random.Next(kinds.Length)].ToArray();
                        asked = kind[random.Next(kind.Length)];
                    }
                    played.Add($"{line} {asked}");
                    if (asked.StartsWith("hold", StringComparison.Ordinal)) holdSince = Time.time;
                    moves[asked]();
                    nextMove = Time.time + random.Next(3, 16) / 30f;
                }
                yield return null;
            }

            var order = $"seed {seed}, each move after the line it was made at: {string.Join(" | ", played)}";
            Assert.IsEmpty(wrong, order);
            Assert.AreEqual(45, line, "the tutorial is blocked, " + order);
            yield return WaitForScene("MainScreen");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_LongPressBeforeTheAttack_LeavesTheAwaitedMovePulsing()
        {
            yield return EnterTutorialUpToTheAttack();
            var tentacules = BoardCard("Tentacules");
            yield return Touch(tentacules);
            yield return new WaitForSeconds(0.2f);  // the pulse of "Attaquer" has started

            Publish("LongTouchEvent");
            yield return null;
            Assert.IsFalse(AttackButton().isActiveAndEnabled, "setup: the long press did not hide the attack menu");
            Assert.IsTrue(TentaculesIsLit(), "nothing pulses any more");
            Publish("TouchEndedEvent");

            yield return Touch(tentacules);
            var pulsed = false;
            for (var until = Time.time + 1.5f; !pulsed && Time.time < until;)
            {
                pulsed = AttackButton().GetComponent<Image>().color == Color.green;
                yield return null;
            }
            Assert.IsTrue(pulsed, "\"Attaquer\" does not pulse in the menu that was opened again");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_LeftWithTheTargetWindowOpen_LeavesNoPulseToTheNextGame()
        {
            yield return EnterTutorialUpToTheAttack();
            yield return Touch(BoardCard("Tentacules"));
            Press(AttackButton());
            yield return null;
            object Pulsing() => FindType("DisplayCards").GetProperty("CardToHighlight").GetValue(null);
            Assert.AreEqual("Jean-Michel Bruitages", Pulsing(), "setup: the target window did not open");

            var written = WarningsAndErrors();
            // Unity chooses what goes first with a scene: here the pool goes before the window, and a card of the window after it
            var card = Object.Instantiate(WindowCards().First().gameObject);
            Object.DontDestroyOnLoad(card);
            _cleanUp.Add(() => Object.Destroy(card));
            var shownCard = FindType("CardDisplay").GetProperty("InGameCard");
            shownCard.SetValue(card.GetComponent(shownCard.DeclaringType), shownCard.GetValue(WindowCards().First().GetComponent(shownCard.DeclaringType)));
            ((List<GameObject>)Get(((Component)OpenWindows().Single()).GetComponentInChildren(FindType("DisplayCards")), "DisplayCards", "associatedGameObject")).Add(card);
            Object.DestroyImmediate(Find("CardPoolManager"));
            yield return LeaveTheTutorial();
            Assert.IsNull(Pulsing(), "the target of the tutorial would pulse in a two-player game");
            Assert.IsEmpty(written.Where(message => message.Contains("CardPoolManager")), "the window that goes with its scene looks for the pool of its cards");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_PlayedToItsLastLine_GoesBackToTheMenu()
        {
            yield return EnterTutorialUpToLElfette();
            yield return PutCardDown("L'Elfette");
            yield return WaitForLine(45);
            yield return WaitForScene("MainScreen");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_LeavesEveryCardToTheTwoPlayers(
            [Values("left at its first line", "left with the target window open", "played to its last line", "started twice")] string way)
        {
            yield return EnterMainScreen();
            Invoke(Decks(), "ResetDeckPools");  // they outlive the scenes: as at the start of the game, whatever ran before
            var offered = OfferedCards();

            switch (way)
            {
                case "left with the target window open":
                    yield return EnterTutorialUpToTheAttack();
                    yield return Touch(BoardCard("Tentacules"));
                    Press(AttackButton());
                    yield return null;
                    yield return LeaveTheTutorial();
                    break;
                case "played to its last line":
                    Time.captureDeltaTime = 1f / 30f;  // the time of the way is no part of this test; TearDown puts it back
                    yield return test_Tutorial_PlayedToItsLastLine_GoesBackToTheMenu();
                    break;
                default:
                    yield return EnterTutorial();
                    yield return LeaveTheTutorial();
                    break;
            }

            if (way == "started twice")
            {
                Invoke(Find("SceneLoader"), "GoToTutorial");  // from the menu it came back to, not through _preload
                yield return WaitForGame("TutoPlayerGame");
                CollectionAssert.IsSubsetOf(new[] { "Cliché Raciste", "Musique de Mega Drive", "L'Elfette" },
                    CardsOf("GetOpponentPlayerCards", "HandCards").Select(TitleOf), "the second tutorial deals other cards");
                yield return LeaveTheTutorial();
            }

            CollectionAssert.AreEqual(offered, OfferedCards(), "cards are missing from the menu after the tutorial");
        }

        private IEnumerator LeaveTheTutorial()
        {
            if (AnyWindowOpen())
            {
                // Back waits for the answer to a window: the scene goes without it
                Invoke(Get(Find("TutoPlayerGameLoop"), "GameLoop", "_sceneLoaderService"), "LoadMainScreen");
                yield return WaitForScene("MainScreen");
                yield break;
            }
            Publish("BackButtonPressedEvent");
            yield return null;
            Press(TopWindow().GetComponentsInChildren<Button>().Single(button => button.name == "PositiveButton"));
            yield return WaitForScene("MainScreen");
        }

        private static object Decks() => Get(Find("SceneLoader"), "SceneLoader", "_deckManagementService");

        /// <summary>The cards the menu offers, those of player one then those of player two.</summary>
        private static string[] OfferedCards()
        {
            var decks = Decks();
            return new[] { "Deck1AllCards", "Deck2AllCards" }
                .SelectMany(pool => ((IEnumerable)decks.GetType().GetProperty(pool).GetValue(decks)).Cast<object>().Select(card => pool + ": " + TitleOf(card)))
                .ToArray();
        }

        [Test]
        public void test_Volumes_ChosenInTheOptions_ComeBackAtTheNextStart()
        {
            var keys = new[] { "JDG_MusicVolume", "JDG_SoundEffectVolume" };
            var saved = keys.Where(PlayerPrefs.HasKey).ToDictionary(key => key, key => PlayerPrefs.GetFloat(key));
            var audioSystem = FindType("Sound.AudioSystem");
            var instance = audioSystem.BaseType.BaseType.BaseType.GetProperty("Instance");
            var running = instance.GetValue(null);
            var objects = new List<GameObject>();

            // What a start of the game does: a new audio system, with the volumes of the preload scene
            (Component system, AudioSource music, AudioSource effects) Start()
            {
                instance.GetSetMethod(true).Invoke(null, new object[] { null });
                var root = new GameObject("audio");
                objects.Add(root);
                root.SetActive(false);
                var system = root.AddComponent(audioSystem);
                var music = root.AddComponent<AudioSource>();
                var effects = root.AddComponent<AudioSource>();
                music.volume = 0.277f;
                effects.volume = 0.114f;
                audioSystem.GetField("musicAudioSource", AnyInstance).SetValue(system, music);
                audioSystem.GetField("soundEffectAudioSource", AnyInstance).SetValue(system, effects);
                root.SetActive(true);
                return (system, music, effects);
            }

            try
            {
                foreach (var key in keys) PlayerPrefs.DeleteKey(key);
                var first = Start();
                Assert.AreEqual(0.277f, first.music.volume, 0.001f, "music without a saved volume");
                Assert.AreEqual(0.114f, first.effects.volume, 0.001f, "sound effects without a saved volume");

                Invoke(first.system, "ChangeMusicVolume", 0f);
                Invoke(first.system, "ChangeSoundEffectVolume", 0.6f);
                var next = Start();

                Assert.AreEqual(0f, next.music.volume, 0.001f, "the music was muted");
                Assert.AreEqual(0.6f, next.effects.volume, 0.001f, "the sound effects were raised");
            }
            finally
            {
                objects.ForEach(Object.DestroyImmediate);
                instance.GetSetMethod(true).Invoke(null, new[] { running });
                foreach (var key in keys) PlayerPrefs.DeleteKey(key);
                foreach (var pair in saved) PlayerPrefs.SetFloat(pair.Key, pair.Value);
                PlayerPrefs.Save();
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Back_AnswersNonToThePauseWindow_AndAsksAgainAfterIt()
        {
            yield return EnterTwoPlayerGame();

            for (var time = 1; time <= 2; time++)
            {
                PressBack();
                yield return null;
                Assert.AreEqual(1, OpenWindowCount(), $"Back did not open the pause window, time {time}");
                PressBack();
                yield return null;
                Assert.AreEqual(0, OpenWindowCount(), $"Back did not close the pause window, time {time}");
                Assert.AreEqual("Game", SceneManager.GetActiveScene().name, "Back left the game");
            }

            PressBack();
            yield return null;
            Press(TopWindow().GetComponentsInChildren<Button>().Single(button => button.name == "PositiveButton"));
            yield return null;
            PressBack();
            Assert.IsFalse(AnyWindowOpen(), "Back asks again while the menu loads");
            yield return WaitForScene("MainScreen");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Back_DoesNotOpenThePauseWindow_OverAWindowThatWaitsForAnAnswer()
        {
            yield return OpenEquipmentSelector();

            PressBack();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "Back opened the pause window over a choice");

            yield return CloseWindow();
            PressBack();  // closes the hand
            PressBack();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "Back does not ask to leave once the choice is made");
            yield return CloseWindow();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Back_ClosesTheMenuOfACard_ThenTheHand_BeforeItAsksToLeave()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            var playerOne = Owner("Player1");
            Invoke(Find("GameLoop"), "HandleSingleTouch", PlaceInvocation("Sangoku", playerOne), playerOne, false);
            yield return null;
            Assert.IsTrue(AttackMenu().activeSelf, "setup: the menu of the card on the board did not open");
            PressBack();
            yield return null;
            Assert.IsFalse(AttackMenu().activeSelf, "Back did not close the menu of the card on the board");
            Assert.AreEqual(0, OpenWindowCount(), "Back asked to leave the game over the menu of a card");

            var menu = Find("InGameMenuScript");
            var miniMenu = (GameObject)Get(menu, "InGameMenuScript", "miniMenuCard");
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard", Asset("Fantôme De Japonaise"), playerOne);
            Invoke(menu, "ClickHandCard");
            yield return null;
            ClickCard(card);
            Assert.IsTrue(miniMenu.activeSelf, "setup: the menu of the card in the hand did not open");
            var hand = (GameObject)Get(menu, "InGameMenuScript", "handScreen");
            PressBack();
            yield return null;
            Assert.IsFalse(miniMenu.activeSelf, "Back did not close the menu of the card in the hand");
            Assert.IsTrue(hand.activeSelf, "the hand closed with the menu of its card");
            Assert.AreEqual(0, OpenWindowCount(), "Back asked to leave the game over the hand");
            ClickCard(card);
            Assert.IsTrue(miniMenu.activeSelf, "a touch on the card does not bring its menu back");

            PressBack();
            PressBack();
            yield return null;
            Assert.IsFalse(hand.activeSelf, "Back did not close the hand");
            Assert.IsTrue(((GameObject)Get(menu, "InGameMenuScript", "backgroundInformation")).activeSelf, "the board did not come back");
            Assert.AreEqual(0, OpenWindowCount(), "Back asked to leave the game with the hand");
            PressBack();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "Back does not ask to leave once nothing is open");
            yield return CloseWindow();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_MenusOfTheBoardAndOfTheHand_AreNotOpenTogether()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            var playerOne = Owner("Player1");
            var card = PlaceInvocation("Sangoku", playerOne);
            Invoke(Find("InGameMenuScript"), "ClickHandCard");
            yield return null;
            Invoke(Find("GameLoop"), "HandleSingleTouch", card, playerOne, false);  // the board shows beside the hand
            Assert.IsTrue(AttackMenu().activeSelf, "setup: the menu of the card on the board did not open");

            ClickCard(Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard", Asset("Fantôme De Japonaise"), playerOne));
            Assert.IsFalse(AttackMenu().activeSelf, "a menu of the board would stay behind the window that \"Poser la carte\" opens");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Back_ClosesTheDetailOfACard_BeforeItAsksToLeave()
        {
            yield return OpenCardDetail();

            PressBack();
            yield return null;
            Assert.AreEqual(0, OpenWindowCount(), "Back asked to leave the game over the detail of a card");
            AssertTheHandIsBack();

            PressBack();
            yield return null;
            Assert.IsFalse(((GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "handScreen")).activeSelf, "Back did not close the hand");
            Assert.AreEqual(0, OpenWindowCount(), "Back asked to leave the game with the hand");
            PressBack();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "Back did not ask to leave once the detail and the hand were closed");
            yield return CloseWindow();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardPutDownFromItsDetail_ShowsTheHandAgain_NotAnEmptyOne()
        {
            yield return OpenCardDetail();

            Invoke(Find("InGameMenuScript"), "ClickPutCard");
            yield return null;
            yield return null;
            AssertTheHandIsBack();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardDetail_HasItsButtonsInsideTheScreen_AtTheScaleOfTheCanvas()
        {
            yield return OpenCardDetail();
            var menu = ((GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "miniMenuCard")).transform;
            var canvas = menu.GetComponentInParent<Canvas>().rootCanvas;
            var corners = new Vector3[4];

            foreach (RectTransform button in menu)
            {
                button.GetWorldCorners(corners);
                Assert.GreaterOrEqual(corners[0].x, Screen.safeArea.xMin - 1f, $"{button.name} is out on the left");
                Assert.GreaterOrEqual(corners[0].y, Screen.safeArea.yMin - 1f, $"{button.name} is out at the bottom");
                Assert.LessOrEqual(corners[2].x, Screen.safeArea.xMax + 1f, $"{button.name} is out on the right");
                Assert.LessOrEqual(corners[2].y, Screen.safeArea.yMax + 1f, $"{button.name} is out at the top");
            }

            var wanted = (Vector3)Get(Find("InGameMenuScript"), "InGameMenuScript", "buttonGroupPosition") * canvas.scaleFactor;
            Debug.Log($"card detail: screen {Screen.width}x{Screen.height}, scale {canvas.scaleFactor}, menu {menu.position}, wanted {wanted}");
            Assert.AreEqual(wanted.x, menu.position.x, 1f, "the buttons do not follow the scale of the canvas");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardDetail_OfASecondCard_ShowsThatCard()
        {
            yield return OpenCardDetail();
            var menu = Find("InGameMenuScript");
            Invoke(menu, "DetailCardClick");  // "Retour"
            yield return null;
            var second = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard",
                Asset("Frangipanus"), Owner("Player1"));
            ClickCard(second);
            Invoke(menu, "DetailCardClick");
            yield return null;
            yield return null;  // the texts are written in Update

            var panel = (GameObject)Get(menu, "InGameMenuScript", "detailCardPanel");
            var display = panel.GetComponentInChildren(FindType("CardDisplay"), true);
            var shownCard = Get(display, "CardDisplay", "_card");
            var title = Get(panel.GetComponentInChildren(FindType("UpdateDescription"), true), "UpdateDescription", "titleCardText");
            Assert.AreSame(Asset("Frangipanus"), shownCard, "the detail still shows the first card");
            Assert.AreEqual(shownCard.GetType().GetProperty("Title").GetValue(shownCard),
                title.GetType().GetProperty("text").GetValue(title), "the panel still names the first card");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_MessageBox_CanBeReadOnItsParchment_AndEveryMessageFits()
        {
            yield return EnterTwoPlayerGame();
            using var screen = new ScreenPicture(2340, 1080);
            yield return null;
            yield return OpenMessageBox();
            var window = ((Component)OpenWindows().Single()).transform;
            window.position = OverlayCanvas().transform.position;  // it opens at the centre of a screen that batch mode does not have
            yield return null;
            var title = TextNamed(window, "TitleText");
            var body = TextNamed(window, "DescriptionText");
            foreach (var text in new[] { title, body }) ((Behaviour)text).enabled = false;
            var picture = screen.Take();
            _cleanUp.Add(() => Object.Destroy(picture));
            var wrong = new List<string>();
            foreach (var text in new[] { title, body })
            {
                var contrast = ScreenPicture.LowestContrast(picture, OnScreen(text), ((Graphic)text).color);
                if (contrast < 4.5f) wrong.Add($"{text.name} on the parchment: {contrast:0.0} to 1");
                ((Behaviour)text).enabled = true;
            }

            var longest = Resources.LoadAll<ScriptableObject>("Cards").Select(TitleOf).OrderByDescending(name => name.Length).First();
            var json = Resources.Load<TextAsset>("Localization/fr").text;
            string[] Values(string part) => Regex.Matches(part, "\"\\w+\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Cast<Match>()
                .Select(match => Regex.Unescape(match.Groups[1].Value)).ToArray();
            var messages = Values(json);
            var titles = Values(Regex.Match(json, "\"CARDS_SELECTOR_TITLE\": \\{(.*?)\\n  \\}", RegexOptions.Singleline).Groups[1].Value);
            Assert.Greater(titles.Length, 10, "setup: the titles of the selectors were not read");
            Assert.Greater(messages.Length, 100, "setup: the messages were not read");
            // a mark after a letter is a plural, the first and the last one are names, the others numbers
            IEnumerable<string> Filled(IEnumerable<string> texts) => texts.SelectMany(text => new[] { longest, "Squalala !" }.Select(name =>
                Regex.Replace(Regex.Replace(text, "(?<=\\w)\\{\\d\\}", "s"), "\\{[12]\\}", "10").Replace("{0}", name).Replace("{3}", name))).Distinct();
            foreach (var (text, message) in Filled(messages).Append("Veux-tu chercher directement Jean-Michel Bruitages dans ta pioche ?").Select(message => (body, message)).Concat(Filled(titles).Select(message => (title, message))))
            {
                Write(text, message);
                if (!Fits(text)) wrong.Add($"does not fit in {text.name}: {message}");
                wrong.AddRange(BadLines(text).Select(line => $"{line} in: {message}"));
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_HandAndMessageBox_LookTheSame_OnEveryScreen([Values("Game", "TutoPlayerGame")] string scene)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            var menu = Find("InGameMenuScript");
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (800, 480), (1600, 720), (2340, 1080), (2560, 1600) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                Invoke(menu, "ClickHandCard");
                yield return null;
                yield return null;  // the cards of the opening before are gone, the new ones are laid out
                var cards = ((List<GameObject>)Get(Find("HandCardDisplay"), "HandCardDisplay", "CreatedCards"))
                    .Select(card => OnScreen(card.transform)).ToArray();
                var view = OnScreen(((GameObject)Get(menu, "InGameMenuScript", "handScreen")).transform);
                var share = cards[0].width / (cards[1].xMin - cards[0].xMin);
                if (Mathf.Abs(share - 0.688f) > 0.01f) wrong.Add($"{width}x{height}: a card takes {share:P0} of its place, 69 % at 2340x1080");
                if (Mathf.Abs(cards[0].width / cards[0].height - 300f / 415f) > 0.005f) wrong.Add($"{width}x{height}: a card is {cards[0].width / cards[0].height:0.000} wide for 1 high, its scan 0.723");
                if (cards[0].yMin < view.yMin || cards[0].yMax > view.yMax) wrong.Add($"{width}x{height}: the cards of the hand are cut");
                Invoke(menu, "ClickHandCard");

                yield return OpenMessageBox();
                var box = OnScreen(((Component)OpenWindows().Single()).transform.GetChild(0));
                if (Mathf.Abs(box.width / width - 0.419f) > 0.01f) wrong.Add($"{width}x{height}: the window takes {box.width / width:P0} of the screen, 42 % at 2340x1080");
                if (box.xMin < 0f || box.yMin < 0f || box.xMax > width || box.yMax > height) wrong.Add($"{width}x{height}: the window is out of the screen, {box}");
                yield return CloseMessageBox();
            }
            CollectionAssert.IsEmpty(wrong);
        }

        /// <summary>The board follows the camera and the labels the canvas: their relation must not change with the shape of the screen.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_Board_IsWhole_AndClearOfTheLabels_OnEveryScreen([Values("Game", "TutoPlayerGame")] string scene)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            if (scene == "TutoPlayerGame") ((Component)Find("DialogueUI")).gameObject.SetActive(false);
            var camera = Camera.main;
            var board = camera.transform.parent.GetComponent<Renderer>().bounds;
            var card = ((Component)Object.FindFirstObjectByType(FindType("PhysicalCardDisplay"))).GetComponent<Renderer>().bounds.size;
            Assert.AreEqual(22.9f, card.z, 0.1f, "setup: the size of a card");
            Assert.AreEqual(300f / 415f, card.x / card.z, 0.005f, "a card of the board has not the shape of its scan");
            var places = new List<(string name, Vector3 centre)>();
            foreach (var player in new[] { "Player1Locations", "Player2Locations" })
            {
                var all = FindType("CardLocation").GetField(player, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                foreach (var field in all.GetType().GetFields())
                {
                    if (field.GetValue(all) is Vector3 one) places.Add(($"{player}.{field.Name}", one));
                    else places.AddRange(((Vector3[])field.GetValue(all)).Select((place, slot) => ($"{player}.{field.Name}[{slot}]", place)));
                }
                places.AddRange(places.Where(each => each.name == player + ".YellowTrash").Select(each => (each.name + " of 20 cards", each.centre + Vector3.up * 1.9f)).ToArray());
            }
            var labels = new[] { "CurrentPlayerText", "PhaseText", "LifePointP1Label", "LifePointP1Text", "LifePointP2Label", "LifePointP2Text" }.Select(name => TextNamed(null, name))
                .Concat(new Component[] { NextPhaseButton(), HandButton() }).ToArray();

            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (800, 480), (2560, 1600), (1280, 720), (2340, 1080), (2400, 1080), (2520, 1080) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                yield return null;
                var texts = labels.Select(each => (each.name, place: Ink(each))).ToArray();
                foreach (var (name, place) in texts)
                    if (place.xMin < 0f || place.yMin < 0f || place.xMax > width || place.yMax > height) wrong.Add($"{width}x{height}: {name} is out of the screen, {place}");

                camera.aspect = (float)width / height;
                for (var side = 1; side <= 2; side++)
                {
                    Rect OnBoard(Vector3 centre, Vector3 size)
                    {
                        var a = camera.WorldToViewportPoint(centre - new Vector3(size.x, 0f, size.z) / 2f);
                        var b = camera.WorldToViewportPoint(centre + new Vector3(size.x, 0f, size.z) / 2f);
                        return Rect.MinMaxRect(Mathf.Min(a.x, b.x) * width, Mathf.Min(a.y, b.y) * height, Mathf.Max(a.x, b.x) * width, Mathf.Max(a.y, b.y) * height);
                    }
                    var drawn = OnBoard(board.center, board.size);
                    foreach (var (name, place) in places.Select(each => (each.name, OnBoard(each.centre, card))).Append(("the board", drawn)))
                    {
                        var margin = name.EndsWith("20 cards", StringComparison.Ordinal) ? 0f : 0.005f * height;  // a pile rises towards the camera
                        if (place.yMin < margin || place.yMax > height - margin || place.xMin < 0f || place.xMax > width)
                            wrong.Add($"{width}x{height}, side {side}: {name} goes from {place.yMin:0.0} to {place.yMax:0.0}");
                    }
                    foreach (var (name, place) in texts)
                        if (place.Overlaps(drawn)) wrong.Add($"{width}x{height}, side {side}: {name} is over the board, {place}");
                    camera.transform.Rotate(0f, 0f, 180f);  // the screen turns with the player
                }
                camera.ResetAspect();
            }
            CollectionAssert.IsEmpty(wrong);
        }

        /// <summary>Where a text is written, or a button is drawn, on the screen.</summary>
        private static Rect Ink(Component graphic)
        {
            if (!(graphic.GetType().GetProperty("textBounds")?.GetValue(graphic) is Bounds written)) return OnScreen(graphic);
            var min = graphic.transform.TransformPoint(written.min);
            var max = graphic.transform.TransformPoint(written.max);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Hand_HasOneBackground_AndAScrollBarOnlyWhenItScrolls([Values("Game", "TutoPlayerGame")] string scene)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            using var screen = new ScreenPicture(2340, 1080);
            yield return null;
            Invoke(Find("InGameMenuScript"), "ClickHandCard");
            yield return null;
            var display = Find("HandCardDisplay");
            var panel = ((Component)display).GetComponentInParent<ScrollRect>();
            var bar = panel.horizontalScrollbar;
            var deck = CardsOf("GetCurrentPlayerCards", "Deck");
            foreach (var count in new[] { 1, 3, 4, 8 })
            {
                var hand = (IList)Activator.CreateInstance(typeof(ObservableCollection<>).MakeGenericType(FindType("InGameCard")));
                foreach (var card in deck.Take(count)) hand.Add(card);
                Invoke(display, "BuildCards", hand);
                for (var frame = 0; frame < 3; frame++) yield return null;

                var backgrounds = panel.GetComponentsInChildren<Image>()
                    .Where(image => image.enabled && image.GetComponentInParent(FindType("OnHover")) == null && image.GetComponentInParent<Scrollbar>() == null);
                CollectionAssert.AreEqual(new[] { panel.name }, backgrounds.Select(image => image.name).ToArray(), $"backgrounds behind {count} cards");
                Assert.AreEqual(count > 3, bar.gameObject.activeSelf, $"the scroll bar under {count} cards");
                if (count > 3) Assert.Less(bar.size, 1f, "the handle fills its bar");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardDetail_WritesItsCardsAtOneSize_InWholeAndWellBrokenLines([Values("Game", "TutoPlayerGame")] string scene)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            var menu = Find(scene == "Game" ? "InGameMenuScript" : "TutoInGameMenuScript");
            ((GameObject)Get(menu, "InGameMenuScript", "detailCardPanel")).SetActive(true);
            var panel = (Component)Find("UpdateDescription");
            var card = FindType("CardDisplay").GetProperty("Card");
            Component Shown(string field) => (Component)Get(panel, "UpdateDescription", field);
            var window = ((GameObject)Get(menu, "InGameMenuScript", "detailCardPanel")).transform;
            var label = TextNamed(window, "DescriptionLabel");
            var star = OnScreen(((GameObject)Get(panel, "UpdateDescription", "collectorImage")).transform);
            float WrittenSize(Component text)
            {
                Characters(text);
                return (float)text.GetType().GetProperty("fontSize").GetValue(text) * text.transform.lossyScale.x;
            }
            var sizes = new Dictionary<string, List<float>> { ["shortDescriptionText"] = new List<float>(), ["descriptionText"] = new List<float>() };
            var wrong = new List<string>();
            var cards = Resources.LoadAll<ScriptableObject>("Cards");
            Assert.AreEqual(166, cards.Length, "setup: cards");
            foreach (var each in cards)
            {
                card.SetValue(panel.GetComponent(FindType("CardDisplay")), each);
                Invoke(panel, "Refresh");
                foreach (var field in new[] { "titleCardText", "shortDescriptionText", "descriptionText", "familyText" })
                {
                    var text = Shown(field);
                    if (!text.gameObject.activeInHierarchy || string.IsNullOrEmpty(Drawn(text))) continue;
                    if (!Fits(text)) wrong.Add($"{TitleOf(each)}: {field} does not fit");
                    wrong.AddRange(BadLines(text).Select(line => $"{TitleOf(each)}: {field}: {line}"));
                    if (sizes.TryGetValue(field, out var list)) list.Add((float)text.GetType().GetProperty("fontSize").GetValue(text));
                }
                if (WrittenSize(Shown("titleCardText")) < WrittenSize(label)) wrong.Add($"{TitleOf(each)}: the title is smaller than « Description »");
                var title = Ink(Shown("titleCardText"));
                if (title.yMin < Ink(label).yMax) wrong.Add($"{TitleOf(each)}: the title runs into « Description »");
                if (title.xMax > star.xMin) wrong.Add($"{TitleOf(each)}: the title runs into the star");
                if (title.yMax > OnScreen(window.GetComponent<Image>()).yMax) wrong.Add($"{TitleOf(each)}: the title is out of the window");
            }
            foreach (var pair in sizes)
            {
                Debug.Log($"[sizes] {scene} {pair.Key}: " + string.Join(", ", pair.Value.GroupBy(size => size)
                    .OrderByDescending(group => group.Key).Select(group => $"{group.Key:0.##} x{group.Count()}")));
            }
            CollectionAssert.IsEmpty(wrong);
            Assert.IsTrue(sizes["shortDescriptionText"].All(size => size == 32f), "the descriptions have several sizes");
            Assert.GreaterOrEqual(sizes["descriptionText"].Count(size => size == 32f), 135, "most rule texts do not have the same size");
            Assert.LessOrEqual(sizes["descriptionText"].Max(), 32f, "a rule text is larger than the others");
            Assert.GreaterOrEqual(sizes["descriptionText"].Min(), 27f, "a rule text is much smaller than the others");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardDetail_StartsEveryTextAtOneLeftEdge_AwayFromThePicture_OnEveryScreen([Values("Game", "TutoPlayerGame")] string scene)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            var menu = Find(scene == "Game" ? "InGameMenuScript" : "TutoInGameMenuScript");
            Set(menu, "CurrentSelectedCard", Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard",
                Asset("Koaloutre-Ornithambas Lapinzord nain de Californie"), Owner("Player1")));
            Invoke(menu, "DetailCardClick");
            var panel = ((GameObject)Get(menu, "InGameMenuScript", "detailCardPanel")).transform;
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (2560, 1600), (2340, 1080), (2400, 1080), (2520, 1080) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                yield return null;
                var unit = panel.lossyScale.x;
                var picture = OnScreen(panel.GetComponentInChildren(FindType("CardDisplay")));
                if (Mathf.Abs(picture.width / picture.height - 300f / 415f) > 0.005f) wrong.Add($"{width}x{height}: the picture is {picture.width / picture.height:0.000} wide for 1 high, its scan 0.723");
                foreach (var name in new[] { "Title Text", "DescriptionLabel", "ShortDescriptionText", "FamilyLabel", "CardTypeText", "DetailDescriptionText" })
                {
                    var text = TextNamed(panel, name);
                    var pen = (float)CharacterField(Characters(text).First(each => (bool)CharacterField(each, "isVisible")), "origin");
                    var margin = (text.transform.TransformPoint(pen, 0f, 0f).x - picture.xMax) / unit;
                    if (Mathf.Abs(margin - 43f) > 1.5f) wrong.Add($"{width}x{height}: {name} starts {margin:0.#} from the picture instead of 43");
                }
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardDetail_LinesItsLabelsUpWithTheirValues_AwayFromTheEdge([Values("Game", "TutoPlayerGame")] string scene)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            var menu = Find(scene == "Game" ? "InGameMenuScript" : "TutoInGameMenuScript");
            Set(menu, "CurrentSelectedCard", Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard",
                Asset("Cliché Raciste"), Owner("Player1")));
            Invoke(menu, "DetailCardClick");
            yield return null;
            yield return null;
            var panel = ((GameObject)Get(menu, "InGameMenuScript", "detailCardPanel")).transform;
            var unit = panel.lossyScale.x;
            // where the pen starts, where it stops, and the line it writes on, in units of the canvas
            (float start, float end, float line) Pen(string name)
            {
                var text = TextNamed(panel, name);
                var drawn = Characters(text).Where(each => (bool)CharacterField(each, "isVisible")).ToArray();
                float X(object character, string field) => text.transform.TransformPoint((float)CharacterField(character, field), 0f, 0f).x / unit;
                return (X(drawn.First(), "origin"), X(drawn.Last(), "xAdvance"),
                    text.transform.TransformPoint(0f, (float)CharacterField(drawn.First(), "baseLine"), 0f).y / unit);
            }

            var picture = OnScreen(panel.GetComponentInChildren(FindType("CardDisplay")));
            Assert.AreEqual(300f / 415f, picture.width / picture.height, 0.005f, "the picture of the card has not the shape of its scan");
            var wrong = new List<string>();
            void Near(float expected, float actual, string what)
            {
                if (Mathf.Abs(expected - actual) > 1.5f) wrong.Add($"{what}: {actual:0.#} instead of {expected:0.#}");
            }
            Near(Pen("Title Text").start, Pen("DescriptionLabel").start, "« Description » starts under the title");
            var gap = Pen("AttackText").start - Pen("AttackLabel").end;
            foreach (var (label, value) in new[] { ("AttackLabel", "AttackText"), ("DefenseLabel", "DefenseText"), ("FamilyLabel", "FamilyText") })
            {
                Near(gap, Pen(value).start - Pen(label).end, $"distance of {value} from its label");
                Near(Pen(label).line, Pen(value).line, $"line of {value}");
            }
            Near(Pen("AttackLabel").line, Pen("DefenseLabel").line, "line of the defence");

            var corners = new Vector3[4];
            foreach (RectTransform button in ((GameObject)Get(menu, "InGameMenuScript", "miniMenuCard")).transform)
            {
                button.GetWorldCorners(corners);
                if (corners[0].x / unit < 30f) wrong.Add($"{button.name} touches the edge of the screen");
                if (corners[2].x > OnScreen(panel.GetComponent<Image>()).xMin) wrong.Add($"{button.name} goes over the panel");
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_LifeLabels_AreInThePlural_AndWhole([Values("Game", "TutoPlayerGame")] string scene)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            foreach (var player in new[] { "1", "2" })
            {
                var label = TextNamed(null, $"LifePointP{player}Label");
                Assert.AreEqual($"Points de vie J{player}", Drawn(label));
                Assert.IsTrue(Fits(label), $"the label of player {player} is cut");
                Assert.AreEqual(1, Lines(label).Count, $"the label of player {player} takes two lines");
                if (scene == "Game") continue;
                var box = OnScreen(((Component)Find("DialogueUI")).transform.Find("Image").GetComponent<Image>());
                Assert.LessOrEqual(box.xMax, OnScreen(label).xMin, "the dialogue box covers the label");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Lines_NeverBreakBeforeAFrenchSign_NorWhileTheyAreWritten()
        {
            yield return EnterTutorial();
            var ui = (MonoBehaviour)Find("DialogueUI");
            var lines = (string[])FindType("DialogueObject").GetProperty("Dialogue").GetValue(Get(ui, "DialogueUI", "testDialogue"));
            var label = (Component)Get(ui, "DialogueUI", "textLabel");
            ui.StopAllCoroutines();
            ((MonoBehaviour)Get(ui, "DialogueUI", "typewriterEffect")).StopAllCoroutines();
            var wrong = new List<string>();
            foreach (var line in lines)
            {
                for (var length = 1; length <= line.Length; length++)
                {
                    Write(label, line.Substring(0, length));
                    wrong.AddRange(BadLines(label).Select(bad => $"{bad} in: {line.Substring(0, length)}"));
                }
                Assert.AreEqual(line, label.GetType().GetProperty("text").GetValue(label), "the text itself changed");
                Assert.AreEqual(line.Length, Drawn(label).Length, "what is drawn has another length");
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [TestCase("Quoi ?! Non ; si : « oui »", "Quoi~?! Non~; si~: «~oui~»")]
        [TestCase("la carte \" Tentacules \" et la carte \" Fisti \" !", "la carte \"~Tentacules~\" et la carte \"~Fisti~\"~!")]
        [TestCase("la carte \" Tent", "la carte \"~Tent")]  // while it is being written
        [TestCase("<color=\"red\">Attention</color> : <b>non</b> !", "<color=\"red\">Attention</color>~: <b>non</b>~!")]
        [TestCase("le chèque de 42 € pour", "le chèque de 42~€ pour")]
        [TestCase("plus de 30 cartes !", "plus de 30~cartes~!")]
        [TestCase("1 étoile d'ATQ", "1~étoile d'ATQ")]
        [TestCase("30 / 30", "30 / 30")]
        [TestCase("<size=30>Le joueur 1</size> gagne", "<size=30>Le joueur 1</size> gagne")]
        [TestCase("rien, ici", "rien, ici")]
        [TestCase("chercher Jean-Michel - ou L'homme-banane", "chercher Jean_Michel - ou L'homme_banane")]
        [TestCase("chercher Jean-", "chercher Jean-")]  // while it is being written
        [TestCase("", "")]
        [TestCase(null, null)]
        public void test_FrenchSpacing_KeepsASignWithItsWord(string written, string drawn)
        {
            var type = FindType("FrenchSpacing");
            Assert.AreEqual(drawn?.Replace('~', '\x00a0').Replace('_', '\x2011'),
                type.GetMethod("PreprocessText").Invoke(Activator.CreateInstance(type), new object[] { written }));
        }

        /// <summary>The warning is over the window it speaks of, which waits.</summary>
        private static IEnumerator CloseTheWarning(string message)
        {
            Assert.AreEqual(2, OpenWindowCount(), "a confirmation without a card gets one warning over its window");
            CollectionAssert.Contains(TextsOf(TopWindow()), message);
            yield return PressOk();
        }

        private static string[] TextsOf(Component window) => window.GetComponentsInChildren<Graphic>()
            .Select(graphic => graphic.GetType().GetProperty("text")?.GetValue(graphic) as string).Where(text => text != null).ToArray();

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ChoiceWindow_ConfirmedWithoutItsCards_WarnsOnce_AndDoesNothing(
            [Values("OkButton", "PositiveButton")] string button, [Values(1, 2)] int number)
        {
            yield return EnterTwoPlayerGame();
            var done = new List<int>();
            var optionsType = FindType("JDG.Application.Services.CardSelectorOptions");
            var options = Activator.CreateInstance(optionsType);
            Action<object> single = card => done.Add(card == null ? 0 : 1);
            Action<List<object>> several = cards => done.Add(cards.Count);
            var name = button == "OkButton" ? "Ok" : "Positive";
            // the service outlives the scenes: a card can be left in it
            Invoke(Resolve("JDG.Application.Services.ICardSelectionService"), "SelectCard", CardsOf("GetCurrentPlayerCards", "Deck").Last());
            foreach (var (property, value) in new (string, object)[]
                     {
                         ("Title", "Test"), ("Cards", CardsOf("GetCurrentPlayerCards", "Deck").Take(3).ToList()), ("NumberCardSelection", number),
                         ($"Show{name}Button", true), (number == 1 ? $"On{name}Single" : $"On{name}Multiple", number == 1 ? single : (object)several)
                     })
                optionsType.GetProperty(property).SetValue(options, value);
            var dialogs = FindType("JDG.Application.Services.IDialogService");
            dialogs.GetMethod("ShowCardSelector").Invoke(Resolve(dialogs.FullName), new[] { OverlayCanvas().transform, options });
            yield return null;
            var window = TopWindow();
            void Confirm() => window.GetComponentsInChildren<Button>().Single(each => each.name == button).onClick.Invoke();
            var warning = number == 1 ? "Tu dois choisir une carte !" : "Tu dois choisir 2 cartes !";

            Confirm();
            yield return null;
            yield return CloseTheWarning(warning);
            if (number == 2)
            {
                Invoke(WindowCards().First(), "OnPointerClick", new object[] { null });
                Confirm();
                yield return null;
                yield return CloseTheWarning(warning);
            }
            else Invoke(WindowCards().First(), "OnPointerClick", new object[] { null });
            Assert.IsEmpty(done, "the choice was carried out without its cards");
            Assert.AreEqual(1, OpenWindowCount(), "the window closed without its cards");

            if (number == 2) Invoke(WindowCards().Last(), "OnPointerClick", new object[] { null });
            Confirm();
            yield return null;
            CollectionAssert.AreEqual(new[] { number }, done, "the choice was not carried out once, with its cards");
            Assert.IsFalse(AnyWindowOpen(), "the window stayed open");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_EquipmentAndAttack_ConfirmedWithoutATarget_SayThatOneIsNeeded()
        {
            yield return OpenEquipmentSelector();
            yield return Click("Oui");
            yield return CloseTheWarning("Tu dois choisir une carte !");
            yield return CloseWindow();

            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            var attacker = PlaceInvocation("Fantôme De Japonaise", Owner("Player2"));
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Attack", "Player2"));
            Invoke(Find("GameLoop"), "HandleSingleTouch", attacker, Owner("Player2"), true);
            yield return null;
            Press(AttackButton());
            yield return null;
            yield return Click("Oui");
            yield return CloseTheWarning("Tu dois choisir une carte !");
            Assert.IsFalse(NextPhaseButton().isActiveAndEnabled, "the turn can go on behind the window of the target");
            yield return CloseWindow();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardMenu_Closes_WhenThePlayerMovesTheHand_NotOnATapWithoutMovement(
            [Values("Game", "TutoPlayerGame")] string scene, [Values("list", "scroll bar")] string way)
        {
            if (scene == "Game")
            {
                yield return EnterTwoPlayerGame();
                yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            }
            else
            {
                yield return EnterTutorialWithShortLines();
                yield return WalkToLine(13);
            }
            var menu = Find("InGameMenuScript");
            var miniMenu = (GameObject)Get(menu, "InGameMenuScript", "miniMenuCard");
            var hand = ((GameObject)Get(menu, "InGameMenuScript", "handScreen")).GetComponent<ScrollRect>();
            Press(HandButton());
            yield return null;
            var card = scene == "Game" ? CardsOf("GetCurrentPlayerCards", "HandCards").First()
                : CardsOf("GetCurrentPlayerCards", "HandCards").Single(each => TitleOf(each) == "Cliché Raciste");
            ClickCard(card);
            for (var frame = 0; frame < 20; frame++) yield return null;
            Assert.IsTrue(miniMenu.activeSelf, "the menu closed by itself");

            var before = hand.horizontalNormalizedPosition;
            if (way == "list") yield return Drag(hand, -300f);
            else yield return PressTheTrack(hand.horizontalScrollbar);
            Assert.AreNotEqual(before, hand.horizontalNormalizedPosition, "setup: the hand did not move");
            Assert.IsFalse(miniMenu.activeSelf, "the menu of a card floats over another one");

            ClickCard(card);
            for (var frame = 0; frame < 20; frame++) yield return null;
            Assert.IsTrue(miniMenu.activeSelf, "a touch does not bring the menu back where the hand is now");
            Invoke(menu, "DetailCardClick");
            for (var frame = 0; frame < 5; frame++) yield return null;
            Assert.IsTrue(miniMenu.activeSelf, "the detail lost its \"Retour\"");
        }

        /// <summary>A finger that goes down on the list, moves and leaves.</summary>
        private static IEnumerator Drag(ScrollRect list, float pixels, float upwards = 0f)
        {
            var finger = PutAFingerOn(list, list.transform.position);
            yield return Move(finger, list, new Vector2(pixels, upwards));
            ExecuteEvents.Execute(list.gameObject, finger, ExecuteEvents.endDragHandler);
            yield return null;
        }

        /// <summary>What the input module sends for a finger that goes down and starts to move.</summary>
        private static PointerEventData PutAFingerOn(Component target, Vector2 place)
        {
            var finger = new PointerEventData(EventSystem.current) { pressPosition = place, position = place };
            finger.pointerPressRaycast = new RaycastResult { screenPosition = place };
            ExecuteEvents.Execute(target.gameObject, finger, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(target.gameObject, finger, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target.gameObject, finger, ExecuteEvents.initializePotentialDrag);
            ExecuteEvents.Execute(target.gameObject, finger, ExecuteEvents.beginDragHandler);
            return finger;
        }

        private static IEnumerator Move(PointerEventData finger, Component target, Vector2 pixels)
        {
            for (var frame = 0; frame < 5; frame++)
            {
                finger.position += pixels / 5f;
                ExecuteEvents.Execute(target.gameObject, finger, ExecuteEvents.dragHandler);
                yield return null;
            }
        }

        /// <summary>The hand of eight cards, open, and the card that opens its menu.</summary>
        private IEnumerator OpenAHandOfEight(string scene, Action<object, GameObject, ScrollRect> opened)
        {
            if (scene == "Game")
            {
                yield return EnterTwoPlayerGame();
                yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            }
            else
            {
                yield return EnterTutorialWithShortLines();
                yield return WalkToLine(13);
            }
            var card = HoldCards(scene, 8);
            var menu = Find("InGameMenuScript");
            yield return null;
            Press(HandButton());
            yield return new WaitForSecondsRealtime(0.5f);
            opened(card, (GameObject)Get(menu, "InGameMenuScript", "miniMenuCard"), ((GameObject)Get(menu, "InGameMenuScript", "handScreen")).GetComponent<ScrollRect>());
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardMenu_StaysOpen_UnderAFingerThatDoesNotMoveTheHand(
            [Values("Game", "TutoPlayerGame")] string scene, [Values("swipe up", "slip", "handle of the scroll bar")] string way)
        {
            object card = null;
            GameObject miniMenu = null;
            ScrollRect hand = null;
            yield return OpenAHandOfEight(scene, (first, itsMenu, list) => (card, miniMenu, hand) = (first, itsMenu, list));

            // The list is still going back to its first card when the menu opens: that move is not the finger's either
            hand.content.anchoredPosition += new Vector2(150f, 0f);
            yield return null;
            ClickCard(card);
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsTrue(miniMenu.activeSelf, "setup: the menu closed before the finger came");
            var before = hand.content.anchoredPosition.x;

            if (way == "handle of the scroll bar")
            {
                var bar = hand.horizontalScrollbar;
                Vector2 middle = bar.handleRect.TransformPoint(bar.handleRect.rect.center);
                var finger = PutAFingerOn(bar, middle);
                yield return null;
                ExecuteEvents.Execute(bar.gameObject, finger, ExecuteEvents.pointerUpHandler);
            }
            else yield return Drag(hand, way == "slip" ? -5f * hand.transform.lossyScale.x : 0f, 300f);
            for (var until = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < until;) yield return null;
            Assert.AreEqual(before, hand.content.anchoredPosition.x, 10f, "the list went on after a finger that hardly moved it");
            Assert.IsTrue(miniMenu.activeSelf, "the menu closed though the list did not move");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardMenu_OpenedWhileAnotherFingerHoldsTheHand_ClosesWhenThatFingerMovesIt(
            [Values("Game", "TutoPlayerGame")] string scene, [Values("list", "scroll bar")] string way)
        {
            object card = null;
            GameObject miniMenu = null;
            ScrollRect hand = null;
            yield return OpenAHandOfEight(scene, (first, itsMenu, list) => (card, miniMenu, hand) = (first, itsMenu, list));
            var target = way == "list" ? (Component)hand : hand.horizontalScrollbar;
            var place = way == "list" ? (Vector2)hand.transform.position
                : (Vector2)hand.horizontalScrollbar.handleRect.TransformPoint(hand.horizontalScrollbar.handleRect.rect.center);
            var move = new Vector2(way == "list" ? -150f : 40f, 0f);

            var finger = PutAFingerOn(target, place);
            yield return Move(finger, target, move);
            ClickCard(card);
            for (var frame = 0; frame < 20; frame++) yield return null;
            Assert.IsTrue(miniMenu.activeSelf, "the menu closed while the other finger did not move");

            var before = hand.content.anchoredPosition.x;
            yield return Move(finger, target, move);
            Assert.Greater(Mathf.Abs(hand.content.anchoredPosition.x - before), 10f, "setup: the hand did not move");
            Assert.IsFalse(miniMenu.activeSelf, "the menu floats over another card while the other finger moves the hand");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardMenu_StaysOpen_WhenTheFingerThatDraggedTheHandLeaves_JustAfterAnotherOneOpenedIt(
            [Values("Game", "TutoPlayerGame")] string scene)
        {
            object card = null;
            GameObject miniMenu = null;
            ScrollRect hand = null;
            yield return OpenAHandOfEight(scene, (first, itsMenu, list) => (card, miniMenu, hand) = (first, itsMenu, list));
            var finger = PutAFingerOn(hand, hand.transform.position);
            finger.pointerId = 0;
            yield return Move(finger, hand, new Vector2(-200f, 0f));
            yield return new WaitForSecondsRealtime(0.5f);

            Vector2 place = hand.transform.position;
            var second = new PointerEventData(EventSystem.current) { pointerId = 1, pressPosition = place, position = place };
            ExecuteEvents.Execute(hand.gameObject, second, ExecuteEvents.initializePotentialDrag);
            ClickCard(card);
            var before = hand.content.anchoredPosition.x;
            ExecuteEvents.Execute(hand.gameObject, finger, ExecuteEvents.endDragHandler);
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(before, hand.content.anchoredPosition.x, 10f, "the list goes on after a slow drag, as after a flick");
            Assert.IsTrue(miniMenu.activeSelf, "the menu closed though the list did not move");
        }

        private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static PropertyInfo SimulatedTouches => typeof(Input).GetProperty("simulateTouchEnabled", AnyStatic);

        /// <summary>A finger on the glass, as the device simulator of the editor sends it.</summary>
        private static void PutOnTheGlass(int finger, TouchPhase phase, Vector2 place)
        {
            SimulatedTouches.SetValue(null, true);
            typeof(Input).GetMethod("SimulateTouch", AnyStatic, null, new[] { typeof(Touch) }, null)
                .Invoke(null, new object[] { new Touch { fingerId = finger, phase = phase, position = place } });
        }

        private void LiftEveryFingerAtTheEnd() => _cleanUp.Add(() =>
        {
            foreach (var touch in Input.touches) PutOnTheGlass(touch.fingerId, TouchPhase.Ended, touch.position);
            SimulatedTouches.SetValue(null, false);
        });

        /// <summary>A place where a finger touches a card of the list, and not a menu or the text over it.</summary>
        private static Vector2 FreePlaceOf(ScrollRect list)
        {
            var room = OnScreen(list);
            var touched = new List<RaycastResult>();
            for (var y = 0.2f; y < 0.9f; y += 0.1f)
            for (var x = 0.8f; x > 0.2f; x -= 0.05f)
            {
                var place = new Vector2(Screen.width * x, room.yMin + room.height * y);
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = place }, touched);
                if (touched.Count > 0 && touched[0].gameObject.transform.IsChildOf(list.content)) return place;
            }
            Assert.Fail("setup: no card of the list can be touched");
            return default;
        }

        /// <summary>
        /// A list's inertia and spring run on the unscaled clock, which no capture time speeds up: the list itself is made this
        /// many times quicker (same distances, same speeds asked of it), and every wait on it is as many times shorter.
        /// </summary>
        private const float Hurry = 4f;

        private static void HurryUp(ScrollRect list)
        {
            list.decelerationRate = Mathf.Pow(list.decelerationRate, Hurry);
            list.elasticity /= Hurry;
        }

        /// <summary>
        /// The real input module, with the few frames a phone draws during a flick: none between the press and the release, where no
        /// drag is told, or one, where the drag begins and the list has not followed it yet.
        /// </summary>
        private static IEnumerator FlickOnTheGlass(ScrollRect list, float pixels, int framesOfTheMove)
        {
            var from = FreePlaceOf(list);
            PutOnTheGlass(0, TouchPhase.Began, from);
            yield return null;
            for (var frame = 0; frame < framesOfTheMove; frame++)
            {
                PutOnTheGlass(0, TouchPhase.Moved, from + new Vector2(pixels / 2f, 0f));
                yield return null;
            }
            PutOnTheGlass(0, TouchPhase.Ended, from + new Vector2(pixels, 0f));
            yield return ComeToRest(list, 0.01f * Mathf.Abs(pixels) / list.transform.lossyScale.x);
        }

        /// <summary>
        /// Waits until the list moves less than this in 0.3 s of its own time (see Hurry): its spring has then ended, and its inertia
        /// has about as little left to go. Three seconds at most.
        /// </summary>
        private static IEnumerator ComeToRest(ScrollRect list, float move)
        {
            var (place, since, frames) = (list.content.anchoredPosition.x, Time.realtimeSinceStartup, 0);
            for (var until = since + 3f / Hurry; Time.realtimeSinceStartup < until && (frames < 10 || Time.realtimeSinceStartup - since < 0.3f / Hurry); frames++)
            {
                yield return null;
                if (Mathf.Abs(list.content.anchoredPosition.x - place) > move)
                    (place, since, frames) = (list.content.anchoredPosition.x, Time.realtimeSinceStartup, 0);
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ChoiceWindow_ListFollowsAQuickFlick_AndNoCardIsChosen([Values(0, 1)] int framesOfTheMove)
        {
            yield return EnterTwoPlayerGame();
            LiftEveryFingerAtTheEnd();
            ShowCards(CardsOf("GetCurrentPlayerCards", "Deck").Take(12));
            yield return new WaitForSecondsRealtime(0.5f);
            var list = ((Component)OpenWindows().Single()).GetComponentInChildren<ScrollRect>();
            HurryUp(list);
            var length = 0.15f * Screen.width;
            var expected = length / list.transform.lossyScale.x;

            var start = list.content.anchoredPosition.x;
            yield return FlickOnTheGlass(list, -length, framesOfTheMove);
            Assert.AreEqual(start - expected, list.content.anchoredPosition.x, 0.2f * expected, "a flick to the left");
            yield return FlickOnTheGlass(list, length, framesOfTheMove);
            Assert.AreEqual(start, list.content.anchoredPosition.x, 0.2f * expected, "a flick to the right");
            Assert.IsFalse(WindowCards().Any(card => (bool)card.GetType().GetProperty("IsSelected").GetValue(card)), "a flick chose the card under it");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Hand_FollowsAQuickFlick_AndATapMovesNothing(
            [Values("Game", "TutoPlayerGame")] string scene, [Values(0, 1)] int framesOfTheMove)
        {
            object card = null;
            GameObject miniMenu = null;
            ScrollRect hand = null;
            yield return OpenAHandOfEight(scene, (first, itsMenu, list) => (card, miniMenu, hand) = (first, itsMenu, list));
            LiftEveryFingerAtTheEnd();
            HurryUp(hand);
            var length = 0.15f * Screen.width;
            var expected = length / hand.transform.lossyScale.x;
            float Place() => hand.content.anchoredPosition.x;
            IEnumerator Flick(float pixels) => FlickOnTheGlass(hand, pixels, framesOfTheMove);

            var start = Place();
            yield return Flick(-length);
            Assert.AreEqual(start - expected, Place(), 0.2f * expected, "a flick to the left");
            Assert.IsFalse(miniMenu.activeSelf, "the flick opened the menu of the card under it");
            yield return Flick(-length);
            Assert.AreEqual(start - 2f * expected, Place(), 0.4f * expected, "a second flick to the left");
            var before = Place();
            yield return Flick(length);
            Assert.AreEqual(before + expected, Place(), 0.2f * expected, "a flick to the right");

            before = Place();
            ClickCard(card);
            Assert.IsTrue(miniMenu.activeSelf, "setup: no menu");
            yield return Flick(-length);
            Assert.AreEqual(before - expected, Place(), 0.2f * expected, "a flick beside an open menu");
            Assert.IsFalse(miniMenu.activeSelf, "the menu floats over another card");

            hand.horizontalNormalizedPosition = 1f;
            before = Place();
            ClickCard(card);
            yield return Flick(-length);
            Assert.AreEqual(before, Place(), 2f, "the list left its end");
            Assert.IsTrue(miniMenu.activeSelf, "the menu closed though the list did not move");
            miniMenu.SetActive(false);

            hand.horizontalNormalizedPosition = 0f;
            yield return null;
            before = Place();
            var tapped = OnScreen(hand.content.GetChild(0)).center;
            PutOnTheGlass(0, TouchPhase.Began, tapped);
            yield return null;
            PutOnTheGlass(0, TouchPhase.Ended, tapped + new Vector2(3f, 0f));
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsTrue(miniMenu.activeSelf, "a tap does not open the menu of the card");
            Assert.AreEqual(before, Place(), 0.5f, "a tap moves the list");
        }

        /// <summary>
        /// The list goes back to its end for seconds after a push past it, the last hundredths of a unit very slowly: a flick
        /// that comes meanwhile is followed as from a list at rest.
        /// </summary>
        private static IEnumerator FlickAfterAPushPastEachEnd(ScrollRect list, int framesOfTheMove, Action<string> check)
        {
            var length = 0.15f * Screen.width;
            var expected = length / list.transform.lossyScale.x;
            var lost = new List<string>();
            foreach (var end in new[] { 0f, 1f })
            foreach (var seconds in new[] { 0.2f, 1f, 2f })
            foreach (var inwards in new[] { true, false })
            {
                list.StopMovement();
                list.horizontalNormalizedPosition = end;
                yield return null;
                var place = list.content.anchoredPosition.x;
                var outwards = end == 0f ? 1f : -1f;
                yield return Drag(list, outwards * 0.3f * Screen.width);
                yield return new WaitForSecondsRealtime(seconds / Hurry);
                var left = list.content.anchoredPosition.x - place;
                yield return FlickOnTheGlass(list, inwards ? -outwards * length : outwards * length, framesOfTheMove);

                var went = (list.content.anchoredPosition.x - place) * -outwards;
                var wanted = inwards ? expected : 0f;
                if (Mathf.Abs(went - wanted) > (inwards ? 0.2f * expected : 2f))
                    lost.Add($"end {end}, {seconds} s after the push, still {left} past it: went {went} for {wanted}");
                check($"end {end}, {seconds} s after the push, {(inwards ? "inwards" : "outwards")}");
            }
            Assert.IsEmpty(lost, string.Join("\n", lost));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Hand_FollowsAQuickFlick_JustAfterAPushPastItsEnd(
            [Values("Game", "TutoPlayerGame")] string scene, [Values(0, 1)] int framesOfTheMove)
        {
            GameObject miniMenu = null;
            ScrollRect hand = null;
            yield return OpenAHandOfEight(scene, (_, itsMenu, list) => (miniMenu, hand) = (itsMenu, list));
            LiftEveryFingerAtTheEnd();
            HurryUp(hand);
            yield return FlickAfterAPushPastEachEnd(hand, framesOfTheMove,
                when => Assert.IsFalse(miniMenu.activeSelf, "the flick opened the menu of the card under it: " + when));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ChoiceWindow_ListFollowsAQuickFlick_JustAfterAPushPastItsEnd([Values(0, 1)] int framesOfTheMove)
        {
            yield return EnterTwoPlayerGame();
            LiftEveryFingerAtTheEnd();
            ShowCards(CardsOf("GetCurrentPlayerCards", "Deck").Take(12));
            yield return new WaitForSecondsRealtime(0.5f);
            var list = ((Component)OpenWindows().Single()).GetComponentInChildren<ScrollRect>();
            HurryUp(list);
            yield return FlickAfterAPushPastEachEnd(list, framesOfTheMove, when => Assert.IsFalse(
                WindowCards().Any(card => (bool)card.GetType().GetProperty("IsSelected").GetValue(card)), "a flick chose the card under it: " + when));
            yield return PressOk();
        }

        private IEnumerator RestAFinger(Vector2 place)
        {
            LiftEveryFingerAtTheEnd();
            PutOnTheGlass(0, TouchPhase.Began, place);
            yield return null;
            yield return null;
            Assert.AreEqual(1, Input.touchCount, "setup: the finger that rests is not on the glass");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_HandCard_TappedByASecondFinger_OpensItsMenuBesideThatCard([Values("Game", "TutoPlayerGame")] string scene)
        {
            object card = null;
            GameObject miniMenu = null;
            yield return OpenAHandOfEight(scene, (first, itsMenu, _) => (card, miniMenu) = (first, itsMenu));
            var display = FindType("CardDisplay");
            var tapped = ((List<GameObject>)Get(Find("HandCardDisplay"), "HandCardDisplay", "CreatedCards"))
                .Single(each => display.GetProperty("InGameCard").GetValue(each.GetComponent(display)) == card);
            var place = OnScreen(tapped.transform).center;
            Invoke(Find("InGameMenuScript"), "DisplayMiniMenuCardAtPosition", (Vector3)place);
            var beside = miniMenu.transform.position;
            miniMenu.SetActive(false);

            yield return RestAFinger(new Vector2(Screen.width - 1f, Screen.height / 2f));
            ExecuteEvents.Execute(tapped, new PointerEventData(EventSystem.current) { pointerId = 1, pressPosition = place, position = place }, ExecuteEvents.pointerClickHandler);
            Assert.IsTrue(miniMenu.activeSelf, "setup: no menu");
            Assert.Less(Vector3.Distance(beside, miniMenu.transform.position), 1f, $"the menu is at {miniMenu.transform.position}, beside the card it is at {beside}");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_BoardCard_TouchedByASecondFinger_AnswersThatFinger([Values("Game", "TutoPlayerGame")] string scene)
        {
            string title;
            if (scene == "Game")
            {
                yield return EnterTwoPlayerGame();
                yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
                var side = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
                var mine = PileOf(side, "Deck").Cast<object>().First(each => each.GetType().Name == "InGameInvocationCard");
                PileOf(side, "Deck").Remove(mine);
                PileOf(side, "InvocationCards").Add(mine);
                yield return null;
                title = TitleOf(mine);
            }
            else
            {
                yield return EnterTutorialUpToTheAttack();
                title = "Tentacules";
            }
            yield return new WaitForFixedUpdate();  // the touch finds the cards where the last step of the physics saw them
            yield return null;
            var card = GameObject.Find(title + (PhaseAndPlayer().Item2 == "Player1" ? "P1" : "P2"));
            Vector2 place = Camera.main.WorldToScreenPoint(card.transform.position);
            var picture = (GameObject)Get(Find("GameLoop"), "GameLoop", "bigImageCard");

            yield return RestAFinger(new Vector2(1f, 1f));
            Assert.IsFalse(AttackMenu().activeSelf, "setup: the finger that rests opened a menu");
            PutOnTheGlass(1, TouchPhase.Began, place);
            yield return null;
            yield return null;
            Debug.Log($"FINGERS {string.Join(" ", Input.touches.Select(touch => $"{touch.fingerId}:{touch.phase}:{touch.position}"))}, mouse {Input.mousePosition} {Input.GetMouseButton(0)}, screen {Screen.width}x{Screen.height}");
            Assert.AreEqual(2, Input.touchCount, "setup: two fingers");
            Assert.IsTrue(AttackMenu().activeSelf, "the card does not answer the second finger");
            Assert.Less(Vector2.Distance(place, AttackMenu().transform.position), 2f, $"the menu is at {AttackMenu().transform.position}, the card at {place}");

            yield return new WaitForSeconds(1f);
            Assert.IsTrue(picture.activeSelf, "the long press of the second finger does not enlarge its card");
            PutOnTheGlass(1, TouchPhase.Ended, place);
            yield return null;
            yield return null;
            Assert.IsFalse(picture.activeSelf, "the big picture stays though its finger left");
            Assert.IsNull(Invoke(Resolve("IInputService"), "GetCurrentTouchPosition"), "the finger that rests counts as the one that left");

            PutOnTheGlass(0, TouchPhase.Ended, Vector2.one);
            yield return null;
            yield return null;
            Assert.AreEqual(0, Input.touchCount, "setup: a finger is still on the glass");
            PutOnTheGlass(0, TouchPhase.Began, place);
            PutOnTheGlass(0, TouchPhase.Ended, place);
            yield return null;
            yield return null;
            yield return null;
            Assert.IsTrue(AttackMenu().activeSelf, "a tap over in one frame does not open the menu");
            Assert.Less(Vector2.Distance(place, AttackMenu().transform.position), 2f);
        }

        /// <summary>No finger is down in a test: this is a press already over at the frame that tells it.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardMenu_StaysOpen_WhenItsButtonIsPressedAndReleasedInOneFrame()
        {
            object card = null;
            GameObject miniMenu = null;
            yield return OpenAHandOfEight("Game", (first, itsMenu, _) => (card, miniMenu) = (first, itsMenu));
            ClickCard(card);
            yield return null;
            Assert.IsTrue(miniMenu.activeSelf, "setup: no menu");

            var button = OnScreen(ButtonNamed("PutCardButton")).center;
            PublishAt("TouchStartedEvent", button);
            PublishAt("TouchEndedEvent", button);
            Assert.IsTrue(miniMenu.activeSelf, "the menu closes under a quick tap on \"Poser la carte\", before the click");
            Assert.IsNotNull(Invoke(Resolve("IInputService"), "GetCurrentTouchPosition"));
            yield return null;
            Assert.IsNull(Invoke(Resolve("IInputService"), "GetCurrentTouchPosition"), "the finger stays on the screen after it left");
        }

        private void PublishAt(string name, Vector2 pixel)
        {
            var type = FindType("JDG.Domain.Events." + name);
            var touch = Activator.CreateInstance(type);
            type.GetField("Position").SetValue(touch, Activator.CreateInstance(FindType("JDG.Domain.ValueObjects.Vector2"), pixel.x, pixel.y));
            var bus = Resolve("JDG.Application.IEventBus");
            bus.GetType().GetMethod("Publish").MakeGenericMethod(type).Invoke(bus, new[] { touch });
        }

        /// <summary>A finger on the right end of the bar, beside its handle.</summary>
        private static IEnumerator PressTheTrack(Scrollbar bar)
        {
            var room = OnScreen(bar);
            var finger = new PointerEventData(EventSystem.current) { position = new Vector2(room.xMax - 2f, room.center.y) };
            finger.pointerPressRaycast = new RaycastResult { screenPosition = finger.position };
            ExecuteEvents.Execute(bar.gameObject, finger, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(bar.gameObject, finger, ExecuteEvents.pointerDownHandler);
            yield return null;
            yield return null;
            ExecuteEvents.Execute(bar.gameObject, finger, ExecuteEvents.pointerUpHandler);
            yield return null;
        }

        /// <summary>The current player holds this many cards, the first of them one that opens its menu.</summary>
        private object HoldCards(string scene, int count)
        {
            var side = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            IList Pile(string name) => (IList)(side.GetType().GetProperty(name)?.GetValue(side) ?? side.GetType().GetField(name).GetValue(side));
            var (hand, deck) = (Pile("HandCards"), Pile("Deck"));
            var first = scene == "Game" ? hand[0] : hand.Cast<object>().Single(each => TitleOf(each) == "Cliché Raciste");
            foreach (var card in hand.Cast<object>().Where(each => each != first).ToArray())
            {
                hand.Remove(card);
                deck.Insert(0, card);
            }
            while (hand.Count < count)
            {
                hand.Add(deck[0]);
                deck.RemoveAt(0);
            }
            return first;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardMenu_StaysOpen_WhenTheHandMovesByItself_UntilThePlayerMovesIt(
            [Values("Game", "TutoPlayerGame")] string scene, [Values(1, 3, 8)] int count)
        {
            if (scene == "Game")
            {
                yield return EnterTwoPlayerGame();
                yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            }
            else
            {
                yield return EnterTutorialWithShortLines();
                yield return WalkToLine(13);
            }
            var card = HoldCards(scene, count);
            var menu = Find("InGameMenuScript");
            var miniMenu = (GameObject)Get(menu, "InGameMenuScript", "miniMenuCard");
            var hand = ((GameObject)Get(menu, "InGameMenuScript", "handScreen")).GetComponent<ScrollRect>();
            IEnumerator StaysOpen(float seconds, string when)
            {
                for (var until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;)
                {
                    yield return null;
                    Assert.IsTrue(miniMenu.activeSelf, $"the menu closed by itself, {when}");
                }
            }

            yield return null;
            Press(HandButton());
            var opened = Time.realtimeSinceStartup;
            foreach (var after in new[] { 0f, 0.2f, 0.5f, 1f, 2f })
            {
                yield return StaysOpenUntil(after);
                ClickCard(card);
                Assert.IsTrue(miniMenu.activeSelf, $"setup: no menu {after} s after the hand opened");
            }
            IEnumerator StaysOpenUntil(float after) =>
                after > 0f ? StaysOpen(opened + after - Time.realtimeSinceStartup, $"{after} s after the hand opened at the latest") : StaysOpen(0f, "");
            yield return StaysOpen(1f, "2 s after the hand opened");
            Assert.AreEqual(count, hand.content.childCount, "setup: cards in the hand");

            hand.content.anchoredPosition += new Vector2(150f, 0f);
            yield return StaysOpen(1f, "while the list went back to its first card");
            hand.horizontalNormalizedPosition = 1f;
            yield return StaysOpen(0.2f, "when the list was placed at its last card");
            hand.horizontalNormalizedPosition = 0f;
            yield return StaysOpen(0.2f, "when the list was placed at its first card");
            hand.content.sizeDelta += new Vector2(-300f, 0f);
            yield return StaysOpen(1f, "when the list became shorter");

            yield return Drag(hand, -300f);
            Assert.IsFalse(miniMenu.activeSelf, "the menu stays where it was while the player moves the hand");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Windows_WithOneButton_HaveItInTheMiddle()
        {
            yield return EnterTwoPlayerGame();
            var cards = CardsOf("GetCurrentPlayerCards", "Deck").Take(3).ToList();
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (2340, 1080), (2400, 1080) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                foreach (var (kind, open) in new[] { ("MessageBoxOptions", "ShowMessageBox"), ("CardSelectorOptions", "ShowCardSelector") })
                foreach (var shown in new[] { new[] { "Ok" }, new[] { "Positive" }, new[] { "Negative" }, new[] { "Positive", "Negative" } })
                {
                    OpenAWindow(kind, open, cards, shown);
                    yield return null;
                    var buttons = TopWindow().GetComponentsInChildren<Button>().Where(button => button.name.EndsWith("Button")).ToArray();
                    CollectionAssert.AreEquivalent(shown.Select(name => name + "Button"), buttons.Select(button => button.name), "setup: the buttons of the window");
                    var places = buttons.OrderBy(button => button.name == "NegativeButton").Select(button => OnScreen(button).center.x / width).ToArray();
                    var expected = shown.Length == 1 ? new[] { 0.5f } : new[] { 0.40f, 0.59f };
                    if (places.Zip(expected, (place, wanted) => Mathf.Abs(place - wanted)).Any(gap => gap > 0.006f))
                        wrong.Add($"{width}x{height}: {open} with {string.Join(" and ", shown)} at {string.Join(" and ", places.Select(place => place.ToString("0.000")))}");
                    buttons.Last().onClick.Invoke();
                    yield return null;
                    Assert.IsFalse(AnyWindowOpen(), "setup: the window did not close");
                }
            }
            CollectionAssert.IsEmpty(wrong);
        }

        private void OpenAWindow(string kind, string open, List<object> cards, params string[] shown)
        {
            var type = FindType("JDG.Application.Services." + kind);
            var options = Activator.CreateInstance(type);
            type.GetProperty("Title").SetValue(options, "Test");
            type.GetProperty("Message")?.SetValue(options, "Test");
            type.GetProperty("Cards")?.SetValue(options, cards);
            type.GetProperty("NumberCardSelection")?.SetValue(options, 0);
            foreach (var name in shown) type.GetProperty($"Show{name}Button").SetValue(options, true);
            Invoke(Resolve("JDG.Application.Services.IDialogService"), open, OverlayCanvas().transform, options);
        }

        /// <summary>The places are those the device tests tap: they are the same whatever is drawn in the window.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_Windows_StretchNothing_AndKeepTheirSizeAndTheirButtons()
        {
            yield return EnterTwoPlayerGame();
            var cards = CardsOf("GetCurrentPlayerCards", "Deck").Take(5).ToList();
            var places = new Dictionary<string, Vector2>
            {
                ["OkButton"] = new Vector2(3f, -203.1f), ["PositiveButton"] = new Vector2(-234.9f, -203.1f), ["NegativeButton"] = new Vector2(217.1f, -203.1f)
            };
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (1280, 720), (2340, 1080), (2400, 1080), (2520, 1080) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                var (unit, middle) = (width / 2340f, new Vector2(width, height) / 2f);
                foreach (var (kind, open) in new[] { ("MessageBoxOptions", "ShowMessageBox"), ("CardSelectorOptions", "ShowCardSelector") })
                foreach (var shown in new[] { new[] { "Ok" }, new[] { "Positive", "Negative" } })
                {
                    OpenAWindow(kind, open, cards, shown);
                    yield return null;
                    yield return null;
                    void Check(string what, Rect drawn, Vector2 centre, Vector2 size)
                    {
                        Debug.Log($"WINDOW {width}x{height} {open} {what}: centre {drawn.center.x / width:0.0000},{1f - drawn.center.y / height:0.0000}, size {drawn.width / unit:0.0}x{drawn.height / unit:0.0}");
                        if (Vector2.Distance((drawn.center - middle) / unit, centre) > 1f || Vector2.Distance(drawn.size / unit, size) > 1f)
                            wrong.Add($"{width}x{height}: {open}, {what} at {(drawn.center - middle) / unit}, {drawn.size / unit}");
                    }
                    var window = TopWindow().transform;
                    Check("the window", OnScreen(window.GetChild(0)), new Vector2(0.2f, 0f), new Vector2(979.7f, 593.8f));
                    if (kind == "CardSelectorOptions") Check("the list", OnScreen(window.GetComponentInChildren<ScrollRect>()), new Vector2(3.5f, 12.5f), new Vector2(902f, 346.4f));
                    foreach (var button in window.GetComponentsInChildren<Button>().Where(button => places.ContainsKey(button.name)))
                        Check(button.name, OnScreen(button), places[button.name], new Vector2(417.2f, 66.4f));
                    foreach (var graphic in window.GetComponentsInChildren<Graphic>())
                    {
                        var scale = graphic.transform.lossyScale;
                        if (Mathf.Abs(scale.x / scale.y - 1f) > 0.005f) wrong.Add($"{width}x{height}: {open}, {graphic.name} is stretched {scale.x / scale.y:0.00} times");
                    }
                    window.GetComponentsInChildren<Button>().Last(button => places.ContainsKey(button.name)).onClick.Invoke();
                    yield return null;
                    Assert.IsFalse(AnyWindowOpen(), "setup: the window did not close");
                }
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_AlphaV_AsksForACard_WithItsOnlyButtonInTheMiddle()
        {
            yield return EnterTwoPlayerGame();
            using var screen = new ScreenPicture(2400, 1080);
            yield return null;
            yield return OpenTheChoiceOfAlphaV();
            var buttons = TopWindow().GetComponentsInChildren<Button>().Where(button => button.name.EndsWith("Button")).ToArray();
            CollectionAssert.AreEqual(new[] { "PositiveButton" }, buttons.Select(button => button.name));
            Assert.AreEqual(0.5f, OnScreen(buttons[0]).center.x / 2400f, 0.006f, "the only button is not in the middle");
        }

        private IEnumerator OpenTheChoiceOfAlphaV()
        {
            var cards = Resolve("ICardCollectionService");
            var (mine, other) = (Invoke(cards, "GetCurrentPlayerCards"), Invoke(cards, "GetOpponentPlayerCards"));
            var factory = Resolve("JDG.Application.Services.ICardFactory");
            var player = Owner(PhaseAndPlayer().Item2);
            var deck = (IList)(mine.GetType().GetProperty("Deck")?.GetValue(mine) ?? mine.GetType().GetField("Deck").GetValue(mine));
            deck.Add(Invoke(factory, "CreateInvocationCard", Asset("Amiral Oméga 3"), player));
            Invoke(Resolve("IInvocationCardScreen"), "OnPutDown", Invoke(factory, "CreateInvocationCard", Asset("Alpha V De Gelganech"), player), mine, other, OverlayCanvas().transform);
            yield return null;
            yield return Click("Oui");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_LinesThatGoOnByThemselves_WaitForTheAnswerToAWindow()
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(5);
            yield return OpenMessageBox();
            var line = Line();
            yield return new WaitForSeconds(5f);
            Assert.AreEqual(line, Line(), "the tutorial went on behind the window");

            yield return CloseMessageBox();
            for (var until = Time.time + 10f; Line() == line && Time.time < until;) yield return null;
            Assert.AreEqual(line + 1, Line(), "the tutorial does not go on once the window is closed");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_TentaculesIsReached_WhileTheLineOfTheAttackIsWritten()
        {
            yield return EnterTutorialUpToTheAttack();
            Assert.AreEqual(1f, Dialogue().alpha, "setup: the line is not on the screen");
            Assert.IsFalse(Dialogue().blocksRaycasts, "the text takes the touch meant for Tentacules, which it covers");
        }

        private static CanvasGroup Dialogue() => (CanvasGroup)Get(Find("DialogueUI"), "DialogueUI", "dialogueCanvasGroup");

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_ClicheRaciste_AnnouncesTentacules_WithoutAQuestion()
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(13);
            yield return PutCardDown("Cliché Raciste");
            var texts = TextsOf(TopWindow());
            CollectionAssert.Contains(texts, "Information");
            CollectionAssert.Contains(texts, "Cliché Raciste appelle Tentacules sur le terrain !");
            CollectionAssert.AreEqual(new[] { "OkButton" }, TopWindow().GetComponentsInChildren<Button>().Select(button => button.name));
            yield return PressOk();
            CollectionAssert.AreEquivalent(new[] { "Cliché Raciste", "Tentacules" }, Board("GetCurrentPlayerCards"));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_OpenWindow_TakesEveryTouchOfTheScreen_AndItsButtonsStillAnswer(
            [Values("the menu", "the hand of a game", "two windows")] string where)
        {
            if (where == "the menu")
            {
                yield return EnterMainScreen();
                foreach (var label in new[] { "Jouer", "Deux joueurs", "Choix des cartes", "Au joueur 2" }) yield return Click(label);
            }
            else
            {
                yield return EnterTwoPlayerGame();
                Press(HandButton());
                yield return null;
                if (where == "two windows") yield return OpenAnotherMessageBox();
                yield return OpenAnotherMessageBox();
            }
            yield return null;
            var window = TopWindow();
            foreach (var place in new[] { new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.99f), new Vector2(0.2f, 0.5f), new Vector2(0.88f, 0.1f) })
                Assert.IsTrue(TouchedFirst(new Vector2(place.x * Screen.width, place.y * Screen.height)).IsChildOf(window.transform),
                    $"what is behind the window answers at {place}");
            var ok = window.GetComponentsInChildren<Button>().Single(button => button.name == "OkButton");
            Assert.IsTrue(TouchedFirst(ok.transform.position).IsChildOf(ok.transform), "the window covers its own button");
        }

        private static Transform TouchedFirst(Vector2 place)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = place }, hits);
            Assert.IsNotEmpty(hits, $"nothing takes the touch at {place}");
            return hits[0].gameObject.transform;
        }

        private IEnumerator OpenAnotherMessageBox()
        {
            var optionsType = FindType("JDG.Application.Services.MessageBoxOptions");
            var options = Activator.CreateInstance(optionsType);
            optionsType.GetProperty("ShowOkButton").SetValue(options, true);
            var dialogs = FindType("JDG.Application.Services.IDialogService");
            dialogs.GetMethod("ShowMessageBox").Invoke(Resolve(dialogs.FullName), new[] { OverlayCanvas().transform, options });
            yield return null;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Back_LeavesTheHandOpen_WhileTheScriptNeedsIt_AndClosesItAfterTheMove()
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(13);
            Press(HandButton());
            yield return null;
            PressBack();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "Back does not ask to leave while \"Retour\" is off");
            PressBack();
            yield return null;
            Assert.IsTrue(HandIsOpen(), "Back closed the hand, whose button is off: the player is stuck");

            ClickCard(CardsOf("GetCurrentPlayerCards", "HandCards").Single(card => TitleOf(card) == "Cliché Raciste"));
            Press(ButtonNamed("PutCardButton"));
            yield return null;
            yield return PressOk();
            yield return null;
            PressBack();
            Assert.IsFalse(HandIsOpen(), "Back did not close the hand once \"Retour\" is on");
            yield return WaitForLine(14);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_Text_LeavesTheCardsOfTheHandFree_AndComesBackWhenItCloses(
            [Values("2340x1080", "2400x1080", "1920x1080", "2520x1080", "2640x1080", "3120x1284")] string size)
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(13);
            var box = (RectTransform)Dialogue().transform;
            var numbers = size.Split('x').Select(int.Parse).ToArray();
            using (new ScreenPicture(numbers[0], numbers[1]))
            {
                yield return null;
                yield return null;
                var place = OnScreen(box);
                Press(HandButton());
                yield return null;
                yield return null;
                var screen = OnScreen(OverlayCanvas().transform);
                var text = OnScreen(box);
                Assert.IsTrue(text.xMin >= screen.xMin && text.xMax <= screen.xMax && text.yMin >= screen.yMin && text.yMax <= screen.yMax + 0.5f, "the text leaves the screen");
                foreach (var card in (List<GameObject>)Get(Find("TutoHandCardDisplay"), "HandCardDisplay", "CreatedCards"))
                    Assert.IsFalse(text.Overlaps(OnScreen(card.transform)), $"the text covers {card.name}");

                var label = (Component)Get(Find("DialogueUI"), "DialogueUI", "textLabel");
                foreach (var line in (string[])Get(Get(Find("DialogueUI"), "DialogueUI", "testDialogue"), "DialogueObject", "dialogue"))
                {
                    Write(label, line);
                    Canvas.ForceUpdateCanvases();
                    var bounds = (Bounds)label.GetType().GetProperty("textBounds").GetValue(label);
                    Assert.IsTrue(label.transform.TransformPoint(bounds.min).y >= text.yMin - 1f && label.transform.TransformPoint(bounds.max).y <= text.yMax + 1f,
                        "a line is longer than the box above the hand: " + line);
                }

                Invoke(Find("TutoInGameMenuScript"), "HideHand");
                yield return null;
                yield return null;
                Assert.AreEqual(place.center.y, OnScreen(box).center.y, 1f, "the text did not go back to its place");
                Assert.AreEqual(place.height, OnScreen(box).height, 1f, "the text did not take its size back");
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_LongPress_EnlargesTheCard_AndASlowPressOnAttaquerStillAttacks()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            var attacker = PlaceInvocation("Fantôme De Japonaise", Owner("Player2"));
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Attack", "Player2"));
            var picture = (GameObject)Get(Find("GameLoop"), "GameLoop", "bigImageCard");
            var finger = PutAFingerOnTheBoard();
            finger.Card = attacker;
            Publish("TouchStartedEvent");
            Publish("TouchEndedEvent");
            Assert.IsTrue(AttackButton().isActiveAndEnabled, "setup: the attack menu did not open");

            finger.IsOverTheInterface = true;
            Publish("TouchStartedEvent");
            Publish("LongTouchEvent");
            Assert.IsTrue(AttackButton().isActiveAndEnabled, "\"Attaquer\" goes away under the finger that presses it slowly");
            Publish("TouchEndedEvent");
            Press(AttackButton());
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "the slow press does not attack");
            yield return CloseWindow();

            finger.IsOverTheInterface = false;
            Publish("TouchStartedEvent");
            Publish("LongTouchEvent");
            Assert.IsTrue(picture.activeSelf, "a long press on a card of the player does not enlarge it");
            var drawn = OnScreen(picture.GetComponent<Image>());
            Assert.AreEqual(300f / 415f, drawn.width / drawn.height, 0.005f, "the big picture has not the shape of the scan of its card");
            Assert.IsFalse(AttackMenu().activeSelf, "the menu is drawn with the big picture");
            Publish("TouchEndedEvent");
            Assert.IsFalse(picture.activeSelf, "the big picture stays once the finger is lifted");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardThatChangesSides_IsTurnedTowardsThePlayerOfItsRow()
        {
            yield return EnterTwoPlayerGame();
            var one = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            var two = Invoke(Resolve("ICardCollectionService"), "GetOpponentPlayerCards");
            IList Pile(object side, string name) => (IList)side.GetType().GetField(name).GetValue(side);
            object Take(object side, string type)
            {
                var card = Pile(side, "Deck").Cast<object>().First(each => each.GetType().Name == type);
                Pile(side, "Deck").Remove(card);
                return card;
            }
            float Turned(object card, string owner) => GameObject.Find(TitleOf(card) + owner).transform.eulerAngles.y;
            const float TowardsOne = 180f, TowardsTwo = 0f;

            var taken = Take(two, "InGameInvocationCard");
            Pile(two, "InvocationCards").Add(taken);
            yield return null;
            yield return null;
            Assert.AreEqual(TowardsTwo, Turned(taken, "P2"), 0.1f, "setup: the card of player two");
            Pile(two, "InvocationCards").Remove(taken);
            Pile(one, "InvocationCards").Add(taken);
            yield return null;
            yield return null;
            Assert.AreEqual(TowardsOne, Turned(taken, "P2"), 0.1f, "the card player one took is upside down in the row");
            Pile(one, "InvocationCards").Remove(taken);
            Pile(two, "InvocationCards").Add(taken);
            yield return null;
            yield return null;
            Assert.AreEqual(TowardsTwo, Turned(taken, "P2"), 0.1f, "the card did not turn back with its owner");

            var field = Take(one, "InGameFieldCard");
            two.GetType().GetProperty("FieldCard").SetValue(two, field);
            yield return null;
            yield return null;
            Assert.AreEqual(TowardsTwo, Turned(field, "P1"), 0.1f, "the field card laid on the opponent's side is upside down");
        }

        /// <summary>The two cards lie at one height: without an order, the one nearer to the middle of the screen covers the other.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_EquippedInvocation_IsDrawnOverItsEquipment_AndTheTouchFindsTheCardThatIsSeen()
        {
            yield return EnterTwoPlayerGame();
            var pairs = new List<(object invocation, object equipment, string owner)>();
            foreach (var (getter, owner) in new[] { ("GetCurrentPlayerCards", "P1"), ("GetOpponentPlayerCards", "P2") })
            {
                var side = Invoke(Resolve("ICardCollectionService"), getter);
                IList Pile(string name) => (IList)side.GetType().GetField(name).GetValue(side);
                object Take(string type)
                {
                    // the random deck may have dealt its few equipment cards to the hand
                    var card = Pile("Deck").Cast<object>().Concat(Pile("HandCards").Cast<object>()).First(each => each.GetType().Name == type);
                    Pile("Deck").Remove(card);
                    Pile("HandCards").Remove(card);
                    return card;
                }
                for (var slot = 0; slot < 2; slot++)
                {
                    var (invocation, equipment) = (Take("InGameInvocationCard"), Take("InGameEquipmentCard"));
                    invocation.GetType().GetProperty("EquipmentCard").SetValue(invocation, equipment);
                    Pile("InvocationCards").Add(invocation);
                    pairs.Add((invocation, equipment, owner));
                }
            }
            yield return null;
            yield return null;
            yield return new WaitForFixedUpdate();  // the touch finds the cards where the last step of the physics saw them
            yield return null;

            var raycast = Resolve("IRaycastService");
            string TouchedAt(Vector3 place)
            {
                var first = ((IEnumerable)Invoke(raycast, "CardsUnder", Camera.main.WorldToScreenPoint(place))).Cast<object>().FirstOrDefault();
                return first == null ? null : TitleOf(first.GetType().GetProperty("Card").GetValue(first));
            }
            foreach (var (invocation, equipment, owner) in pairs)
            {
                var (over, under) = (GameObject.Find(TitleOf(invocation) + owner), GameObject.Find(TitleOf(equipment) + owner));
                Assert.Greater(over.GetComponent<Renderer>().sortingOrder, under.GetComponent<Renderer>().sortingOrder, $"{TitleOf(equipment)} covers {TitleOf(invocation)}");
                var (centre, towardsTheMiddle) = (under.transform.position, owner == "P1" ? Vector3.forward : Vector3.back);
                Assert.AreEqual(TitleOf(invocation), TouchedAt(centre - 4f * towardsTheMiddle), "where both cards lie");
                Assert.AreEqual(TitleOf(equipment), TouchedAt(centre + 7f * towardsTheMiddle), "where the equipment is seen");
            }
            var hidden = Object.FindObjectsByType(FindType("PhysicalCardDisplay"), FindObjectsSortMode.None).Cast<Component>()
                .Where(card => (bool)card.GetType().GetProperty("IsFaceHidden").GetValue(card)).ToArray();
            Assert.IsNotEmpty(hidden);
            Assert.IsTrue(hidden.All(card => card.GetComponent<Renderer>().sortingOrder == 0), "a pile is not drawn from its bottom to its top");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_ZonesThatPulse_AreDrawnOverTheirCards()
        {
            yield return EnterTutorial();
            var top = (int)FindType("PhysicalCardDisplay").GetField("TopSortingOrder").GetRawConstantValue();
            var zones = Object.FindObjectsByType(FindType("OnePlayer.HighLightPlane"), FindObjectsInactive.Include, FindObjectsSortMode.None).Cast<Component>().ToArray();
            Assert.AreEqual(6, zones.Length, "setup: the zones of the board");
            foreach (var zone in zones) Assert.Greater(zone.GetComponent<Renderer>().sortingOrder, top, $"{zone.name} pulses under the cards");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_QuestionOfTheEndOfATurn_IsAskedOnTheScreenOfItsPlayer([Values("Oui", "Non", "Oui with the last star")] string answer)
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            LayEffect("GetCurrentPlayerCards", "Convocation au lycée", "Player1");
            var players = Resolve("JDG.Application.Services.IPlayerService");
            if (answer.EndsWith("star", StringComparison.Ordinal)) Invoke(players, "SetHealth", Owner("Player1"), 0.5f);
            var camera = Camera.main.transform.rotation;
            var held = CardsOf("GetOpponentPlayerCards", "HandCards").Length;

            NextPhaseButton().onClick.Invoke();
            yield return new WaitForSeconds(0.7f);
            Assert.AreEqual(1, OpenWindowCount(), "setup: Convocation au lycée did not ask");
            Assert.AreEqual("Joueur 1", PlayerLabel(), "the question of player one is asked on the screen of player two");
            Assert.AreEqual("Phase de pose", PhaseLabel(), "the phase that ends has no name");
            Assert.AreEqual(camera, Camera.main.transform.rotation, "the board is already turned");
            Assert.AreEqual("Player1", PhaseAndPlayer().Item2);
            Assert.AreEqual(held, CardsOf("GetOpponentPlayerCards", "HandCards").Length, "player two has drawn");
            NextPhaseButton().onClick.Invoke();
            Assert.AreEqual("Player1", PhaseAndPlayer().Item2, "the turn passed behind the question");

            TopWindow().GetComponentsInChildren<Button>().Single(button => button.name == (answer == "Non" ? "NegativeButton" : "PositiveButton")).onClick.Invoke();
            NextPhaseButton().onClick.Invoke();
            yield return null;
            NextPhaseButton().onClick.Invoke();  // the window is gone, the turn has just passed or is about to
            yield return new WaitForSeconds(1f);
            if (answer.EndsWith("star", StringComparison.Ordinal))
            {
                Assert.AreEqual("GameOver", PhaseAndPlayer().Item1, "the duel goes on without a star");
                Assert.AreEqual("Joueur 1", PlayerLabel(), "a turn starts behind the result");
                Assert.AreEqual(1, OpenWindowCount(), "the result is not announced once");
                yield break;
            }
            Assert.AreEqual("Player2", PhaseAndPlayer().Item2, "the turn did not pass, or passed twice");
            Assert.AreEqual("Joueur 2", PlayerLabel());
            Assert.AreEqual(answer == "Oui" ? 1 : 0, CardsOf("GetOpponentPlayerCards", "EffectCards").Length);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_AttackPhaseCancelledByTheOpponent_IsTold_WithTheCard_BeforeTheTurnPasses([Values] bool withAQuestion)
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            LayEffect("GetOpponentPlayerCards", "Maniabilité pourrie", "Player1");
            if (withAQuestion) LayEffect("GetCurrentPlayerCards", "Convocation au lycée", "Player2");
            Invoke(Resolve("JDG.Application.Services.IPlayerService"), "EnableBlockAttack", Owner("Player2"));
            var camera = Camera.main.transform.rotation;

            NextPhaseButton().onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "the player is not told, or told more than once at a time");
            CollectionAssert.Contains(TextsOf(TopWindow()), "Maniabilité pourrie annule ta phase d'attaque !");
            Assert.AreEqual("Joueur 2", PlayerLabel());
            Assert.AreEqual("Phase d'attaque", PhaseLabel(), "the phase that is cancelled has no name");
            Assert.AreEqual(camera, Camera.main.transform.rotation, "the board is already turned");
            yield return PressOk();
            yield return null;
            if (withAQuestion)
            {
                Assert.AreEqual(1, OpenWindowCount(), "the question does not follow the information");
                Assert.AreEqual("Joueur 2", PlayerLabel());
                yield return Click("Oui");
            }

            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(AnyWindowOpen());
            Assert.AreEqual(("Choose", "Player1"), PhaseAndPlayer(), "the turn did not pass once");
            Assert.AreEqual("Joueur 1", PlayerLabel());
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_CardMenus_HaveWholeButtons_ClearOfEachOther_OnEveryScreen([Values("Game", "TutoPlayerGame")] string scene)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            const float least = 45f * 2340f / 780f;  // MinimumTouchTarget, in units of the canvas
            var camera = Camera.main;
            var script = Find("InGameMenuScript");
            var (board, hand) = (AttackMenu().transform, ((GameObject)Get(script, "InGameMenuScript", "miniMenuCard")).transform);
            var card = ((Component)Object.FindFirstObjectByType(FindType("PhysicalCardDisplay"))).GetComponent<Renderer>().bounds.size;
            // the player who plays has his row at the bottom of the screen
            var row = PlacesOf("Player1Locations", "InvocationCards");
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (1280, 720), (1920, 1080), (2340, 1080), (2400, 1080), (2520, 1080) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                yield return null;
                camera.aspect = (float)width / height;
                var unit = OverlayCanvas().transform.lossyScale.x;

                void Check(Transform menu, string where)
                {
                    foreach (Transform button in menu) button.gameObject.SetActive(true);
                    Canvas.ForceUpdateCanvases();
                    var places = menu.Cast<RectTransform>().Select(button => (button.name, rect: OnScreen(button))).ToArray();
                    foreach (var (name, rect) in places)
                    {
                        if (rect.width < least * unit - 0.5f || rect.height < least * unit - 0.5f) wrong.Add($"{width}x{height}: {name} is {rect.width / unit:0}x{rect.height / unit:0}");
                        if (rect.xMin < 0f || rect.yMin < 0f || rect.xMax > width || rect.yMax > height) wrong.Add($"{width}x{height}: {name} is out of the screen, {where}: {rect}");
                    }
                    if (places[0].rect.Overlaps(places[1].rect)) wrong.Add($"{width}x{height}: {places[0].name} {places[0].rect} and {places[1].name} {places[1].rect} overlap");
                    foreach (Transform button in menu)
                    {
                        var label = TextNamed(button, "Text (TMP)");
                        if (!Fits(label) || Lines(label).Count != 1) wrong.Add($"{width}x{height}: the label of {button.name} is cut or broken");
                        var (written, room) = (Ink(label), OnScreen(button));
                        if (written.xMin < room.xMin + 10f * unit || written.xMax > room.xMax - 10f * unit) wrong.Add($"{width}x{height}: the label of {button.name} touches its edges");
                    }
                }

                foreach (var slot in new[] { row[0], row[3] })
                foreach (var corner in new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f) })
                {
                    var touch = camera.WorldToViewportPoint(slot + Vector3.Scale(corner, card));
                    if (scene == "TutoPlayerGame" && touch.y > 0.5f) touch = Vector3.one - touch;
                    ((Behaviour)Find("InvocationMenuManager")).GetType().GetMethod("ShowMenu").Invoke(Find("InvocationMenuManager"), new object[] { new Vector3(touch.x * width, touch.y * height) });
                    Check(board, $"touched at {touch.x:0.00},{touch.y:0.00}");
                }
                AttackMenu().SetActive(false);
                hand.gameObject.SetActive(true);
                hand.position = new Vector3(width, height) / 2f;
                Check(hand, "in the middle");
                foreach (var (name, labels) in new[] { ("PutCardButton", new[] { "Poser la carte", "Équiper une invocation", "Contrer" }), ("DetailCardButton", new[] { "Retour", "Détails" }) })
                foreach (var written in labels)
                {
                    var label = TextNamed(hand.Find(name), "Text (TMP)");
                    Write(label, written);
                    if (!Fits(label)) wrong.Add($"{width}x{height}: « {written} » is cut");
                }
                hand.gameObject.SetActive(false);
                camera.ResetAspect();
            }

            // the menu of the hand comes back inside the screen of the phone, which a picture does not replace
            foreach (var touch in new[] { Vector3.zero, new Vector3(Screen.width, 0f), new Vector3(0f, Screen.height), new Vector3(Screen.width, Screen.height) })
            {
                Invoke(script, "DisplayMiniMenuCardAtPosition", touch);
                foreach (var button in hand.Cast<RectTransform>().Select(each => (each.name, rect: OnScreen(each))))
                    if (button.rect.xMin < -1f || button.rect.yMin < -1f || button.rect.xMax > Screen.width + 1f || button.rect.yMax > Screen.height + 1f)
                        wrong.Add($"{button.name} is out of the screen for a touch at {touch}: {button.rect}");
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_ChoiceWindow_HasItsCardsInItsMiddle_AndALongListStartsAndEndsAtItsEdges()
        {
            yield return EnterTwoPlayerGame();
            var cards = CardsOf("GetCurrentPlayerCards", "Deck");
            var wrong = new List<string>();
            foreach (var (width, height) in new[] { (1280, 720), (2340, 1080), (2400, 1080), (2520, 1080) })
            {
                using var screen = new ScreenPicture(width, height);
                yield return null;
                foreach (var count in new[] { 1, 2, 3, 4, 12 })
                {
                    ShowCards(cards.Take(count));
                    yield return null;
                    yield return null;
                    var list = ((Component)OpenWindows().Single()).GetComponentInChildren<ScrollRect>();
                    var view = OnScreen(list.viewport != null ? list.viewport : (RectTransform)list.transform);
                    Rect[] Shown() => WindowCards().Select(card => OnScreen(card.transform)).OrderBy(rect => rect.xMin).ToArray();
                    var shown = Shown();
                    Assert.AreEqual(count, shown.Length, "setup: the cards of the window");
                    Debug.Log($"PLACES {width}x{height}, {count}: " + string.Join(" ", shown.Select(rect => $"{rect.center.x / width:0.0000},{1f - rect.center.y / height:0.0000}")));
                    if (count <= 3)
                    {
                        if (Mathf.Abs((shown[0].xMin + shown[count - 1].xMax) / 2f - view.center.x) > 1f) wrong.Add($"{width}x{height}: {count} card(s) from {shown[0].xMin:0} to {shown[count - 1].xMax:0}, in a window from {view.xMin:0} to {view.xMax:0}");
                    }
                    else
                    {
                        if (Mathf.Abs(shown[0].xMin - view.xMin) > 1f) wrong.Add($"{width}x{height}: {count} cards start at {shown[0].xMin:0}, the window at {view.xMin:0}");
                        if (!list.horizontalScrollbar.isActiveAndEnabled) wrong.Add($"{width}x{height}: no bar with {count} cards");
                        list.horizontalNormalizedPosition = 1f;
                        yield return null;
                        var end = Shown()[count - 1].xMax;
                        if (Mathf.Abs(end - view.xMax) > 1f) wrong.Add($"{width}x{height}: {count} cards end at {end:0}, the window at {view.xMax:0}");
                    }
                    yield return PressOk();
                }
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_YellowBin_Touched_ShowsItsCards_AndChangesNothing()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            var (one, two) = (Get(Find("CardLocation"), "CardLocation", "player1Cards"), Get(Find("CardLocation"), "CardLocation", "player2Cards"));
            var (binOne, binTwo) = (PlacesOf("Player1Locations", "YellowTrash")[0], PlacesOf("Player2Locations", "YellowTrash")[0]);
            yield return TouchTheBoard(binOne);
            yield return TouchTheBoard(binTwo);
            Assert.IsFalse(AnyWindowOpen(), "an empty bin answered");

            yield return Bury(one, 3);
            yield return Bury(two, 5);
            string State() => PhaseAndPlayer() + string.Join("|", new[] { one, two }.SelectMany(side => new[] { "Deck", "HandCards", "InvocationCards", "EffectCards", "YellowCards" }
                .Select(pile => string.Join(",", PileOf(side, pile).Cast<object>().Select(TitleOf)))));
            var before = State();
            yield return TouchTheBoard(PlacesOf("Player1Locations", "Deck")[0]);
            Assert.IsFalse(AnyWindowOpen(), "the deck showed its cards");

            foreach (var (side, bin, title) in new[] { (one, binOne, "Poubelle jaune du joueur 1"), (two, binTwo, "Poubelle jaune du joueur 2") })
            {
                yield return TouchTheBoard(bin);
                Assert.AreEqual(1, OpenWindowCount(), title);
                var window = ((Component)OpenWindows().Single()).transform;
                var written = TextNamed(window, "TitleText");
                Assert.AreEqual(title, written.GetType().GetProperty("text").GetValue(written));
                CollectionAssert.AreEqual(PileOf(side, "YellowCards").Cast<object>().Select(TitleOf).Reverse(),
                    WindowCards().OrderBy(card => card.transform.GetSiblingIndex()).Select(card => TitleOf(FindType("CardDisplay").GetProperty("InGameCard").GetValue(card.GetComponent(FindType("CardDisplay"))))),
                    "the last card thrown away is not the first shown");
                CollectionAssert.AreEqual(new[] { "OkButton" }, window.GetComponentsInChildren<Button>().Select(button => button.name));
                foreach (var card in WindowCards()) Invoke(card, "OnPointerClick", new object[] { null });
                Assert.IsFalse(WindowCards().Any(card => (bool)FindType("OnHover").GetProperty("IsSelected").GetValue(card)), "a card can be chosen");
                yield return TouchTheBoard(bin);
                Assert.AreEqual(1, OpenWindowCount(), "the bin answers behind a window");
                yield return PressOk();
                Assert.IsFalse(AnyWindowOpen(), "Ok did not close the list");
                Assert.AreEqual(before, State(), "looking at a bin changed the game");
            }

            // Both bins show beside the open hand: they answer there, as the cards of the board do
            var hand = (GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "handScreen");
            Invoke(Find("InGameMenuScript"), "ClickHandCard");
            yield return null;
            foreach (var bin in new[] { binOne, binTwo })
            {
                yield return TouchTheBoard(bin);
                Assert.AreEqual(1, OpenWindowCount(), "the bin beside the hand did not answer");
                Assert.IsTrue(TouchedFirst(RectTransformUtility.WorldToScreenPoint(null, hand.transform.position)).IsChildOf(((Component)TopWindow()).transform), "the hand is over the list");
                yield return PressOk();
                Assert.IsFalse(AnyWindowOpen(), "Ok did not close the list over the hand");
                Assert.IsTrue(hand.activeInHierarchy, "looking at a bin closed the hand");
                Assert.AreEqual(before, State(), "looking at a bin from the hand changed the game");
            }
            Assert.IsTrue(TouchedFirst(RectTransformUtility.WorldToScreenPoint(null, hand.transform.position)).IsChildOf(hand.transform), "the hand does not answer any more");
            PressBack();
            yield return null;
            Assert.IsFalse(hand.activeSelf, "setup: the hand did not close");

            var attacker = PlaceInvocation("Fantôme De Japonaise", Owner("Player1"));
            Invoke(Find("GameLoop"), "HandleSingleTouch", attacker, Owner("Player1"), true);
            Assert.IsTrue(AttackMenu().activeSelf, "setup: the menu of the card did not open");
            yield return TouchTheBoard(binTwo);
            Assert.IsFalse(AttackMenu().activeSelf, "the touch did not close the menu");
            Assert.IsFalse(AnyWindowOpen(), "the touch that closes a menu also opened the bin");

            var state = Resolve("JDG.Infrastructure.Services.GameStateService");
            var phase = FindType("JDG.Domain.Phase");
            foreach (var (name, answers) in new[] { ("End", false), ("Draw", false), ("Attack", true) })
            {
                Invoke(state, "SetPhase", Enum.Parse(phase, name));
                yield return TouchTheBoard(binTwo);
                Assert.AreEqual(answers, AnyWindowOpen(), $"phase {name}");
            }
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_YellowBin_Touched_DoesNotAnswer()
        {
            yield return EnterTutorialWithShortLines();
            yield return WalkToLine(13);
            yield return null;
            foreach (var (side, place) in new[] { ("player1Cards", "Player1Locations"), ("player2Cards", "Player2Locations") })
            {
                yield return Bury(Get(Find("CardLocation"), "CardLocation", side), 2);
                yield return TouchTheBoard(PlacesOf(place, "YellowTrash")[0]);
                Assert.IsNotNull(Invoke(Resolve("IRaycastService"), "GetTouchedFaceDownCard"), "setup: the finger is not on the bin");
                Assert.IsFalse(AnyWindowOpen(), "a bin opens a window over the script");
                Assert.AreEqual(13, Line());
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Pile_OfAnySize_IsWholeOnEveryScreen_AndIsFoundByTheTouch(
            [Values("Game", "TutoPlayerGame")] string scene, [Values(30, 60)] int count)
        {
            yield return scene == "Game" ? EnterTwoPlayerGame() : EnterTutorial();
            if (scene == "TutoPlayerGame") ((Component)Find("DialogueUI")).gameObject.SetActive(false);
            var location = Find("CardLocation");
            var sides = new[] { "player1Cards", "player2Cards" }.Select(side => Get(location, "CardLocation", side)).ToArray();
            var camera = Camera.main;
            var size = ((Component)Object.FindFirstObjectByType(FindType("PhysicalCardDisplay"))).GetComponent<Renderer>().bounds.size;
            var wrong = new List<string>();
            foreach (var (owner, bin) in new[] { (0, PlacesOf("Player1Locations", "YellowTrash")[0]), (1, PlacesOf("Player2Locations", "YellowTrash")[0]) })
            {
                var cards = new List<object>();
                foreach (var pile in sides.SelectMany(side => new[] { "Deck", "HandCards", "YellowCards" }.Select(name => Silent(PileOf(side, name)))))
                {
                    cards.AddRange(pile.Cast<object>());
                    while (pile.Count > 0) pile.RemoveAt(pile.Count - 1);
                }
                Assert.GreaterOrEqual(cards.Count, count, "setup: not enough cards");
                foreach (var card in cards.Take(count)) Silent(PileOf(sides[owner], "YellowCards")).Add(card);
                foreach (var card in cards.Skip(count).Take(30)) PileOf(sides[owner], "Deck").Add(card);
                Invoke(location, "UpdateCardLocation");
                yield return new WaitForFixedUpdate();
                yield return null;

                var laid = Object.FindObjectsByType(FindType("PhysicalCardDisplay"), FindObjectsSortMode.None).Cast<Component>().Where(card => card.transform.position.x < 500f).ToArray();
                var heap = laid.Where(card => Mathf.Abs(card.transform.position.x - bin.x) < 0.1f && Mathf.Abs(card.transform.position.z - bin.z) < 0.1f).OrderBy(card => card.transform.position.y).ToArray();
                Assert.AreEqual(count, heap.Length, "setup: the cards of the bin");
                CollectionAssert.AreEqual(PileOf(sides[owner], "YellowCards"), heap.Select(card => FindType("PhysicalCardDisplay").GetProperty("Card").GetValue(card)), "the last card is not on top");
                for (var i = 1; i < count; i++) Assert.Greater(heap[i].transform.position.y - heap[i - 1].transform.position.y, 0.01f, "two cards at one height");

                foreach (var (width, height) in new[] { (800, 480), (2560, 1600), (1280, 720), (2340, 1080), (2400, 1080), (2520, 1080) })
                {
                    camera.aspect = (float)width / height;
                    for (var side = 1; side <= 2; side++)
                    {
                        foreach (var card in laid)
                        foreach (var corner in new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f) })
                        {
                            var seen = camera.WorldToViewportPoint(card.transform.position + Vector3.Scale(corner, size));
                            var cut = Mathf.Max(-seen.y, seen.y - 1f) * height;
                            if (cut > 0f || seen.x < 0f || seen.x > 1f) wrong.Add($"{width}x{height}, side {side}, bin {owner + 1}: {card.name} is cut by {cut:0.0} px");
                        }
                        var touched = Physics.RaycastAll(camera.ViewportPointToRay(camera.WorldToViewportPoint(heap[count - 1].transform.position))).OrderBy(hit => hit.distance).First();
                        if (touched.transform != heap[count - 1].transform) wrong.Add($"{width}x{height}: the touch finds {touched.transform.name}, not the top of the bin");
                        camera.transform.Rotate(0f, 0f, 180f);  // the screen turns with the player
                    }
                    camera.ResetAspect();
                }
            }
            Assert.IsEmpty(wrong, wrong.Count + " faults, the first ones: " + string.Join("; ", wrong.Take(6)));
        }

        /// <summary>The places of a kind of card on the board, only one for a pile or the field.</summary>
        private static Vector3[] PlacesOf(string player, string kind)
        {
            var all = FindType("CardLocation").GetField(player, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            var places = all.GetType().GetField(kind).GetValue(all);
            return places is Vector3 one ? new[] { one } : (Vector3[])places;
        }

        private static IList PileOf(object side, string name) => (IList)side.GetType().GetField(name).GetValue(side);

        /// <summary>The list under a pile: a change of it is told to nobody.</summary>
        private static IList Silent(IList pile) => (IList)(pile.GetType().GetProperty("Items", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(pile) ?? pile);

        /// <summary>The first cards of the deck go to the yellow bin of its player.</summary>
        private static IEnumerator Bury(object side, int count)
        {
            var deck = PileOf(side, "Deck");
            foreach (var card in deck.Cast<object>().Take(count).ToArray())
            {
                deck.Remove(card);
                Silent(PileOf(side, "YellowCards")).Add(card);  // some cards leave the bin by their own rule
            }
            Invoke(Find("CardLocation"), "UpdateCardLocation");
            yield return new WaitForFixedUpdate();  // the touch finds the cards where the last step of the physics saw them
            yield return null;
        }

        /// <summary>A window that only shows cards, opened through the dialog service of the game.</summary>
        private void ShowCards(IEnumerable<object> cards)
        {
            var type = FindType("JDG.Application.Services.CardSelectorOptions");
            var options = Activator.CreateInstance(type);
            foreach (var (property, value) in new (string, object)[] { ("Title", "Test"), ("Cards", cards.ToList()), ("ShowOkButton", true), ("NumberCardSelection", 0) })
                type.GetProperty(property).SetValue(options, value);
            Invoke(Resolve("JDG.Application.Services.IDialogService"), "ShowCardSelector", OverlayCanvas().transform, options);
        }

        /// <summary>A finger on a place of the board: the game finds by itself what lies there.</summary>
        private IEnumerator TouchTheBoard(Vector3 place)
        {
            var input = FindType("IInputService");
            var position = Nullable.GetUnderlyingType(input.GetMethod("GetCurrentTouchPosition").ReturnType);
            var finger = typeof(DispatchProxy).GetMethods().Single(method => method.Name == "Create" && method.IsGenericMethodDefinition)
                .MakeGenericMethod(input, typeof(Finger)).Invoke(null, null);
            var pixel = Camera.main.WorldToScreenPoint(place);
            ((Finger)finger).Place = Activator.CreateInstance(position, pixel.x, pixel.y);
            Set(Resolve("IRaycastService"), "_inputService", finger);
            Publish("TouchStartedEvent");
            Publish("TouchEndedEvent");
            yield return null;
        }

        public class Finger : DispatchProxy
        {
            public object Place;

            protected override object Invoke(MethodInfo method, object[] arguments) => method.Name == "GetCurrentTouchPosition" ? Place : null;
        }

        private static string PlayerLabel() => TurnLabel("playerText");

        private static string PhaseLabel() => TurnLabel("roundText");

        private static string TurnLabel(string field)
        {
            var label = Get(Find("RoundDisplayManager"), "RoundDisplayManager", field);
            return (string)label.GetType().GetProperty("text").GetValue(label);
        }

        /// <summary>The effect card is on the board as an earlier turn left it.</summary>
        private void LayEffect(string side, string title, string owner)
        {
            var cards = Invoke(Resolve("ICardCollectionService"), side);
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateEffectCard", Asset(title), Owner(owner));
            ((IList)cards.GetType().GetField("EffectCards").GetValue(cards)).Add(card);
        }

        private static Component TextNamed(Transform parent, string name) => (parent != null
                ? parent.GetComponentsInChildren(FindType("TMPro.TextMeshProUGUI"), true)
                : Object.FindObjectsByType(FindType("TMPro.TextMeshProUGUI"), FindObjectsSortMode.None).Cast<Component>())
            .Single(each => each.name == name);

        private static void Write(Component text, string value) => text.GetType().GetProperty("text").SetValue(text, value);

        /// <summary>The characters TextMeshPro draws, once the text is laid out.</summary>
        private static object[] Characters(Component text)
        {
            text.GetType().GetMethod("ForceMeshUpdate").Invoke(text, new object[] { true, true });
            return Laid(text, "characterInfo", "characterCount");
        }

        private static object[] Laid(Component text, string array, string count)
        {
            var info = text.GetType().GetProperty("textInfo").GetValue(text);
            return ((Array)CharacterField(info, array)).Cast<object>().Take((int)CharacterField(info, count)).ToArray();
        }

        private static object CharacterField(object laid, string field) => laid.GetType().GetField(field).GetValue(laid);

        private static string Drawn(Component text) =>
            new string(Characters(text).Select(each => (char)CharacterField(each, "character")).ToArray());

        /// <summary>The first and the last character with a shape of each line.</summary>
        private static List<(int first, int last)> Lines(Component text) => Laid(text, "lineInfo", "lineCount")
            .Select(line => ((int)CharacterField(line, "firstVisibleCharacterIndex"), (int)CharacterField(line, "lastVisibleCharacterIndex"))).ToList();

        private static IEnumerable<string> BadLines(Component text)
        {
            var drawn = Drawn(text);
            foreach (var (first, last) in Lines(text))
            {
                if (first >= drawn.Length || last >= drawn.Length || last < first) continue;
                bool Opens(int index) => drawn.Take(index).Count(each => each == '"') % 2 == 0;
                if ("!?:;»".IndexOf(drawn[first]) >= 0 || (drawn[first] == '"' && !Opens(first))) yield return $"a line starts with {drawn[first]}";
                if (last == drawn.TrimEnd().Length - 1) continue;  // the end of the text, or of what is written of it
                if (drawn[last] == '«' || (drawn[last] == '"' && Opens(last))) yield return $"a line ends with {drawn[last]}";
                if (drawn[last] is '-' or '\x2011' && char.IsLetterOrDigit(drawn[last + 1])) yield return $"a word is cut after its hyphen, before {drawn[last + 1]}";
            }
        }

        /// <summary>The room a text has: its rectangle without its margins, in its own units.</summary>
        private static Rect Room(Component text)
        {
            var rect = ((RectTransform)text.transform).rect;
            var margin = text.GetType().GetProperty("margin")?.GetValue(text) is Vector4 value ? value : Vector4.zero;
            return Rect.MinMaxRect(rect.xMin + margin.x, rect.yMin + margin.w, rect.xMax - margin.z, rect.yMax - margin.y);
        }

        private static Rect OnScreen(Component graphic)
        {
            var room = Room(graphic);
            var min = graphic.transform.TransformPoint(room.min);
            var max = graphic.transform.TransformPoint(room.max);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static bool Fits(Component text)
        {
            if (Drawn(text).Length == 0) return true;
            var bounds = (Bounds)text.GetType().GetProperty("textBounds").GetValue(text);
            var room = Room(text);
            return !(bool)text.GetType().GetProperty("isTextOverflowing").GetValue(text)
                && bounds.min.x >= room.xMin - 2f && bounds.max.x <= room.xMax + 2f
                && bounds.min.y >= room.yMin - 2f && bounds.max.y <= room.yMax + 2f;
        }

        private void PressBack() => Invoke(Find("GameLoop"), "OnBackPressed",
            Activator.CreateInstance(FindType("JDG.Domain.Events.BackButtonPressedEvent")));

        /// <summary>Two players, laying phase, an invocation clicked in the hand and its detail shown.</summary>
        private IEnumerator OpenCardDetail()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard",
                Asset("Fantôme De Japonaise"), Owner("Player1"));
            ToTheHand(card);
            var menu = Find("InGameMenuScript");
            Invoke(menu, "ClickHandCard");
            yield return null;
            ClickCard(card);
            Invoke(menu, "DetailCardClick");
            yield return null;
            Assert.IsTrue(((GameObject)Get(menu, "InGameMenuScript", "detailCardPanel")).activeSelf, "setup: the detail did not open");
        }

        private void AssertTheHandIsBack()
        {
            var menu = Find("InGameMenuScript");
            Assert.IsFalse(((GameObject)Get(menu, "InGameMenuScript", "detailCardPanel")).activeSelf, "the detail stayed open");
            Assert.IsTrue(((GameObject)Get(menu, "InGameMenuScript", "handScreen")).activeSelf, "the hand did not come back");
            var cards = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            var held = ((IList)cards.GetType().GetField("HandCards").GetValue(cards)).Count;
            Assert.Greater(held, 0, "setup: the player holds no card");
            var shown = (List<GameObject>)Get(Find("HandCardDisplay"), "HandCardDisplay", "CreatedCards");
            Assert.AreEqual(held, shown.Count, "the hand came back without its cards");
        }

        /// <summary>Two players, laying phase, the hand open, one invocation on the board and an equipment being played.</summary>
        private IEnumerator OpenEquipmentSelector()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");

            var playerOne = Owner("Player1");
            PlaceInvocation("Fantôme De Japonaise", playerOne);
            var equipment = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateEquipmentCard", Asset("Le salami"), playerOne);
            var menu = Find("InGameMenuScript");
            Invoke(menu, "ClickHandCard");
            yield return null;

            // the card of the hand is clicked, then put down as the mini menu does
            ClickCard(equipment);
            yield return null;
            _equipment = equipment;
            Invoke(menu, "ClickPutCard");
            yield return null;
            yield return null;
            Assert.IsTrue(AnyWindowOpen(), "setup: the equipment selector did not open");
        }

        private IEnumerator EnterTwoPlayerGame()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return EnterMainScreen();
                foreach (var label in new[] { "Jouer", "Deux joueurs" }) yield return Click(label);
                UnityEngine.Random.InitState(20261216);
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

        /// <summary>Publishes what OnHover publishes when a card of the hand is clicked.</summary>
        private void ClickCard(object card)
        {
            var eventType = FindType("JDG.Domain.Events.InGameCardClickedEvent");
            var clicked = Activator.CreateInstance(eventType);
            eventType.GetField("Card").SetValue(clicked, card);
            var bus = Resolve("JDG.Application.IEventBus");
            FindType("JDG.Application.IEventBus").GetMethods().First(method => method.Name == "Publish")
                .MakeGenericMethod(eventType).Invoke(bus, new[] { clicked });
        }

        private static Object[] OpenWindows() =>
            Object.FindObjectsByType(FindType("OpenDialogWindow"), FindObjectsSortMode.None);

        private static int OpenWindowCount() => OpenWindows().Length;

        /// <summary>A message box with its Ok button, opened on the board through the dialog service of the game.</summary>
        private IEnumerator OpenMessageBox()
        {
            var optionsType = FindType("JDG.Application.Services.MessageBoxOptions");
            var options = Activator.CreateInstance(optionsType);
            foreach (var (property, value) in new (string, object)[] { ("Title", "Test"), ("Message", "Test"), ("ShowOkButton", true) })
            {
                optionsType.GetProperty(property).SetValue(options, value);
            }
            var canvas = OverlayCanvas().transform;
            var dialogs = FindType("JDG.Application.Services.IDialogService");
            dialogs.GetMethod("ShowMessageBox").Invoke(Resolve(dialogs.FullName), new[] { canvas, options });
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "setup: the message box did not open");
        }

        private static IEnumerator CloseMessageBox()
        {
            ((Component)OpenWindows().Single()).GetComponentsInChildren<Button>().Single().onClick.Invoke();
            yield return null;
            Assert.IsFalse(AnyWindowOpen(), "setup: the window did not close");
        }

        /// <summary>The game starts once; here the scene of its start is loaded again and its audio system would find the old one.</summary>
        private static void DropTheSoundOfTheTestBefore()
        {
            foreach (var old in Object.FindObjectsByType(FindType("Sound.AudioSystem"), FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(((Component)old).gameObject);
        }

        private static AudioSource GameSource(string field) => (AudioSource)Get(Find("Sound.AudioSystem"), "Sound.AudioSystem", field);

        private static Component[] WindowCards() =>
            OpenWindows().Cast<Component>().SelectMany(window => window.GetComponentsInChildren(FindType("OnHover"))).ToArray();

        private static void ClickWindowCard(string title) => Invoke(WindowCards().Single(card =>
        {
            var shown = FindType("CardDisplay").GetProperty("InGameCard").GetValue(card.GetComponent(FindType("CardDisplay")));
            return (string)shown.GetType().GetProperty("Title").GetValue(shown) == title;
        }), "OnPointerClick", new object[] { null });

        private static IEnumerator PressOk()
        {
            TopWindow().GetComponentsInChildren<Button>().Single(button => button.name == "OkButton").onClick.Invoke();
            yield return null;  // a closed window is gone at the end of the frame
        }

        private static Canvas OverlayCanvas() => Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .First(each => each.isRootCanvas && each.renderMode != RenderMode.WorldSpace);  // a ScreenPicture gives it a camera

        private IEnumerator CloseWindow()
        {
            yield return Click("Non");
            Assert.IsFalse(AnyWindowOpen(), "setup: the window did not close");
        }

        private static bool AnyWindowOpen() => (bool)FindType("OpenDialogWindow").GetProperty("AnyOpen").GetValue(null);

        private IEnumerator EnterTutorial()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return EnterMainScreen();
                Invoke(Find("SceneLoader"), "GoToTutorial");
                yield return WaitForGame("TutoPlayerGame");
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        /// <summary>
        /// The real scene and script, but no line waits for a tap (the space key in the editor). Only the lines that ask for a move
        /// take two seconds to be written, so that a move can be made before their last letter.
        /// </summary>
        private IEnumerator EnterTutorialWithShortLines()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return EnterTutorial();
                var ui = (MonoBehaviour)Find("DialogueUI");
                var writer = (MonoBehaviour)Find("TypewriterEffect");
                var dialogue = Object.Instantiate((Object)Get(ui, "DialogueUI", "testDialogue"));
                var triggers = (Array)Get(dialogue, "DialogueObject", "nextDialogueTriggers");
                var lines = new string[triggers.Length];
                for (var line = 0; line < lines.Length; line++)
                {
                    var trigger = triggers.GetValue(line).ToString();
                    if (trigger == "Tap") triggers.SetValue(Enum.Parse(triggers.GetType().GetElementType(), "Automatic"), line);
                    lines[line] = new string('a', trigger is "PutCard" or "NextPhase" or "PutEffectCard" ? 50 : 10);
                }
                Set(dialogue, "dialogue", lines);
                Set(dialogue, "soundDialogueIndex", Array.Empty<int>());

                foreach (var video in new[] { "tutoVideo", "contreVideo" })
                    ((GameObject)Get(Find("TutoPlayerGameLoop"), "TutoPlayerGameLoop", video)).GetComponent<VideoPlayer>().clip = null;  // ends by itself
                ui.StopAllCoroutines();
                writer.StopAllCoroutines();
                Set(writer, "currentTypewriterSpeed", 25f);
                Invoke(ui, "ShowDialogue", dialogue);
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private IEnumerator EnterTutorialUpToTheAttack()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return EnterTutorialWithShortLines();
                yield return PutTheFirstCardsDown();
                yield return WaitForLine(16);
                Press(NextPhaseButton());
                yield return WaitForLine(19);
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private IEnumerator EnterTutorialUpToLElfette()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return EnterTutorialUpToTheAttack();
                yield return AttackIfTheGameLetsIt();
                Press(NextPhaseButton());
                yield return WaitForLine(38);
                yield return PutCardDown("Musique de Mega Drive");
                Press(HandButton());
                yield return WaitForLine(41);
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private int Line() =>
            (int)FindType("JDG.Application.Services.ITutorialStateService").GetProperty("CurrentDialogIndex")
                .GetValue(Resolve("JDG.Application.Services.ITutorialStateService"));

        private IEnumerator WaitForLine(int line)
        {
            for (var until = Time.time + 40f; Line() < line && Time.time < until;) yield return null;
            Assert.AreEqual(line, Line(), "the tutorial is blocked");
            yield return null;  // the button the line lights answers from the next frame
        }

        /// <summary>WaitForLine without its real seconds, for the way to what the test looks at.</summary>
        private IEnumerator WalkToLine(int line)
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;
            try { yield return WaitForLine(line); }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private IEnumerator PutTheFirstCardsDown()
        {
            yield return WalkToLine(13);
            yield return PutCardDown("Cliché Raciste");
            yield return PressOk();
            yield return null;
            Press(HandButton());
        }

        private IEnumerator PutCardDown(string title)
        {
            yield return null;
            Press(HandButton());
            yield return null;
            ClickCard(CardsOf("GetCurrentPlayerCards", "HandCards").Single(card => TitleOf(card) == title));
            Press(ButtonNamed("PutCardButton"));
            yield return null;
        }

        private IEnumerator AttackIfTheGameLetsIt()
        {
            var tentacules = BoardCard("Tentacules");
            if (tentacules == null) yield break;
            yield return Touch(tentacules);
            Press(AttackButton());
            yield return null;
            if (!AnyWindowOpen()) yield break;
            ClickWindowCard("Jean-Michel Bruitages");
            yield return PressOk();
        }

        /// <summary>What pulses in green is the move the line waits for, and only until it is made: the buttons that break this.</summary>
        private IEnumerable<string> WrongLights()
        {
            var tentaculesIsReady = TentaculesIsAwaited();
            var handIsAsked = CardToPutDown() != null && HandIsOpen() != HandHolds(CardToPutDown());
            var phaseIsAsked = (Line() == 16 && PhaseAndPlayer() == ("Choose", "Player2"))
                               || (Line() == 19 && PhaseAndPlayer() == ("Attack", "Player2") && !tentaculesIsReady);
            if (phaseIsAsked != Lit(NextPhaseButton())) yield return $"\"Phase suivante\" at line {Line()}, {PhaseAndPlayer()}";
            if (Lit(AttackButton()) && !tentaculesIsReady) yield return $"\"Attaquer\" at line {Line()}, {PhaseAndPlayer()}";
            if (TentaculesIsLit() && !tentaculesIsReady) yield return $"Tentacules at line {Line()}, {PhaseAndPlayer()}";
            if (Lit(HandButton()) && !handIsAsked) yield return $"the hand button at line {Line()}, {PhaseAndPlayer()}";
        }

        private static bool Lit(Component button) => (bool)Get(button.GetComponent(FindType("HighLightButton")), "HighLightButton", "isActivated");

        private static bool TentaculesIsLit() => Object.FindObjectsByType(FindType("HighLightPhysicalCard"), FindObjectsSortMode.None)
            .Any(card => (bool)Get(card, "HighLightPhysicalCard", "isActivated"));

        private bool TentaculesIsAwaited() =>
            Line() == 19 && PhaseAndPlayer() == ("Attack", "Player2") && BoardCard("Tentacules") != null;

        /// <summary>The card the line asks the player to put down, null at the other lines.</summary>
        private string CardToPutDown() => PhaseAndPlayer() != ("Choose", "Player2") ? null
            : Line() == 13 ? "Cliché Raciste"
            : Line() == 38 ? "Musique de Mega Drive"
            : Line() == 41 ? "L'Elfette" : null;

        private bool HandHolds(string title) => CardsOf("GetCurrentPlayerCards", "HandCards").Any(card => TitleOf(card) == title);

        private static bool HandIsOpen() => new[] { "handScreen", "detailCardPanel" }
            .Any(panel => ((GameObject)Get(Find("TutoInGameMenuScript"), "InGameMenuScript", panel)).activeSelf);

        private static bool TouchIsDetected()
        {
            var input = Get(Find("TutoPlayerGameLoop"), "GameLoop", "_inputManager");
            return !(bool)input.GetType().GetField("isTouchDetectionDisabled", AnyInstance).GetValue(input);
        }

        private static Component TopWindow() =>
            OpenWindows().Cast<Component>().OrderBy(window => window.transform.GetSiblingIndex()).LastOrDefault();

        /// <summary>Every control that answers now, but the one that leaves the tutorial. What comes before ':' is the kind of the move.</summary>
        private Dictionary<string, Action> MovesInReach(TouchedCard finger)
        {
            string Shown(Component card) =>
                TitleOf(FindType("CardDisplay").GetProperty("InGameCard").GetValue(card.GetComponent(FindType("CardDisplay"))));
            var hover = FindType("OnHover");
            var moves = new Dictionary<string, Action> { ["back"] = () => Publish("BackButtonPressedEvent") };

            foreach (var button in new[] { "InHandButton", "PutCardButton", "DetailCardButton", "NextActionButton", "AttackButton", "SpecialButton" }.Select(ButtonNamed))
                if (button.isActiveAndEnabled && button.interactable) moves[button.name] = () => Press(button);

            foreach (var card in (List<GameObject>)Get(Find("TutoHandCardDisplay"), "HandCardDisplay", "CreatedCards"))
                if (card.activeInHierarchy) moves["hand:" + Shown(card.transform)] = () => Invoke(card.GetComponent(hover), "OnPointerClick", new object[] { null });

            if (TopWindow() is { } window)
            {
                foreach (var button in window.GetComponentsInChildren<Button>().Where(button => button.name != "PositiveButton"))
                    moves["window button:" + button.name] = () => Press(button);
                foreach (var card in window.GetComponentsInChildren(hover))
                    moves["window card:" + Shown(card)] = () => Invoke(card, "OnPointerClick", new object[] { null });
            }

            if (!TouchIsDetected()) return moves;
            foreach (var side in new[] { "GetCurrentPlayerCards", "GetOpponentPlayerCards" })
            foreach (var pile in new[] { "InvocationCards", "EffectCards", "YellowCards" })
            foreach (var card in CardsOf(side, pile))
            {
                void Aim() => (finger.Card, finger.FaceDownCard) = pile == "YellowCards" ? ((object)null, card) : (card, null);
                moves["touch:" + TitleOf(card)] = () =>
                {
                    Aim();
                    Publish("TouchStartedEvent");
                    Publish("TouchEndedEvent");
                };
                moves["hold:" + TitleOf(card)] = () =>
                {
                    Aim();
                    Publish("TouchStartedEvent");
                };
            }
            return moves;
        }

        /// <summary>The next move of a player who does what the line asks, null when it asks for nothing.</summary>
        private string AskedMove()
        {
            if (TopWindow() is { } window)
            {
                if (window.GetComponentsInChildren<Button>().Any(button => button.name == "NegativeButton")) return "window button:NegativeButton";
                var target = window.GetComponentsInChildren(FindType("OnHover")).Any(card => !(bool)FindType("OnHover").GetProperty("IsSelected").GetValue(card)
                    && TitleOf(FindType("CardDisplay").GetProperty("InGameCard").GetValue(card.GetComponent(FindType("CardDisplay")))) == "Jean-Michel Bruitages");
                return target ? "window card:Jean-Michel Bruitages" : "window button:OkButton";
            }
            if (CardToPutDown() is { } title)
                return !HandIsOpen() || !HandHolds(title) ? "InHandButton" : ButtonNamed("PutCardButton").isActiveAndEnabled ? "PutCardButton" : "hand:" + title;
            if (Line() == 16) return "NextActionButton";
            if (Line() != 19) return null;
            return !TentaculesIsAwaited() ? "NextActionButton" : AttackButton().isActiveAndEnabled ? "AttackButton" : "touch:Tentacules";
        }

        /// <summary>A finger on the button: a grey or hidden one does not answer.</summary>
        private static void Press(Button button)
        {
            if (button.isActiveAndEnabled)
                ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        }

        /// <summary>A finger on a card of the board, wherever it is drawn.</summary>
        private IEnumerator Touch(object card)
        {
            PutAFingerOnTheBoard().Card = card;
            Publish("TouchStartedEvent");
            yield return null;
            yield return null;  // "Attaquer" lights up one frame after its menu
        }

        private TouchedCard PutAFingerOnTheBoard()
        {
            var raycast = FindType("IRaycastService");
            var stub = typeof(DispatchProxy).GetMethods().Single(method => method.Name == "Create" && method.IsGenericMethodDefinition)
                .MakeGenericMethod(raycast, typeof(TouchedCard)).Invoke(null, null);
            FindType("GameLoop").GetField("_raycastService", AnyInstance).SetValue(Find("GameLoop"), stub);
            return (TouchedCard)stub;
        }

        private void Publish(string name)
        {
            var type = FindType("JDG.Domain.Events." + name);
            var bus = Resolve("JDG.Application.IEventBus");
            bus.GetType().GetMethod("Publish").MakeGenericMethod(type).Invoke(bus, new[] { Activator.CreateInstance(type) });
        }

        public class TouchedCard : DispatchProxy
        {
            public object Card;
            public object FaceDownCard;
            public bool IsOverTheInterface;

            protected override object Invoke(MethodInfo method, object[] arguments) =>
                method.ReturnType == typeof(bool) ? IsOverTheInterface
                : method.Name == "GetTouchedFaceDownCard" ? FaceDownCard
                : IsOverTheInterface && method.Name == "GetTouchedVisibleCard" ? null : Card;
        }

        private static Button AttackButton() => ButtonNamed("AttackButton");

        private object BoardCard(string title) =>
            CardsOf("GetCurrentPlayerCards", "InvocationCards").FirstOrDefault(card => TitleOf(card) == title);

        private string[] Board(string side) => CardsOf(side, "InvocationCards").Select(TitleOf).ToArray();

        private object[] CardsOf(string side, string pile)
        {
            var cards = Invoke(Resolve("ICardCollectionService"), side);
            var type = cards.GetType();
            return ((IEnumerable)(type.GetProperty(pile)?.GetValue(cards) ?? type.GetField(pile).GetValue(cards))).Cast<object>().ToArray();
        }

        private static string TitleOf(object card) => (string)card.GetType().GetProperty("Title").GetValue(card);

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

        private void ToTheHand(object card)
        {
            var cards = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            ((IList)cards.GetType().GetField("HandCards").GetValue(cards)).Add(card);
        }

        private object PlaceInvocation(string name, object owner)
        {
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard", Asset(name), owner);
            ToTheHand(card);
            var canvas = OverlayCanvas();
            var placement = FindType("ICardPlacementService");
            Assert.IsTrue((bool)placement.GetMethod("PlaceInvocationCard")
                .Invoke(Resolve(placement.FullName), new[] { card, canvas.transform }), $"setup: {name} not placed");
            return card;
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

        private static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, AnyInstance).SetValue(target, value);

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

        private static readonly Dictionary<string, Type> Types = new Dictionary<string, Type>();

        private static Type FindType(string name)
        {
            if (Types.TryGetValue(name, out var type)) return type;
            type = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(assembly =>
                {
                    try { return assembly.GetTypes(); }
                    catch (ReflectionTypeLoadException error) { return error.Types.Where(each => each != null).ToArray(); }
                })
                .FirstOrDefault(each => each.FullName == name || each.Name == name);
            Assert.IsNotNull(type, $"setup: no type {name}");
            Types[name] = type;
            return type;
        }
    }
}
