using System.Reflection;
using Cards.InvocationCards;
using JDG.Application;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Infrastructure.Cards;
using NSubstitute;
using NUnit.Framework;
using Services;
using UnityEngine;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// F69: an invocation never has fewer than 0 stars (StarOrder), and Convocation au lycée adds the family of the field
    /// card to the families the invocation has and takes none away (EffectCardRules.WithFieldFamily).
    /// </summary>
    [TestFixture]
    public class CardRuleFixesTests
    {
        private static InGameInvocationCard Card(float attack, float defense, params CardFamily[] families)
        {
            var baseCard = ScriptableObject.CreateInstance<InvocationCard>();
            var stats = new InvocationCardStats { Attack = attack, Defense = defense, Families = families };
            typeof(InvocationCard).GetField("_invocationCardStats", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(baseCard, stats);

            return new InGameInvocationCard(
                baseCard,
                CardOwner.Player1,
                Substitute.For<IEventBus>(),
                Substitute.For<ICardCollectionProvider>(),
                Substitute.For<IAbilityProvider>(),
                Substitute.For<IConditionProvider>());
        }

        [Test]
        public void Recompute_AStarCardTakesMoreThanTheCardHas_LeavesZeroNotLess()
        {
            var order = new StarOrder(Substitute.For<ICardSyncService>());
            var card = Card(1f, 1f);
            card.AuraAttack = -3f;
            card.AuraDefense = -0.5f;

            order.Recompute(card);

            Assert.AreEqual(0f, card.Attack);
            Assert.AreEqual(0.5f, card.Defense);
            card.AuraDefense = -4f;
            order.Recompute(card);
            Assert.AreEqual(0f, card.Defense);
        }

        [Test]
        public void Recompute_StarsAboveZero_AreKept()
        {
            var order = new StarOrder(Substitute.For<ICardSyncService>());
            var card = Card(2.5f, 3f);

            order.Recompute(card);

            Assert.AreEqual(2.5f, card.Attack);
            Assert.AreEqual(3f, card.Defense);
        }

        [Test]
        public void WithFieldFamily_AddsTheFieldFamilyAfterTheOwnOnes()
        {
            var card = Card(3f, 2f, CardFamily.Comics);

            CollectionAssert.AreEqual(new[] { CardFamily.Comics, CardFamily.Japan }, EffectCardRules.WithFieldFamily(card.Families, CardFamily.Japan));
        }

        [Test]
        public void WithFieldFamily_AFamilyTheCardAlreadyHas_IsNotAddedTwice()
        {
            var card = Card(3f, 2f, CardFamily.Comics, CardFamily.Japan);

            CollectionAssert.AreEqual(new[] { CardFamily.Comics, CardFamily.Japan }, EffectCardRules.WithFieldFamily(card.Families, CardFamily.Comics));
        }

        [Test]
        public void WithFieldFamily_ACardWithNoFamily_GetsTheFieldFamily()
        {
            var card = Card(3f, 2f);

            CollectionAssert.AreEqual(new[] { CardFamily.Japan }, EffectCardRules.WithFieldFamily(card.Families, CardFamily.Japan));
        }
    }
}
