using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Tests.Abilities.Contre
{
    [TestFixture]
    public class ContreReactionTrackerTests
    {
        private FakeEventBus _bus;
        private ContreReactionTracker _tracker;

        [SetUp]
        public void SetUp()
        {
            _bus = new FakeEventBus();
            _tracker = new ContreReactionTracker(_bus);
        }

        [TearDown]
        public void TearDown() => _tracker.Dispose();

        [Test]
        public void CountsInvocationSummons_PerPlayer()
        {
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player2, CardType = CardType.Invocation, CardTitle = "A" });
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player2, CardType = CardType.Invocation, CardTitle = "B" });
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player1, CardType = CardType.Invocation, CardTitle = "C" });

            Assert.AreEqual(2, _tracker.InvocationsSummonedThisTurn(CardOwner.Player2));
            Assert.AreEqual(1, _tracker.InvocationsSummonedThisTurn(CardOwner.Player1));
        }

        [Test]
        public void NonInvocationPlays_DoNotCountAsSummons_ButAreRecorded()
        {
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player2, CardType = CardType.Effect, CardTitle = "Eff" });

            Assert.AreEqual(0, _tracker.InvocationsSummonedThisTurn(CardOwner.Player2));
            Assert.AreEqual(1, _tracker.CardsPlayedThisTurn(CardOwner.Player2).Count);
            Assert.AreEqual("Eff", _tracker.CardsPlayedThisTurn(CardOwner.Player2)[0].Title);
        }

        [Test]
        public void AccumulatesDamage_PerPlayer()
        {
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player1, Damage = 3f });
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player1, Damage = 2f });

            Assert.AreEqual(5f, _tracker.DamageTakenThisTurn(CardOwner.Player1));
            Assert.AreEqual(0f, _tracker.DamageTakenThisTurn(CardOwner.Player2));
        }

        [Test]
        public void TurnStart_ResetsAllTallies()
        {
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player2, CardType = CardType.Invocation, CardTitle = "A" });
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player1, Damage = 4f });

            _bus.Publish(new TurnStartEvent { CurrentPlayer = CardOwner.Player1, TurnNumber = 2 });

            Assert.AreEqual(0, _tracker.InvocationsSummonedThisTurn(CardOwner.Player2));
            Assert.AreEqual(0f, _tracker.DamageTakenThisTurn(CardOwner.Player1));
            Assert.AreEqual(0, _tracker.CardsPlayedThisTurn(CardOwner.Player2).Count);
        }

        [Test]
        public void Dispose_StopsTracking()
        {
            _tracker.Dispose();
            _bus.Publish(new PlayerDamagedEvent { PlayerId = CardOwner.Player1, Damage = 9f });
            Assert.AreEqual(0f, _tracker.DamageTakenThisTurn(CardOwner.Player1));
        }
    }
}
