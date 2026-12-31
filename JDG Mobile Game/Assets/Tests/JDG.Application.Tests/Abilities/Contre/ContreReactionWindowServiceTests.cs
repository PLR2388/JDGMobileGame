using NSubstitute;
using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Tests.Abilities.Contre
{
    [TestFixture]
    public class ContreReactionWindowServiceTests
    {
        private FakeEventBus _bus;
        private FakeContreCardZones _zones;
        private IContreEligibility _eligibility;
        private ContreReactionWindowService _service;

        [SetUp]
        public void SetUp()
        {
            _bus = new FakeEventBus();
            _zones = new FakeContreCardZones();
            _eligibility = Substitute.For<IContreEligibility>();
            _eligibility.IsEligible(Arg.Any<IInGameCard>(), Arg.Any<CardOwner>(), Arg.Any<ContreTriggerInfo>()).Returns(true);
            _service = new ContreReactionWindowService(_bus, _zones, eligibility: _eligibility);
        }

        [TearDown]
        public void TearDown() => _service.Dispose();

        private static IInGameCard ContreCard()
        {
            var card = Substitute.For<IInGameCard>();
            card.Type.Returns(CardType.Contre);
            return card;
        }

        private IInGameCard GiveContreCard(CardOwner owner)
        {
            var cards = new FakePlayerCards(owner);
            var c = ContreCard();
            cards.AddToHand(c);
            _zones.Set(owner, cards);
            return c;
        }

        private void GiveEmptyHand(CardOwner owner) => _zones.Set(owner, new FakePlayerCards(owner));

        private static ContreTriggerInfo Trigger(ContreTrigger kind, CardOwner actor = CardOwner.Player1, bool direct = false)
            => new ContreTriggerInfo { Kind = kind, Actor = actor, IsDirect = direct };

        [Test]
        public void Offer_OpensWindow_ForOpponentOfActor_WhenEligibleCardHeld()
        {
            var card = GiveContreCard(CardOwner.Player2);

            var opened = _service.Offer(Trigger(ContreTrigger.AttackDeclared, direct: true));

            Assert.IsTrue(opened);
            Assert.IsTrue(_service.IsOpen);
            Assert.AreEqual(CardOwner.Player2, _service.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.AttackDeclared, _service.CurrentTrigger.Kind);
            CollectionAssert.AreEqual(new[] { card }, _service.EligibleCards);
        }

        [Test]
        public void Offer_DoesNotOpen_WhenNoCardIsEligible()
        {
            GiveContreCard(CardOwner.Player2);
            _eligibility.IsEligible(Arg.Any<IInGameCard>(), Arg.Any<CardOwner>(), Arg.Any<ContreTriggerInfo>()).Returns(false);

            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.CardPlayed)));
            Assert.IsFalse(_service.IsOpen);
            Assert.IsEmpty(_service.EligibleCards);
        }

        [Test]
        public void Offer_ListsOnlyEligibleCards()
        {
            var cards = new FakePlayerCards(CardOwner.Player2);
            var good = ContreCard();
            var bad = ContreCard();
            cards.AddToHand(good);
            cards.AddToHand(bad);
            _zones.Set(CardOwner.Player2, cards);
            _eligibility.IsEligible(bad, Arg.Any<CardOwner>(), Arg.Any<ContreTriggerInfo>()).Returns(false);

            _service.Offer(Trigger(ContreTrigger.CardPlayed));

            CollectionAssert.AreEqual(new[] { good }, _service.EligibleCards);
        }

        [Test]
        public void EligibleCards_ACardThatLeftTheHandUnderTheWindow_IsNotOfferedAnyMore()
        {
            var card = GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.CardDied));

            GiveEmptyHand(CardOwner.Player2);

            CollectionAssert.DoesNotContain(_service.EligibleCards, card);
        }

        [Test]
        public void Offer_IgnoresNonContreCards()
        {
            var cards = new FakePlayerCards(CardOwner.Player2);
            var inv = Substitute.For<IInGameCard>();
            inv.Type.Returns(CardType.Invocation);
            cards.AddToHand(inv);
            _zones.Set(CardOwner.Player2, cards);

            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.CardPlayed)));
        }

        [Test]
        public void Offer_DoesNotOpen_ForActorsOwnContreCards()
        {
            GiveContreCard(CardOwner.Player1);
            GiveEmptyHand(CardOwner.Player2);

            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.CardPlayed, CardOwner.Player1)));
        }

        [Test]
        public void Offer_ReactingPlayerFollowsActor()
        {
            GiveContreCard(CardOwner.Player1);

            Assert.IsTrue(_service.Offer(Trigger(ContreTrigger.ContrePlayed, CardOwner.Player2)));
            Assert.AreEqual(CardOwner.Player1, _service.WaitingPlayer);
        }

        [Test]
        public void Offer_KindNone_Ignored()
        {
            GiveContreCard(CardOwner.Player2);
            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.None)));
        }

        [Test]
        public void Offer_WhileOpen_ReturnsFalse_AndKeepsFirstWindow()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));

            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.CardPlayed)));
            Assert.AreEqual(ContreTrigger.AttackDeclared, _service.CurrentTrigger.Kind);
        }

        [Test]
        public void WhatHappenedUnderAnOpenWindow_IsOfferedInOrder_OneWindowAfterTheOther()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.CardDied));

            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.PlayerDamaged)));
            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.CardPlayed)), "the gate goes on with it at once");
            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.AttackResolved)));

            _service.Close();
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _service.CurrentTrigger.Kind);
            _bus.Publish(new ContreCardResolvedEvent { Owner = CardOwner.Player2, Executed = true });
            Assert.AreEqual(ContreTrigger.AttackResolved, _service.CurrentTrigger.Kind);
            _service.Close();
            Assert.IsFalse(_service.IsOpen);
        }

        [Test]
        public void TheLastLifePoints_GoBeforeTheOpenWindow_WhichComesBackAfter()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.CardDied));
            var lethal = Trigger(ContreTrigger.PlayerDamaged);
            lethal.IsLethal = true;

            Assert.IsTrue(_service.Offer(lethal));
            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.AttackResolved)));
            Assert.IsTrue(_service.IsLastChance);
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _service.CurrentTrigger.Kind);

            _service.Close();
            Assert.IsFalse(_service.IsLastChance);
            Assert.AreEqual(ContreTrigger.CardDied, _service.CurrentTrigger.Kind);
            _service.Close();
            Assert.AreEqual(ContreTrigger.AttackResolved, _service.CurrentTrigger.Kind);
        }

        [Test]
        public void TheLastLifePoints_WithoutACardThatSaves_LeaveTheOpenWindowAsItIs()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.CardDied));
            _eligibility.IsEligible(Arg.Any<IInGameCard>(), Arg.Any<CardOwner>(), Arg.Any<ContreTriggerInfo>()).Returns(false);
            var lethal = Trigger(ContreTrigger.PlayerDamaged);
            lethal.IsLethal = true;

            Assert.IsFalse(_service.Offer(lethal));

            Assert.IsFalse(_service.IsLastChance);
            Assert.AreEqual(ContreTrigger.CardDied, _service.CurrentTrigger.Kind);
            Assert.AreEqual(1, _service.EligibleCards.Count);
        }

        // The player asked plays a Contre card, which acts before it is said to be resolved
        private void AContreActs(CardOwner player) =>
            _bus.Publish(new ContreCardPlayRequestedEvent { Owner = player, ContreCard = ContreCard() });

        private void Resolved(CardOwner player) => _bus.Publish(new ContreCardResolvedEvent { Owner = player, Executed = true });

        [Test]
        public void WhatAContreCardDoesToTheOtherPlayer_IsOfferedToThem_OnceItsWindowCloses()
        {
            GiveContreCard(CardOwner.Player1);
            GiveContreCard(CardOwner.Player2);
            var closed = new System.Collections.Generic.List<ContreReactionWindowClosedEvent>();
            _bus.Subscribe<ContreReactionWindowClosedEvent>(closed.Add);
            var card = new object();
            var played = Trigger(ContreTrigger.CardPlayed);
            played.PlayedCard = card;
            _service.Offer(played);
            AContreActs(CardOwner.Player2);

            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.CardDied, CardOwner.Player1)), "a cost of the card");
            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.PlayerDamaged, CardOwner.Player2)));
            Assert.AreEqual(ContreTrigger.CardPlayed, _service.CurrentTrigger.Kind);
            Resolved(CardOwner.Player2);

            Assert.AreEqual(CardOwner.Player1, _service.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _service.CurrentTrigger.Kind);
            Assert.AreSame(card, _service.CurrentTrigger.CardOnItsWay, "it waits for this answer too");
            Assert.IsTrue(closed[0].IsAnotherNext);
            _service.Close();
            Assert.IsFalse(_service.IsOpen, "the cost was not kept");
            Assert.AreEqual(2, closed.Count);
            Assert.IsFalse(closed[1].IsAnotherNext);
        }

        [Test]
        public void TheLastLifePointsTakenByAContreCard_HoldTheDuelFromTheLoss_AndGoFirst()
        {
            GiveContreCard(CardOwner.Player1);
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));
            AContreActs(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.CardDied, CardOwner.Player2));
            var lethal = Trigger(ContreTrigger.PlayerDamaged, CardOwner.Player2);
            lethal.IsLethal = true;

            Assert.IsFalse(_service.Offer(lethal), "the card has not finished");
            Assert.IsTrue(_service.IsLastChance);
            Assert.AreEqual(ContreTrigger.AttackDeclared, _service.CurrentTrigger.Kind);
            Resolved(CardOwner.Player2);

            Assert.IsTrue(_service.CurrentTrigger.IsLethal);
            Assert.IsTrue(_service.IsLastChance);
            _service.Close();
            Assert.IsFalse(_service.IsLastChance);
            Assert.AreEqual(ContreTrigger.CardDied, _service.CurrentTrigger.Kind);
        }

        [Test]
        public void WithoutAContreCardPlayed_ThePlayerWhoActsIsNotAsked()
        {
            GiveContreCard(CardOwner.Player1);
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.CardDied));

            _service.Offer(Trigger(ContreTrigger.CardDied, CardOwner.Player2)); // the attacker dies in the same fight
            _service.Close();

            Assert.IsFalse(_service.IsOpen);
        }

        [Test]
        public void TheDuelEndsOnTheCloseBeforeANextWindow_TheCloseIsSaidAgainWithoutIt()
        {
            GiveContreCard(CardOwner.Player1);
            GiveContreCard(CardOwner.Player2);
            var last = 0;
            _bus.Subscribe<ContreReactionWindowClosedEvent>(evt =>
            {
                if (evt.IsAnotherNext) _bus.Publish(new PhaseChangedEvent { NewPhase = Phase.GameOver });
                else last++;
            });
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));
            AContreActs(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.CardDied, CardOwner.Player2));

            Resolved(CardOwner.Player2);

            Assert.IsFalse(_service.IsOpen);
            Assert.AreEqual(1, last, "what waits for the windows must not wait for ever");
        }

        [Test]
        public void TriggerNotAccepted_IsNotKept()
        {
            var accepted = true;
            using var window = new ContreReactionWindowService(_bus, _zones, accepts: _ => accepted);
            GiveContreCard(CardOwner.Player2);
            window.Offer(Trigger(ContreTrigger.CardPlayed));
            accepted = false;
            window.Offer(Trigger(ContreTrigger.CardDied));
            accepted = true;

            window.Close();

            Assert.IsFalse(window.IsOpen);
        }

        [Test]
        public void Offer_PublishesOpenedEvent()
        {
            GiveContreCard(CardOwner.Player2);
            ContreReactionWindowOpenedEvent? opened = null;
            _bus.Subscribe<ContreReactionWindowOpenedEvent>(e => opened = e);

            _service.Offer(Trigger(ContreTrigger.AttackDeclared));

            Assert.IsTrue(opened.HasValue);
            Assert.AreEqual(CardOwner.Player2, opened.Value.WaitingPlayer);
        }

        [Test]
        public void GameEvents_DoNotOpenWindowOnTheirOwn()
        {
            GiveContreCard(CardOwner.Player2);
            _bus.Publish(new TurnStartEvent { CurrentPlayer = CardOwner.Player1, TurnNumber = 1 });
            _bus.Publish(new CardPlayedEvent { Owner = CardOwner.Player1, CardType = CardType.Invocation, CardTitle = "X" });
            _bus.Publish(new PlayerDamagedEvent());
            _bus.Publish(new AttackExecutedEvent());
            _bus.Publish(new CardDiedEvent());
            Assert.IsFalse(_service.IsOpen);
        }

        [Test]
        public void ClosesWindow_WhenWaitingPlayersContreCardResolves()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));

            _bus.Publish(new ContreCardResolvedEvent { Owner = CardOwner.Player2, Ability = ContreAbilityName.None, Executed = true, Message = "ok" });

            Assert.IsFalse(_service.IsOpen);
            Assert.IsNull(_service.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.None, _service.CurrentTrigger.Kind);
        }

        [Test]
        public void ContreCardResolvedEvent_ForDifferentPlayer_DoesNotCloseWindow()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));

            _bus.Publish(new ContreCardResolvedEvent { Owner = CardOwner.Player1, Ability = ContreAbilityName.None, Executed = true, Message = "ok" });

            Assert.IsTrue(_service.IsOpen);
        }

        [Test]
        public void ClosesWindow_OnPhaseChanged_Defensively()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));
            _bus.Publish(new PhaseChangedEvent { OldPhase = Phase.Attack, NewPhase = Phase.End, TurnNumber = 1 });
            Assert.IsFalse(_service.IsOpen);
        }

        [Test]
        public void ClosesWindow_OnNewTurnStart_Defensively()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));
            _bus.Publish(new TurnStartEvent { CurrentPlayer = CardOwner.Player2, TurnNumber = 2 });
            Assert.IsFalse(_service.IsOpen);
        }

        [Test]
        public void ManualClose_PublishesClosedEvent()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));
            ContreReactionWindowClosedEvent? closed = null;
            _bus.Subscribe<ContreReactionWindowClosedEvent>(evt => closed = evt);

            _service.Close();

            Assert.IsFalse(_service.IsOpen);
            Assert.AreEqual(CardOwner.Player2, closed.Value.WaitingPlayer);
        }

        [Test]
        public void Close_WhenAlreadyClosed_IsNoOp()
        {
            _service.Close();
            Assert.IsFalse(_service.IsOpen);
        }

        [Test]
        public void AfterClose_NextOffer_ReopensWindow()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Offer(Trigger(ContreTrigger.AttackDeclared));
            _service.Close();
            Assert.IsTrue(_service.Offer(Trigger(ContreTrigger.CardPlayed)));
        }

        [Test]
        public void OnlyTheAcceptedTrigger_OpensAWindow_AndNoAnswerToIt()
        {
            using var window = new ContreReactionWindowService(_bus, _zones, accepts: trigger => trigger.Kind == ContreTrigger.CardPlayed);
            GiveContreCard(CardOwner.Player1);
            GiveContreCard(CardOwner.Player2);

            Assert.IsFalse(window.Offer(Trigger(ContreTrigger.AttackDeclared)), "a trigger that is not accepted");
            Assert.IsTrue(window.Offer(Trigger(ContreTrigger.CardPlayed)), "the accepted trigger");
            Assert.IsFalse(window.OfferChain(new ContreTriggerInfo { Kind = ContreTrigger.ContrePlayed, Actor = CardOwner.Player2 }), "an answer to the Contre card");
            Assert.AreEqual(CardOwner.Player2, window.WaitingPlayer);
        }

        [Test]
        public void Dispose_StopsOffers()
        {
            GiveContreCard(CardOwner.Player2);
            _service.Dispose();
            Assert.IsFalse(_service.Offer(Trigger(ContreTrigger.AttackDeclared)));
        }
    }
}
