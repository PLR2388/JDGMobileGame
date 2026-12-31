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
        public void CardPlayed_NotOffered_TheGateDeclaresItBeforeItIsPutDown()
        {
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player1, CardType = CardType.Effect });
            _window.DidNotReceive().Offer(Arg.Any<ContreTriggerInfo>());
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
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player2, Damage = 5f, HealthDamage = 3f });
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

        // Who is offered a reaction: the player who is not playing, in the Choose and Attack phases, while the game goes on;
        // either player for what the one who is asked does with a Contre card

        private void Turn(CardOwner player, Phase phase)
        {
            _bus.Publish(new TurnStartEvent { CurrentPlayer = player, TurnNumber = 1 });
            _bus.Publish(new PhaseChangedEvent { NewPhase = phase });
        }

        [TestCase(Phase.Choose, 1)]
        [TestCase(Phase.Attack, 1)]
        [TestCase(Phase.Draw, 0)]
        [TestCase(Phase.End, 0)]
        public void Loss_OfTheWaitingPlayer_OfferedOnlyInChooseAndAttack(Phase phase, int offers)
        {
            Turn(CardOwner.Player1, phase);
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player2, Damage = 3f, HealthDamage = 3f });
            _window.Received(offers).Offer(Arg.Any<ContreTriggerInfo>());
        }

        [Test]
        public void Loss_OfThePlayerWhoPlays_NotOffered()
        {
            Turn(CardOwner.Player1, Phase.Choose);
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player1, Damage = 3f, HealthDamage = 3f });
            _bus.Publish(new CardDiedEvent { Owner = CardOwner.Player1 });
            _window.DidNotReceive().Offer(Arg.Any<ContreTriggerInfo>());
        }

        [Test]
        public void Loss_OfThePlayerWhoPlays_OfferedWhenItIsDoneByThePlayerAsked()
        {
            Turn(CardOwner.Player1, Phase.Attack);
            _window.WaitingPlayer.Returns(CardOwner.Player2);

            _bus.Publish(new CardDiedEvent { Owner = CardOwner.Player1 });

            Assert.AreEqual(ContreTrigger.CardDied, _last.Kind);
            Assert.AreEqual(CardOwner.Player2, _last.Actor);
        }

        [Test]
        public void LossOfTheLastLifePoints_OfferedAsLethal()
        {
            Turn(CardOwner.Player1, Phase.Attack);
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player2, Damage = 5f, HealthDamage = 2f, IsDefeated = true });
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _last.Kind);
            Assert.IsTrue(_last.IsLethal);
            Assert.AreEqual(2f, _last.Damage);
        }

        [Test]
        public void SpecialSummon_OfThePlayerWhoPlays_Offered()
        {
            Turn(CardOwner.Player1, Phase.Choose);
            var summoned = new object();
            _bus.Publish(new InvocationSpecialSummonedEvent { Owner = CardOwner.Player1, Invocation = summoned });
            Assert.AreEqual(ContreTrigger.SpecialSummon, _last.Kind);
            Assert.AreEqual(CardOwner.Player1, _last.Actor);
            Assert.AreSame(summoned, _last.Target);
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
