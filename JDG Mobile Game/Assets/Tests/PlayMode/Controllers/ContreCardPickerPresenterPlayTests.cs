using System.Collections.Generic;
using System.Reflection;
using Cards.ContreCards;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Events;
using NSubstitute;
using NUnit.Framework;
using UnityEngine;
using VContainer;

namespace JDG.PlayMode.Tests
{
    /// <summary>C7: picker lists only the waiting player's Contre cards and publishes the play request.</summary>
    [TestFixture]
    public class ContreCardPickerPresenterPlayTests
    {
        private GameObject _root;
        private GameObject _panel;
        private EventBus _bus;
        private IContreReactionWindowService _window;
        private IContreCardZones _zones;
        private IPlayerCardCollectionMutable _cards;
        private ContreCardPickerPresenter _presenter;

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(f, "missing field " + name);
            f.SetValue(target, value);
        }

        private static IInGameCard Card(CardType type)
        {
            var c = Substitute.For<IInGameCard>();
            c.Type.Returns(type);
            return c;
        }

        private void Build(bool open, CardOwner? waiting, params IInGameCard[] hand)
        {
            _bus = new EventBus();
            _window = Substitute.For<IContreReactionWindowService>();
            _window.IsOpen.Returns(open);
            _window.WaitingPlayer.Returns(waiting);
            _cards = Substitute.For<IPlayerCardCollectionMutable>();
            _cards.HandCards.Returns(new List<IInGameCard>(hand));
            _window.EligibleCards.Returns(new List<IInGameCard>(hand));
            _zones = Substitute.For<IContreCardZones>();
            _zones.GetCards(Arg.Any<CardOwner>()).Returns(_cards);

            _root = new GameObject("PickerRoot");
            _panel = new GameObject("Panel");
            _panel.transform.SetParent(_root.transform, false);
            _panel.SetActive(false);
            _presenter = _root.AddComponent<ContreCardPickerPresenter>();
            SetField(_presenter, "panelRoot", _panel);
            _presenter.Construct(Substitute.For<ILocalizationService>(), _window, _zones, _bus, Substitute.For<IObjectResolver>());
        }

