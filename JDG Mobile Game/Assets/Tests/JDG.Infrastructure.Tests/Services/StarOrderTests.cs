using System;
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
    /// F65: the stars of an invocation are worked out again, in one fixed order.
    /// </summary>
    [TestFixture]
    public class StarOrderTests
    {
        private StarOrder _order;

        [SetUp]
        public void SetUp()
        {
            _order = new StarOrder(Substitute.For<ICardSyncService>());
        }

        private static InGameInvocationCard Card(float attack, float defense)
        {
            var baseCard = ScriptableObject.CreateInstance<InvocationCard>();
            var stats = new InvocationCardStats { Attack = attack, Defense = defense, Families = new CardFamily[0] };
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
        public void Constructor_NullCardSyncService_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new StarOrder(null));
        }

        [Test]
        public void BeforeEquipment_AddsFieldAndAuraToTheBaseStars()
        {
            var card = Card(3f, 2f);
            card.FieldAttack = 1f;
            card.FieldDefense = 0.5f;
            card.AuraAttack = 0.5f;
            card.AuraDefense = 2f;

            Assert.AreEqual((4.5f, 4.5f), _order.BeforeEquipment(card));
        }

        [Test]
        public void BeforeEquipment_OwnStarsReplaceTheBaseStars()
        {
            var card = Card(1f, 7f);
            card.OwnStars = 4.5f;
            card.FieldAttack = 1f;
            card.FieldDefense = 1f;

            Assert.AreEqual((5.5f, 5.5f), _order.BeforeEquipment(card));
        }

        [Test]
        public void Recompute_NoEquipmentNoEffect_GivesTheStarsBeforeEquipment()
        {
            var card = Card(3f, 2f);
            card.FieldAttack = 1f;
            card.Attack = 99f; // whatever was there is not kept

            _order.Recompute(card);

            Assert.AreEqual(4f, card.Attack);
            Assert.AreEqual(2f, card.Defense);
        }

        [Test]
        public void Recompute_SwapThenHalve_HalvesTheDefenseThatWasSwapped()
        {
            var card = Card(4f, 2f);
            card.EffectSteps.Add((null, EffectStarStep.SwapAttackAndDefense));
            card.EffectSteps.Add((null, EffectStarStep.HalveDefense));

            _order.Recompute(card);

            Assert.AreEqual(2f, card.Attack);
            Assert.AreEqual(2f, card.Defense);
        }

        [Test]
        public void Recompute_HalveThenSwap_SwapsTheDefenseThatWasHalved()
        {
            var card = Card(4f, 2f);
            card.EffectSteps.Add((null, EffectStarStep.HalveDefense));
            card.EffectSteps.Add((null, EffectStarStep.SwapAttackAndDefense));

            _order.Recompute(card);

            Assert.AreEqual(1f, card.Attack);
            Assert.AreEqual(4f, card.Defense);
        }

        [Test]
        public void Recompute_EffectStepsAreTakenOff_BackToTheBaseStars()
        {
            var card = Card(4f, 2f);
            card.EffectSteps.Add((null, EffectStarStep.SwapAttackAndDefense));
            _order.Recompute(card);
            Assert.AreEqual(2f, card.Attack);

            card.EffectSteps.Clear();
            _order.Recompute(card);

            Assert.AreEqual(4f, card.Attack);
            Assert.AreEqual(2f, card.Defense);
        }

        [Test]
        public void Recompute_Twice_EndsTheSame()
        {
            var card = Card(4f, 3f);
            card.AuraAttack = 1f;
            card.AuraDefense = 1f;
            card.EffectSteps.Add((null, EffectStarStep.HalveDefense));

            _order.Recompute(card);
            _order.Recompute(card);

            Assert.AreEqual(5f, card.Attack);
            Assert.AreEqual(2f, card.Defense);
        }
    }
}
