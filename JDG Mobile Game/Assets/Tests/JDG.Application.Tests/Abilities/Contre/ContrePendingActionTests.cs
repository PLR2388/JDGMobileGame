using NSubstitute;
using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;

namespace JDG.Application.Tests.Abilities.Contre
{
    /// <summary>
    /// Tests for <see cref="ContrePendingAction"/> - the seam that lets Contre abilities
    /// cancel, redirect, or end the attack phase during a declared attack.
    /// </summary>
    [TestFixture]
    public class ContrePendingActionTests
    {
        private ContrePendingAction _pending;
        private IInGameInvocationCard _attacker;
        private IInGameInvocationCard _redirectTarget;

        [SetUp]
        public void SetUp()
        {
            _pending = new ContrePendingAction();
            _attacker = Substitute.For<IInGameInvocationCard>();
            _redirectTarget = Substitute.For<IInGameInvocationCard>();
        }

        [Test]
        public void InitialState_NotCancelled_NoRedirect_NoEndPhase()
        {
            Assert.IsFalse(_pending.Cancelled);
            Assert.IsNull(_pending.RedirectTarget);
            Assert.IsFalse(_pending.EndAttackPhase);
        }

        [Test]
        public void Cancel_SetsCancelledTrue()
        {
            _pending.Cancel();
            Assert.IsTrue(_pending.Cancelled);
        }

        [Test]
        public void EndPhase_SetsEndAttackPhaseTrue()
        {
            _pending.EndPhase();
            Assert.IsTrue(_pending.EndAttackPhase);
        }

        [Test]
        public void Redirect_SetsRedirectTarget()
        {
            _pending.Redirect(_redirectTarget);
            Assert.AreSame(_redirectTarget, _pending.RedirectTarget);
        }

        [Test]
        public void Redirect_WithNull_ClearsRedirectTarget()
        {
            _pending.Redirect(_redirectTarget);
            _pending.Redirect(null);
            Assert.IsNull(_pending.RedirectTarget);
        }

        [Test]
        public void Reset_ClearsAllState()
        {
            _pending.Cancel();
            _pending.EndPhase();
            _pending.Redirect(_redirectTarget);

            _pending.Reset();

            Assert.IsFalse(_pending.Cancelled);
            Assert.IsFalse(_pending.EndAttackPhase);
            Assert.IsNull(_pending.RedirectTarget);
        }

        [Test]
        public void MultipleCancels_Idempotent()
        {
            _pending.Cancel();
            _pending.Cancel();
            Assert.IsTrue(_pending.Cancelled);
        }

        [Test]
        public void MultipleEndPhase_Idempotent()
        {
            _pending.EndPhase();
            _pending.EndPhase();
            Assert.IsTrue(_pending.EndAttackPhase);
        }

        [Test]
        public void Redirect_OverwritesPreviousTarget()
        {
            var first = Substitute.For<IInGameInvocationCard>();
            var second = Substitute.For<IInGameInvocationCard>();

            _pending.Redirect(first);
            Assert.AreSame(first, _pending.RedirectTarget);

            _pending.Redirect(second);
            Assert.AreSame(second, _pending.RedirectTarget);
        }

        [Test]
        public void CancelAndEndPhase_BothCanBeSet()
        {
            _pending.Cancel();
            _pending.EndPhase();

            Assert.IsTrue(_pending.Cancelled);
            Assert.IsTrue(_pending.EndAttackPhase);
        }

        [Test]
        public void CancelAndRedirect_BothCanBeSet()
        {
            _pending.Cancel();
            _pending.Redirect(_redirectTarget);

            Assert.IsTrue(_pending.Cancelled);
            Assert.AreSame(_redirectTarget, _pending.RedirectTarget);
        }

        [Test]
        public void EndPhaseAndRedirect_BothCanBeSet()
        {
            _pending.EndPhase();
            _pending.Redirect(_redirectTarget);

            Assert.IsTrue(_pending.EndAttackPhase);
            Assert.AreSame(_redirectTarget, _pending.RedirectTarget);
        }

        [Test]
        public void AllThree_CanBeSetSimultaneously()
        {
            _pending.Cancel();
            _pending.EndPhase();
            _pending.Redirect(_redirectTarget);

            Assert.IsTrue(_pending.Cancelled);
            Assert.IsTrue(_pending.EndAttackPhase);
            Assert.AreSame(_redirectTarget, _pending.RedirectTarget);
        }

        [Test]
        public void Reset_AfterAllThreeSet_ClearsEverything()
        {
            _pending.Cancel();
            _pending.EndPhase();
            _pending.Redirect(_redirectTarget);

            _pending.Reset();

            Assert.IsFalse(_pending.Cancelled);
            Assert.IsFalse(_pending.EndAttackPhase);
            Assert.IsNull(_pending.RedirectTarget);
        }
    }
}