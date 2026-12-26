using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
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
        public void TearDown() => LogAssert.ignoreFailingMessages = false;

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
            var names = new[] { "Automatic", "PutCard", "NextPhase", "PutEffectCard" };
            var triggers = Array.CreateInstance(triggerType, names.Length);
            for (var i = 0; i < names.Length; i++) triggers.SetValue(Enum.Parse(triggerType, names[i]), i);
            var dialogue = ScriptableObject.CreateInstance(FindType("DialogueObject"));
            Set(dialogue, "dialogue", new[] { "a", "b", "c", "d" });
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
                yield return new WaitForSeconds(1f);
                Assert.AreEqual(0f, group.alpha, "the dialogue did not hide for the move");

                Invoke(ui, "TriggerReceived", triggers.GetValue(1));
                start = Time.time;
                while (Text() != "c" && Time.time - start < 5f) yield return null;
                Assert.AreEqual("c", Text(), "setup: the move did not bring the next line");
                Invoke(ui, "TriggerReceived", triggers.GetValue(2));  // a quick player: the line has just been written
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual("d", Text(), "a move made while the line can still be read had to wait");
            }
            finally
            {
                Object.Destroy(box);
                Object.Destroy(dialogue);
            }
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
