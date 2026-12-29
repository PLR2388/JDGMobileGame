using NSubstitute;
using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Tests.Abilities.Contre
{
    /// <summary>
    /// Chain: P1 attacks, P2 reacts with a Contre, P1 may answer with Claquement de doigts /
    /// Steelbook vide which cancels P2's Contre before it resolves.
    /// </summary>
    [TestFixture]
    public class ContreChainTests
    {
        private const CardOwner P1 = CardOwner.Player1;
        private const CardOwner P2 = CardOwner.Player2;

        private FakeEventBus _bus;
        private FakePlayerCards _p1, _p2;
        private FakeContreCardZones _zones;
        private ContreReactionWindowService _window;
        private ContrePendingAction _pending;
        private ContreCardResolutionService _service;
        private int _closed;
        private readonly System.Collections.Generic.List<ContreCardResolvedEvent> _resolved = new System.Collections.Generic.List<ContreCardResolvedEvent>();

        [SetUp]
        public void SetUp()
        {
            _closed = 0;
            _resolved.Clear();
            _bus = new FakeEventBus();
            _p1 = new FakePlayerCards(P1);
            _p2 = new FakePlayerCards(P2);
            _zones = new FakeContreCardZones();
            _zones.Set(P1, _p1);
            _zones.Set(P2, _p2);

            var eligibility = Substitute.For<IContreEligibility>();
            eligibility.IsEligible(Arg.Any<IInGameCard>(), Arg.Any<CardOwner>(), Arg.Any<ContreTriggerInfo>()).Returns(true);
            _window = new ContreReactionWindowService(_bus, _zones, eligibility: eligibility);
            _pending = new ContrePendingAction();

            var registry = new ContreAbilityRegistry();
            ContreAbilityRegistrar.RegisterAll(registry);
            _service = new ContreCardResolutionService(
                _bus, _zones, Substitute.For<IPlayerService>(), registry, new ContreAbilityResolver(),
                new FakeReactionSnapshot(), _pending, _window);

            _bus.Subscribe<ContreReactionWindowClosedEvent>(_ => _closed++);
            _bus.Subscribe<ContreCardResolvedEvent>(e => _resolved.Add(e));
        }

        [TearDown]
        public void TearDown()
        {
            _service.Dispose();
            _window.Dispose();
        }

        private static IInGameCard Contre(string title)
        {
            var c = Substitute.For<IInGameCard>();
            c.Title.Returns(title);
            c.Type.Returns(CardType.Contre);
            return c;
        }

        private IInGameCard OpenAttackWindowAndPlaySegpa(IInGameCard counter)
        {
            var segpa = Contre("Classe de Segpa");
            _p2.Hand.Add(segpa);
            if (counter != null) _p1.Hand.Add(counter);
            Assert.IsTrue(_window.Offer(new ContreTriggerInfo { Kind = ContreTrigger.AttackDeclared, Actor = P1, IsDirect = true }));
            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = segpa, Owner = P2 });
            return segpa;
        }

        [Test]
        public void NoCounterCard_ContreResolvesImmediately_AndWindowCloses()
        {
            var segpa = OpenAttackWindowAndPlaySegpa(null);

            Assert.IsTrue(_pending.Cancelled);
            Assert.Contains(segpa, _p2.Graveyard);
            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _closed);
        }

        [Test]
        public void CounterCardHeld_ContreIsHeld_AndWindowSwitchesToCounterPlayer()
        {
            var segpa = OpenAttackWindowAndPlaySegpa(Contre("Claquement de doigts"));

            Assert.IsFalse(_pending.Cancelled, "Contre must not resolve yet");
            Assert.Contains(segpa, _p2.Hand);
            Assert.IsTrue(_window.IsOpen);
            Assert.AreEqual(P1, _window.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.ContrePlayed, _window.CurrentTrigger.Kind);
            Assert.AreEqual(0, _closed, "attack gate must not proceed yet");
        }

        [Test]
        public void Claquement_CancelsContre_ToGraveyard_WithoutEffect()
        {
            var claquement = Contre("Claquement de doigts");
            var segpa = OpenAttackWindowAndPlaySegpa(claquement);

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = claquement, Owner = P1 });

            Assert.IsFalse(_pending.Cancelled, "cancelled Contre has no effect");
            Assert.Contains(segpa, _p2.Graveyard);
            Assert.Contains(claquement, _p1.Graveyard);
            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _closed);
        }

        [Test]
        public void Steelbook_CancelsContre_BackToDeck()
        {
            var steelbook = Contre("Steelbook vide");
            var segpa = OpenAttackWindowAndPlaySegpa(steelbook);

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = steelbook, Owner = P1 });

            Assert.IsFalse(_pending.Cancelled);
            Assert.Contains(segpa, _p2.Deck);
            Assert.IsFalse(_p2.Hand.Contains(segpa));
            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _closed);
        }

        [Test]
        public void CounterPlayerPasses_ContreResolvesNormally()
        {
            var segpa = OpenAttackWindowAndPlaySegpa(Contre("Claquement de doigts"));

            _window.Close(); // P1 passes

            Assert.IsTrue(_pending.Cancelled);
            Assert.Contains(segpa, _p2.Graveyard);
            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _closed, "single close for the whole chain");
        }

        [Test]
        public void Cancelled_PublishesResolvedNotExecuted_ForTheCancelledCard()
        {
            var claquement = Contre("Claquement de doigts");
            var segpa = OpenAttackWindowAndPlaySegpa(claquement);

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = claquement, Owner = P1 });

            var cancelled = _resolved.Find(e => e.Owner == P2);
            Assert.AreSame(segpa, cancelled.ContreCard);
            Assert.IsFalse(cancelled.Executed);
        }
    }
}
