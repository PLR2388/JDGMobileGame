using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.CardRules;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using NUnit.Framework;
using Services;
using UnityEngine;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// Each of the 22 Contre cards played on its trigger in a game of CardRuleGame, with the Contre services and the real
    /// board adapter of the game scene. One test per card at least, named after its <see cref="ContreAbilityName"/>.
    /// The expected effects are those of docs/features/contre-hot-seat.md, table "The 22 cards".
    /// </summary>
    [TestFixture]
    public class ContreCardsTests
    {
        private const string Seb = "Seb Du Grenier";         // 3/3
        private const string Jdg = "Joueur Du Grenier";      // 3/3
        private const string Karim = "Karim";                // 2.5/2.5
        private const string Voisin = "Le voisin";           // 1.5/2
        private const string JeuPourri = "Jeu pourri";       // 1.5/3.5, no ability
        private const string Papy = "Papy Grenier";          // 4/2
        private const string Remi = "Rémi";                  // 3/2
        private const string Effect = "Faux raccord";        // a shiny effect card: takes a field card of the deck
        private const string Damage = "Bolossage gratuit";   // 2.5 life per invocation of the player who puts it down
        private const string Feather = "Plume de phénix";    // special summons an invocation of the yellow bin
        private const string Rice = "Petite portion de « riz »"; // the invocations of its owner attack twice this turn
        private const string Seals = "Sceaux magiques";      // three shields, with no invocation on the board of its owner
        private const string Scar = "Cicatrice maudite";     // the invocations of the opponent cannot attack in the turn they are invoked
        private const string Cassette = "Cassette VHS";      // 0.25 attack for each card in the hand

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private CardRuleGame _game;
        private IEventBus _bus;
        private ContreReactionTracker _tracker;
        private ContreReactionWindowService _window;
        private ContreCardResolutionService _resolution;
        private ContreTriggerRouter _router;
        private AttackReactionGate _gate;
        private ContreBoardAdapter _board;
        private readonly List<ContreCardResolvedEvent> _resolved = new List<ContreCardResolvedEvent>();
        private readonly List<IDisposable> _subscriptions = new List<IDisposable>();
        private int _opened;

        [OneTimeSetUp]
        public void CreateGame() => _game = new CardRuleGame();

        [OneTimeTearDown]
        public void DisposeGame() => _game.Dispose();

        // What GameSceneScope builds, one stack per test
        [SetUp]
        public void BuildContre()
        {
            _resolved.Clear();
            _opened = 0;
            _bus = _game.Resolve<IEventBus>();
            var players = _game.Resolve<IPlayerService>();
            var collections = _game.Resolve<ICardCollectionService>();
            var zones = new ContreCardZonesAdapter(collections);
            _board = new ContreBoardAdapter(collections, (EffectCardScreen)_game.Resolve<IEffectCardScreen>(),
                _game.Resolve<CombatService>(), _bus);
            var registry = new ContreAbilityRegistry();
            ContreAbilityRegistrar.RegisterAll(registry);
            var resolver = new ContreAbilityResolver();
            _tracker = new ContreReactionTracker(_bus);
            var eligibility = new ContreEligibility(zones, players, registry, resolver, _tracker, _board);
            var pending = new ContrePendingAction();
            _window = new ContreReactionWindowService(_bus, zones, eligibility: eligibility);
            _resolution = new ContreCardResolutionService(_bus, zones, players, registry, resolver, _tracker, pending, _window, _board);
            _gate = new AttackReactionGate(_bus, _window, pending);
            _router = new ContreTriggerRouter(_bus, _window);
            _subscriptions.Add(_bus.Subscribe<ContreCardResolvedEvent>(e => _resolved.Add(e)));
            _subscriptions.Add(_bus.Subscribe<ContreReactionWindowOpenedEvent>(_ => _opened++));
            foreach (var made in Field<List<GameObject>>(_game, "_objects"))
                foreach (var component in made.GetComponents<MonoBehaviour>())
                    component.GetType().GetMethod("SetReactionGate")?.Invoke(component, new object[] { _gate });
        }

        [TearDown]
        public void DisposeContre()
        {
            foreach (var subscription in _subscriptions) subscription.Dispose();
            _subscriptions.Clear();
            _resolution.Dispose();
            _window.Dispose();
            _router.Dispose();
            _tracker.Dispose();
            _gate.Dispose();
            _board.Dispose();
            CollectionAssert.IsEmpty(_game.Errors);
        }

        // ---- the guard --------------------------------------------------------------------------------------------

        [Test]
        public void EveryContreCardHasATestNamedAfterIt()
        {
            var tests = GetType().GetMethods()
                .Where(method => method.GetCustomAttribute<TestAttribute>() != null)
                .Select(method => method.Name)
                .ToList();
            var missing = Enum.GetValues(typeof(ContreAbilityName)).Cast<ContreAbilityName>()
                .Where(name => name != ContreAbilityName.None)
                .Where(name => !tests.Any(test => test.StartsWith(name + "_", StringComparison.Ordinal)))
                .ToList();

            CollectionAssert.IsEmpty(missing);
        }

        // ---- attack declared --------------------------------------------------------------------------------------

        [Test]
        public void CanardSignal_DirectAttackOnEmptyBoard_AnInvocationOfTheDeckTakesIt()
        {
            StartTurnThree(Of(Seb), Of("Canard-signal", Karim, Effect, "Slime", Voisin, Jdg, Papy, Remi));
            Board(1, Seb);
            var chosen = InDeck(2, Remi);
            UnityEngine.Random.InitState(1);
            var unshuffled = _game.Pile(2).Where(title => title != Remi).ToArray();
            var played = 0;
            _subscriptions.Add(_bus.Subscribe<CardPlayedEvent>(_ => played++));

            var outcome = DeclareAttack(Seb, null);
            var card = Play("Canard-signal", chosen);

            Resolved(card);
            CollectionAssert.AreEqual(Of(Remi), _game.Invocations(2));
            CollectionAssert.DoesNotContain(_game.Pile(2), Remi);
            Assert.AreSame(chosen, outcome().RedirectTarget);
            Assert.IsFalse(outcome().Cancelled);
            CollectionAssert.AreEquivalent(unshuffled, _game.Pile(2));
            CollectionAssert.AreNotEqual(unshuffled, _game.Pile(2), "deck shuffled");
            Assert.AreEqual(1, _opened, "no window for the special summon");
            Assert.AreEqual(0, played, "a special summon is not a card played");
            CollectionAssert.Contains(_game.YellowBin(2), "Canard-signal");
        }

        [Test]
        public void Assist_TheAttackedInvocationGoesBackToHandAndTheChosenOneTakesTheAttack()
        {
            StartTurnThree(Of(Seb), Of("Assist' !", Voisin, Papy, Karim));
            Board(1, Seb);
            Board(2, Karim);
            var chosen = InHand(2, Papy);

            var outcome = DeclareAttack(Seb, Karim);
            var card = Play("Assist' !", chosen);

            Resolved(card);
            CollectionAssert.Contains(_game.Hand(2), Karim);
            CollectionAssert.AreEqual(Of(Papy), _game.Invocations(2));
            Assert.AreSame(chosen, outcome().RedirectTarget);
            CollectionAssert.Contains(_game.YellowBin(2), "Assist' !");
        }

        [Test]
        public void ClasseDeSegpa_CancelsTheAttackAndEndsTheAttackPhase()
        {
            StartTurnThree(Of(Seb), Of("Classe de Segpa"));
            Board(1, Seb);

            var outcome = DeclareAttack(Seb, null);
            var card = Play("Classe de Segpa");

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled);
            Assert.IsTrue(outcome().EndAttackPhase);
            CollectionAssert.Contains(_game.YellowBin(2), "Classe de Segpa");
        }

        [Test]
        public void HitboxBuguee_CancelsTheAttackAndTheAttackingPlayerLosesItsAttack()
        {
            StartTurnThree(Of(Seb), Of("Hitbox buguée"));
            Board(1, Seb);

            var outcome = DeclareAttack(Seb, null);
            var card = Play("Hitbox buguée");

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled);
            Assert.IsFalse(outcome().EndAttackPhase);
            Assert.AreEqual(27f, _game.Life(1));
            Assert.AreEqual(30f, _game.Life(2));
            CollectionAssert.Contains(_game.YellowBin(2), "Hitbox buguée");
        }

        [Test]
        public void ReversDuDroit_CancelsTheAttackAndTheAttackingPlayerLosesTwiceItsAttack()
        {
            StartTurnThree(Of(Seb), Of("Revers du droit"));
            Board(1, Seb);

            var outcome = DeclareAttack(Seb, null);
            var card = Play("Revers du droit");

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled);
            Assert.AreEqual(24f, _game.Life(1)); // open question 7: the player loses the life
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(2), "Revers du droit");
        }

        [Test]
        public void EtouffeSousLesJeuxDeMerde_DiscardsTheChosenCardAndDestroysTheAttacker()
        {
            const string etouffe = "Étouffé sous les jeux de merde";
            StartTurnThree(Of(Seb), Of(etouffe, Karim, Voisin));
            Board(1, Seb);
            var discard = InHand(2, Voisin);

            var outcome = DeclareAttack(Seb, null);
            var card = Play(etouffe, discard);

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled);
            CollectionAssert.Contains(_game.YellowBin(1), Seb);
            CollectionAssert.Contains(_game.YellowBin(2), Voisin);
            CollectionAssert.Contains(_game.YellowBin(2), etouffe);
            CollectionAssert.Contains(_game.Hand(2), Karim);
        }

        [Test]
        public void SalutMetalleux_TheAttackerChangesSideUntilTheEndOfItsNewHoldersTurn()
        {
            StartTurnThree(Of(Seb), Of("Salut métalleux", Karim));
            Board(1, Seb);
            Board(2, Karim);

            var outcome = DeclareAttack(Seb, Karim);
            var card = Play("Salut métalleux");

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled);
            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.AreEquivalent(Of(Karim, Seb), _game.Invocations(2));

            _game.EndTurn();
            CollectionAssert.Contains(_game.Invocations(2), Seb, "held during the new holder's turn");
            _game.NextPhase();
            Assert.IsTrue(_game.CanAttack(Seb), "the new holder can attack with it");

            _game.EndTurn();
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            CollectionAssert.DoesNotContain(_game.Invocations(2), Seb);
        }

        [Test]
        public void SalutMetalleux_OwnerBoardFullAtTheEndOfTheControl_TheInvocationGoesToHand()
        {
            StartTurnThree(Of(Seb, Jdg, Voisin, JeuPourri, Remi), Of("Salut métalleux", Karim));
            Board(1, Seb);
            Board(2, Karim);
            DeclareAttack(Seb, Karim);
            Play("Salut métalleux");
            Board(1, Jdg, Voisin, JeuPourri, Remi);

            _game.EndTurn();
            _game.EndTurn();

            CollectionAssert.Contains(_game.Hand(1), Seb); // open question 8
            Assert.AreEqual(4, _game.Invocations(1).Length);
            CollectionAssert.DoesNotContain(_game.Invocations(2), Seb);
        }

        [Test]
        public void Kenavo_TheChosenInvocationKillsTheAttacker_TheAttackIsCancelledAndTheLifeIsLost()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Karim, Papy));
            Board(1, Seb);
            Board(2, Karim, Papy);

            var outcome = DeclareAttack(Seb, Karim);
            var card = Play("Kenavo !", OnBoard(2, Papy));

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled);
            CollectionAssert.Contains(_game.YellowBin(1), Seb);
            Assert.AreEqual(29f, _game.Life(1)); // 4 against 3
            CollectionAssert.AreEquivalent(Of(Karim, Papy), _game.Invocations(2));
            CollectionAssert.Contains(_game.YellowBin(2), "Kenavo !");
        }

        [Test]
        public void Kenavo_TheAttackerSurvives_TheAttackGoesOn()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Karim, Voisin));
            Board(1, Seb);
            Board(2, Karim, Voisin);

            var outcome = DeclareAttack(Seb, Karim);
            var card = Play("Kenavo !", OnBoard(2, Voisin));

            Resolved(card);
            Assert.IsFalse(outcome().Cancelled);
            CollectionAssert.Contains(_game.YellowBin(2), Voisin);
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            Assert.AreEqual(28.5f, _game.Life(2)); // 1.5 against 3
        }

        [Test]
        public void Kenavo_AnInvocationForbiddenToAttackMayStrike()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Papy));
            Board(1, Seb);
            Board(2, Papy);
            OnBoard(2, Papy).BlockAttack();

            var outcome = DeclareAttack(Seb, Papy);
            var card = Play("Kenavo !", OnBoard(2, Papy));

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled); // open question 9
        }

        [Test]
        public void Kenavo_AnInvocationLockedForTheDuelCannotBeChosen()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Papy, Voisin));
            Board(1, Seb);
            Board(2, Papy, Voisin);
            _board.LockAttackForDuel(OnBoard(2, Papy)); // Écran de fin nul

            DeclareAttack(Seb, Papy);
            var card = Play("Kenavo !", OnBoard(2, Papy));

            Resolved(card);
            CollectionAssert.AreEqual(Of(Papy), _game.Invocations(2), "the other one struck");
            CollectionAssert.Contains(_game.YellowBin(2), Voisin);
        }

        [Test]
        public void NotOffered_KenavoWhenTheOnlyInvocationIsLockedForTheDuel()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Papy));
            Board(1, Seb);
            Board(2, Papy);
            _board.LockAttackForDuel(OnBoard(2, Papy));

            DeclareAttack(Seb, Papy);

            Assert.IsFalse(_window.IsOpen);
        }

        [Test]
        public void Kenavo_TheCardPlayedIsNotCountedInTheHandByCassetteVhs()
        {
            _game.Start(Of(Seb), Of("Kenavo !", Karim, Cassette));
            _game.EndTurn();
            Board(2, Karim);
            Assert.IsTrue(_game.Equip(Cassette, 2, Karim), "equip");
            _game.EndTurn();
            Board(1, Seb);

            DeclareAttack(Seb, Karim);
            var card = Play("Kenavo !", OnBoard(2, Karim));

            Resolved(card);
            Assert.AreEqual(3, _game.Hand(2).Length, "setup: hand without Kenavo !");
            Assert.AreEqual(29.75f, _game.Life(1)); // 2.5 and 3 x 0.25 against 3
            Assert.AreEqual(1, _game.YellowBin(2).Count(title => title == "Kenavo !"));
        }

        // ---- card played ------------------------------------------------------------------------------------------

        [Test]
        public void LeCancer_TheInvocationBeingPlayedGoesToItsOwnersBin()
        {
            _game.Start(Of(JeuPourri), Of("Le cancer"));

            PutDown(JeuPourri);
            var card = Play("Le cancer");

            Resolved(card);
            CollectionAssert.Contains(_game.YellowBin(1), JeuPourri);
            CollectionAssert.IsEmpty(_game.Invocations(1));
            Assert.AreEqual(0, _tracker.InvocationsSummonedThisTurn(CardOwner.Player1));
            CollectionAssert.Contains(_game.YellowBin(2), "Le cancer");
        }

        [Test]
        public void ClochetteDe10Grammes_TheInvocationWithAnAbilityBeingPlayedGoesToTheBin()
        {
            _game.Start(Of(Voisin), Of("Clochette de 10 grammes"));

            PutDown(Voisin);
            var card = Play("Clochette de 10 grammes");

            Resolved(card);
            CollectionAssert.Contains(_game.YellowBin(1), Voisin);
            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(2), "Clochette de 10 grammes");
        }

        [TestCase(JeuPourri)]
        [TestCase(Karim)] // its asset names the ability that does nothing
        public void NotOffered_ClochetteForAnInvocationWithoutAbility(string plain)
        {
            _game.Start(Of(plain), Of("Clochette de 10 grammes"));

            PutDown(plain);

            Assert.IsFalse(_window.IsOpen);
            CollectionAssert.AreEqual(Of(plain), _game.Invocations(1));
        }

        [Test]
        public void CrotteDeNez_ThreeLifePerInvocationOfTheTurn_AndTheCardIsPlayed()
        {
            _game.Start(Of(JeuPourri, Karim), Of("Crotte de nez"));
            PutDown(JeuPourri);
            _window.Close(); // "Passer"

            PutDown(Karim);
            var card = Play("Crotte de nez");

            Resolved(card);
            Assert.AreEqual(24f, _game.Life(1));
            CollectionAssert.AreEquivalent(Of(JeuPourri, Karim), _game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(2), "Crotte de nez");
        }

        [Test]
        public void MauvaiseTraduction_TheEffectCardDoesNotActAndGoesToTheBin()
        {
            _game.Start(Of(Damage, Karim), Of("Mauvaise traduction"));
            Board(1, Karim);

            PutDown(Damage);
            var card = Play("Mauvaise traduction");

            Resolved(card);
            Assert.AreEqual(30f, _game.Life(2), "the effect did not act");
            CollectionAssert.Contains(_game.YellowBin(1), Damage);
            CollectionAssert.IsEmpty(_game.EffectCards(1));
            CollectionAssert.IsEmpty(_tracker.CardsPlayedThisTurn(CardOwner.Player1));
            CollectionAssert.Contains(_game.YellowBin(2), "Mauvaise traduction");
        }

        [Test]
        public void Passed_TheEffectCardActs()
        {
            _game.Start(Of(Damage, Karim), Of("Mauvaise traduction"));
            Board(1, Karim);
            PutDown(Damage);

            _window.Close();

            Assert.Less(_game.Life(2), 30f);
            CollectionAssert.AreEqual(Of(Damage), _game.EffectCards(1));
        }

        [Test]
        public void Slime_TheCardStaysInHandAndCannotBePlayedBeforeTheNextTurn()
        {
            _game.Start(Of(Karim), Of("Slime"));
            var stopped = InHand(1, Karim);

            PutDown(Karim);
            var card = Play("Slime");

            Resolved(card);
            CollectionAssert.Contains(_game.Hand(1), Karim);
            CollectionAssert.IsEmpty(_game.Invocations(1));
            Assert.AreEqual(0, _tracker.InvocationsSummonedThisTurn(CardOwner.Player1));
            Assert.IsTrue(_board.IsPlayForbidden(stopped));
            CollectionAssert.Contains(_game.YellowBin(2), "Slime");

            _game.EndTurn();
            Assert.IsFalse(_board.IsPlayForbidden(stopped));
        }

        [Test]
        public void InjonctionDuTribunal_DiscardsTheChosenCardAndTheShinyCardGoesToTheBin()
        {
            _game.Start(Of(Effect), Of("Injonction du tribunal", Karim, Voisin));
            var discard = InHand(2, Voisin);

            PutDown(Effect);
            var card = Play("Injonction du tribunal", discard);

            Resolved(card);
            CollectionAssert.Contains(_game.YellowBin(1), Effect);
            CollectionAssert.IsEmpty(_game.EffectCards(1));
            Assert.IsNull(_game.FieldCard(1), "the effect did not act");
            CollectionAssert.IsEmpty(_tracker.CardsPlayedThisTurn(CardOwner.Player1));
            CollectionAssert.Contains(_game.YellowBin(2), Voisin);
            CollectionAssert.Contains(_game.Hand(2), Karim);
            CollectionAssert.Contains(_game.YellowBin(2), "Injonction du tribunal");
        }

        // ---- after a fight, a death, a loss of life ---------------------------------------------------------------

        [Test]
        public void DanseDeLaVictoire_TheWinnerFightsItsAlliesInOrderUntilItDies_NobodyLosesLife()
        {
            StartTurnThree(Of(Seb, Karim, JeuPourri, Voisin), Of("Danse de la victoire", Remi));
            Board(1, Seb, Karim, JeuPourri, Voisin);
            Board(2, Remi);

            Attack(Seb, Remi); // 3 against 2
            var life = _game.Life(1);
            var card = Play("Danse de la victoire");

            Resolved(card);
            CollectionAssert.AreEquivalent(Of(Seb, Karim), _game.YellowBin(1));
            CollectionAssert.AreEquivalent(Of(JeuPourri, Voisin), _game.Invocations(1));
            Assert.AreEqual(life, _game.Life(1)); // open question 1
            CollectionAssert.Contains(_game.YellowBin(2), "Danse de la victoire");
        }

        [Test]
        public void EcranDeFinNul_TheWinnerNeverAttacksAgain()
        {
            StartTurnThree(Of(Seb, Jdg), Of("Écran de fin nul", Remi));
            Board(1, Seb, Jdg);
            Board(2, Remi);

            Attack(Seb, Remi);
            var card = Play("Écran de fin nul");

            Resolved(card);
            CollectionAssert.Contains(_game.YellowBin(2), "Écran de fin nul");
            _game.EndTurn();
            _game.EndTurn();
            _game.NextPhase();
            Assert.AreEqual("Attack", _game.Phase);
            Assert.IsFalse(_game.CanAttack(Seb));
            Assert.IsTrue(_game.CanAttack(Jdg), "only the winner is locked");

            // Even after it left the board
            var winner = OnBoard(1, Seb);
            _board.ReturnToHand(winner);
            Cards(1).HandCards.Remove(winner);
            Cards(1).InvocationCards.Add(winner);
            Assert.IsFalse(_game.CanAttack(Seb));
        }

        [Test]
        public void Repop_TheInvocationThatJustDiedComesBack()
        {
            StartTurnThree(Of(Seb), Of("Repop", Karim));
            Board(1, Seb);
            Board(2, Karim);

            Attack(Seb, Karim);
            var card = Play("Repop");

            Resolved(card);
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(2));
            CollectionAssert.DoesNotContain(_game.YellowBin(2), Karim);
            CollectionAssert.Contains(_game.YellowBin(2), "Repop");
        }

        [Test]
        public void Repop_UnderCicatriceMaudite_TheInvocationAttacksInTheNextTurnOfItsOwner()
        {
            StartTurnThree(Of(Seb, Scar), Of("Repop", Karim, JeuPourri));
            Board(1, Seb);
            Assert.IsTrue(_game.PutDown(Scar), "equip");
            Board(2, Karim);
            Attack(Seb, Karim);

            var card = Play("Repop");

            Resolved(card);
            _game.EndTurn();
            PutDown(JeuPourri);
            _game.NextPhase();
            Assert.IsTrue(_game.CanAttack(Karim), "it was not invoked in this turn");
            Assert.IsFalse(_game.CanAttack(JeuPourri), "this one was");
        }

        [Test]
        public void OneFight_EachTriggerIsOfferedInTurn_PassedOrPlayed()
        {
            StartTurnThree(Of(Seb), Of("Repop", "Cependant !", "Écran de fin nul", Karim));
            Board(1, Seb);
            Board(2, Karim);
            _game.Resolve<IPlayerService>().SetHealth(CardOwner.Player2, 20f);

            Attack(Seb, Karim);
            Assert.AreEqual(ContreTrigger.CardDied, _window.CurrentTrigger.Kind);
            _window.Close(); // "Passer"
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _window.CurrentTrigger.Kind);
            Play("Cependant !");
            Assert.AreEqual(20.5f, _game.Life(2)); // 3 against 2.5
            Assert.AreEqual(ContreTrigger.AttackResolved, _window.CurrentTrigger.Kind);
            var card = Play("Écran de fin nul");

            Resolved(card);
            Assert.AreEqual(3, _opened);
            Assert.IsTrue(OnBoard(1, Seb).AttackLockedForDuel);
            CollectionAssert.Contains(_game.Hand(2), "Repop");
        }

        [Test]
        public void PhaseChangeUnderAWindow_TheTriggersThatWaitAreDropped()
        {
            StartTurnThree(Of(Seb), Of("Repop", "Écran de fin nul", Karim));
            Board(1, Seb);
            Board(2, Karim);
            Attack(Seb, Karim);

            _game.NextPhase();

            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, _opened);
        }

        [Test]
        public void InvocationDiscardedByItsOwnContre_DoesNotOfferRepop()
        {
            const string etouffe = "Étouffé sous les jeux de merde";
            StartTurnThree(Of(Seb), Of(etouffe, "Repop", Karim));
            Board(1, Seb);

            DeclareAttack(Seb, null);
            var card = Play(etouffe, InHand(2, Karim));

            Resolved(card);
            CollectionAssert.Contains(_game.YellowBin(2), Karim);
            Assert.AreEqual(1, _opened);
        }

        [Test]
        public void Cependant_TwiceTheLifeJustLostIsAdded()
        {
            StartTurnThree(Of(Seb), Of("Cependant !"));
            Board(1, Seb);
            _game.Resolve<IPlayerService>().ChangeHealth(CardOwner.Player2, -10);
            _window.Close(); // "Passer" on that first loss

            Attack(Seb, "Player");
            Assert.AreEqual(17f, _game.Life(2));
            var card = Play("Cependant !");

            Resolved(card);
            Assert.AreEqual(23f, _game.Life(2));
            CollectionAssert.Contains(_game.YellowBin(2), "Cependant !");
        }

        [Test]
        public void SauvegardeEffacee_GivesTheLifeBackAndRemovesTheCardsPlayedThisTurn()
        {
            StartTurnThree(Of(Seb, Karim, "Main bionique"), Of("Sauvegarde effacée"));
            Board(1, Seb);
            PutDown(Karim);
            PutDown("Main bionique");

            Attack(Seb, "Player");
            var card = Play("Sauvegarde effacée");

            Resolved(card);
            Assert.AreEqual(30f, _game.Life(2));
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1), "only the cards of this turn leave");
            CollectionAssert.Contains(_game.YellowBin(1), Karim);
            CollectionAssert.Contains(_game.YellowBin(1), "Main bionique");
            CollectionAssert.Contains(_game.YellowBin(2), "Sauvegarde effacée");
        }

        [Test]
        public void SauvegardeEffacee_RemovesPetitePortionDeRiz_TheAttackNotUsedYetIsLost()
        {
            StartTurnThree(Of(Seb, Jdg, Rice), Of("Sauvegarde effacée"));
            Board(1, Seb, Jdg);
            PutDown(Rice);

            Attack(Seb, "Player");
            var card = Play("Sauvegarde effacée");

            Resolved(card);
            CollectionAssert.Contains(_game.YellowBin(1), Rice);
            Assert.IsFalse(_game.CanAttack(Seb), "it has attacked once");
            Attack(Jdg, "Player");
            Assert.IsFalse(_game.CanAttack(Jdg), "one attack left, not two");
        }

        [Test]
        public void SauvegardeEffacee_RemovesSceauxMagiques_TheShieldsLeaveWithTheCard()
        {
            StartTurnThree(Of(Seb, Seals), Of("Sauvegarde effacée"));
            PutDown(Seals);
            var players = _game.Resolve<IPlayerService>();
            Assert.AreEqual(3, players.GetPlayerState(CardOwner.Player1).ShieldCount, "setup: shields");
            Board(1, Seb);

            Attack(Seb, "Player");
            var card = Play("Sauvegarde effacée");

            Resolved(card);
            CollectionAssert.Contains(_game.YellowBin(1), Seals);
            Assert.AreEqual(0, players.GetPlayerState(CardOwner.Player1).ShieldCount);
        }

        [Test]
        public void SauvegardeEffacee_ATurboCradozaureOfAnEarlierTurnSavesItsInvocation()
        {
            StartTurnThree(Of(Seb, Karim, "Turbo Cradozaure"), Of("Sauvegarde effacée"));
            Board(1, Seb);
            Assert.IsTrue(_game.PutDown("Turbo Cradozaure"), "equip");
            _game.EndTurn();
            _game.EndTurn();
            PutDown(Karim);
            var saved = OnBoard(1, Karim);
            var turbo = OnBoard(1, Seb).EquipmentCard;
            Assert.IsNotNull(turbo);
            OnBoard(1, Seb).EquipmentCard = null; // moved by hand onto an invocation of this turn
            saved.EquipmentCard = turbo;

            Attack(Seb, "Player");
            var card = Play("Sauvegarde effacée");

            Resolved(card);
            Assert.AreEqual(30f, _game.Life(2));
            CollectionAssert.Contains(_game.Invocations(1), Karim); // open question 5
            Assert.IsNull(_game.EquipmentOf(1, Karim));
            CollectionAssert.Contains(_game.YellowBin(1), "Turbo Cradozaure");
        }

        // ---- end of turn ------------------------------------------------------------------------------------------

        [Test]
        public void LeTripleDwa_TheChosenInvocationDeadThisTurnComesBackWhenThereIsOneSlot()
        {
            StartTurnThree(Of(Seb, Jdg, Papy), Of("Le triple dwa", Karim, Voisin, Remi, JeuPourri, Jdg, Seb, Papy));
            Board(1, Seb, Jdg, Papy);
            Board(2, Karim, Voisin, Remi);
            Attack(Seb, Karim);
            Attack(Jdg, Voisin);
            Attack(Papy, Remi);
            var old = InHand(2, JeuPourri);
            _game.Resolve<ICardCollectionService>().GetOpponentPlayerCards().HandCards.Remove(old);
            _game.Resolve<ICardCollectionService>().GetOpponentPlayerCards().YellowCards.Add(old);
            Cards(2).InvocationCards.Add((InGameInvocationCard)Take(2, Jdg));
            Cards(2).InvocationCards.Add((InGameInvocationCard)Take(2, Seb));
            Cards(2).InvocationCards.Add((InGameInvocationCard)Take(2, Papy));
            var chosen = Cards(2).YellowCards.First(each => each.Title == Voisin);

            var passed = 0;
            _gate.DeclareEndOfTurn(CardOwner.Player1, () => passed++);
            var card = Play("Le triple dwa", chosen);

            Resolved(card);
            Assert.AreEqual(1, passed);
            CollectionAssert.Contains(_game.Invocations(2), Voisin);
            Assert.AreEqual(4, _game.Invocations(2).Length);
            CollectionAssert.IsSubsetOf(Of(Karim, Remi, JeuPourri, "Le triple dwa"), _game.YellowBin(2));
        }

        // ---- a Contre answering a Contre --------------------------------------------------------------------------

        [Test]
        public void ClaquementDeDoigts_TheAnsweredContreDoesNotActAndGoesToTheBin()
        {
            StartTurnThree(Of(Seb, "Claquement de doigts"), Of("Classe de Segpa", "Steelbook vide"));
            Board(1, Seb);

            var outcome = DeclareAttack(Seb, null);
            var segpa = Play("Classe de Segpa");
            var claquement = Play("Claquement de doigts");

            Resolved(claquement);
            Assert.IsFalse(_resolved.Single(e => ReferenceEquals(e.ContreCard, segpa)).Executed);
            Assert.IsFalse(outcome().Cancelled, "the game goes on");
            Assert.IsFalse(outcome().EndAttackPhase);
            CollectionAssert.Contains(_game.YellowBin(2), "Classe de Segpa");
            CollectionAssert.Contains(_game.YellowBin(1), "Claquement de doigts");
            Assert.IsFalse(_window.IsOpen, "the chain cannot be answered again");
            CollectionAssert.Contains(_game.Hand(2), "Steelbook vide");
        }

        [Test]
        public void SteelbookVide_TheAnsweredContreDoesNotActAndGoesBackToTheShuffledDeck()
        {
            StartTurnThree(Of(Seb, "Steelbook vide"), Of("Classe de Segpa", "Claquement de doigts"));
            Board(1, Seb);
            UnityEngine.Random.InitState(1);
            var unshuffled = _game.Pile(2);

            var outcome = DeclareAttack(Seb, null);
            var segpa = Play("Classe de Segpa");
            var steelbook = Play("Steelbook vide");

            Resolved(steelbook);
            Assert.IsFalse(outcome().Cancelled, "the game goes on");
            CollectionAssert.Contains(_game.Pile(2), "Classe de Segpa");
            CollectionAssert.DoesNotContain(_game.Hand(2), "Classe de Segpa");
            CollectionAssert.Contains(_game.YellowBin(1), "Steelbook vide");
            CollectionAssert.AreNotEqual(unshuffled, _game.Pile(2).Where(title => title != "Classe de Segpa").ToArray(), "deck shuffled");
            Assert.IsFalse(_window.IsOpen, "the chain cannot be answered again");
            CollectionAssert.Contains(_game.Hand(2), "Claquement de doigts");
        }

        // ---- flows ------------------------------------------------------------------------------------------------

        [Test]
        public void NoValidTargetAnyMore_TheCardStaysInHandAndTheWindowCloses()
        {
            StartTurnThree(Of(Seb), Of("Repop", Karim));
            Board(1, Seb);
            Board(2, Karim);
            Attack(Seb, Karim);
            var dead = Cards(2).YellowCards.First(each => each.Title == Karim);
            Cards(2).YellowCards.Remove(dead); // gone by itself before the answer
            Cards(2).HandCards.Add(dead);

            var card = Play("Repop");

            Assert.IsFalse(_resolved.Single().Executed);
            CollectionAssert.Contains(Cards(2).HandCards, card);
            CollectionAssert.DoesNotContain(_game.YellowBin(2), "Repop");
            Assert.IsFalse(_window.IsOpen);
        }

        [Test]
        public void SpecialSummonByAnotherCard_OpensNoWindow() // open question 2
        {
            _game.Start(Of(Feather, Karim), Of("Le cancer"));
            var cards = Cards(1);
            var buried = InHand(1, Karim);
            cards.HandCards.Remove(buried);
            cards.YellowCards.Add(buried);

            PutDown(Feather);

            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
            Assert.AreEqual(0, _opened);
        }

        [Test]
        public void PhaseChangeDuringAChain_TheHeldCardsStayInHandAndTheGateAnswersOnce()
        {
            StartTurnThree(Of(Seb, "Claquement de doigts"), Of("Classe de Segpa"));
            Board(1, Seb);
            var calls = 0;
            _gate.Declare(Attacked(Seb, null), _ => calls++);
            Play("Classe de Segpa");

            _game.NextPhase();

            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, calls);
            CollectionAssert.Contains(_game.Hand(2), "Classe de Segpa");
            CollectionAssert.Contains(_game.Hand(1), "Claquement de doigts");
        }

        [Test]
        public void PhaseChangeWhileACardIsBeingPlayed_BothCardsStayInHand()
        {
            _game.Start(Of(Karim), Of("Le cancer"));
            PutDown(Karim);
            Assert.IsTrue(_window.IsOpen);

            _game.NextPhase();

            Assert.IsFalse(_window.IsOpen);
            CollectionAssert.Contains(_game.Hand(1), Karim);
            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.Contains(_game.Hand(2), "Le cancer");
        }

        [Test]
        public void TurnChangeDuringTheEndOfTurnWindow_TheHeldCardStaysInHandAndTheEndGoesOnOnce()
        {
            StartTurnThree(Of(Seb), Of("Le triple dwa", Karim));
            Board(1, Seb);
            Board(2, Karim);
            Attack(Seb, Karim);
            var passed = 0;
            _gate.DeclareEndOfTurn(CardOwner.Player1, () => passed++);
            Assert.IsTrue(_window.IsOpen);

            _game.EndTurn();

            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(1, passed);
            CollectionAssert.Contains(_game.Hand(2), "Le triple dwa");
        }

        // ---- the game ---------------------------------------------------------------------------------------------

        private static string[] Of(params string[] titles) => titles;

        private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);

        private PlayerCards Cards(int player) => Field<PlayerCards[]>(_game, "_cards")[player - 1];

        // Nobody attacks on the first turn of the game: player one's second turn
        private void StartTurnThree(string[] p1, string[] p2)
        {
            _game.Start(p1, p2);
            _game.EndTurn();
            _game.EndTurn();
        }

        private InGameCard Take(int player, string title)
        {
            var cards = Cards(player);
            var card = cards.HandCards.Concat(cards.Deck).First(each => each.Title == title);
            if (!cards.HandCards.Remove(card)) cards.Deck.Remove(card);
            return card;
        }

        // The board as an earlier turn left it
        private void Board(int player, params string[] titles)
        {
            foreach (var title in titles) Cards(player).InvocationCards.Add((InGameInvocationCard)Take(player, title));
        }

        private InGameInvocationCard OnBoard(int player, string title) => Cards(player).InvocationCards.First(card => card.Title == title);

        private InGameCard InHand(int player, string title) => Cards(player).HandCards.First(card => card.Title == title);

        private InGameCard InDeck(int player, string title) => Cards(player).Deck.First(card => card.Title == title);

        private void PutDown(string title) => Assert.IsTrue(_game.PutDown(title), "put down " + title);

        private void Attack(string attacker, string target)
        {
            if (_game.Phase == "Choose") _game.NextPhase();
            Assert.IsTrue(_game.Attack(attacker, target), attacker + " attacks " + target);
        }

        // What GameLoop.DeclareAttack hands the gate; a null target is a direct attack
        private ContreTriggerInfo Attacked(string attacker, string target)
        {
            if (_game.Phase == "Choose") _game.NextPhase();
            return new ContreTriggerInfo
            {
                Actor = CardOwner.Player1,
                Attacker = OnBoard(1, attacker),
                Target = target == null ? Cards(2).Player : OnBoard(2, target),
                IsDirect = target == null
            };
        }

        private Func<AttackOutcome> DeclareAttack(string attacker, string target)
        {
            AttackOutcome? outcome = null;
            _gate.Declare(Attacked(attacker, target), result => outcome = result);
            return () =>
            {
                Assert.IsTrue(outcome.HasValue, "the attack still waits");
                return outcome.Value;
            };
        }

        // The player asked plays this card of their hand, as the picker does
        private IInGameCard Play(string title, params IInGameCard[] chosen)
        {
            Assert.IsTrue(_window.IsOpen, "no window for " + title);
            var card = _window.EligibleCards.FirstOrDefault(each => each.Title == title);
            Assert.IsNotNull(card, title + " is not offered");
            _bus.Publish(new ContreCardPlayRequestedEvent
            {
                ContreCard = card,
                Owner = _window.WaitingPlayer.Value,
                ChosenCards = chosen.Cast<object>().ToArray()
            });
            return card;
        }

        private void Resolved(IInGameCard card)
        {
            Assert.Greater(_opened, 0);
            var result = _resolved.Single(e => ReferenceEquals(e.ContreCard, card));
            Assert.IsTrue(result.Executed, result.Message);
            Assert.IsFalse(_window.IsOpen);
        }
    }
}
