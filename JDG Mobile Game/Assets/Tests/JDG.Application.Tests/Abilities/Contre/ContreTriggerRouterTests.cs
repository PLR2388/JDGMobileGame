using NSubstitute;
using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Tests.Abilities.Contre
{
    [TestFixture]
    public class ContreTriggerRouterTests
    {
        private FakeEventBus _bus;
        private IContreReactionWindowService _window;
        private ContreTriggerRouter _router;
        private ContreTriggerInfo _last;

        [SetUp]
        public void SetUp()
        {
            _bus = new FakeEventBus();
            _window = Substitute.For<IContreReactionWindowService>();
            _window.Offer(Arg.Do<ContreTriggerInfo>(t => _last = t));
            _router = new ContreTriggerRouter(_bus, _window);
        }

        [TearDown]
        public void TearDown() => _router.Dispose();

        [Test]
        public void CardPlayed_OffersCardPlayed_ActorIsPlayer()
        {
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player1, CardType = CardType.Effect });
            Assert.AreEqual(ContreTrigger.CardPlayed, _last.Kind);
            Assert.AreEqual(CardOwner.Player1, _last.Actor);
        }

        [Test]
        public void ContreCardPlayed_NotOffered()
        {
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player1, CardType = CardType.Contre });
            _window.DidNotReceive().Offer(Arg.Any<ContreTriggerInfo>());
        }

        [Test]
        public void PlayerDamaged_ActorIsOpponentOfVictim()
        {
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player2, Damage = 3f });
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _last.Kind);
            Assert.AreEqual(CardOwner.Player1, _last.Actor);
            Assert.AreEqual(3f, _last.Damage);
        }

        [Test]
        public void AttackExecuted_DefenderDestroyed_OffersAttackResolved()
        {
            _bus.Publish(new AttackExecutedEvent { DefenderDestroyed = true, AttackerOwner = CardOwner.Player1 });
            Assert.AreEqual(ContreTrigger.AttackResolved, _last.Kind);
            Assert.AreEqual(CardOwner.Player1, _last.Actor);
        }

        [Test]
        public void AttackExecuted_DefenderSurvives_NotOffered()
        {
            _bus.Publish(new AttackExecutedEvent { DefenderDestroyed = false });
            _window.DidNotReceive().Offer(Arg.Any<ContreTriggerInfo>());
        }

        [Test]
        public void CardDied_ActorIsOpponentOfOwner()
        {
            _bus.Publish(new CardDiedEvent { Owner = CardOwner.Player2 });
            Assert.AreEqual(ContreTrigger.CardDied, _last.Kind);
            Assert.AreEqual(CardOwner.Player1, _last.Actor);
        }

        [Test]
        public void Dispose_StopsRouting()
        {
            _router.Dispose();
            _bus.Publish(new CardDiedEvent { Owner = CardOwner.Player2 });
            _window.DidNotReceive().Offer(Arg.Any<ContreTriggerInfo>());
        }
    }
}