        private void Choose(IInGameCard card) =>
            typeof(ContreCardPickerPresenter)
                .GetMethod("OnCardChosen", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_presenter, new object[] { card });

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            _bus?.ClearAllSubscriptions();
        }

        [Test]
        public void Show_WithContreCardInHand_ShowsPanel_AndDoesNotCloseWindow()
        {
            Build(true, CardOwner.Player2, Card(CardType.Contre), Card(CardType.Invocation));
            _presenter.Show();
            Assert.IsTrue(_panel.activeSelf);
            _window.DidNotReceive().Close();
        }

        [Test]
        public void Show_WithNoContreCardInHand_ClosesWindow_AndKeepsPanelHidden()
        {
            Build(true, CardOwner.Player2, Card(CardType.Invocation));
            _presenter.Show();
            Assert.IsFalse(_panel.activeSelf);
            _window.Received(1).Close();
        }

        [Test]
        public void Show_WhenWindowClosed_DoesNothing()
        {
            Build(false, null, Card(CardType.Contre));
            _presenter.Show();
            Assert.IsFalse(_panel.activeSelf);
            _window.DidNotReceive().Close();
        }

        [Test]
        public void Show_ListsOnlyEligibleCards_NotWholeHand()
        {
            var eligible = Card(CardType.Contre);
            var held = Card(CardType.Contre);
            Build(true, CardOwner.Player1, eligible, held);
            _window.EligibleCards.Returns(new List<IInGameCard> { eligible });
            _presenter.Show();
            Assert.IsTrue(_panel.activeSelf);
            _zones.DidNotReceive().GetCards(Arg.Any<CardOwner>());
        }

        [Test]
        public void Cancel_RaisesCancelled_AndHidesPanel()
        {
            Build(true, CardOwner.Player2, Card(CardType.Contre));
            var raised = 0;
            _presenter.Cancelled += () => raised++;
            _presenter.Show();
            void Back() => typeof(ContreCardPickerPresenter)
                .GetMethod("OnCancelClicked", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_presenter, null);
            Back();
            Assert.AreEqual(0, raised, "the second tap of a double tap");
            SetField(_presenter, "_nextPressAllowedAt", 0f); // as if the panel had been there for longer
            Back();
            Assert.AreEqual(1, raised);
            Assert.IsFalse(_panel.activeSelf);
        }

        [Test]
        public void ChoosingCard_PublishesPlayRequest_ForWaitingPlayer_AndHidesPanel()
        {
            var contre = Card(CardType.Contre);
            Build(true, CardOwner.Player2, contre);
            _presenter.Show();
            ContreCardPlayRequestedEvent? got = null;
            _bus.Subscribe<ContreCardPlayRequestedEvent>(e => got = e);

            Choose(contre);

            Assert.IsTrue(got.HasValue);
            Assert.AreSame(contre, got.Value.ContreCard);
            Assert.AreEqual(CardOwner.Player2, got.Value.Owner);
            Assert.IsFalse(_panel.activeSelf);
        }

        [TestCase(1, true)] // the effect takes the only target by itself
        [TestCase(2, false)]
        public void AContreThatAsksASecondQuestion_IsPlayedOnceItIsAnswered(int targets, bool isPlayedAtOnce)
        {
            var kenavo = Card(CardType.Contre);
            var striker = Card(CardType.Invocation);
            Build(true, CardOwner.Player2, kenavo);
            var eligibility = Substitute.For<IContreEligibility>();
            eligibility.ChoicesFor(kenavo, CardOwner.Player2, Arg.Any<ContreTriggerInfo>()).Returns(new List<IInGameCard> { striker });
            eligibility.ChoiceCountFor(kenavo, CardOwner.Player2, Arg.Any<ContreTriggerInfo>()).Returns(1);
            var next = new List<IInGameCard>();
            for (var i = 0; i < targets; i++) next.Add(Card(CardType.Invocation));
            eligibility.NextChoicesFor(kenavo, CardOwner.Player2, Arg.Any<ContreTriggerInfo>(), Arg.Any<IReadOnlyList<IInGameCard>>()).Returns(next);
            _presenter.Construct(Substitute.For<ILocalizationService>(), _window, _zones, _bus, Substitute.For<IObjectResolver>(), eligibility);
            _presenter.Show();
            ContreCardPlayRequestedEvent? got = null;
            _bus.Subscribe<ContreCardPlayRequestedEvent>(e => got = e);

            Choose(kenavo);

            Assert.AreEqual(isPlayedAtOnce, got.HasValue);
            Assert.AreEqual(!isPlayedAtOnce, _panel.activeSelf, "the second question is on the panel");
            if (isPlayedAtOnce) CollectionAssert.AreEqual(new[] { striker }, got.Value.ChosenCards);
        }

        [Test]
        public void TheChoiceOfAProtector_ListsTheInvocations_AndIsNotAContrePlayed()
        {
            var protector = Card(CardType.Invocation);
            Build(true, CardOwner.Player1, protector, Card(CardType.Invocation));
            var trigger = new ContreTriggerInfo { Kind = ContreTrigger.ProtectorChoice, Target = Card(CardType.Invocation) };
            _window.CurrentTrigger.Returns(trigger);
            var played = 0;
            _bus.Subscribe<ContreCardPlayRequestedEvent>(_ => played++);

            _presenter.Show();
            Assert.IsTrue(_panel.activeSelf);
            _window.DidNotReceive().Close();
            typeof(ContreCardPickerPresenter).GetMethod("OnProtectorChosen", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_presenter, new object[] { protector });

            _window.Received(1).Choose(protector);
            Assert.AreEqual(0, played);
            Assert.IsFalse(_panel.activeSelf);
        }

        [Test]
        public void ChoosingNullCard_PublishesNothing()
        {
            Build(true, CardOwner.Player2, Card(CardType.Contre));
            var count = 0;
            _bus.Subscribe<ContreCardPlayRequestedEvent>(e => count++);
            Choose(null);
            Assert.AreEqual(0, count);
        }

        [Test]
        public void ChoosingCard_WithNoWaitingPlayer_PublishesNothing()
        {
            Build(false, null, Card(CardType.Contre));
            var count = 0;
            _bus.Subscribe<ContreCardPlayRequestedEvent>(e => count++);
            Choose(Card(CardType.Contre));
            Assert.AreEqual(0, count);
        }

        [Test]
        public void LargeCard_LeavesWhenTheFingerSlidesBeforeItIsLifted()
        {
            _root = new GameObject("card", typeof(RectTransform));
            var card = _root.AddComponent<ContreCardPickerCardInteraction>();
            var closed = 0;
            var played = 0;
            card.Configure(() => played++, () => { }, () => closed++);
            // the long press has just shown the large card
            typeof(ContreCardPickerCardInteraction).GetField("_longPressTriggered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(card, true);

            card.OnBeginDrag(null);
            card.OnPointerUp(null);

            Assert.AreEqual(1, closed);
            Assert.AreEqual(0, played);
        }

        [Test]
        public void Hide_HidesPanel()
        {
            Build(true, CardOwner.Player2, Card(CardType.Contre));
            _presenter.Show();
            _presenter.Hide();
            Assert.IsFalse(_panel.activeSelf);
        }
    }
}
