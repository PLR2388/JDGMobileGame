using System.Linq;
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
    /// End-to-end resolution of a representative sample of Contre effects across every
    /// category: life gain/loss, destruction, revival, swap, bounce, cancel, and control.
    /// </summary>
    [TestFixture]
    public class ContreAbilityTests
    {
        private const CardOwner Me = CardOwner.Player1;
        private const CardOwner Foe = CardOwner.Player2;

        private FakePlayerCards _mine;
        private FakePlayerCards _foe;
        private FakeReactionSnapshot _reaction;
        private IPlayerService _playerService;

        [SetUp]
        public void SetUp()
        {
            _mine = new FakePlayerCards(Me);
            _foe = new FakePlayerCards(Foe);
            _reaction = new FakeReactionSnapshot();
            _playerService = Substitute.For<IPlayerService>();
        }

        private ContreAbilityContext Ctx()
            => new ContreAbilityContext(Me, Foe, _mine, _foe, _playerService, _reaction, null);

        // What the card answers, as the router or the gate hands it over
        private ContreAbilityContext Ctx(ContreTriggerInfo info, ContrePendingAction pending = null)
            => new ContreAbilityContext(Me, Foe, _mine, _foe, _playerService, _reaction, null, info, pending);

        private static ContreTriggerInfo Lost(float damage)
            => new ContreTriggerInfo { Kind = ContreTrigger.PlayerDamaged, Actor = Foe, Damage = damage };

        private static ContreTriggerInfo BeingPlayed(IInGameCard card)
            => new ContreTriggerInfo { Kind = ContreTrigger.CardPlayed, Actor = Foe, PlayedCard = card };

        // A Contre card the opponent has just played: it has left their hand
        private static ContreTriggerInfo Contre(IInGameCard card)
            => new ContreTriggerInfo { Kind = ContreTrigger.ContrePlayed, Actor = Foe, PlayedCard = card };

        private static IInGameInvocationCard Inv(string title, float atk = 1, float def = 1, bool collector = false)
        {
            var card = Substitute.For<IInGameInvocationCard>();
            card.Title.Returns(title);
            card.Attack.Returns(atk);
            card.Defense.Returns(def);
            card.Collector.Returns(collector);
            card.Type.Returns(CardType.Invocation);
            return card;
        }

        private static IInGameCard Plain(string title, CardType type)
        {
            var card = Substitute.For<IInGameCard>();
            card.Title.Returns(title);
            card.Type.Returns(type);
            return card;
        }

        private static IInGameEffectCard Effect(string title)
        {
            var card = Substitute.For<IInGameEffectCard>();
            card.Title.Returns(title);
            card.Type.Returns(CardType.Effect);
            return card;
        }

        // ---------- Life gain / loss ----------

        [Test]
        public void CrotteDeNez_DealsThreeDamagePerSummon()
        {
            _reaction.Summoned[Foe] = 2;
            var ability = new CrotteDeNezAbility();

            Assert.IsTrue(ability.CanActivate(Ctx()));
            Assert.IsTrue(ability.Execute(Ctx()).IsSuccess);
            _playerService.Received(1).ChangeHealth(Foe, -6);
        }

        [Test]
        public void CrotteDeNez_NoSummons_CannotActivate()
        {
            Assert.IsFalse(new CrotteDeNezAbility().CanActivate(Ctx()));
        }

        [Test]
        public void Cependant_RegainsDoubleTheLifeJustLost()
        {
            _reaction.Damage[Me] = 9f; // what the turn cost is not the amount
            var ability = new CependantAbility();
            var context = Ctx(Lost(4f));

            Assert.IsTrue(ability.CanActivate(context));
            Assert.IsTrue(ability.Execute(context).IsSuccess);
            _playerService.Received(1).ChangeHealth(Me, 8f);
        }

        [Test]
        public void ReversDuDroit_SendsTwiceItsAttackBackToTheAttacker_AndBlocksAttack()
        {
            var attacker = Inv("Bruiser", atk: 5);
            _foe.Field.Add(attacker);
            var ability = new ReversDuDroitAbility();

            Assert.IsTrue(ability.CanActivate(Ctx()));
            Assert.IsTrue(ability.Execute(Ctx()).IsSuccess);
            CollectionAssert.AreEqual(new[] { attacker }, _foe.Graveyard);
            _playerService.Received(1).ChangeHealth(Foe, -9f); // 10 against 1
            attacker.Received().BlockAttack();
        }

        // ---------- Destruction ----------

        [Test]
        public void LeCancer_SendsTheInvocationBeingPlayedToGraveyard()
        {
            var onField = Inv("Older");
            var played = Inv("Fresh");
            _foe.Field.Add(onField);
            _foe.Hand.Add(played);
            var pending = new ContrePendingAction();

            var result = new LeCancerAbility().Execute(Ctx(BeingPlayed(played), pending));

            Assert.IsTrue(result.IsSuccess);
            Assert.IsTrue(pending.Cancelled);
            Assert.IsFalse(_foe.Hand.Contains(played));
            Assert.IsTrue(_foe.Graveyard.Contains(played));
            Assert.IsTrue(_foe.Field.Contains(onField));
        }

        [Test]
        public void DanseDeLaVictoire_WinnerFightsEachAlly_LifeLostForEach()
        {
            var winner = Inv("Champion", atk: 9);
            var weak1 = Inv("Weak1", atk: 1);
            var weak2 = Inv("Weak2", atk: 2);
            _foe.Field.Add(weak1);
            _foe.Field.Add(winner);
            _foe.Field.Add(weak2);
            var context = Ctx(new ContreTriggerInfo
            {
                Kind = ContreTrigger.AttackResolved, Actor = Foe, Attacker = winner, TargetDestroyed = true
            });

            var ability = new DanseDeLaVictoireAbility();
            Assert.IsTrue(ability.CanActivate(context));
            Assert.IsTrue(ability.Execute(context).IsSuccess);

            CollectionAssert.AreEqual(new[] { winner }, _foe.Field);
            CollectionAssert.AreEquivalent(new[] { weak1, weak2 }, _foe.Graveyard);
            _playerService.Received(2).ChangeHealth(Foe, -8f); // 9 against 1, twice
        }

        [Test]
        public void DanseDeLaVictoire_WithSingleInvocation_CannotActivate()
        {
            _foe.Field.Add(Inv("Lonely"));
            Assert.IsFalse(new DanseDeLaVictoireAbility().CanActivate(Ctx()));
        }

        [Test]
        public void Etouffe_DiscardsHandCardAndDestroysAttacker()
        {
            var handCard = Plain("Fodder", CardType.Effect);
            _mine.Hand.Add(handCard);
            var attacker = Inv("Attacker", atk: 4);
            _foe.Field.Add(attacker);

            var ability = new EtouffeSousLesJeuxDeMerdeAbility();
            Assert.IsTrue(ability.CanActivate(Ctx()));
            Assert.IsTrue(ability.Execute(Ctx()).IsSuccess);

            Assert.IsFalse(_mine.Hand.Contains(handCard));
            Assert.IsTrue(_mine.Graveyard.Contains(handCard));
            Assert.IsFalse(_foe.Field.Contains(attacker));
            Assert.IsTrue(_foe.Graveyard.Contains(attacker));
        }

        // ---------- Revival / summon ----------

        [Test]
        public void LeTripleDwa_RevivesUpToThreeInvocationsDeadThisTurn()
        {
            var earlier = Inv("Earlier");
            var i1 = Inv("R1"); var i2 = Inv("R2"); var i3 = Inv("R3"); var i4 = Inv("R4");
            foreach (var card in new[] { earlier, i1, i2, i3, i4 }) _mine.Graveyard.Add(card);
            _reaction.Died[Me] = new System.Collections.Generic.List<IInGameInvocationCard> { i1, i2, i3, i4 };

            var ability = new LeTripleDwaAbility();
            Assert.IsTrue(ability.CanActivate(Ctx()));
            Assert.IsTrue(ability.Execute(Ctx()).IsSuccess);

            Assert.AreEqual(3, _mine.Field.Count);
            CollectionAssert.DoesNotContain(_mine.Field, earlier);
            Assert.AreEqual(2, _mine.Graveyard.Count); // the one that died earlier, and one of the four
        }

        [Test]
        public void Repop_ResummonsTheInvocationThatJustDied()
        {
            var died = Inv("Buried");
            var later = Inv("Other");
            _mine.Graveyard.Add(died);
            _mine.Graveyard.Add(later);
            var context = Ctx(new ContreTriggerInfo { Kind = ContreTrigger.CardDied, Actor = Foe, Target = died });

            Assert.IsTrue(new RepopAbility().Execute(context).IsSuccess);
            CollectionAssert.AreEqual(new[] { died }, _mine.Field);
            CollectionAssert.AreEqual(new[] { later }, _mine.Graveyard);
        }

        [Test]
        public void CanardSignal_WithEmptyField_SpecialSummonsFromHand()
        {
            var handInv = Inv("Blocker");
            _mine.Hand.Add(handInv);

            var ability = new CanardSignalAbility();
            Assert.IsTrue(ability.CanActivate(Ctx()));
            Assert.IsTrue(ability.Execute(Ctx()).IsSuccess);
            Assert.IsTrue(_mine.Field.Contains(handInv));
            Assert.IsFalse(_mine.Hand.Contains(handInv));
        }

        [Test]
        public void Assist_SwapsFieldInvocationWithHandInvocation()
        {
            var fieldInv = Inv("OnField");
            var handInv = Inv("InHand");
            _mine.Field.Add(fieldInv);
            _mine.Hand.Add(handInv);

            var ability = new AssistAbility();
            Assert.IsTrue(ability.CanActivate(Ctx()));
            Assert.IsTrue(ability.Execute(Ctx()).IsSuccess);

            Assert.IsTrue(_mine.Field.Contains(handInv));
            Assert.IsFalse(_mine.Field.Contains(fieldInv));
            Assert.IsTrue(_mine.Hand.Contains(fieldInv));
        }

        // ---------- Cancel / bounce ----------

        [Test]
        public void MauvaiseTraduction_SendsTheEffectCardBeingPlayedToGraveyard()
        {
            var effect = Effect("Buff");
            _foe.Hand.Add(effect);
            var pending = new ContrePendingAction();

            Assert.IsTrue(new MauvaiseTraductionAbility().Execute(Ctx(BeingPlayed(effect), pending)).IsSuccess);
            Assert.IsTrue(pending.Cancelled);
            Assert.IsFalse(_foe.Hand.Contains(effect));
            Assert.IsTrue(_foe.Graveyard.Contains(effect));
        }

        [Test]
        public void Slime_KeepsTheCardBeingPlayedInTheHand()
        {
            var played = Inv("Recent");
            _foe.Hand.Add(played);
            var pending = new ContrePendingAction();
            var context = Ctx(BeingPlayed(played), pending);

            var ability = new SlimeAbility();
            Assert.IsTrue(ability.CanActivate(context));
            Assert.IsTrue(ability.Execute(context).IsSuccess);

            Assert.IsTrue(pending.Cancelled);
            CollectionAssert.AreEqual(new[] { played }, _foe.Hand);
            CollectionAssert.IsEmpty(_foe.Graveyard);
        }

        [Test]
        public void ClaquementDeDoigts_SendsOpponentContreCardToGraveyard()
        {
            var contre = Plain("Some Contre", CardType.Contre);
            var pending = new ContrePendingAction();
            var context = Ctx(Contre(contre), pending);

            var ability = new ClaquementDeDoigtsAbility();
            Assert.IsTrue(ability.CanActivate(context));
            Assert.IsTrue(ability.Execute(context).IsSuccess);
            Assert.IsTrue(_foe.Graveyard.Contains(contre));
            Assert.IsFalse(pending.Cancelled, "the attack that the cancelled card answered goes on");
        }

        [Test]
        public void SteelbookVide_ReturnsOpponentContreCardToDeck()
        {
            var contre = Plain("Some Contre", CardType.Contre);

            Assert.IsTrue(new SteelbookVideAbility().Execute(Ctx(Contre(contre))).IsSuccess);
            Assert.IsTrue(_foe.Deck.Contains(contre));
        }

        [Test]
        public void Slime_OnAContre_ReturnsItToTheHand_AndLeavesTheAttackAlone()
        {
            var contre = Plain("Some Contre", CardType.Contre);
            var pending = new ContrePendingAction();

            Assert.IsTrue(new SlimeAbility().Execute(Ctx(Contre(contre), pending)).IsSuccess);

            CollectionAssert.AreEqual(new[] { contre }, _foe.Hand);
            Assert.IsFalse(pending.Cancelled);
        }

        [Test]
        public void Injonction_OnAShinyContre_SendsItToTheGraveyard_AndLeavesTheAttackAlone()
        {
            var contre = Plain("Some Contre", CardType.Contre);
            contre.Collector.Returns(true);
            var discard = Plain("Fodder", CardType.Effect);
            _mine.Hand.Add(discard);
            var pending = new ContrePendingAction();
            var context = Ctx(Contre(contre), pending);

            Assert.IsTrue(new InjonctionDuTribunalAbility().CanActivate(context));
            Assert.IsTrue(new InjonctionDuTribunalAbility().Execute(context).IsSuccess);

            CollectionAssert.AreEqual(new[] { contre }, _foe.Graveyard);
            CollectionAssert.AreEqual(new[] { discard }, _mine.Graveyard);
            Assert.IsFalse(pending.Cancelled);
        }

        // ---------- Control ----------

        [Test]
        public void SalutMetalleux_TakesControlOfAttacker()
        {
            var attacker = Inv("Traitor", atk: 6);
            _foe.Field.Add(attacker);

            var ability = new SalutMetalleuxAbility();
            Assert.IsTrue(ability.CanActivate(Ctx()));
            Assert.IsTrue(ability.Execute(Ctx()).IsSuccess);

            Assert.IsFalse(_foe.Field.Contains(attacker));
            Assert.IsTrue(_mine.Field.Contains(attacker));
            attacker.Received().ControlCard();
            attacker.Received().BlockAttack();
        }

        [Test]
        public void SauvegardeEffacee_RefundsDamageAndGraveyardsTurnPlays()
        {
            var threat = Inv("Threat");
            var sameTitle = Inv("Threat"); // put down on an earlier turn
            _foe.Field.Add(sameTitle);
            _foe.Field.Add(threat);
            _reaction.SetPlayed(Foe, new PlayedCardInfo("Threat", CardType.Invocation, threat));

            var ability = new SauvegardeEffaceeAbility();
            var context = Ctx(Lost(5f));
            Assert.IsTrue(ability.CanActivate(context));
            Assert.IsTrue(ability.Execute(context).IsSuccess);

            _playerService.Received(1).ChangeHealth(Me, 5f);
            CollectionAssert.AreEqual(new[] { threat }, _foe.Graveyard);
            CollectionAssert.AreEqual(new[] { sameTitle }, _foe.Field);
        }

        // ---------- Declared-attack mode (trigger-aware) ----------

        private ContreAbilityContext Declared(object attacker, object target, bool direct, out ContrePendingAction pending)
        {
            pending = new ContrePendingAction();
            var info = new ContreTriggerInfo
            {
                Kind = ContreTrigger.AttackDeclared, Actor = Foe, Attacker = attacker, Target = target, IsDirect = direct
            };
            return new ContreAbilityContext(Me, Foe, _mine, _foe, _playerService, _reaction, null, info, pending);
        }

        [Test]
        public void Declared_CanardSignal_RequiresDirectAttack()
        {
            _mine.Hand.Add(Inv("Blocker"));
            var attacker = Inv("Atk", 5);
            _foe.Field.Add(attacker);
            Assert.IsFalse(new CanardSignalAbility().CanActivate(Declared(attacker, Inv("T"), false, out _)));
            Assert.IsTrue(new CanardSignalAbility().CanActivate(Declared(attacker, null, true, out _)));
        }

        [Test]
        public void Declared_CanardSignal_SummonsBlocker_AndRedirectsAttack()
        {
            var blocker = Inv("Blocker");
            _mine.Hand.Add(blocker);
            var attacker = Inv("Atk", 5);
            _foe.Field.Add(attacker);
            var ctx = Declared(attacker, null, true, out var pending);

            Assert.IsTrue(new CanardSignalAbility().Execute(ctx).IsSuccess);

            Assert.AreSame(blocker, pending.RedirectTarget);
            Assert.IsFalse(pending.Cancelled);
        }

        [Test]
        public void Declared_Segpa_CancelsAndEndsAttackPhase()
        {
            var attacker = Inv("Atk", 5);
            _foe.Field.Add(attacker);
            var ctx = Declared(attacker, null, true, out var pending);

            Assert.IsTrue(new ClasseDeSegpaAbility().Execute(ctx).IsSuccess);

            Assert.IsTrue(pending.Cancelled);
            Assert.IsTrue(pending.EndAttackPhase);
        }

        [Test]
        public void Declared_Hitbox_ReflectsDeclaredAttackersAttack_NotStrongest()
        {
            var attacker = Inv("Weak", 2);
            _foe.Field.Add(Inv("Strong", 9));
            _foe.Field.Add(attacker);
            var ctx = Declared(attacker, null, true, out var pending);

            Assert.IsTrue(new HitboxBugueeAbility().Execute(ctx).IsSuccess);

            Assert.IsTrue(pending.Cancelled);
            _playerService.Received(1).ChangeHealth(Foe, -2f);
        }

        [Test]
        public void Declared_Revers_StrikesTheDeclaredAttacker_NotTheStrongest()
        {
            var attacker = Inv("Weak", 2);
            _foe.Field.Add(Inv("Strong", 9));
            _foe.Field.Add(attacker);
            var ctx = Declared(attacker, null, true, out var pending);

            Assert.IsTrue(new ReversDuDroitAbility().Execute(ctx).IsSuccess);

            Assert.IsTrue(pending.Cancelled);
            CollectionAssert.AreEqual(new[] { attacker }, _foe.Graveyard);
            _playerService.Received(1).ChangeHealth(Foe, -3f); // 4 against 1
        }

        [Test]
        public void Declared_Salut_NotOfferedOnDirectAttack()
        {
            _foe.Field.Add(Inv("Atk", 5));
            Assert.IsFalse(new SalutMetalleuxAbility().CanActivate(Declared(_foe.Field[0], null, true, out _)));
        }

        [Test]
        public void Declared_Salut_TakesDeclaredAttacker_AndCancels()
        {
            var attacker = Inv("Weak", 2);
            _foe.Field.Add(Inv("Strong", 9));
            _foe.Field.Add(attacker);
            var ctx = Declared(attacker, Inv("Mine"), false, out var pending);

            Assert.IsTrue(new SalutMetalleuxAbility().Execute(ctx).IsSuccess);

            Assert.IsTrue(_mine.Field.Contains(attacker));
            Assert.IsTrue(pending.Cancelled);
        }

        [Test]
        public void Declared_Assist_NotOfferedOnDirectAttack()
        {
            _mine.Field.Add(Inv("F"));
            _mine.Hand.Add(Inv("H"));
            Assert.IsFalse(new AssistAbility().CanActivate(Declared(Inv("A"), null, true, out _)));
        }

        [Test]
        public void Declared_Assist_SwapsTargetAndRedirectsToNewInvocation()
        {
            var target = Inv("Target");
            var other = Inv("Other");
            var handInv = Inv("InHand");
            _mine.Field.Add(other);
            _mine.Field.Add(target);
            _mine.Hand.Add(handInv);
            var ctx = Declared(Inv("A"), target, false, out var pending);

            Assert.IsTrue(new AssistAbility().Execute(ctx).IsSuccess);

            Assert.IsFalse(_mine.Field.Contains(target));
            Assert.IsTrue(_mine.Field.Contains(handInv));
            Assert.AreSame(handInv, pending.RedirectTarget);
        }

        [Test]
        public void Declared_Etouffe_DestroysDeclaredAttacker_AndCancels()
        {
            var attacker = Inv("Weak", 2);
            _foe.Field.Add(Inv("Strong", 9));
            _foe.Field.Add(attacker);
            _mine.Hand.Add(Plain("Junk", CardType.Effect));
            var ctx = Declared(attacker, null, true, out var pending);

            Assert.IsTrue(new EtouffeSousLesJeuxDeMerdeAbility().Execute(ctx).IsSuccess);

            Assert.IsTrue(_foe.Graveyard.Contains(attacker));
            Assert.IsTrue(pending.Cancelled);
        }
    }
}
