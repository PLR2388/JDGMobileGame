using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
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

        [SetUp]
        public void SetUp() => LogAssert.ignoreFailingMessages = true;  // the scenes log errors of their own at start

        [TearDown]
        public void TearDown()
        {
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

            yield return CloseWindow();  // a selector left open logs an error when the next test unloads the scene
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
            yield return CloseWindow();  // a selector left open logs an error when the next test unloads the scene
        }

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
            yield return CloseWindow();  // a window left open logs an error when the next test unloads the scene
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
            Assert.AreEqual(1, OpenWindowCount(), "Ok without a card closed the window");
            Assert.IsNotNull(FindType("DisplayCards").GetProperty("CardToHighlight").GetValue(null), "Ok without a card stopped the pulse");

            ClickWindowCard("Fisti");
            yield return PressOk();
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

            Invoke(loop, "TriggerScenarioAction", 26);  // the line that names tuto1.png
            Assert.IsFalse(panel.activeSelf, "a white panel covers the dialogue");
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
            var triggerType = FindType("OnePlayer.DialogueBox.NextDialogueTrigger");
            var names = new[] { "Automatic", "PutCard", "NextPhase", "PutEffectCard", "Tap" };
            var triggers = Array.CreateInstance(triggerType, names.Length);
            for (var i = 0; i < names.Length; i++) triggers.SetValue(Enum.Parse(triggerType, names[i]), i);
            var dialogue = ScriptableObject.CreateInstance(FindType("DialogueObject"));
            Set(dialogue, "dialogue", new[] { "a", "b", "c", "d", "e" });
            Set(dialogue, "nextDialogueTriggers", triggers);
            Set(dialogue, "audioClips", new[] { AudioClip.Create("voice", 4410, 1, 44100, false) });
            Set(dialogue, "soundDialogueIndex", new[] { 0 });

            var box = new GameObject("dialogue", typeof(RectTransform), typeof(CanvasGroup));
            box.SetActive(false);
            var label = new GameObject("label", typeof(RectTransform)).AddComponent(FindType("TMPro.TextMeshProUGUI"));
            label.transform.SetParent(box.transform, false);
            box.AddComponent(FindType("TypewriterEffect"));
            var ui = box.AddComponent(FindType("DialogueUI"));
            var group = box.GetComponent<CanvasGroup>();
            Set(ui, "dialogueBox", box);
            Set(ui, "textLabel", label);
            Set(ui, "testDialogue", dialogue);
            Set(ui, "dialogueCanvasGroup", group);
            string Text() => (string)label.GetType().GetProperty("text").GetValue(label);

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

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_HandUnderTheDialogue_AnswersWhileTheLineIsWritten()
        {
            yield return EnterTutorialWithShortLines();
            yield return WaitForLine(13);
            yield return null;
            Press(HandButton());
            yield return new WaitForSeconds(0.5f);  // the cards are laid out, the line is still being written
            Assert.IsTrue(HandIsOpen(), "setup: the hand did not open");

            var box = ((GameObject)Get(Find("DialogueUI"), "DialogueUI", "dialogueBox")).transform;
            var canvas = box.GetComponentInParent<Canvas>().rootCanvas;
            var corners = new Vector3[4];
            ((RectTransform)box).GetWorldCorners(corners);
            var firstHits = new List<GameObject>();
            for (var x = 0.05f; x < 1f; x += 0.1f)
            {
                var point = Vector3.Lerp(Vector3.Lerp(corners[0], corners[1], 0.5f), Vector3.Lerp(corners[3], corners[2], 0.5f), x);
                var finger = new PointerEventData(EventSystem.current)
                {
                    position = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, point)
                };
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(finger, hits);
                if (hits.Any(hit => hit.gameObject.GetComponentInParent(FindType("OnHover")) != null)) firstHits.Add(hits[0].gameObject);
            }

            Assert.AreEqual(13, Line(), "setup: the line is over");
            Assert.AreEqual(1f, box.GetComponent<CanvasGroup>().alpha, "setup: the text is no longer shown");
            Assert.IsNotEmpty(firstHits, "setup: no card of the hand is under the text");
            Assert.IsEmpty(firstHits.Where(hit => hit.transform.IsChildOf(box)).Select(hit => hit.name), "the text takes the touches meant for the cards");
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

            yield return WaitForLine(12);
            AssertOrder(false);
            var order = box.parent.Cast<Transform>().ToArray();

            yield return WaitForLine(13);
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
            yield return WaitForLine(14);
            AssertOrder(false);
            CollectionAssert.AreEqual(order, box.parent.Cast<Transform>().Where(order.Contains), "the canvas did not get its order back");

            yield return WaitForLine(16);
            AssertOrder(true);
            Press(NextPhaseButton());
            yield return WaitForLine(17);
            AssertOrder(false);
            yield return WaitForLine(19);
            yield return Touch(BoardCard("Tentacules"));
            Assert.AreEqual(1f, box.GetComponent<CanvasGroup>().alpha, "setup: the text is no longer shown");
            Assert.IsTrue(AttackButton().isActiveAndEnabled, "setup: the attack menu did not open");
            AssertOrder(true);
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

                if (holdSince >= 0f && Time.time - holdSince >= 2f && TouchIsDetected()) Publish("LongTouchEvent");
                if (holdSince >= 0f && Time.time - holdSince >= 2.1f)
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
            Assert.AreEqual(42, line, "the tutorial is blocked, " + order);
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

            LogAssert.ignoreFailingMessages = true;  // the window that goes with its scene no longer finds the pool of its cards
            yield return LeaveTheTutorial();
            Assert.IsNull(Pulsing(), "the target of the tutorial would pulse in a two-player game");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_PlayedToItsLastLine_GoesBackToTheMenu()
        {
            yield return EnterTutorialUpToTheAttack();
            yield return AttackIfTheGameLetsIt();
            Press(NextPhaseButton());

            yield return WaitForLine(38);
            yield return PutCardDown("Musique de Mega Drive");
            Press(HandButton());
            yield return WaitForScene("MainScreen");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Tutorial_LeavesEveryCardToTheTwoPlayers(
            [Values("left at its first line", "left with the target window open", "played to its last line", "started twice")] string way)
        {
            yield return EnterMainScreen();
            Invoke(Decks(), "ResetDeckPools");  // they outlive the scenes: as at the start of the game, whatever ran before
            var offered = OfferedCards();
            LogAssert.ignoreFailingMessages = true;  // the window that goes with its scene no longer finds the pool of its cards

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
        public IEnumerator test_Back_PressedTwice_OpensOnePauseWindow_AndAsksAgainAfterNon()
        {
            yield return EnterTwoPlayerGame();

            PressBack();
            PressBack();
            yield return null;
            PressBack();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "Back opened a pause window over the first one");

            yield return CloseWindow();
            PressBack();
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "Back did not ask again after \"Non\"");
            yield return CloseWindow();  // a window left open logs an error when the next test unloads the scene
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
            Assert.AreEqual(1, OpenWindowCount(), "Back did not ask to leave once the detail was closed");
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

        private void PressBack() => Invoke(Find("GameLoop"), "OnBackPressed",
            Activator.CreateInstance(FindType("JDG.Domain.Events.BackButtonPressedEvent")));

        /// <summary>Two players, laying phase, an invocation clicked in the hand and its detail shown.</summary>
        private IEnumerator OpenCardDetail()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item1 == "Choose");
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard",
                Asset("Fantôme De Japonaise"), Owner("Player1"));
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
            yield return EnterMainScreen();
            foreach (var label in new[] { "Jouer", "Deux joueurs" }) yield return Click(label);
            UnityEngine.Random.InitState(20261216);
            yield return Click("Aléatoire");
            yield return WaitForGame("Game");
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
            ((Component)OpenWindows().Single()).GetComponentsInChildren(FindType("OnHover"));

        private static void ClickWindowCard(string title) => Invoke(WindowCards().Single(card =>
        {
            var shown = FindType("CardDisplay").GetProperty("InGameCard").GetValue(card.GetComponent(FindType("CardDisplay")));
            return (string)shown.GetType().GetProperty("Title").GetValue(shown) == title;
        }), "OnPointerClick", new object[] { null });

        private static IEnumerator PressOk()
        {
            ((Component)OpenWindows().Single()).GetComponentsInChildren<Button>().Single(button => button.name == "OkButton").onClick.Invoke();
            yield return null;  // a closed window is gone at the end of the frame
        }

        private static Canvas OverlayCanvas() => Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .First(each => each.isRootCanvas && each.renderMode == RenderMode.ScreenSpaceOverlay);

        private IEnumerator CloseWindow()
        {
            yield return Click("Non");
            Assert.IsFalse(AnyWindowOpen(), "setup: the window did not close");
        }

        private static bool AnyWindowOpen() => (bool)FindType("OpenDialogWindow").GetProperty("AnyOpen").GetValue(null);

        private IEnumerator EnterTutorial()
        {
            yield return EnterMainScreen();
            Invoke(Find("SceneLoader"), "GoToTutorial");
            yield return WaitForGame("TutoPlayerGame");
        }

        /// <summary>
        /// The real scene and script, but no line waits for a tap (the space key in the editor). Only the lines that ask for a move
        /// take two seconds to be written, so that a move can be made before their last letter.
        /// </summary>
        private IEnumerator EnterTutorialWithShortLines()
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

            ((GameObject)Get(Find("TutoPlayerGameLoop"), "TutoPlayerGameLoop", "tutoVideo")).GetComponent<VideoPlayer>().clip = null;  // ends by itself
            ui.StopAllCoroutines();
            writer.StopAllCoroutines();
            Set(writer, "currentTypewriterSpeed", 25f);
            Invoke(ui, "ShowDialogue", dialogue);
        }

        private IEnumerator EnterTutorialUpToTheAttack()
        {
            yield return EnterTutorialWithShortLines();
            yield return PutTheFirstCardsDown();
            yield return WaitForLine(16);
            Press(NextPhaseButton());
            yield return WaitForLine(19);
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

        private IEnumerator PutTheFirstCardsDown()
        {
            yield return WaitForLine(13);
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
            : Line() == 38 ? "Musique de Mega Drive" : null;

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
                moves["touch:" + TitleOf(card)] = () =>
                {
                    finger.Card = card;
                    Publish("TouchStartedEvent");
                    Publish("TouchEndedEvent");
                };
                moves["hold:" + TitleOf(card)] = () =>
                {
                    finger.Card = card;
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
            FindType("GameLoop").GetField("_raycastService", AnyInstance).SetValue(Find("TutoPlayerGameLoop"), stub);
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

            protected override object Invoke(MethodInfo method, object[] arguments) => Card;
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
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);  // goes to the menu by itself
            yield return WaitForScene("MainScreen");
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

        private object PlaceInvocation(string name, object owner)
        {
            var card = Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateInvocationCard", Asset(name), owner);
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
