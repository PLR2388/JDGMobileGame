using System;
using NSubstitute;
using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Tests.Abilities.Contre
{
    [TestFixture]
    public class AttackReactionGateTests
    {
        private FakeEventBus _bus;
        private IContreReactionWindowService _window;
        private ContrePendingAction _pending;
        private AttackReactionGate _gate;

        [SetUp]
        public void SetUp()
        {
            _bus = new FakeEventBus();
            _window = Substitute.For<IContreReactionWindowService>();
            _pending = new ContrePendingAction();
            _gate = new AttackReactionGate(_bus, _window, _pending);
        }

        private static ContreTriggerInfo Info(bool direct = true)
            => new ContreTriggerInfo { Actor = CardOwner.Player1, IsDirect = direct };

        [Test]
        public void NoWindow_ProceedsImmediately_WithDefaultOutcome()
        {
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(false);
            AttackOutcome? got = null;

            _gate.Declare(Info(), o => got = o);

            Assert.IsTrue(got.HasValue);
            Assert.IsFalse(got.Value.Cancelled);
            Assert.IsNull(got.Value.RedirectTarget);
        }

        [Test]
        public void Declare_PublishesAttackDeclaredEvent_AndOffersAttackDeclaredKind()
        {
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(false);
            AttackDeclaredEvent? evt = null;
            _bus.Subscribe<AttackDeclaredEvent>(e => evt = e);

            _gate.Declare(Info(), _ => { });

            Assert.IsTrue(evt.HasValue);
            Assert.IsTrue(evt.Value.IsDirect);
            _window.Received(1).Offer(Arg.Is<ContreTriggerInfo>(t => t.Kind == ContreTrigger.AttackDeclared));
        }

        [Test]
        public void WindowOpen_WaitsUntilClosed_ThenReportsPendingOutcome()
        {
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(true);
            AttackOutcome? got = null;
            _gate.Declare(Info(), o => got = o);
            Assert.IsFalse(got.HasValue);

            var blocker = new object();
            _pending.Redirect(blocker);
            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2 });

            Assert.AreSame(blocker, got.Value.RedirectTarget);
        }

        [Test]
        public void WindowClosed_AnotherOneOpensAtOnce_TheAttackWaitsForItsCloseToo()
        {
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(true);
            var calls = 0;
            _gate.Declare(Info(), _ => calls++);

            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2, IsAnotherNext = true });
            Assert.AreEqual(0, calls);
            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player1 });

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void WindowOpen_Cancel_IsReported()
        {
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(true);
            AttackOutcome? got = null;
            _gate.Declare(Info(), o => got = o);

            _pending.Cancel();
            _pending.EndPhase();
            _bus.Publish(new ContreReactionWindowClosedEvent());

            Assert.IsTrue(got.Value.Cancelled);
            Assert.IsTrue(got.Value.EndAttackPhase);
        }

        [Test]
        public void Proceed_FiresOnce_EvenIfClosedTwice()
        {
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(true);
            var calls = 0;
            _gate.Declare(Info(), _ => calls++);

            _bus.Publish(new ContreReactionWindowClosedEvent());
            _bus.Publish(new ContreReactionWindowClosedEvent());

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void Declare_ResetsStalePendingState()
        {
            _pending.Cancel();
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(false);
            AttackOutcome? got = null;

            _gate.Declare(Info(), o => got = o);

            Assert.IsFalse(got.Value.Cancelled);
        }

        [Test]
        public void EndOfTurn_NoWindow_ProceedsImmediately_AndOffersEndOfTurnKind()
        {
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(false);
            var proceeded = 0;

            _gate.DeclareEndOfTurn(CardOwner.Player1, () => proceeded++);

            Assert.AreEqual(1, proceeded);
            _window.Received(1).Offer(Arg.Is<ContreTriggerInfo>(t => t.Kind == ContreTrigger.EndOfTurn && t.Actor == CardOwner.Player1));
        }

        [Test]
        public void EndOfTurn_WindowOpen_WaitsUntilClosed_ThenProceedsOnce()
        {
            _window.Offer(Arg.Any<ContreTriggerInfo>()).Returns(true);
            var proceeded = 0;

            _gate.DeclareEndOfTurn(CardOwner.Player1, () => proceeded++);
            Assert.AreEqual(0, proceeded);

            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2 });
            _bus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = CardOwner.Player2 });

            Assert.AreEqual(1, proceeded);
        }
    }
}
