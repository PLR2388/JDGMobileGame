using System.Collections;
using System.Reflection;
using Cards.ContreCards;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Application.Repositories;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Events;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Events;
using NSubstitute;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace JDG.PlayMode.Tests
{
    /// <summary>
    /// C7: the reaction prompt shows on window open, hides on close, and Pass closes the window.
    /// The presenter is a thin MonoBehaviour wired in Start(), so it is exercised at runtime.
    /// </summary>
    [TestFixture]
    public class ContreReactionPromptPresenterPlayTests
    {
        private GameObject _root;
        private GameObject _banner;
        private Button _pass;
        private Button _respond;
        private EventBus _bus;
        private IContreReactionWindowService _window;

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(f, "missing field " + name);
            f.SetValue(target, value);
        }

        private static Button NewButton(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            return go.GetComponent<Button>();
        }

        private IEnumerator Build(bool windowAlreadyOpen = false, CardOwner turnOf = CardOwner.Player1)
        {
            var state = _state = Substitute.For<IGameStateRepository>();
            state.CurrentPlayer.Returns(PlayerId.FromCardOwner(turnOf));
            _bus = new EventBus();
            _window = Substitute.For<IContreReactionWindowService>();
            _window.IsOpen.Returns(windowAlreadyOpen);
            var loc = Substitute.For<ILocalizationService>();
            loc.GetLocalizedValue(Arg.Any<string>()).Returns(call => call.Arg<string>());

            _root = new GameObject("PromptRoot");
            _root.SetActive(false); // defer Start() until fields are injected
            _banner = new GameObject("Banner");
            _banner.transform.SetParent(_root.transform, false);
            _pass = NewButton("Pass", _banner.transform);
            _respond = NewButton("Respond", _banner.transform);

            var presenter = _presenter = _root.AddComponent<ContreReactionPromptPresenter>();
            SetField(presenter, "bannerRoot", _banner);
            SetField(presenter, "passButton", _pass);
            SetField(presenter, "respondButton", _respond);
            presenter.Construct(loc, _window, _bus, state);

            _root.SetActive(true);
            // This asmdef is Editor-only, so tests run under the EditMode runner where Unity
            // never calls Start(); invoke it explicitly.
            presenter.GetType().GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(presenter, null);
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            var stray = GameObject.Find("ContreHandoffOverlay");
            if (stray != null) Object.DestroyImmediate(stray);
            _bus?.ClearAllSubscriptions();
        }

        private ContreReactionPromptPresenter _presenter;
        private IGameStateRepository _state;

        private void Open(CardOwner waiting = CardOwner.Player2) =>
            _bus.Publish(new ContreReactionWindowOpenedEvent { WaitingPlayer = waiting, Reason = "test" });

        private Button OverlayButton(string name) =>
            GameObject.Find("ContreHandoffOverlay").transform.Find(name).GetComponent<Button>();

        // As if the screen had been there for longer than a double tap
        private void WaitForTheDoubleTap() => SetField(_presenter, "_nextPressAllowedAt", 0f);

        [UnityTest]
        public IEnumerator Overlay_HiddenAtStart()
        {
            yield return Build();
            Assert.IsFalse(_presenter.IsOverlayVisible);
        }

        [UnityTest]
        public IEnumerator Open_ShowsOpaqueReactScreen_AndLegacyBannerStaysHidden()
        {
            yield return Build();
            Open();
            Assert.IsTrue(_presenter.IsOverlayVisible);
            Assert.IsTrue(_presenter.IsReactScreen);
            Assert.IsFalse(_banner.activeSelf);
            var bg = GameObject.Find("ContreHandoffOverlay").GetComponent<Image>();
            Assert.AreEqual(1f, bg.color.a, "must fully hide the active player's hand");
        }

        [UnityTest]
        public IEnumerator PassClick_ClosesWindow()
        {
            yield return Build();
            Open();
            WaitForTheDoubleTap();
            OverlayButton("Secondary").onClick.Invoke();
            _window.Received(1).Close();
        }

        [UnityTest]
        public IEnumerator DoubleTap_TheSecondTapIsNotTakenByTheScreenThatHasJustAppeared()
        {
            yield return Build();
            Open();
            OverlayButton("Secondary").onClick.Invoke();
            _window.DidNotReceive().Close();

            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2 });
            OverlayButton("Primary").onClick.Invoke();
            Assert.IsTrue(_presenter.IsOverlayVisible, "\"Continuer\"");
        }

        [UnityTest]
        public IEnumerator ReactScreen_SaysWhatIsAnswered_AfterItsUsualText()
        {
            yield return Build();
            foreach (var (kind, reason) in new[]
                     {
                         (ContreTrigger.AttackDeclared, "CONTRE_REASON_ATTACK_DECLARED"),
                         (ContreTrigger.CardPlayed, "CONTRE_REASON_CARD_PLAYED"),
                         (ContreTrigger.CardDied, "CONTRE_REASON_CARD_DIED"),
                         (ContreTrigger.PlayerDamaged, "CONTRE_REASON_PLAYER_DAMAGED"),
                         (ContreTrigger.AttackResolved, "CONTRE_REASON_ATTACK_RESOLVED"),
                         (ContreTrigger.ContrePlayed, "CONTRE_REASON_CONTRE_PLAYED"),
                         (ContreTrigger.EndOfTurn, "CONTRE_REASON_END_OF_TURN"),
                         (ContreTrigger.SpecialSummon, "CONTRE_REASON_SPECIAL_SUMMON")
                     })
            {
                _window.CurrentTrigger.Returns(new ContreTriggerInfo { Kind = kind });
                Open();
                var text = GameObject.Find("ContreHandoffOverlay").transform.Find("Message").GetComponent<TMPro.TextMeshProUGUI>().text;
                Assert.AreEqual("CONTRE_HANDOFF_REACT\n" + reason, text);
                Close(CardOwner.Player2);
                Press("Primary"); // the phone is back with the active player
            }
        }

        [UnityTest]
        public IEnumerator ReactScreen_TheLastLifePoints_SaysThatPassingEndsTheDuel()
        {
            yield return Build();
            _window.CurrentTrigger.Returns(new ContreTriggerInfo { Kind = ContreTrigger.PlayerDamaged, IsLethal = true });

            Open();

            var text = GameObject.Find("ContreHandoffOverlay").transform.Find("Message").GetComponent<TMPro.TextMeshProUGUI>().text;
            Assert.AreEqual("CONTRE_HANDOFF_REACT\nCONTRE_REASON_LAST_LIFE", text);
        }

        [UnityTest]
        public IEnumerator GameOverOnTheCloseOfTheWindow_NoReturnScreenAfterIt()
        {
            yield return Build();
            Open();
            _bus.Publish(new PhaseChangedEvent { OldPhase = Phase.Attack, NewPhase = Phase.GameOver });

            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2 });

            Assert.IsFalse(_presenter.IsOverlayVisible);
        }

        [UnityTest]
        public IEnumerator GameOver_LeavesNoReactionScreenOverTheResult([Values] bool windowOpen)
        {
            yield return Build();
            Open();
            if (!windowOpen) _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2 });
            var ended = 0;
            _bus.Subscribe<ContreHandoffEndedEvent>(_ => ended++);

            _bus.Publish(new PhaseChangedEvent { OldPhase = Phase.Attack, NewPhase = Phase.GameOver });

            Assert.IsFalse(_presenter.IsOverlayVisible);
            Assert.AreEqual(1, ended, "the turn flow is given back");
        }

        [UnityTest]
        public IEnumerator Close_ShowsReturnScreen_ThenContinueHidesOverlay()
        {
            yield return Build();
            Open(CardOwner.Player2);
            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2 });
            Assert.IsTrue(_presenter.IsOverlayVisible);
            Assert.IsFalse(_presenter.IsReactScreen, "return screen before resuming");

            WaitForTheDoubleTap();
            OverlayButton("Primary").onClick.Invoke();
            Assert.IsFalse(_presenter.IsOverlayVisible);
        }

        [UnityTest]
        public IEnumerator ChainOpen_ReshowsReactScreen()
        {
            yield return Build();
            Open(CardOwner.Player2);
            Open(CardOwner.Player1);
            Assert.IsTrue(_presenter.IsReactScreen);
        }

        private static string Message() =>
            GameObject.Find("ContreHandoffOverlay").transform.Find("Message").GetComponent<TMPro.TextMeshProUGUI>().text;

        private void Close(CardOwner waiting, bool isAnotherNext = false) =>
            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = waiting, IsAnotherNext = isAnotherNext });

        private void Press(string button)
        {
            WaitForTheDoubleTap();
            OverlayButton(button).onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator OwnTurn_ThePhoneComesBackFirst_ThenTheReactScreenWithoutPassingIt()
        {
            yield return Build(windowAlreadyOpen: true);
            Open(CardOwner.Player2);
            Close(CardOwner.Player2, isAnotherNext: true);
            _window.WaitingPlayer.Returns(CardOwner.Player1);
            Open(CardOwner.Player1);
            Assert.IsFalse(_presenter.IsReactScreen, "the other player still has the phone");
            Assert.AreEqual("CONTRE_HANDOFF_RETURN", Message());

            Press("Primary");
            Assert.IsTrue(_presenter.IsReactScreen);
            Assert.AreEqual("CONTRE_TUTORIAL_REACT", Message());

            _window.IsOpen.Returns(false);
            Close(CardOwner.Player1);
            Assert.AreEqual("CONTRE_HANDOFF_YOUR_TURN", Message(), "nobody to give the phone to");
            Press("Primary");
            Assert.IsFalse(_presenter.IsOverlayVisible);
        }

        [UnityTest]
        public IEnumerator TheEndOfOnesOwnTurn_ThePlayerWhoHasThePhone_IsAskedAtOnce([Values(CardOwner.Player1, CardOwner.Player2)] CardOwner player)
        {
            yield return Build(turnOf: player);
            _window.CurrentTrigger.Returns(new ContreTriggerInfo { Kind = ContreTrigger.EndOfTurn });

            Open(player);

            Assert.IsTrue(_presenter.IsOverlayVisible && _presenter.IsReactScreen);
            Assert.AreEqual("CONTRE_TUTORIAL_REACT\nCONTRE_REASON_OWN_END_OF_TURN", Message());
            Close(player);
            Assert.AreEqual("CONTRE_HANDOFF_YOUR_TURN", Message());
        }

        [UnityTest]
        public IEnumerator TheEndOfTheTurn_TheOtherPlayerFirst_ThenThePhoneComesBackForTheSecondWindow()
        {
            yield return Build(windowAlreadyOpen: true);
            _window.CurrentTrigger.Returns(new ContreTriggerInfo { Kind = ContreTrigger.EndOfTurn });
            Open(CardOwner.Player2);
            Assert.AreEqual("CONTRE_HANDOFF_REACT\nCONTRE_REASON_END_OF_TURN", Message());
            Close(CardOwner.Player2);
            _window.WaitingPlayer.Returns(CardOwner.Player1);

            Open(CardOwner.Player1);

            Assert.AreEqual("CONTRE_HANDOFF_RETURN", Message(), "the other player still has the phone");
            Press("Primary");
            Assert.AreEqual("CONTRE_TUTORIAL_REACT\nCONTRE_REASON_OWN_END_OF_TURN", Message());
        }

        [UnityTest]
        public IEnumerator OwnTurn_TwoWindowsInARow_TheSecondComesAtOnce_AndTheOtherPlayerIsGivenThePhone()
        {
            yield return Build();
            Open(CardOwner.Player2);
            Open(CardOwner.Player1); // a chain: the phone goes to the active player
            Assert.AreEqual("CONTRE_HANDOFF_REACT", Message());
            Close(CardOwner.Player2, isAnotherNext: true);
            Open(CardOwner.Player1);
            Assert.IsTrue(_presenter.IsReactScreen);
            Assert.AreEqual("CONTRE_TUTORIAL_REACT", Message());

            Close(CardOwner.Player1, isAnotherNext: true);
            Open(CardOwner.Player2);
            Assert.AreEqual("CONTRE_HANDOFF_REACT", Message());
            Close(CardOwner.Player2);
            Assert.AreEqual("CONTRE_HANDOFF_RETURN", Message());
        }

        [UnityTest]
        public IEnumerator WindowsInARow_ThePlayerWhoHasThePhone_IsNotToldToTakeItAgain()
        {
            yield return Build();
            Open(CardOwner.Player2);
            Assert.AreEqual("CONTRE_HANDOFF_REACT", Message());

            Close(CardOwner.Player2, isAnotherNext: true); // "Passer"
            Open(CardOwner.Player2);
            Assert.AreEqual("CONTRE_TUTORIAL_REACT", Message());

            Close(CardOwner.Player2);
            Assert.AreEqual("CONTRE_HANDOFF_RETURN", Message());
            Open(CardOwner.Player2); // the attack goes on before "Continuer", and hits
            Assert.AreEqual("CONTRE_TUTORIAL_REACT", Message());

            Close(CardOwner.Player2);
            Press("Primary");
            Open(CardOwner.Player2);
            Assert.AreEqual("CONTRE_HANDOFF_REACT", Message(), "the active player had it back");
        }

        [UnityTest]
        public IEnumerator TheTurnPassesToThePlayerWhoHasThePhone_NothingToGiveBack()
        {
            yield return Build();
            Open(CardOwner.Player2);
            Close(CardOwner.Player2);

            _bus.Publish(new PlayerTurnChangedEvent { NewPlayer = CardOwner.Player2 });

            Assert.AreEqual("CONTRE_HANDOFF_YOUR_TURN", Message());
        }

        [UnityTest]
        public IEnumerator ASpecialSummon_TheInvocationIsNamed()
        {
            yield return Build();
            var loc = Substitute.For<ILocalizationService>();
            loc.GetLocalizedValue(Arg.Any<string>()).Returns(call => call.Arg<string>() == "CONTRE_REASON_SPECIAL_SUMMON" ? "{0} arrives" : "");
            _presenter.Construct(loc, _window, _bus, _state);
            var summoned = Substitute.For<IInGameCard>();
            summoned.Title.Returns("Karim");
            _window.CurrentTrigger.Returns(new ContreTriggerInfo { Kind = ContreTrigger.SpecialSummon, Target = summoned });

            Open();

            Assert.AreEqual("\nKarim arrives", Message());
        }

        [UnityTest]
        public IEnumerator TheChoiceOfAProtector_CannotBePassed()
        {
            yield return Build();
            Open(CardOwner.Player2);
            Assert.IsTrue(OverlayButton("Secondary").gameObject.activeSelf);
            _window.CurrentTrigger.Returns(new ContreTriggerInfo { Kind = ContreTrigger.ProtectorChoice });

            Open(CardOwner.Player1);

            Assert.AreEqual("CONTRE_HANDOFF_REACT\nCONTRE_REASON_PROTECTOR_CHOICE", Message());
            Assert.IsFalse(OverlayButton("Secondary").gameObject.activeSelf, "\"Passer\"");
        }

        [UnityTest]
        public IEnumerator AfterDestroy_EventsNoLongerThrow()
        {
            yield return Build();
            Object.DestroyImmediate(_root);
            _root = null;
            Assert.DoesNotThrow(() => Open());
        }
    }
}
