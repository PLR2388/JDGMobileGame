using System.Collections.Generic;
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
    /// Verifies the full seam: publishing ContreCardPlayRequestedEvent (as ContreCardHandler does)
    /// resolves the effect, mutates state, discards the card, and reports the outcome.
    /// </summary>
    [TestFixture]
    public class ContreCardResolutionServiceTests
    {
        private const CardOwner Me = CardOwner.Player1;
        private const CardOwner Foe = CardOwner.Player2;

        private FakeEventBus _bus;
        private FakePlayerCards _mine;
        private FakePlayerCards _foe;
        private FakeContreCardZones _zones;
        private FakeReactionSnapshot _reaction;
        private IPlayerService _playerService;
        private ContreAbilityRegistry _registry;
        private ContreCardResolutionService _service;
        private readonly List<ContreCardResolvedEvent> _resolved = new List<ContreCardResolvedEvent>();

        [SetUp]
        public void SetUp()
        {
            _bus = new FakeEventBus();
            _mine = new FakePlayerCards(Me);
            _foe = new FakePlayerCards(Foe);
            _zones = new FakeContreCardZones();
            _zones.Set(Me, _mine);
            _zones.Set(Foe, _foe);
            _reaction = new FakeReactionSnapshot();
            _playerService = Substitute.For<IPlayerService>();

            _registry = new ContreAbilityRegistry();
            ContreAbilityRegistrar.RegisterAll(_registry);

            _service = new ContreCardResolutionService(
                _bus, _zones, _playerService, _registry, new ContreAbilityResolver(), _reaction);

            _resolved.Clear();
            _bus.Subscribe<ContreCardResolvedEvent>(e => _resolved.Add(e));
        }

        [TearDown]
        public void TearDown() => _service.Dispose();

        private IInGameCard ContreCard(string title)
        {
            var card = Substitute.For<IInGameCard>();
            card.Title.Returns(title);
            card.Type.Returns(CardType.Contre);
            return card;
        }

        [Test]
        public void PlayingContre_ResolvesEffect_AndDiscardsCard()
        {
            var card = ContreCard("Crotte de nez");
            _mine.Hand.Add(card);
            _reaction.Summoned[Foe] = 3; // opponent summoned 3 invocations this turn

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = card, Owner = Me });

            // Effect ran: 3 x 3 = 9 damage to the opponent.
            _playerService.Received(1).ChangeHealth(Foe, -9);

            // Card discarded to owner graveyard.
            Assert.IsFalse(_mine.Hand.Contains(card), "Contre card should leave the hand");
            Assert.IsTrue(_mine.Graveyard.Contains(card), "Contre card should be in the graveyard");

            // Outcome reported.
            Assert.AreEqual(1, _resolved.Count);
            Assert.AreEqual(ContreAbilityName.CrotteDeNez, _resolved[0].Ability);
            Assert.IsTrue(_resolved[0].Executed);
            Assert.AreSame(card, _resolved[0].ContreCard);
        }

        [Test]
        public void PlayingContre_WithNoValidTarget_ReturnsToHand_AndReportsNotExecuted()
        {
            var card = ContreCard("Crotte de nez");
            _mine.Hand.Add(card);
            // No summons recorded -> CanActivate is false.

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = card, Owner = Me });

            _playerService.DidNotReceiveWithAnyArgs().ChangeHealth(default, default);
            Assert.IsTrue(_mine.Hand.Contains(card), "No valid target: card stays in hand");
            Assert.IsFalse(_mine.Graveyard.Contains(card));
            Assert.AreEqual(1, _resolved.Count);
            Assert.AreEqual(ContreAbilityName.CrotteDeNez, _resolved[0].Ability);
            Assert.IsFalse(_resolved[0].Executed);
        }

        [Test]
        public void PlayingContre_ThatIsInTheYellowBin_DoesNothing()
        {
            var card = ContreCard("Crotte de nez");
            _mine.Graveyard.Add(card);
            _reaction.Summoned[Foe] = 3;

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = card, Owner = Me });

            _playerService.DidNotReceiveWithAnyArgs().ChangeHealth(default, default);
            CollectionAssert.AreEqual(new[] { card }, _mine.Graveyard);
        }

        [Test]
        public void PlayingUnmappedContre_DiscardsAndReportsNone()
        {
            var card = ContreCard("Totally Unknown Card");
            _mine.Hand.Add(card);

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = card, Owner = Me });

            Assert.IsTrue(_mine.Graveyard.Contains(card));
            Assert.AreEqual(1, _resolved.Count);
            Assert.AreEqual(ContreAbilityName.None, _resolved[0].Ability);
            Assert.IsFalse(_resolved[0].Executed);
        }

        [Test]
        public void PlayingContre_AsPlayer2_UsesCorrectOwnerAndOpponent()
        {
            var card = ContreCard("Crotte de nez");
            _foe.Hand.Add(card); // player 2 owns and plays it
            _reaction.Summoned[Me] = 2; // player 1 (their opponent) summoned 2

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = card, Owner = Foe });

            _playerService.Received(1).ChangeHealth(Me, -6); // damage lands on player 1
            Assert.IsTrue(_foe.Graveyard.Contains(card));
        }

        [Test]
        public void Dispose_StopsHandlingEvents()
        {
            _service.Dispose();
            var card = ContreCard("Crotte de nez");
            _mine.Hand.Add(card);
            _reaction.Summoned[Foe] = 1;

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = card, Owner = Me });

            Assert.AreEqual(0, _resolved.Count);
            Assert.IsTrue(_mine.Hand.Contains(card)); // untouched
        }
    }
}
