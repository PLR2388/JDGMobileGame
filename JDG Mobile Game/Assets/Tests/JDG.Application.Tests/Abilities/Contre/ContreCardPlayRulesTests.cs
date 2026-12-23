using JDG.Application.Abilities.Contre;
using JDG.Domain.Enums;
using NUnit.Framework;

namespace JDG.Application.Tests.Abilities.Contre
{
    [TestFixture]
    public class ContreCardPlayRulesTests
    {
        [Test]
        public void CanInteract_Contre_WindowOpen_TrueEvenIfNormalRuleDenies()
            => Assert.IsTrue(ContreCardPlayRules.CanInteract(CardType.Contre, true, false));

        [Test]
        public void CanInteract_Contre_WindowClosed_FollowsNormalRule()
        {
            Assert.IsFalse(ContreCardPlayRules.CanInteract(CardType.Contre, false, false));
            Assert.IsTrue(ContreCardPlayRules.CanInteract(CardType.Contre, false, true));
        }

        [Test]
        public void CanInteract_Invocation_WindowOpen_FollowsNormalRule()
            => Assert.IsFalse(ContreCardPlayRules.CanInteract(CardType.Invocation, true, false));

        [Test]
        public void CanPlace_Contre_WindowOpen_True()
            => Assert.IsTrue(ContreCardPlayRules.CanPlace(CardType.Contre, true, false, false));

        [Test]
        public void CanPlace_Contre_WindowClosed_FalseEvenIfNormalRuleAllows()
            => Assert.IsFalse(ContreCardPlayRules.CanPlace(CardType.Contre, false, false, true));

        [Test]
        public void CanPlace_Contre_GameOver_False()
            => Assert.IsFalse(ContreCardPlayRules.CanPlace(CardType.Contre, true, true, true));

        [Test]
        public void CanPlace_Invocation_FollowsNormalRule()
        {
            Assert.IsTrue(ContreCardPlayRules.CanPlace(CardType.Invocation, false, false, true));
            Assert.IsFalse(ContreCardPlayRules.CanPlace(CardType.Invocation, true, false, false));
        }

        [Test]
        public void IsBlockedByOpenWindow_OnlyNonContreWhileOpen()
        {
            Assert.IsTrue(ContreCardPlayRules.IsBlockedByOpenWindow(CardType.Effect, true));
            Assert.IsFalse(ContreCardPlayRules.IsBlockedByOpenWindow(CardType.Contre, true));
            Assert.IsFalse(ContreCardPlayRules.IsBlockedByOpenWindow(CardType.Effect, false));
        }
    }
}
