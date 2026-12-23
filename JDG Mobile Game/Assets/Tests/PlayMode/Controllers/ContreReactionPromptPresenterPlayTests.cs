using System.Collections;
using System.Reflection;
using Cards.ContreCards;
using JDG.Application.Abilities.Contre;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Events;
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

        private IEnumerator Build(bool windowAlreadyOpen = false)
        {
            _bus = new EventBus();
            _window = Substitute.For<IContreReactionWindowService>();
            _window.IsOpen.Returns(windowAlreadyOpen);
            var loc = Substitute.For<ILocalizationService>();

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
            presenter.Construct(loc, _window, _bus);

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

        private void Open(CardOwner waiting = CardOwner.Player2) =>
            _bus.Publish(new ContreReactionWindowOpenedEvent { WaitingPlayer = waiting, Reason = "test" });

        private Button OverlayButton(string name) =>
            GameObject.Find("ContreHandoffOverlay").transform.Find(name).GetComponent<Button>();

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
            OverlayButton("Secondary").onClick.Invoke();
            _window.Received(1).Close();
        }

        [UnityTest]
        public IEnumerator Close_ShowsReturnScreen_ThenContinueHidesOverlay()
        {
            yield return Build();
            Open(CardOwner.Player2);
            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2 });
            Assert.IsTrue(_presenter.IsOverlayVisible);
            Assert.IsFalse(_presenter.IsReactScreen, "return screen before resuming");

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
