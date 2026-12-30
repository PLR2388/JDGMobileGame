using System.Collections.Generic;
using NSubstitute;
using NUnit.Framework;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Tests.Abilities.Contre
{
    /// <summary>
    /// End-to-end integration tests for the complete Contre reaction window flow:
    /// Event → Router → Window → Eligibility → Picker → Resolution → Cleanup.
    /// </summary>
    [TestFixture]
    public class ContreIntegrationTests
    {
        private const CardOwner P1 = CardOwner.Player1;
        private const CardOwner P2 = CardOwner.Player2;

        private FakeEventBus _bus;
        private FakePlayerCards _p1Cards;
        private FakePlayerCards _p2Cards;
        private FakeContreCardZones _zones;
        private FakeReactionSnapshot _reaction;
        private IPlayerService _playerService;
        private ContreAbilityRegistry _registry;
        private ContreReactionTracker _tracker;
        private ContreEligibility _eligibility;
        private ContreReactionWindowService _window;
        private ContreTriggerRouter _router;
        private ContreCardResolutionService _resolution;
        private ContrePendingAction _pending;
        private AttackReactionGate _attackGate;

        private readonly List<ContreCardResolvedEvent> _resolved = new List<ContreCardResolvedEvent>();
        private readonly List<ContreReactionWindowOpenedEvent> _opened = new List<ContreReactionWindowOpenedEvent>();
        private readonly List<ContreReactionWindowClosedEvent> _closed = new List<ContreReactionWindowClosedEvent>();

        [SetUp]
        public void SetUp()
        {
            _bus = new FakeEventBus();
            _p1Cards = new FakePlayerCards(P1);
            _p2Cards = new FakePlayerCards(P2);
            _zones = new FakeContreCardZones();
            _zones.Set(P1, _p1Cards);
            _zones.Set(P2, _p2Cards);
            _reaction = new FakeReactionSnapshot();
            _playerService = Substitute.For<IPlayerService>();

            _registry = new ContreAbilityRegistry();
            ContreAbilityRegistrar.RegisterAll(_registry);

            _tracker = new ContreReactionTracker(_bus);
            _eligibility = new ContreEligibility(_zones, _playerService, _registry, new ContreAbilityResolver(), _reaction);
            _window = new ContreReactionWindowService(_bus, _zones, eligibility: _eligibility);
            _router = new ContreTriggerRouter(_bus, _window);
            _pending = new ContrePendingAction();
            _resolution = new ContreCardResolutionService(
                _bus, _zones, _playerService, _registry, new ContreAbilityResolver(), _reaction, _pending, _window);
            _attackGate = new AttackReactionGate(_bus, _window, _pending);

            _resolved.Clear();
            _opened.Clear();
            _closed.Clear();
            _bus.Subscribe<ContreCardResolvedEvent>(e => _resolved.Add(e));
            _bus.Subscribe<ContreReactionWindowOpenedEvent>(e => _opened.Add(e));
            _bus.Subscribe<ContreReactionWindowClosedEvent>(e => _closed.Add(e));
        }

        [TearDown]
        public void TearDown()
        {
            _resolution.Dispose();
            _window.Dispose();
            _router.Dispose();
            _tracker.Dispose();
        }

        private IInGameCard ContreCard(string title)
        {
            var card = Substitute.For<IInGameCard>();
            card.Title.Returns(title);
            card.Type.Returns(CardType.Contre);
            return card;
        }

        private IInGameInvocationCard Inv(string title, float atk = 1, float def = 1)
        {
            var card = Substitute.For<IInGameInvocationCard>();
            card.Title.Returns(title);
            card.Attack.Returns(atk);
            card.Defense.Returns(def);
            card.Type.Returns(CardType.Invocation);
            return card;
        }

        // What the components that put a card down do, before it leaves the hand
        private AttackOutcome? DeclarePlay(CardOwner actor, IInGameCard card)
        {
            AttackOutcome? outcome = null;
            _attackGate.DeclareCardPlayed(new ContreTriggerInfo { Actor = actor, PlayedCard = card }, o => outcome = o);
            return outcome;
        }

        // ============================================
        // FULL FLOW: Attack Declaration → Window → Resolution
        // ============================================

        [Test]
        public void FullFlow_AttackDeclared_P2PlaysSegpa_P1HasNoCounter_AttackCancelled()
        {
            // Setup: P1 attacks, P2 has "Classe de Segpa"
            var segpa = ContreCard("Classe de Segpa");
            _p2Cards.Hand.Add(segpa);

            // P1 declares attack (direct)
            var attacker = Inv("P1 Attacker", 5);
            _p1Cards.Field.Add(attacker);

            // AttackReactionGate declares attack
            bool callbackCalled = false;
            AttackOutcome? outcome = null;
            _attackGate.Declare(new ContreTriggerInfo
            {
                Kind = ContreTrigger.AttackDeclared,
                Actor = P1,
                Attacker = attacker,
                IsDirect = true
            }, o => { outcome = o; callbackCalled = true; });

            // Window should be open for P2
            Assert.IsTrue(_window.IsOpen);
            Assert.AreEqual(P2, _window.WaitingPlayer);
            Assert.AreEqual(1, _opened.Count);
            Assert.IsFalse(callbackCalled); // Waiting for window to close

            // P2 plays Segpa
            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = segpa, Owner = P2 });

            // Segpa resolves: cancels attack, ends attack phase
            Assert.IsTrue(_pending.Cancelled);
            Assert.IsTrue(_pending.EndAttackPhase);
            Assert.IsTrue(_p2Cards.Graveyard.Contains(segpa));

            // Window closes
            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _closed.Count);

            // Callback fires with cancelled outcome
            Assert.IsTrue(callbackCalled);
            Assert.IsNotNull(outcome);
            Assert.IsTrue(outcome.Value.Cancelled);
            Assert.IsTrue(outcome.Value.EndAttackPhase);
        }

        [Test]
        public void FullFlow_AttackDeclared_P2PlaysSegpa_P1AnswersWithClaquement_CounterCancelsSegpa()
        {
            var segpa = ContreCard("Classe de Segpa");
            var claquement = ContreCard("Claquement de doigts");
            _p2Cards.Hand.Add(segpa);
            _p1Cards.Hand.Add(claquement);

            var attacker = Inv("P1 Attacker", 5);
            _p1Cards.Field.Add(attacker);

            bool callbackCalled = false;
            _attackGate.Declare(new ContreTriggerInfo
            {
                Kind = ContreTrigger.AttackDeclared,
                Actor = P1,
                Attacker = attacker,
                IsDirect = true
            }, o => { callbackCalled = true; });

            // P2 plays Segpa
            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = segpa, Owner = P2 });

            // Window switches to P1 for counter
            Assert.IsTrue(_window.IsOpen);
            Assert.AreEqual(P1, _window.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.ContrePlayed, _window.CurrentTrigger.Kind);

            // P1 plays Claquement
            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = claquement, Owner = P1 });

            // Segpa cancelled (to graveyard), Claquement used (to graveyard)
            Assert.IsTrue(_p2Cards.Graveyard.Contains(segpa));
            Assert.IsTrue(_p1Cards.Graveyard.Contains(claquement));
            Assert.IsFalse(_pending.Cancelled); // Segpa cancelled, no effect

            // Window closes
            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _closed.Count);

            // Callback fires (attack not cancelled by Segpa since it was countered)
            Assert.IsTrue(callbackCalled);
        }

        [Test]
        public void FullFlow_CardPlayed_P2PlaysLeCancer_P1CardGoesToTheBin()
        {
            var played = Inv("Fresh Summon");
            _p1Cards.Hand.Add(played);
            var leCancer = ContreCard("Le cancer");
            _p2Cards.Hand.Add(leCancer);

            AttackOutcome? outcome = null;
            _attackGate.DeclareCardPlayed(new ContreTriggerInfo { Actor = P1, PlayedCard = played }, o => outcome = o);

            Assert.IsTrue(_window.IsOpen);
            Assert.AreEqual(P2, _window.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.CardPlayed, _window.CurrentTrigger.Kind);
            Assert.IsNull(outcome); // the card waits for the answer

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = leCancer, Owner = P2 });

            Assert.IsTrue(outcome.Value.Cancelled);
            Assert.IsFalse(_p1Cards.Hand.Contains(played));
            Assert.IsTrue(_p1Cards.Graveyard.Contains(played));
            Assert.IsTrue(_p2Cards.Graveyard.Contains(leCancer));

            Assert.AreEqual(1, _resolved.Count);
            Assert.AreEqual(ContreAbilityName.LeCancer, _resolved[0].Ability);
            Assert.IsTrue(_resolved[0].Executed);
        }

        [Test]
        public void FullFlow_PlayerDamaged_P2PlaysCependant_RegainsDoubleLife()
        {
            var cependant = ContreCard("Cependant !");
            _p2Cards.Hand.Add(cependant);

            _bus.Publish(new PlayerDamagedEvent { PlayerId = P2, Damage = 4f, HealthDamage = 4f });

            Assert.IsTrue(_window.IsOpen);
            Assert.AreEqual(P2, _window.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _window.CurrentTrigger.Kind);

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = cependant, Owner = P2 });

            _playerService.Received(1).ChangeHealth(P2, 8f); // Double the damage
            Assert.IsTrue(_p2Cards.Graveyard.Contains(cependant));
        }

        [Test]
        public void FullFlow_EndOfP1Turn_P2PlaysLeTripleDwa_RevivesThree()
        {
            var dead = new List<IInGameInvocationCard>();
            for (int i = 0; i < 4; i++)
            {
                dead.Add(Inv($"Dead {i}"));
                _p2Cards.Graveyard.Add(dead[i]);
            }
            _reaction.Died[P2] = dead;

            var tripleDwa = ContreCard("Le triple dwa");
            _p2Cards.Hand.Add(tripleDwa);

            bool callbackCalled = false;
            _attackGate.DeclareEndOfTurn(P1, () => callbackCalled = true);

            Assert.IsTrue(_window.IsOpen);
            Assert.AreEqual(P2, _window.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.EndOfTurn, _window.CurrentTrigger.Kind);

            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = tripleDwa, Owner = P2 });

            Assert.AreEqual(3, _p2Cards.Field.Count);
            Assert.AreEqual(2, _p2Cards.Graveyard.Count); // one invocation left + Le triple dwa
            Assert.IsTrue(_p2Cards.Graveyard.Contains(tripleDwa));
            Assert.IsTrue(callbackCalled);
        }

        [Test]
        public void EndOfTurn_TheActivePlayerIsNotOfferedLeTripleDwa()
        {
            var dead = Inv("Dead");
            _p1Cards.Graveyard.Add(dead);
            _reaction.Died[P1] = new List<IInGameInvocationCard> { dead };
            _p1Cards.Hand.Add(ContreCard("Le triple dwa"));

            bool callbackCalled = false;
            _attackGate.DeclareEndOfTurn(P1, () => callbackCalled = true);

            Assert.IsFalse(_window.IsOpen);
            Assert.IsTrue(callbackCalled);
        }

        // ============================================
        // CHAIN: Contre vs Contre
        // ============================================

        [Test]
        public void Chain_P1Attacks_P2Segpa_P1Steelbook_P2Passes_SegpaResolves()
        {
            var segpa = ContreCard("Classe de Segpa");
            var steelbook = ContreCard("Steelbook vide");
            _p2Cards.Hand.Add(segpa);
            _p1Cards.Hand.Add(steelbook);

            var attacker = Inv("Attacker", 5);
            _p1Cards.Field.Add(attacker);

            bool callbackCalled = false;
            _attackGate.Declare(new ContreTriggerInfo
            {
                Kind = ContreTrigger.AttackDeclared,
                Actor = P1,
                Attacker = attacker,
                IsDirect = true
            }, o => callbackCalled = true);

            // P2 plays Segpa
            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = segpa, Owner = P2 });

            // Window switches to P1
            Assert.AreEqual(P1, _window.WaitingPlayer);

            // P1 plays Steelbook (counters Segpa)
            _bus.Publish(new ContreCardPlayRequestedEvent { ContreCard = steelbook, Owner = P1 });

            // Segpa goes to P2's deck (Steelbook effect)
            Assert.IsTrue(_p2Cards.Deck.Contains(segpa));
            Assert.IsTrue(_p1Cards.Graveyard.Contains(steelbook));
            Assert.IsFalse(_pending.Cancelled);

            // Window closes (Steelbook resolved, no more chain)
            Assert.IsFalse(_window.IsOpen);

            // P2's turn to respond to Steelbook? No - Steelbook is a counter-counter,
            // chain ends here. But wait - the chain should allow P2 to counter Steelbook...
            // Actually, only Claquement/Steelbook can counter. P2 has no more cards.
            // Window closes, Segpa was countered so it doesn't resolve.

            Assert.IsTrue(callbackCalled);
        }

        // ============================================
        // FIZZLE CASES
        // ============================================

        [Test]
        public void Fizzle_CrotteDeNezPlaysWhenNoSummonsRecorded_CardNotOffered()
        {
            // Test that window doesn't open when no cards are eligible
            var crotte = ContreCard("Crotte de nez");
            _p2Cards.Hand.Add(crotte);

            // P1 plays an Effect card (not an invocation), so no summons recorded
            // Crotte de nez requires opponent to have summoned invocations to be eligible
            DeclarePlay(P1, Substitute.For<IInGameEffectCard>());

            // Window should NOT open because no Contre cards are eligible
            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(0, _opened.Count);
        }

        [Test]
        public void Fizzle_RepopPlaysWhenNoGraveyardInvocations_CardNotOffered()
        {
            // Test that Repop is not offered when owner has no graveyard invocations
            var repop = ContreCard("Repop");
            _p2Cards.Hand.Add(repop);

            // P1's card dies, triggering CardDied event
            _bus.Publish(new CardDiedEvent { Owner = P1 });

            // Window should NOT open because Repop requires owner to have graveyard invocations
            Assert.IsFalse(_window.IsOpen);
        }

        [Test]
        public void Eligibility_LeCancer_NotEligibleWhenTheCardBeingPlayedIsNotAnInvocation()
        {
            _p2Cards.Hand.Add(ContreCard("Le cancer"));

            var outcome = DeclarePlay(P1, Substitute.For<IInGameEffectCard>());

            Assert.IsFalse(_window.IsOpen);
            Assert.IsFalse(outcome.Value.Cancelled);
        }

        // ============================================
        // DEFENSIVE CLOSE
        // ============================================

        [Test]
        public void DefensiveClose_PhaseChange_ClosesWindow()
        {
            var card = ContreCard("Crotte de nez");
            _p2Cards.Hand.Add(card);

            DeclarePlay(P1, Inv("Test"));
            Assert.IsTrue(_window.IsOpen);

            _bus.Publish(new PhaseChangedEvent { OldPhase = Phase.Choose, NewPhase = Phase.Attack, TurnNumber = 1 });

            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _closed.Count);
        }

        [Test]
        public void DefensiveClose_TurnStart_ClosesWindow()
        {
            var card = ContreCard("Crotte de nez");
            _p2Cards.Hand.Add(card);

            DeclarePlay(P1, Inv("Test"));
            Assert.IsTrue(_window.IsOpen);

            _bus.Publish(new TurnStartEvent { CurrentPlayer = P1, TurnNumber = 2 });

            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _closed.Count);
        }

        // ============================================
        // MULTIPLE TRIGGERS - One Window After The Other
        // ============================================

        [Test]
        public void MultipleTriggers_WhileWindowOpen_WaitForItsClose()
        {
            var card = ContreCard("Crotte de nez");
            _p2Cards.Hand.Add(card);

            DeclarePlay(P1, Inv("Test"));
            Assert.IsTrue(_window.IsOpen);
            Assert.AreEqual(ContreTrigger.CardPlayed, _window.CurrentTrigger.Kind);

            // Second trigger while window open
            _p2Cards.Hand.Add(ContreCard("Cependant !")); // playable on the second trigger
            _bus.Publish(new PlayerDamagedEvent { PlayerId = P2, Damage = 3f, HealthDamage = 3f });

            // Window unchanged
            Assert.IsTrue(_window.IsOpen);
            Assert.AreEqual(ContreTrigger.CardPlayed, _window.CurrentTrigger.Kind);
            Assert.AreEqual(1, _opened.Count); // Only one opened event

            _window.Close();
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _window.CurrentTrigger.Kind);
            Assert.AreEqual(2, _opened.Count);
        }

        // ============================================
        // ELIGIBILITY INTEGRATION
        // ============================================

        [Test]
        public void Eligibility_OnlyOffersCardsMatchingTrigger()
        {
            var crotte = ContreCard("Crotte de nez"); // CardPlayed trigger
            var segpa = ContreCard("Classe de Segpa"); // AttackDeclared trigger
            _p2Cards.Hand.Add(crotte);
            _p2Cards.Hand.Add(segpa);

            // CardPlayed trigger -> only Crotte eligible
            DeclarePlay(P1, Inv("Test"));

            Assert.IsTrue(_window.IsOpen);
            CollectionAssert.AreEqual(new[] { crotte }, _window.EligibleCards);

            _window.Close();

            // AttackDeclared trigger -> only Segpa eligible
            var attacker = Inv("Attacker");
            _p1Cards.Field.Add(attacker);
            _attackGate.Declare(new ContreTriggerInfo
            {
                Kind = ContreTrigger.AttackDeclared,
                Actor = P1,
                Attacker = attacker,
                IsDirect = true
            }, _ => { });

            CollectionAssert.AreEqual(new[] { segpa }, _window.EligibleCards);
        }

        // ============================================
        // DISABLED WINDOW (Tutorial)
        // ============================================

        [Test]
        public void DisabledWindow_NeverOpens()
        {
            // Create a separate bus and zones so we don't affect the main test window
            var isolatedBus = new FakeEventBus();
            var isolatedP1Cards = new FakePlayerCards(P1);
            var isolatedP2Cards = new FakePlayerCards(P2);
            var isolatedZones = new FakeContreCardZones();
            var isolatedReaction = new FakeReactionSnapshot();
            
            isolatedZones.Set(P1, isolatedP1Cards);
            isolatedZones.Set(P2, isolatedP2Cards);
            
            // Create isolated eligibility for the disabled window test
            var isolatedEligibility = new ContreEligibility(
                isolatedZones, _playerService, _registry, new ContreAbilityResolver(), isolatedReaction);

            var disabledWindow = new ContreReactionWindowService(isolatedBus, isolatedZones, accepts: _ => false, isolatedEligibility);
            var disabledRouter = new ContreTriggerRouter(isolatedBus, disabledWindow);

            var card = ContreCard("Crotte de nez");
            isolatedP2Cards.Hand.Add(card);

            var passed = false;
            var gate = new AttackReactionGate(isolatedBus, disabledWindow, new ContrePendingAction());
            gate.DeclareCardPlayed(new ContreTriggerInfo { Actor = P1, PlayedCard = Inv("Test") }, _ => passed = true);
            Assert.IsTrue(passed);

            Assert.IsFalse(disabledWindow.IsOpen);
            
            disabledWindow.Dispose();
            disabledRouter.Dispose();
        }
    }
}