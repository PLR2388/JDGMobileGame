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
        private const string Rogue = "Professeur Rogue-Like";
        private const string Seals = "Sceaux magiques";      // three shields, with no invocation on the board of its owner
        private const string Scar = "Cicatrice maudite";     // the invocations of the opponent cannot attack in the turn they are invoked
        private const string Cassette = "Cassette VHS";      // 0.25 attack for each card in the hand
        private const string Chaussette = "Jean-Louis La Chaussette"; // 1/1, no invocation can attack or destroy it
        private const string Sandrine = "Sandrine le porte-manteau extraterrestre"; // 1/1, takes with her the invocation that destroys her
        private const string Tentacules = "Tentacules";      // 2.5/4, the opposing invocations can only attack this one
        private const string Dresseur = "Dresseur de Bidulmon"; // 2/2
        private const string Turbo = "Turbo Cradozaure";     // leaves in the place of the invocation that wears it

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private CardRuleGame _game;
        private IEventBus _bus;
        private ContreReactionTracker _tracker;
        private ContreReactionWindowService _window;
        private ContreCardResolutionService _resolution;
        private ContreTriggerRouter _router;
        private AttackReactionGate _gate;
        private ContreBoardAdapter _board;
        private ContreEligibility _eligibility;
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
            _eligibility = new ContreEligibility(zones, players, registry, resolver, _tracker, _board);
            var pending = new ContrePendingAction();
            _window = new ContreReactionWindowService(_bus, zones, eligibility: _eligibility);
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
        public void CanardSignal_JeanLouisLaChaussette_TakesTheAttackAsAnyOther_AndIsDestroyed()
        {
            StartTurnThree(Of(Seb), Of("Canard-signal", Chaussette));
            Board(1, Seb);

            var outcome = DeclareAttack(Seb, null);
            var chosen = InHand(2, Chaussette);
            Resolved(Play("Canard-signal", chosen));
            _game.Attack(Seb, Chaussette);

            Assert.AreSame(chosen, outcome().RedirectTarget);
            CollectionAssert.Contains(_game.YellowBin(2), Chaussette, "without its bonus effect nothing protects it");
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
        public void ReversDuDroit_CancelsTheAttackAndTheAttackerReceivesTwiceItsAttack([Values] bool isDirect)
        {
            StartTurnThree(Of(Seb), Of("Revers du droit", Karim));
            Board(1, Seb);
            Board(2, Karim);

            var outcome = DeclareAttack(Seb, isDirect ? null : Karim);
            var card = Play("Revers du droit");

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled);
            CollectionAssert.Contains(_game.YellowBin(1), Seb);
            Assert.AreEqual(27f, _game.Life(1)); // 6 against 3
            Assert.AreEqual(30f, _game.Life(2));
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(2));
            CollectionAssert.Contains(_game.YellowBin(2), "Revers du droit");
        }

        [Test]
        public void ReversDuDroit_TheDefenceOfTheAttackerHoldsAgainstTwiceItsAttack_ItStays()
        {
            StartTurnThree(Of(JeuPourri), Of("Revers du droit"));
            Board(1, JeuPourri);

            var outcome = DeclareAttack(JeuPourri, null);
            var card = Play("Revers du droit"); // 3 against 3.5

            Resolved(card);
            Assert.IsTrue(outcome().Cancelled);
            CollectionAssert.AreEqual(Of(JeuPourri), _game.Invocations(1));
            Assert.AreEqual(30f, _game.Life(1));
        }

        [Test]
        public void ReversDuDroit_TwiceTheAttackEqualsTheDefence_TheAttackerIsDestroyedWithoutLifeLost()
        {
            StartTurnThree(Of(JeuPourri), Of("Revers du droit"));
            Board(1, JeuPourri);
            OnBoard(1, JeuPourri).Defense = 3f;

            DeclareAttack(JeuPourri, null);
            Resolved(Play("Revers du droit"));

            CollectionAssert.Contains(_game.YellowBin(1), JeuPourri);
            Assert.AreEqual(30f, _game.Life(1));
        }

        [Test]
        public void ReversDuDroit_DestroysAnInvocationThatNoInvocationCanDestroy()
        {
            StartTurnThree(Of(Chaussette), Of("Revers du droit"));
            Board(1, Chaussette);

            DeclareAttack(Chaussette, null);
            Resolved(Play("Revers du droit"));

            CollectionAssert.Contains(_game.YellowBin(1), Chaussette);
            Assert.AreEqual(29f, _game.Life(1)); // 2 against 1
        }

        [Test]
        public void ReversDuDroit_TurboCradozaureLeavesInThePlaceOfTheAttacker_NoLifeLost()
        {
            StartTurnThree(Of(Seb, Turbo), Of("Revers du droit"));
            Board(1, Seb);
            Assert.IsTrue(_game.Equip(Turbo, 1, Seb), "equip");

            DeclareAttack(Seb, null);
            Resolved(Play("Revers du droit"));

            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(1), Turbo);
            Assert.AreEqual(30f, _game.Life(1));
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
        public void EtouffeSousLesJeuxDeMerde_TheContreChosenAsDiscardIsSetAsideWhileItWaits([Values] bool isCancelled)
        {
            const string etouffe = "Étouffé sous les jeux de merde";
            const string claquement = "Claquement de doigts";
            StartTurnThree(Of(Seb, claquement), Of(etouffe, claquement, Karim));
            Board(1, Seb);

            DeclareAttack(Seb, null);
            Play(etouffe, InHand(2, claquement));
            CollectionAssert.DoesNotContain(_game.Hand(2), claquement, "promised: it cannot be played");
            if (isCancelled) Play(claquement);
            else _window.Close(); // "Passer"

            Assert.IsFalse(_window.IsOpen);
            Assert.AreEqual(isCancelled, _game.Hand(2).Contains(claquement), "it comes back when Étouffé does not act");
            Assert.AreEqual(!isCancelled, _game.YellowBin(2).Contains(claquement));
            Assert.AreEqual(!isCancelled, _game.YellowBin(1).Contains(Seb));
            CollectionAssert.Contains(_game.Hand(2), Karim, "never chosen");
        }

        [Test]
        public void EtouffeSousLesJeuxDeMerde_TheChosenDiscardIsGone_NoOtherCardIsDiscarded()
        {
            const string etouffe = "Étouffé sous les jeux de merde";
            StartTurnThree(Of(Seb), Of(etouffe, Voisin, Karim));
            Board(1, Seb);
            var chosen = InHand(2, Voisin);
            Bury(2, Voisin);

            DeclareAttack(Seb, null);
            Play(etouffe, chosen);

            CollectionAssert.IsSubsetOf(Of(etouffe, Karim), _game.Hand(2));
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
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
        public void SalutMetalleux_ACardOfTheHolderThatNeedsTheInvocation_LeavesWithTheTurnWhereItGoesHome()
        {
            const string Cliche = "Cliché Raciste";
            StartTurnThree(Of(Cliche), Of("Salut métalleux", Karim, Tentacules));
            Board(1, Cliche);
            Board(2, Karim);
            DeclareAttack(Cliche, Karim);
            Play("Salut métalleux");
            Board(2, Tentacules);

            _game.EndTurn();
            CollectionAssert.AreEquivalent(Of(Karim, Cliche, Tentacules), _game.Invocations(2));

            _game.EndTurn();
            CollectionAssert.AreEqual(Of(Cliche), _game.Invocations(1));
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(2));
        }

        [Test]
        public void SalutMetalleux_TheInvocationThatCannotStayOnItsNewBoard_GoesToTheYellowBinOfItsOwner()
        {
            const string Moise = "Moïse, le plus grand de tous les Hébreux"; // needs another Human of its board
            StartTurnThree(Of(Moise, Karim), Of("Salut métalleux", JeuPourri));
            Board(1, Karim, Moise);
            Board(2, JeuPourri);
            DeclareAttack(Moise, JeuPourri);
            Play("Salut métalleux");
            var taken = OnBoard(2, Moise);

            _game.EndTurn();

            CollectionAssert.AreEqual(Of(JeuPourri), _game.Invocations(2));
            CollectionAssert.Contains(_game.YellowBin(1), Moise);
            CollectionAssert.DoesNotContain(_game.YellowBin(2), Moise);
            Assert.IsFalse(taken.IsControlled);
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        [TestCase(3)]
        [TestCase(4)]
        public void SalutMetalleux_IsOfferedOnlyWithAFreePlaceForTheInvocation(int held)
        {
            StartTurnThree(Of(Seb), Of("Salut métalleux", Karim, Voisin, JeuPourri, Remi));
            Board(1, Seb);
            Board(2, Of(Karim, Voisin, JeuPourri, Remi).Take(held).ToArray());

            DeclareAttack(Seb, Karim);

            Assert.AreEqual(held < 4, _window.IsOpen);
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

            CollectionAssert.Contains(_game.Hand(1), Seb); // open question 3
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
        public void NotOffered_KenavoWhenACardForbidsTheOnlyInvocationToAttack()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Papy));
            Board(1, Seb);
            Board(2, Papy);
            OnBoard(2, Papy).BlockAttack(); // Cicatrice maudite, Starlight Unicorn

            DeclareAttack(Seb, Papy);

            Assert.IsFalse(_window.IsOpen);
        }

        [Test]
        public void NotOffered_KenavoWhenTheAttackPhaseOfItsPlayerIsSkipped()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Papy));
            Board(1, Seb);
            Board(2, Papy);
            _game.Resolve<IPlayerService>().EnableBlockAttack(CardOwner.Player2); // Maniabilité pourrie

            DeclareAttack(Seb, Papy);

            Assert.IsFalse(_window.IsOpen);
        }

        [Test]
        public void Kenavo_AnInvocationWithNoAttackLeftMayStrike()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Papy));
            Board(1, Seb);
            Board(2, Papy);
            OnBoard(2, Papy).SetRemainedAttackThisTurn(0);

            var outcome = DeclareAttack(Seb, Papy);
            Resolved(Play("Kenavo !"));

            Assert.IsTrue(outcome().Cancelled);
        }

        [Test]
        public void Kenavo_AnotherInvocationIsAttacked_TheSuspendedAttackGoesOn()
        {
            StartTurnThree(Of(Seb, Voisin), Of("Kenavo !", Karim, Papy));
            Board(1, Seb, Voisin);
            Board(2, Karim, Papy);

            var outcome = DeclareAttack(Seb, Karim);
            var card = Play("Kenavo !", OnBoard(2, Papy), OnBoard(1, Voisin));

            Resolved(card);
            CollectionAssert.Contains(_game.YellowBin(1), Voisin);
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            Assert.AreEqual(28f, _game.Life(1)); // 4 against 2
            Assert.IsFalse(outcome().Cancelled);
        }

        [Test]
        public void Kenavo_TheTargetsAreThoseOfAnAttackOfTheStriker()
        {
            StartTurnThree(Of(Seb, Chaussette, Voisin, Tentacules), Of("Kenavo !", Papy));
            Board(1, Seb, Chaussette, Voisin);
            Board(2, Papy);
            DeclareAttack(Seb, Papy);

            CollectionAssert.AreEqual(Of(Seb, Voisin), KenavoTargets(Papy), "Jean-Louis cannot be attacked");
            OnBoard(2, Papy).CanDirectAttack = true;
            CollectionAssert.AreEqual(new[] { Seb, Voisin, Cards(1).Player.Title }, KenavoTargets(Papy));
            OnBoard(2, Papy).CanDirectAttack = false;
            Board(1, Tentacules);
            CollectionAssert.AreEqual(Of(Tentacules), KenavoTargets(Papy), "Tentacules forces the target");
        }

        [Test]
        public void Kenavo_AStrikerThatMayAttackThePlayer_TheLifeOrAShieldIsLost_TheSuspendedAttackGoesOn([Values] bool shielded)
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", Papy));
            Board(1, Seb);
            Board(2, Papy);
            OnBoard(2, Papy).CanDirectAttack = true;
            var players = _game.Resolve<IPlayerService>();
            if (shielded) players.SetShieldCount(CardOwner.Player1, 1);

            var outcome = DeclareAttack(Seb, Papy);
            Resolved(Play("Kenavo !", OnBoard(2, Papy), Cards(1).Player));

            Assert.AreEqual(shielded ? 30f : 26f, _game.Life(1));
            Assert.AreEqual(0, players.GetPlayerState(CardOwner.Player1).ShieldCount);
            CollectionAssert.AreEqual(Of(Papy), _game.Invocations(2));
            Assert.IsFalse(outcome().Cancelled);
        }

        [Test]
        public void Kenavo_PatateIsAttacked_AnInvocationWithMoreDefenceTakesTheAttack()
        {
            StartTurnThree(Of(Seb, "Patate"), Of("Kenavo !", Papy));
            Board(1, Seb, "Patate");
            Board(2, Papy);

            var outcome = DeclareAttack("Patate", Papy);
            Resolved(Play("Kenavo !", OnBoard(2, Papy), OnBoard(1, "Patate")));

            CollectionAssert.Contains(_game.YellowBin(1), Seb);
            CollectionAssert.AreEqual(Of("Patate"), _game.Invocations(1));
            Assert.IsFalse(outcome().Cancelled, "the invocation that launched the attack is still there");
        }

        [Test]
        public void Kenavo_PatateIsAttacked_HerPlayerChoosesWhichInvocationProtectsHer()
        {
            StartTurnThree(Of(Seb, "Patate", JeuPourri), Of("Kenavo !", Papy));
            Board(1, Seb, "Patate", JeuPourri);
            Board(2, Papy);

            var outcome = DeclareAttack("Patate", Papy);
            var kenavo = Play("Kenavo !", OnBoard(2, Papy), OnBoard(1, "Patate"));

            Assert.AreEqual(CardOwner.Player1, _window.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.ProtectorChoice, _window.CurrentTrigger.Kind);
            Assert.AreSame(OnBoard(1, "Patate"), _window.CurrentTrigger.Target);
            CollectionAssert.AreEquivalent(Of(Seb, JeuPourri), _window.EligibleCards.Select(each => each.Title));
            _window.Close();
            Assert.AreEqual(ContreTrigger.ProtectorChoice, _window.CurrentTrigger.Kind, "a choice to make: it cannot be passed");
            _window.Choose(OnBoard(1, Seb)); // Jeu pourri has more defence

            Resolved(kenavo);
            CollectionAssert.Contains(_game.YellowBin(1), Seb);
            CollectionAssert.AreEquivalent(Of("Patate", JeuPourri), _game.Invocations(1));
            Assert.AreEqual(29f, _game.Life(1)); // 4 against 3
            Assert.IsFalse(outcome().Cancelled, "the invocation that launched the attack is still there");
        }

        [Test]
        public void Kenavo_TheChosenProtectorTakesTheAttack_EvenWhenAnotherCardProtectsItInTurn()
        {
            const string granolax = "Granolax", unicorn = "Starlight Unicorn", pink = "Merde magique en plastique rose";
            StartTurnThree(Of(granolax, unicorn, "Patate", pink), Of("Kenavo !", Seb));
            Board(1, granolax, unicorn, "Patate");
            Board(2, Seb);
            Assert.IsTrue(_game.Equip(pink, 1, granolax), "equip");
            Assert.AreEqual(3f, _game.DefenseOf(1, granolax));

            DeclareAttack("Patate", Seb);
            var kenavo = Play("Kenavo !", OnBoard(2, Seb), OnBoard(1, "Patate"));
            CollectionAssert.AreEquivalent(Of(granolax, unicorn), _window.EligibleCards.Select(each => each.Title));
            _window.Choose(OnBoard(1, granolax));

            Resolved(kenavo);
            CollectionAssert.AreEquivalent(Of(unicorn, "Patate"), _game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(1), granolax);
            CollectionAssert.Contains(_game.YellowBin(2), Seb, "3 against 3: both are destroyed");
        }

        [Test]
        public void PhaseChangeDuringTheChoiceOfAProtector_KenavoStaysInHand()
        {
            StartTurnThree(Of(Seb, "Patate", JeuPourri), Of("Kenavo !", Papy));
            Board(1, Seb, "Patate", JeuPourri);
            Board(2, Papy);
            DeclareAttack("Patate", Papy);
            Play("Kenavo !", OnBoard(2, Papy), OnBoard(1, "Patate"));

            _game.NextPhase();

            Assert.IsFalse(_window.IsOpen);
            CollectionAssert.Contains(_game.Hand(2), "Kenavo !");
            Assert.AreEqual(3, _game.Invocations(1).Length);
        }

        private string[] KenavoTargets(string striker) => _eligibility.NextChoicesFor(
            InHand(2, "Kenavo !"), CardOwner.Player2, _window.CurrentTrigger, new IInGameCard[] { OnBoard(2, striker) })
            .Select(target => target.Title).ToArray();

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
        public void LeCancer_TheInvocationThatAnEffectCardSpecialSummonsGoesToItsOwnersBin()
        {
            _game.Start(Of(Feather, Karim), Of("Le cancer"));
            Bury(1, Karim);

            PutDown(Feather);
            Assert.AreEqual(ContreTrigger.SpecialSummon, _window.CurrentTrigger.Kind);
            var card = Play("Le cancer");

            Resolved(card);
            Assert.AreEqual(1, _opened);
            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(1), Karim);
            CollectionAssert.AreEqual(Of(Feather), _game.EffectCards(1), "only the invocation leaves");
            CollectionAssert.Contains(_game.YellowBin(2), "Le cancer");
        }

        [Test]
        public void LeCancer_TheInvocationThatAnotherOneBringsFromThePileGoesToTheBin()
        {
            _game.Start(Of("Fourchette", Dresseur), Of("Le cancer"));
            ToThePile(1, Dresseur);

            PutDown("Fourchette");
            Assert.AreEqual(ContreTrigger.CardPlayed, _window.CurrentTrigger.Kind);
            _window.Close(); // "Passer" on Fourchette itself
            Assert.AreEqual(ContreTrigger.SpecialSummon, _window.CurrentTrigger.Kind);
            Resolved(Play("Le cancer"));

            CollectionAssert.AreEqual(Of("Fourchette"), _game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(1), Dresseur);
        }

        [Test]
        public void LeCancer_TheInvocationThatSheikPointBringsBackGoesToTheBin()
        {
            _game.Start(Of("Sheik Point", Karim), Of("Le cancer"));
            Board(1, "Sheik Point");
            Bury(1, Karim);

            Assert.IsTrue(_game.UseAction("Sheik Point"), "action");
            Resolved(Play("Le cancer"));

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of("Sheik Point", Karim), _game.YellowBin(1));
        }

        [TestCase("Clochette de 10 grammes")]
        [TestCase("Crotte de nez")]
        [TestCase("Slime")]
        [TestCase("Injonction du tribunal")]
        [TestCase("Sauvegarde effacée")]
        public void NotOffered_TheOtherCardsForASpecialSummonByAnotherCard(string contre)
        {
            _game.Start(Of(Feather, Voisin), Of(contre, Karim)); // Le voisin: an ability; Karim: a card to discard
            Bury(1, Voisin);

            PutDown(Feather);
            if (_window.CurrentTrigger.Kind == ContreTrigger.CardPlayed) _window.Close(); // Slime may answer Plume de phénix itself

            CollectionAssert.AreEqual(Of(Voisin), _game.Invocations(1));
            Assert.IsFalse(_window.IsOpen);
        }

        [Test]
        public void LeCancer_PapyGrenier_LaMortIsAskedOnlyWhenTheTurnIsOver()
        {
            _game.Start(Of(Papy, "La Mort"), Of("Le cancer"));
            ToThePile(1, "La Mort");

            PutDown(Papy);
            Resolved(Play("Le cancer"));

            CollectionAssert.Contains(_game.YellowBin(1), Papy);
            CollectionAssert.IsEmpty(_game.Shown, "nothing is asked under the screens of the reaction");
            CollectionAssert.DoesNotContain(_game.Hand(1), "La Mort");

            _game.EndTurn();

            CollectionAssert.Contains(_game.Hand(1), "La Mort");
            Assert.AreEqual(1, _game.Shown.Count(line => line.Contains("La Mort")), "asked once");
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

        // A condition to invoke the card or to keep it on the board is not a bonus effect
        [TestCase("Benzaie")]
        [TestCase("Canardman")]
        [TestCase("Enfant De Juron")]
        [TestCase("Georges Tuséki")]
        [TestCase("Henry Potdebeurre")]
        [TestCase("Jean-Claude")]
        [TestCase("Jean-Guy")]
        [TestCase("L'homme-banane")]
        [TestCase("Moïse, le plus grand de tous les Hébreux")]
        [TestCase("Patron D'Infogrames")]
        [TestCase("Professeur Humblebundledore")]
        [TestCase("Sailor Justice")]
        [TestCase("Vieux Sage")]
        public void NotOffered_ClochetteForAnInvocationThatHasOnlyConditions(string title)
        {
            DeclareOnly(title);
            Assert.IsFalse(_window.IsOpen);
        }

        // An effect that acts when the card arrives or while it is on the board, a drawback included
        [TestCase("Alpha Man")]
        [TestCase("Alpha V De Gelganech")]
        [TestCase("Dictateur Sympa")]
        [TestCase("Koaloutre-Ornithambas Lapinzord nain de Californie")]
        [TestCase("La Mort")]
        [TestCase("La Petite Fille")]
        [TestCase("Lolhitler")]
        [TestCase("Starlight Unicorn")]
        [TestCase(Tentacules)]
        [TestCase("Mecha-Granolax")] // the effect cards of the opponent do nothing to it
        [TestCase("Inspecteur Magret")]
        [TestCase("Bébé Terreur-Nocturne")]
        [TestCase(Papy)]
        public void Offered_ClochetteForAnInvocationWithAnEffectBesideItsConditions(string title)
        {
            DeclareOnly(title);
            Assert.IsTrue(_window.IsOpen);
        }

        // The card is announced as when it is put down, without what its conditions ask for
        private void DeclareOnly(string title)
        {
            _game.Start(Of(title), Of("Clochette de 10 grammes"));
            _gate.DeclareCardPlayed(new ContreTriggerInfo { Actor = CardOwner.Player1, PlayedCard = InHand(1, title) }, _ => { });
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
        public void DanseDeLaVictoire_TheWinnerDestroysItsAllies_TheirPlayerLosesEachDifference()
        {
            StartTurnThree(Of(Papy, Karim, Voisin), Of("Danse de la victoire", Remi));
            Board(1, Papy, Karim, Voisin);
            Board(2, Remi);

            Attack(Papy, Remi);
            var card = Play("Danse de la victoire");

            Resolved(card);
            CollectionAssert.AreEquivalent(Of(Karim, Voisin), _game.YellowBin(1));
            CollectionAssert.AreEqual(Of(Papy), _game.Invocations(1));
            Assert.AreEqual(26.5f, _game.Life(1)); // 4 against 2.5 and 2
            CollectionAssert.Contains(_game.YellowBin(2), "Danse de la victoire");
        }

        [Test]
        public void DanseDeLaVictoire_EveryFightIsResolvedEvenIfTheWinnerDiesInOne()
        {
            StartTurnThree(Of(Seb, Karim, JeuPourri, Voisin), Of("Danse de la victoire", Remi));
            Board(1, Seb, Karim, JeuPourri, Voisin);
            Board(2, Remi);

            Attack(Seb, Remi);
            Resolved(Play("Danse de la victoire"));

            CollectionAssert.AreEquivalent(Of(Seb, Karim, Voisin), _game.YellowBin(1));
            CollectionAssert.AreEqual(Of(JeuPourri), _game.Invocations(1));
            Assert.AreEqual(28f, _game.Life(1)); // 3 against 2.5, 3.5 and 2: 0.5 + 0.5 + 1
        }

        [Test]
        public void DanseDeLaVictoire_EqualStars_BothAreDestroyedWithoutLifeLost()
        {
            StartTurnThree(Of(Seb, Jdg), Of("Danse de la victoire", Remi));
            Board(1, Seb, Jdg);
            Board(2, Remi);

            Attack(Seb, Remi);
            Resolved(Play("Danse de la victoire"));

            CollectionAssert.AreEquivalent(Of(Seb, Jdg), _game.YellowBin(1));
            Assert.AreEqual(30f, _game.Life(1));
        }

        [Test]
        public void DanseDeLaVictoire_TurboCradozaureSavesTheWinnerFromAllTheFightsItLoses()
        {
            StartTurnThree(Of(Seb, JeuPourri, Tentacules, Turbo), Of("Danse de la victoire", Remi));
            Board(1, Seb, JeuPourri, Tentacules);
            Board(2, Remi);
            Assert.IsTrue(_game.Equip(Turbo, 1, Seb), "equip");

            Attack(Seb, Remi);
            Resolved(Play("Danse de la victoire"));

            CollectionAssert.AreEquivalent(Of(Seb, JeuPourri, Tentacules), _game.Invocations(1));
            CollectionAssert.AreEqual(Of(Turbo), _game.YellowBin(1));
            Assert.AreEqual(30f, _game.Life(1));
        }

        [Test]
        public void DanseDeLaVictoire_SandrineTakesOnlyTheAlliesThatDestroyedHer()
        {
            StartTurnThree(Of(Sandrine, Chaussette, Karim, JeuPourri), Of("Danse de la victoire", Remi));
            Board(1, Sandrine, Chaussette, Karim, JeuPourri);
            Board(2, Remi);
            var sandrine = OnBoard(1, Sandrine);
            sandrine.OwnStars = sandrine.Attack = sandrine.Defense = 3f;

            Attack(Sandrine, Remi);
            Resolved(Play("Danse de la victoire"));

            CollectionAssert.AreEquivalent(Of(Sandrine, Karim, JeuPourri), _game.YellowBin(1));
            CollectionAssert.AreEqual(Of(Chaussette), _game.Invocations(1), "beaten, but no invocation can destroy it");
            Assert.AreEqual(29f, _game.Life(1)); // 3 against 2.5 and 3.5
        }

        [TestCase(3f)] // she destroys Karim in the same fight: he is saved from both together
        [TestCase(1f)] // only she takes him
        public void DanseDeLaVictoire_SandrineTakesTurboCradozaure_InThePlaceOfTheAllyThatWearsIt(float stars)
        {
            StartTurnThree(Of(Sandrine, Karim, Turbo), Of("Danse de la victoire", Remi));
            Board(1, Sandrine, Karim);
            Board(2, Remi);
            Assert.IsTrue(_game.Equip(Turbo, 1, Karim));
            SetStars(OnBoard(1, Karim), 3f);
            SetStars(OnBoard(1, Sandrine), stars);
            SetStars(OnBoard(2, Remi), 0.5f);

            Attack(Sandrine, Remi);
            Resolved(Play("Danse de la victoire"));

            CollectionAssert.AreEquivalent(Of(Sandrine, Turbo), _game.YellowBin(1));
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
        }

        [Test]
        public void DanseDeLaVictoire_TheControlledAllyThatSandrineTakes_GoesToTheYellowBinOfItsOwner()
        {
            _game.Start(Of(Sandrine), Of("Danse de la victoire", Remi, Karim, "Le salami"));
            Board(1, Sandrine);
            Board(2, Remi, Karim);
            _game.EndTurn();
            Assert.IsTrue(_game.Equip("Le salami", 2, Karim));
            _game.EndTurn();
            _board.TakeControl(OnBoard(2, Karim), CardOwner.Player1);
            SetStars(OnBoard(2, Remi), 0.5f);

            Attack(Sandrine, Remi);
            Resolved(Play("Danse de la victoire"));

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.AreEqual(Of(Sandrine), _game.YellowBin(1));
            CollectionAssert.IsSubsetOf(Of(Karim, "Le salami"), _game.YellowBin(2));
        }

        private static void SetStars(InGameInvocationCard card, float stars) => card.OwnStars = card.Attack = card.Defense = stars;

        [Test]
        public void ManiabilitePourrie_LeavesMechaGranolaxItsTargetsForKenavo()
        {
            _game.Start(Of(Seb), Of("Mecha-Granolax", Karim));
            Board(1, Seb);
            Board(2, "Mecha-Granolax", Karim);
            _game.Resolve<IPlayerService>().EnableBlockAttack(CardOwner.Player2); // Maniabilité pourrie

            CollectionAssert.IsNotEmpty(_board.AttackTargets(OnBoard(2, "Mecha-Granolax")));
            CollectionAssert.IsEmpty(_board.AttackTargets(OnBoard(2, Karim)));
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

        // Player two holds eight cards when Bloue touche is put down: three of them leave together
        private void DiscardThree(params string[] titles)
        {
            StartTurnThree(Of("Bloue touche"), Of(Rogue, "Repop", Seals, Karim, Voisin, Jdg, Papy, Remi));
            foreach (var title in _game.Hand(1).Except(Of("Bloue touche")).ToList()) ToThePile(1, title);
            foreach (var title in Of(Rogue, "Repop", Seals, Karim, Voisin, Jdg, Papy, Remi).Except(_game.Hand(2)).ToList())
                Cards(2).HandCards.Add(Take(2, title));
            foreach (var title in _game.Hand(2).Except(Of(Rogue, "Repop", Seals, Karim, Voisin, Jdg, Papy, Remi)).ToList()) ToThePile(2, title);
            Assert.AreEqual(8, _game.Hand(2).Length, "setup");
            _game.Choose(titles);

            PutDown("Bloue touche");

            Assert.AreEqual(5, _game.Hand(2).Length);
            CollectionAssert.IsSubsetOf(titles, _game.YellowBin(2));
        }

        [Test]
        public void BloueTouche_RepopDiscardedWithTheInvocation_IsNotOffered()
        {
            DiscardThree(Rogue, "Repop", Seals);

            CollectionAssert.DoesNotContain(_window.EligibleCards.Select(card => card.Title), "Repop");
            Assert.AreEqual(0, _opened, "nobody is asked: no card can answer");
            CollectionAssert.AreEquivalent(Of(Rogue, "Repop", Seals), _game.YellowBin(2));
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        [Test]
        public void CroisementDesEffluves_TwoInvocationsDestroyed_RepopIsOfferedForEachInTurn()
        {
            StartTurnThree(Of("Croisement des effluves", Seb), Of("Repop", Karim, Voisin));
            Board(1, Seb);
            Board(2, Karim, Voisin);

            PutDown("Croisement des effluves");
            Assert.AreEqual(Karim, ((IInGameCard)_window.CurrentTrigger.Target).Title);
            _window.Close(); // "Passer"
            Assert.AreEqual(Voisin, ((IInGameCard)_window.CurrentTrigger.Target).Title);
            var card = Play("Repop");

            Resolved(card);
            Assert.AreEqual(2, _opened);
            CollectionAssert.AreEqual(Of(Voisin), _game.Invocations(2));
            CollectionAssert.AreEquivalent(Of(Karim, "Repop"), _game.YellowBin(2));
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        [Test]
        public void BloueTouche_RepopKept_BringsTheDiscardedInvocationBack()
        {
            DiscardThree(Rogue, Seals, Karim);

            var card = Play("Repop");

            Resolved(card);
            CollectionAssert.AreEqual(Of(Rogue), _game.Invocations(2));
            CollectionAssert.AreEquivalent(Of(Karim, "Repop", Seals), _game.YellowBin(2));
            CollectionAssert.IsEmpty(_game.Misplaced());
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
        public void SauvegardeEffacee_AnInvocationSpecialSummonedThisTurn_IsOneOfTheCardsPlayed()
        {
            StartTurnThree(Of(Seb, Feather, Karim), Of("Sauvegarde effacée"));
            Board(1, Seb);
            Bury(1, Karim);
            PutDown(Feather);
            CollectionAssert.AreEqual(Of(Seb, Karim), _game.Invocations(1), "setup: Karim is back");
            Assert.IsFalse(OnBoard(1, Karim).HasBonusEffect, "setup: special summoned");

            Attack(Seb, "Player");
            Resolved(Play("Sauvegarde effacée"));

            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of(Karim, Feather), _game.YellowBin(1));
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
            StartTurnThree(Of("Torture Ninja", Seals), Of("Sauvegarde effacée")); // an invocation that attacks would send the seals away first
            PutDown(Seals);
            var players = _game.Resolve<IPlayerService>();

            PutDown("Torture Ninja");
            Assert.AreEqual(3, players.GetPlayerState(CardOwner.Player1).ShieldCount, "setup: shields");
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
            CollectionAssert.Contains(_game.Invocations(1), Karim); // open question 2
            Assert.IsNull(_game.EquipmentOf(1, Karim));
            CollectionAssert.Contains(_game.YellowBin(1), "Turbo Cradozaure");
        }

        // ---- the last life points ---------------------------------------------------------------------------------

        [Test]
        public void SauvegardeEffacee_AnInvocationPutDownThenBroughtBackInTheTurn_IsSentAwayOnce()
        {
            StartTurnThree(Of(Seb, Karim, "Turbo Cradozaure", Feather), Of("Sauvegarde effacée"));
            Board(1, Seb);
            Assert.IsTrue(_game.PutDown("Turbo Cradozaure"), "equip");
            _game.EndTurn();
            _game.EndTurn();
            PutDown(Karim);
            var karim = OnBoard(1, Karim);
            Cards(1).InvocationCards.Remove(karim);
            Cards(1).YellowCards.Add(karim);
            PutDown(Feather);
            CollectionAssert.Contains(_game.Invocations(1), Karim, "setup: Karim is back");
            var turbo = OnBoard(1, Seb).EquipmentCard;
            OnBoard(1, Seb).EquipmentCard = null; // moved by hand, as in the case above
            karim.EquipmentCard = turbo;

            Attack(Seb, "Player");
            Resolved(Play("Sauvegarde effacée"));

            CollectionAssert.Contains(_game.Invocations(1), Karim, "saved once is saved");
            Assert.AreEqual(1, _game.YellowBin(1).Count(each => each == "Turbo Cradozaure"));
        }

        [Test]
        public void SauvegardeEffacee_TwoCombinedInvocationsOfTheTurn_AreInTheYellowBinOnce()
        {
            StartTurnThree(Of(Seb, Karim, JeuPourri, "Attaque de la tour Eiffel"), Of("Sauvegarde effacée"));
            Board(1, Seb);
            PutDown(Karim);
            PutDown(JeuPourri);
            _game.Choose(Karim, JeuPourri);
            PutDown("Attaque de la tour Eiffel");
            Assert.IsNotNull(OnBoard(1, Karim).CombinedWith, "setup: combined");

            Attack(Seb, "Player");
            Resolved(Play("Sauvegarde effacée"));

            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            CollectionAssert.AreEquivalent(Of(Karim, JeuPourri, "Attaque de la tour Eiffel"), _game.YellowBin(1));
        }

        [Test]
        public void SauvegardeEffacee_ACardOfTheTurnCombinedWithAnOlderOne_LeavesAlone()
        {
            StartTurnThree(Of(Seb, Karim, "Attaque de la tour Eiffel"), Of("Sauvegarde effacée"));
            Board(1, Seb);
            PutDown(Karim);
            _game.Choose(Seb, Karim);
            PutDown("Attaque de la tour Eiffel");

            Attack(Seb, "Player");
            Resolved(Play("Sauvegarde effacée"));

            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1), "it was not played this turn");
            AssertStars(1, Seb, 3f, 3f);
            CollectionAssert.AreEquivalent(Of(Karim, "Attaque de la tour Eiffel"), _game.YellowBin(1));
        }

        [Test]
        public void SauvegardeEffacee_OnTheLastLifePoints_TheDamageIsCancelled()
        {
            StartTurnThree(Of(Seb), Of("Sauvegarde effacée"));
            Board(1, Seb);
            SetLife(2f);

            Fight(Seb, null);
            Assert.AreEqual(0f, _game.Life(2));
            Assert.IsTrue(_window.IsLastChance);
            Resolved(Play("Sauvegarde effacée"));

            Assert.AreEqual(2f, _game.Life(2), "the life of before the attack, not more");
            Assert.IsFalse(_window.IsLastChance);
        }

        [Test]
        public void NotOffered_CependantOnTheLastLifePoints([Values(3f, 2f)] float life)
        {
            StartTurnThree(Of(Seb), Of("Cependant !"));
            Board(1, Seb);
            SetLife(life);

            Fight(Seb, null);

            Assert.AreEqual(0f, _game.Life(2));
            Assert.AreEqual(0, _opened, "no reaction screen at all");
            Assert.IsFalse(_window.IsLastChance, "nothing holds the end of the duel");
        }

        [Test]
        public void LastLifePointsInAFight_TheCardThatSavesIsAskedBeforeTheDeathIsAnswered()
        {
            StartTurnThree(Of(Seb), Of("Repop", "Cependant !", "Sauvegarde effacée", Karim));
            Board(1, Seb);
            Board(2, Karim);
            SetLife(0.5f);

            Fight(Seb, Karim); // 3 against 2.5
            Assert.IsTrue(_window.IsLastChance);
            CollectionAssert.AreEqual(Of("Sauvegarde effacée"), _window.EligibleCards.Select(each => each.Title));
            Play("Sauvegarde effacée");

            Assert.AreEqual(0.5f, _game.Life(2));
            Assert.IsFalse(_window.IsLastChance);
            Assert.AreEqual(ContreTrigger.CardDied, _window.CurrentTrigger.Kind, "the duel goes on: Repop is offered");
        }

        [Test]
        public void LastLifePoints_NoCardThatSaves_NoWindowHoldsTheEndOfTheDuel([Values] bool isDirect)
        {
            StartTurnThree(Of(Seb), Of("Écran de fin nul", "Repop", Karim));
            Board(1, Seb);
            if (!isDirect) Board(2, Karim);
            SetLife(0.5f);

            Fight(Seb, isDirect ? null : Karim);

            Assert.AreEqual(0f, _game.Life(2));
            Assert.IsFalse(_window.IsLastChance);
            if (isDirect) Assert.IsFalse(_window.IsOpen);
        }

        [Test]
        public void LastLifePoints_TheEndOfTheDuelWaitsForTheAnswerToTheCardThatSaves()
        {
            StartTurnThree(Of(Seb, "Claquement de doigts"), Of("Sauvegarde effacée"));
            Board(1, Seb);
            SetLife(2f);
            Fight(Seb, null);

            Play("Sauvegarde effacée");
            Assert.AreEqual(CardOwner.Player1, _window.WaitingPlayer);
            Assert.IsTrue(_window.IsLastChance);
            Resolved(Play("Claquement de doigts"));

            Assert.AreEqual(0f, _game.Life(2));
            Assert.IsFalse(_window.IsLastChance);
        }

        private void SetLife(float life, CardOwner player = CardOwner.Player2) => _game.Resolve<IPlayerService>().SetHealth(player, life);

        // CardRuleGame.Attack ends the duel at 0 life by itself, where GameLoop waits for the window
        private void Fight(string attacker, string target)
        {
            if (_game.Phase == "Choose") _game.NextPhase();
            var combat = _game.Resolve<CombatService>();
            combat.Attacker = OnBoard(1, attacker);
            combat.Opponent = target == null ? (IInGameInvocationCard)Cards(2).Player : OnBoard(2, target);
            combat.HandleAttack();
        }

        // ---- Blague interdite: no Contre card for a turn -----------------------------------------------------------

        private const string Forbidden = "Blague interdite";

        [Test]
        public void BlagueInterdite_CannotBeCountered()
        {
            _game.Start(Of(Forbidden), Of("Mauvaise traduction", "Slime", "Injonction du tribunal", Karim));

            PutDown(Forbidden);

            Assert.AreEqual(0, _opened);
            CollectionAssert.AreEqual(Of(Forbidden), _game.EffectCards(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BlagueInterdite_NothingOpensAWindowUntilTheTurnEnds(bool isPutDown)
        {
            StartTurnThree(Of(Forbidden, Damage, Seb), Of("Mauvaise traduction", "Le cancer", "Cependant !", "Classe de Segpa", "Le triple dwa", Voisin));
            var asked = new HashSet<string>();
            _subscriptions.Add(_bus.Subscribe<ContreReactionWindowOpenedEvent>(opened => asked.Add(opened.Reason)));
            void Pass()
            {
                while (_window.IsOpen) _window.Close();
            }

            if (isPutDown) PutDown(Forbidden);
            PutDown(Seb);
            Pass();
            PutDown(Damage);
            Pass();
            Board(2, Voisin);
            DeclareAttack(Seb, Voisin);
            Pass();
            Attack(Seb, Voisin);
            Pass();
            var isOver = false;
            _gate.DeclareEndOfTurn(CardOwner.Player1, () => isOver = true);
            Pass();

            Assert.IsTrue(isOver);
            CollectionAssert.AreEquivalent(isPutDown ? Of() : Of("CardPlayed", "PlayerDamaged", "AttackDeclared", "EndOfTurn"), asked);
        }

        [Test]
        public void BlagueInterdite_AContreCardAnswersAgainInTheNextTurn()
        {
            _game.Start(Of(Forbidden, "Le cancer"), Of(Karim));
            PutDown(Forbidden);
            _game.EndTurn();
            CollectionAssert.Contains(_game.YellowBin(1), Forbidden);

            PutDown(Karim);
            Play("Le cancer");

            CollectionAssert.Contains(_game.YellowBin(2), Karim);
        }

        [Test]
        public void BlagueInterdite_DestroyedInItsTurn_StillForbidsTheContreCards()
        {
            _game.Start(Of(Forbidden, "Feuille", Karim, Seb), Of("Le cancer"));
            PutDown(Forbidden);
            _game.Choose(Seb);
            _game.Choose(Forbidden);
            PutDown("Feuille");
            CollectionAssert.Contains(_game.YellowBin(1), Forbidden);

            PutDown(Karim);

            Assert.IsFalse(_window.IsOpen);
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
        }

        // ---- Attaque de la tour Eiffel: two invocations of the active player count as one -------------------------

        private void Combined(string one, string two)
        {
            Board(1, one, two);
            _game.Choose(one, two);
            PutDown("Attaque de la tour Eiffel");
        }

        [Test]
        public void Combined_TheAttackerDestroyedByAContreCard_TakesTheOther()
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Seb, Papy, "La Mort"), Of("Étouffé sous les jeux de merde", Karim, Voisin));
            ToThePile(1, "La Mort");
            Combined(Seb, Papy);
            Board(2, Karim);

            DeclareAttack(Seb, Karim);
            Play("Étouffé sous les jeux de merde", InHand(2, Voisin));

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of(Seb, Papy), _game.YellowBin(1));
            CollectionAssert.DoesNotContain(_game.Hand(1), "La Mort", "Papy Grenier asks once the turn is over");
            _game.EndTurn();
            CollectionAssert.Contains(_game.Hand(1), "La Mort");
        }

        [Test]
        public void Combined_TheAttackerThatChangesSide_EndsTheCombination()
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Seb, Papy), Of("Salut métalleux", Karim));
            Combined(Seb, Papy);
            Board(2, Karim);

            DeclareAttack(Seb, Karim);
            Play("Salut métalleux");

            AssertStars(2, Seb, 3f, 3f);
            AssertStars(1, Papy, 4f, 2f);
            Assert.IsFalse(_game.CanAttack(Papy), "the attack of the two was one");
            _board.SendToYellowBin(OnBoard(2, Seb));
            CollectionAssert.AreEqual(Of(Papy), _game.Invocations(1), "its later destruction is its own");
        }

        [Test]
        public void Combined_TheAttackerDestroyedByAContreCard_TheOneSavedHasNoAttackLeft()
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Seb, Karim, Turbo), Of("Étouffé sous les jeux de merde", Jdg, Voisin));
            Board(1, Seb, Karim);
            Assert.IsTrue(_game.Equip(Turbo, 1, Karim));
            _game.Choose(Seb, Karim);
            PutDown("Attaque de la tour Eiffel");
            Board(2, Jdg);

            DeclareAttack(Seb, Jdg);
            Play("Étouffé sous les jeux de merde", InHand(2, Voisin));

            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
            Assert.IsFalse(_game.CanAttack(Karim), "the attack of the two was one");
        }

        [Test]
        public void Combined_TheOneSentBackToTheHand_EndsTheCombination()
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Seb, Karim), Of());
            Combined(Seb, Karim);

            _board.ReturnToHand(OnBoard(1, Seb));

            AssertStars(1, Karim, 2.5f, 2.5f);
            _board.SendToYellowBin(InHand(1, Seb));
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1), "its later discard is its own");
        }

        [Test]
        public void Combined_KenavoStrikesTheSumOfTheDefenses()
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Seb, Karim), Of("Kenavo !", Jdg));
            Combined(Seb, Karim);
            Board(2, Jdg);

            DeclareAttack(Seb, Jdg);
            Play("Kenavo !", OnBoard(2, Jdg), OnBoard(1, Karim)); // 3 against 5.5

            CollectionAssert.AreEqual(Of(Seb, Karim), _game.Invocations(1));
            CollectionAssert.IsEmpty(_game.Invocations(2));
            Assert.AreEqual(27.5f, _game.Life(2));
        }

        [Test]
        public void Combined_DanseDeLaVictoire_TheTwoDoNotFightEachOther()
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Seb, Karim, Voisin), Of("Danse de la victoire", Remi));
            Combined(Seb, Karim);
            Board(1, Voisin);
            Board(2, Remi);

            Attack(Seb, Remi);
            Play("Danse de la victoire");

            CollectionAssert.AreEqual(Of(Seb, Karim), _game.Invocations(1));
            Assert.AreEqual(26.5f, _game.Life(1), "5.5 against the 2 of Le voisin");
        }

        [Test]
        public void Combined_DanseDeLaVictoire_TheTwoAreAttackedOnce()
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Voisin, JeuPourri, Papy), Of("Danse de la victoire", Remi));
            Combined(Voisin, JeuPourri); // 5.5 of defense
            Board(1, Papy);
            Board(2, Remi);

            Attack(Papy, Remi);
            Play("Danse de la victoire");

            CollectionAssert.AreEqual(Of(Voisin, JeuPourri), _game.Invocations(1));
            Assert.AreEqual(28.5f, _game.Life(1), "4 against 5.5, once");
        }

        [TestCase(Sandrine)] // the half that attacked
        [TestCase(Voisin)]
        public void Combined_DanseDeLaVictoire_SandrineDestroyedInTheCombination_TheDuelGoesOn(string striker)
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Sandrine, Voisin, JeuPourri), Of("Danse de la victoire", Remi));
            Combined(Sandrine, Voisin); // 2.5/3
            Board(1, JeuPourri); // 3.5 of defense
            Board(2, Remi);

            Attack(striker, Remi); // 2.5 against 2
            Resolved(Play("Danse de la victoire"));

            Assert.AreEqual(29f, _game.Life(1));
            CollectionAssert.IsSubsetOf(Of(Sandrine, Voisin), _game.YellowBin(1));
            // Her text counts only when she is the half that attacked
            CollectionAssert.AreEqual(striker == Sandrine ? Of() : Of(JeuPourri), _game.Invocations(1));
            _game.EndTurn();
            Assert.AreEqual(2, _game.CurrentPlayer);
        }

        [TestCase(Voisin)]
        [TestCase(Karim)]
        public void Combined_ReversDuDroit_OneSavedByTurboCradozaure_TheLifeIsLostWhicheverAttacks(string attacker)
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Voisin, Karim, Turbo), Of("Revers du droit"));
            Board(1, Voisin, Karim);
            Assert.IsTrue(_game.Equip(Turbo, 1, Voisin));
            _game.Choose(Voisin, Karim);
            PutDown("Attaque de la tour Eiffel"); // 4/4.5

            DeclareAttack(attacker, null);
            Resolved(Play("Revers du droit"));

            CollectionAssert.AreEqual(Of(Voisin), _game.Invocations(1));
            Assert.AreEqual(26.5f, _game.Life(1), "8 against 4.5");
        }

        [Test]
        public void Combined_KenavoDestroysTheTwo_ButTheOneThatNoInvocationCanDestroy()
        {
            StartTurnThree(Of("Attaque de la tour Eiffel", Voisin, Chaussette), Of("Kenavo !", Jdg));
            Combined(Voisin, Chaussette); // 2.5/3
            Board(2, Jdg);

            DeclareAttack(Voisin, Jdg);
            Play("Kenavo !", OnBoard(2, Jdg), OnBoard(1, Voisin)); // 3 against 3

            CollectionAssert.AreEqual(Of(Chaussette), _game.Invocations(1));
            AssertStars(1, Chaussette, 1f, 1f);
            CollectionAssert.IsEmpty(_game.Invocations(2));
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

        [TestCase(false)]
        [TestCase(true)]
        public void LeTripleDwa_AtTheEndOfOnesOwnTurn_NotAfterBlagueInterdite(bool isForbidden)
        {
            StartTurnThree(Of("Blague interdite", "Le triple dwa", Seb), Of(Karim));
            Bury(1, Seb);
            _bus.Publish(new CardDiedEvent { DeadCard = Cards(1).YellowCards.Single(each => each.Title == Seb), Owner = CardOwner.Player1 });
            if (isForbidden) PutDown("Blague interdite");

            var passed = 0;
            _gate.DeclareEndOfTurn(CardOwner.Player2, () => passed++); // GameLoop: the player whose turn ends is asked second
            Assert.AreEqual(!isForbidden, _window.IsOpen);
            if (isForbidden) return;

            Resolved(Play("Le triple dwa"));
            CollectionAssert.Contains(_game.Invocations(1), Seb);
            Assert.AreEqual(1, passed);
        }

        [Test]
        public void LeTripleDwa_AtTheEndOfOnesOwnTurn_AlsoForASacrificedInvocation()
        {
            StartTurnThree(Of("Le triple dwa", "Georges Tuséki", "Prof de SVT"), Of(Karim));
            Board(1, "Prof de SVT");
            PutDown("Georges Tuséki");
            CollectionAssert.Contains(_game.YellowBin(1), "Prof de SVT", "setup: sacrificed");

            _gate.DeclareEndOfTurn(CardOwner.Player2, () => { });
            Resolved(Play("Le triple dwa"));

            CollectionAssert.AreEquivalent(Of("Georges Tuséki", "Prof de SVT"), _game.Invocations(1));
        }

        [Test]
        public void LeTripleDwa_AtTheEndOfOnesOwnTurn_NoBonusEffect_AndTheOneThatCannotStayLeavesWithTheTurn()
        {
            StartTurnThree(Of("Le triple dwa", Seb, Tentacules, Papy), Of(Karim)); // Tentacules needs a Japan of its board
            foreach (var title in Of(Seb, Tentacules, Papy))
            {
                Bury(1, title);
                _bus.Publish(new CardDiedEvent { DeadCard = Cards(1).YellowCards.Single(each => each.Title == title), Owner = CardOwner.Player1 });
            }

            _gate.DeclareEndOfTurn(CardOwner.Player2, () => { });
            Resolved(Play("Le triple dwa"));
            CollectionAssert.AreEquivalent(Of(Seb, Tentacules, Papy), _game.Invocations(1));
            Assert.IsFalse(Cards(1).InvocationCards.Any(each => each.HasBonusEffect));
            Assert.IsFalse(OnBoard(1, Tentacules).Aggro, "it draws no attack");

            _game.EndTurn();
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1), "his only turn is over for Papy Grenier too");
            CollectionAssert.IsSubsetOf(Of(Tentacules, Papy), _game.YellowBin(1));
        }

        // ---- Sceaux magiques leaves for an invocation that a Contre card summons ----------------------------------

        [TestCase("Canard-signal")]
        [TestCase("Repop")]
        public void SceauxMagiques_LeavesForTheInvocationThatAContreCardSummons(string contre)
        {
            _game.Start(Of(Seb), Of(contre, Seals, Karim));
            _game.EndTurn();
            PutDown(Seals);
            _game.EndTurn();
            Board(1, Seb);
            float Shields() => _game.Resolve<IPlayerService>().GetPlayerState(CardOwner.Player2).ShieldCount;
            Assert.AreEqual(3, Shields(), "setup: the shields");

            if (contre == "Repop")
            {
                Bury(2, Karim);
                _bus.Publish(new CardDiedEvent { DeadCard = Cards(2).YellowCards.Single(each => each.Title == Karim), Owner = CardOwner.Player2 });
                Resolved(Play(contre));
            }
            else
            {
                if (!_game.Pile(2).Contains(Karim)) ToThePile(2, Karim);
                DeclareAttack(Seb, null);
                Resolved(Play(contre, InDeck(2, Karim)));
            }

            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(2));
            CollectionAssert.IsEmpty(_game.EffectCards(2));
            CollectionAssert.Contains(_game.YellowBin(2), Seals);
            Assert.AreEqual(0, Shields());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PetitePortionDeRiz_AnInvocationSpecialSummonedLater_AttacksTwice_UnlessItHadAttacked(bool hasAttacked)
        {
            StartTurnThree(Of(Rice, Karim, Seb), Of(Tentacules));
            Board(1, Seb, Karim);
            Board(2, Tentacules);
            PutDown(Rice);
            var karim = OnBoard(1, Karim);
            if (hasAttacked) Attack(Karim, Tentacules); // 2.5 against 4
            else _board.SendToYellowBin(karim);
            CollectionAssert.Contains(_game.YellowBin(1), Karim, "setup: destroyed");
            while (_window.IsOpen) _window.Close();

            Cards(1).YellowCards.Remove(karim);
            _board.SpecialSummon(CardOwner.Player1, karim);
            while (_window.IsOpen) _window.Close();
            _board.SendToYellowBin(OnBoard(2, Tentacules));

            if (!hasAttacked)
            {
                Attack(Karim, "Player");
                Attack(Karim, "Player");
            }

            Assert.IsFalse(_game.CanAttack(Karim));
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
            Assert.AreEqual(CardOwner.Player2, _window.WaitingPlayer, "Steelbook vide may answer in turn");
            _window.Close(); // "Passer"

            Resolved(claquement);
            Assert.IsFalse(_resolved.Single(e => ReferenceEquals(e.ContreCard, segpa)).Executed);
            Assert.IsFalse(outcome().Cancelled, "the game goes on");
            Assert.IsFalse(outcome().EndAttackPhase);
            CollectionAssert.Contains(_game.YellowBin(2), "Classe de Segpa");
            CollectionAssert.Contains(_game.YellowBin(1), "Claquement de doigts");
            CollectionAssert.Contains(_game.Hand(2), "Steelbook vide");
        }

        [Test]
        public void ClaquementDeDoigts_OnClaquementDeDoigts_TheFirstContreActs()
        {
            StartTurnThree(Of(Seb, "Claquement de doigts"), Of("Classe de Segpa", "Claquement de doigts"));
            Board(1, Seb);

            var outcome = DeclareAttack(Seb, null);
            var segpa = Play("Classe de Segpa");
            var cancelled = Play("Claquement de doigts");
            var last = Play("Claquement de doigts");

            Resolved(last);
            Assert.IsTrue(_resolved.Single(e => ReferenceEquals(e.ContreCard, cancelled)).Cancelled);
            Resolved(segpa);
            Assert.IsTrue(outcome().Cancelled);
            CollectionAssert.IsSubsetOf(Of("Classe de Segpa", "Claquement de doigts"), _game.YellowBin(2));
            CollectionAssert.Contains(_game.YellowBin(1), "Claquement de doigts");
        }

        [Test]
        public void Slime_OnAContre_ItGoesBackToTheHandAndCannotBePlayedBeforeTheNextTurn()
        {
            StartTurnThree(Of(Seb, "Slime"), Of("Classe de Segpa"));
            Board(1, Seb);

            var outcome = DeclareAttack(Seb, null);
            var segpa = Play("Classe de Segpa");
            Resolved(Play("Slime"));

            Assert.IsTrue(_resolved.Single(e => ReferenceEquals(e.ContreCard, segpa)).Cancelled);
            Assert.IsFalse(outcome().Cancelled, "the attack goes on");
            CollectionAssert.Contains(_game.Hand(2), "Classe de Segpa");
            CollectionAssert.Contains(_game.YellowBin(1), "Slime");

            DeclareAttack(Seb, null);
            Assert.IsFalse(_window.IsOpen, "not again in this turn");
            _game.EndTurn();
            _game.EndTurn();
            DeclareAttack(Seb, null);
            Assert.IsTrue(_window.IsOpen, "from the next turn");
        }

        [Test]
        public void InjonctionDuTribunal_OnAShinyContre_DiscardsTheChosenCardAndTheContreGoesToTheBin()
        {
            StartTurnThree(Of(Seb, "Injonction du tribunal", Karim, Voisin), Of("Sauvegarde effacée"));
            Board(1, Seb);
            Attack(Seb, "Player");
            var discard = InHand(1, Voisin);

            Play("Sauvegarde effacée");
            Resolved(Play("Injonction du tribunal", discard));

            Assert.AreEqual(27f, _game.Life(2), "the damage stays");
            CollectionAssert.Contains(_game.YellowBin(2), "Sauvegarde effacée");
            CollectionAssert.IsSubsetOf(Of("Injonction du tribunal", Voisin), _game.YellowBin(1));
            CollectionAssert.Contains(_game.Hand(1), Karim);
        }

        [Test]
        public void InjonctionDuTribunal_TheCardBeingPutDownCannotBeTheDiscard()
        {
            _game.Start(Of(Karim, "Injonction du tribunal", Voisin), Of("Slime"));

            PutDown(Karim);
            Play("Slime");
            var choices = _eligibility.ChoicesFor(InHand(1, "Injonction du tribunal"), CardOwner.Player1, _window.CurrentTrigger);
            CollectionAssert.DoesNotContain(choices, InHand(1, Karim));
            CollectionAssert.Contains(choices, InHand(1, Voisin));
            Resolved(Play("Injonction du tribunal", InHand(1, Voisin)));

            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
            CollectionAssert.DoesNotContain(_game.YellowBin(1), Karim);
            CollectionAssert.Contains(_game.YellowBin(1), Voisin);
        }

        [Test]
        public void ACardThatHasLeftTheHandDuringTheReaction_IsNotPutDown()
        {
            _game.Start(Of(Karim), Of("Slime"));
            PutDown(Karim);
            Assert.IsTrue(_window.IsOpen);

            Bury(1, Karim);
            _window.Close(); // "Passer"

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.AreEqual(Of(Karim), _game.YellowBin(1));
        }

        [Test]
        public void NotOffered_InjonctionOnAContreThatIsNotShiny()
        {
            StartTurnThree(Of(Seb, "Injonction du tribunal", Karim), Of("Classe de Segpa"));
            Board(1, Seb);

            var outcome = DeclareAttack(Seb, null);
            Resolved(Play("Classe de Segpa"));

            Assert.IsTrue(outcome().Cancelled);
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
            _window.Close(); // "Passer": Claquement de doigts could answer

            Resolved(steelbook);
            Assert.IsFalse(outcome().Cancelled, "the game goes on");
            CollectionAssert.Contains(_game.Pile(2), "Classe de Segpa");
            CollectionAssert.DoesNotContain(_game.Hand(2), "Classe de Segpa");
            CollectionAssert.Contains(_game.YellowBin(1), "Steelbook vide");
            CollectionAssert.AreNotEqual(unshuffled, _game.Pile(2).Where(title => title != "Classe de Segpa").ToArray(), "deck shuffled");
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

        // ---- what a Contre card does to a player, answered in the turn of either ----------------------------------

        [Test]
        public void LeCancer_InOnesOwnTurn_OnTheInvocationThatRepopBringsBack()
        {
            StartTurnThree(Of(Seb, "Le cancer"), Of("Repop", Karim));
            Board(1, Seb);
            Board(2, Karim);
            Attack(Seb, Karim);

            Play("Repop");
            Assert.AreEqual(CardOwner.Player1, _window.WaitingPlayer);
            Assert.AreEqual(ContreTrigger.SpecialSummon, _window.CurrentTrigger.Kind);
            Resolved(Play("Le cancer"));

            CollectionAssert.IsEmpty(_game.Invocations(2));
            CollectionAssert.IsSubsetOf(Of(Karim, "Repop"), _game.YellowBin(2));
            CollectionAssert.Contains(_game.YellowBin(1), "Le cancer");
        }

        [Test]
        public void LeCancer_InOnesOwnTurn_OnTheInvocationOfCanardSignal_TheAttackWaitsForTheLastWindow()
        {
            StartTurnThree(Of(Seb, "Le cancer"), Of("Canard-signal", Karim));
            Board(1, Seb);
            var calls = 0;

            _gate.Declare(Attacked(Seb, null), _ => calls++);
            Play("Canard-signal", InHand(2, Karim));
            Assert.AreEqual(CardOwner.Player1, _window.WaitingPlayer);
            Assert.AreEqual(0, calls, "the attack still waits");
            Resolved(Play("Le cancer"));

            Assert.AreEqual(1, calls);
            CollectionAssert.IsEmpty(_game.Invocations(2));
            CollectionAssert.Contains(_game.YellowBin(2), Karim);
        }

        [Test]
        public void LeCancer_InOnesOwnTurn_OnTheInvocationThatAssistBrings()
        {
            StartTurnThree(Of(Seb, "Le cancer"), Of("Assist' !", Remi, Karim));
            Board(1, Seb);
            Board(2, Karim);

            DeclareAttack(Seb, Karim);
            Play("Assist' !", InHand(2, Remi));
            Resolved(Play("Le cancer"));

            CollectionAssert.IsEmpty(_game.Invocations(2));
            CollectionAssert.Contains(_game.YellowBin(2), Remi);
            CollectionAssert.Contains(_game.Hand(2), Karim);
        }

        [Test]
        public void LeCancer_InOnesOwnTurn_OnAnInvocationOfLeTripleDwa_TheEndOfTheTurnWaits()
        {
            StartTurnThree(Of(Seb, Jdg, "Le cancer"), Of("Le triple dwa", Karim, Voisin));
            Board(1, Seb, Jdg);
            Board(2, Karim, Voisin);
            Attack(Seb, Karim);
            Attack(Jdg, Voisin);
            var passed = 0;

            _gate.DeclareEndOfTurn(CardOwner.Player1, () => passed++);
            Play("Le triple dwa");
            Assert.AreEqual(ContreTrigger.SpecialSummon, _window.CurrentTrigger.Kind);
            Assert.AreEqual(0, passed);
            var target = ((IInGameCard)_window.CurrentTrigger.Target).Title;
            Resolved(Play("Le cancer"));

            Assert.AreEqual(1, passed);
            CollectionAssert.AreEqual(Of(target == Karim ? Voisin : Karim), _game.Invocations(2));
            CollectionAssert.Contains(_game.YellowBin(2), target);
        }

        [TestCase("Hitbox buguée")] // the attack of Seb: 3
        [TestCase("Revers du droit")] // twice 3 against a defence of 3
        public void Cependant_InOnesOwnTurn_OnTheLifeThatAContreCardTakes(string contre)
        {
            StartTurnThree(Of(Seb, "Cependant !"), Of(contre));
            Board(1, Seb);
            SetLife(20f, CardOwner.Player1);

            var outcome = DeclareAttack(Seb, null);
            Play(contre);
            Assert.AreEqual(17f, _game.Life(1));
            Assert.AreEqual(3f, _window.CurrentTrigger.Damage);
            Resolved(Play("Cependant !"));

            Assert.AreEqual(23f, _game.Life(1));
            Assert.IsTrue(outcome().Cancelled);
        }

        [Test]
        public void Cependant_InOnesOwnTurn_OnAllTheLifeThatDanseDeLaVictoireTakes()
        {
            StartTurnThree(Of(Papy, Karim, Voisin, "Cependant !"), Of("Danse de la victoire", Remi));
            Board(1, Papy, Karim, Voisin);
            Board(2, Remi);
            SetLife(20f, CardOwner.Player1);
            Attack(Papy, Remi);

            Play("Danse de la victoire");
            Assert.AreEqual(3.5f, _window.CurrentTrigger.Damage, "4 against 2.5 and 2, lost together");
            Resolved(Play("Cependant !"));

            Assert.AreEqual(23.5f, _game.Life(1));
        }

        [Test]
        public void SauvegardeEffacee_InOnesOwnTurn_OnCrotteDeNez_TheCardBeingPlayedWaitsForTheLastWindow()
        {
            _game.Start(Of(Karim, "Sauvegarde effacée"), Of("Crotte de nez"));

            PutDown(Karim);
            Play("Crotte de nez");
            Assert.AreEqual(27f, _game.Life(1));
            CollectionAssert.IsEmpty(_game.Invocations(1), "the card still waits");
            Resolved(Play("Sauvegarde effacée"));

            Assert.AreEqual(30f, _game.Life(1));
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
        }

        [Test]
        public void Kenavo_WhatItsStrikeDoes_IsAnsweredByThePlayerWhoAttacked()
        {
            StartTurnThree(Of(Seb, "Repop", "Sauvegarde effacée"), Of("Kenavo !", Papy));
            Board(1, Seb);
            Board(2, Papy);

            var outcome = DeclareAttack(Seb, Papy);
            Play("Kenavo !", OnBoard(2, Papy));
            Assert.AreEqual(29f, _game.Life(1)); // 4 against 3
            Assert.AreEqual(ContreTrigger.CardDied, _window.CurrentTrigger.Kind);
            Play("Repop");
            Assert.AreEqual(ContreTrigger.PlayerDamaged, _window.CurrentTrigger.Kind);
            Resolved(Play("Sauvegarde effacée"));

            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            Assert.AreEqual(30f, _game.Life(1));
            Assert.IsTrue(outcome().Cancelled, "the attacker was destroyed");
        }

        [Test]
        public void Repop_OnTheInvocationThatTheAnswerOfTheActivePlayerDestroys()
        {
            StartTurnThree(Of(Seb, "Danse de la victoire"), Of("Kenavo !", "Repop", Papy, Karim));
            Board(1, Seb);
            Board(2, Papy, Karim);

            DeclareAttack(Seb, Karim);
            Play("Kenavo !", OnBoard(2, Papy)); // destroys Seb
            Assert.AreEqual(CardOwner.Player1, _window.WaitingPlayer);
            Play("Danse de la victoire"); // Papy destroys Karim
            Assert.AreEqual(CardOwner.Player2, _window.WaitingPlayer);
            Assert.AreEqual(28.5f, _game.Life(2)); // 4 against 2.5
            Resolved(Play("Repop"));

            CollectionAssert.AreEquivalent(Of(Papy, Karim), _game.Invocations(2));
        }

        [Test]
        public void Repop_InOnesOwnTurn_OnTheInvocationThatLeCancerSentToTheBin()
        {
            _game.Start(Of(JeuPourri, "Repop"), Of("Le cancer"));

            PutDown(JeuPourri);
            Play("Le cancer");
            Resolved(Play("Repop"));

            CollectionAssert.AreEqual(Of(JeuPourri), _game.Invocations(1));
            CollectionAssert.DoesNotContain(_game.YellowBin(1), JeuPourri);
        }

        [Test]
        public void Repop_InOnesOwnTurn_AnInvocationThatHasAttacked_HasNoAttackLeftBeforeTheNextTurn()
        {
            StartTurnThree(Of(Seb, "Repop"), Of("Sauvegarde effacée"));
            PutDown(Seb);
            Attack(Seb, "Player");

            Play("Sauvegarde effacée");
            Resolved(Play("Repop"));

            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            Assert.IsFalse(_game.CanAttack(Seb), "one attack in the turn");
            _game.EndTurn();
            _game.EndTurn();
            _game.NextPhase();
            Assert.IsTrue(_game.CanAttack(Seb), "from the next turn");
        }

        [Test]
        public void Repop_InOnesOwnTurn_AnAllyDestroyedByDanse_KeepsItsAttackOnlyIfItHadNotAttacked([Values] bool hasAttacked)
        {
            StartTurnThree(Of(Papy, Karim, "Repop"), Of("Danse de la victoire", Remi, Voisin));
            Board(1, Papy, Karim);
            Board(2, Remi, Voisin);
            if (hasAttacked)
            {
                Attack(Karim, Voisin);
                _window.Close(); // "Passer" on Danse de la victoire
            }
            Attack(Papy, Remi);

            Play("Danse de la victoire");
            Resolved(Play("Repop"));

            CollectionAssert.AreEquivalent(Of(Papy, Karim), _game.Invocations(1));
            Assert.AreEqual(!hasAttacked, _game.CanAttack(Karim));
        }

        [Test]
        public void LastLifePoints_TakenByAContreCardInOnesOwnTurn_OnlySauvegardeEffaceeSaves()
        {
            StartTurnThree(Of(Seb, "Cependant !", "Sauvegarde effacée"), Of("Hitbox buguée"));
            Board(1, Seb);
            SetLife(2f, CardOwner.Player1);

            DeclareAttack(Seb, null);
            Play("Hitbox buguée");
            Assert.AreEqual(0f, _game.Life(1));
            Assert.IsTrue(_window.IsLastChance);
            CollectionAssert.AreEqual(Of("Sauvegarde effacée"), _window.EligibleCards.Select(each => each.Title));
            Resolved(Play("Sauvegarde effacée"));

            Assert.AreEqual(2f, _game.Life(1));
            Assert.IsFalse(_window.IsLastChance);
        }

        [Test]
        public void LastLifePoints_TakenByAContreCardInOnesOwnTurn_NothingToSaveThem_NoWindow()
        {
            StartTurnThree(Of(Seb, "Cependant !"), Of("Hitbox buguée"));
            Board(1, Seb);
            SetLife(2f, CardOwner.Player1);

            DeclareAttack(Seb, null);
            Resolved(Play("Hitbox buguée"));

            Assert.AreEqual(1, _opened);
            Assert.IsFalse(_window.IsLastChance, "nothing holds the end of the duel");
        }

        [Test]
        public void NotOffered_WhatAContreCardCostsItsOwnPlayer()
        {
            StartTurnThree(Of(Seb), Of("Kenavo !", "Repop", "Cependant !", Voisin));
            Board(1, Seb);
            Board(2, Voisin);

            DeclareAttack(Seb, Voisin);
            Resolved(Play("Kenavo !")); // 1.5 against 3: Le voisin loses its own attack

            CollectionAssert.Contains(_game.YellowBin(2), Voisin);
            Assert.AreEqual(28.5f, _game.Life(2));
            Assert.AreEqual(1, _opened);
        }

        [Test]
        public void NotOffered_RepopToThePlayerWhoseInvocationDiesInItsOwnAttack()
        {
            StartTurnThree(Of(Karim, "Repop"), Of("Repop", Karim));
            Board(1, Karim);
            Board(2, Karim);

            Attack(Karim, Karim); // equal stars: both are destroyed
            Assert.AreEqual(CardOwner.Player2, _window.WaitingPlayer);
            _window.Close(); // "Passer"

            Assert.IsFalse(_window.IsOpen, "no Contre card was played");
            CollectionAssert.Contains(_game.YellowBin(1), Karim);
        }

        [Test]
        public void AChainInOnesOwnTurn_GoesToAnyDepth_AndSparesTheCardBeingPutDown()
        {
            _game.Start(Of(Karim, "Sauvegarde effacée", "Injonction du tribunal", Voisin), Of("Crotte de nez", "Slime"));

            PutDown(Karim);
            Play("Crotte de nez");
            var sauvegarde = Play("Sauvegarde effacée");
            Assert.AreEqual(CardOwner.Player2, _window.WaitingPlayer);
            Play("Slime");
            Assert.AreEqual(CardOwner.Player1, _window.WaitingPlayer);
            var choices = _eligibility.ChoicesFor(InHand(1, "Injonction du tribunal"), CardOwner.Player1, _window.CurrentTrigger);
            CollectionAssert.DoesNotContain(choices, InHand(1, Karim));
            CollectionAssert.IsEmpty(_game.Invocations(1));
            Play("Injonction du tribunal", InHand(1, Voisin));

            Resolved(sauvegarde);
            Assert.AreEqual(30f, _game.Life(1));
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(1), Voisin);
        }

        // ---- found on 2026-12-31: a card that can no longer act, and what a change of side keeps -------------------

        private void AssertStars(int player, string title, float attack, float defence, string when = null) =>
            Assert.AreEqual((attack, defence), (_game.AttackOf(player, title), _game.DefenseOf(player, title)), title + " of player " + player + " " + when);

        [TestCase("Feuille")]
        [TestCase("Croisement des effluves")]
        public void AnEffectCardWhoseCostCanNoLongerBePaid_IsNotPlayedAndCostsNothing(string effect)
        {
            const string Claquement = "Claquement de doigts";
            _game.Start(Of(effect, Claquement, Jdg), Of("Mauvaise traduction"));
            Board(1, Jdg);
            foreach (var title in _game.Hand(1).Except(Of(effect, Claquement)).ToList()) ToThePile(1, title);
            var pile = _game.Pile(1);

            PutDown(effect);
            Play("Mauvaise traduction");
            Play(Claquement);

            CollectionAssert.IsEmpty(_game.Shown.Where(line => line.EndsWith(": []")), "nothing can be chosen in this window: it cannot be closed");
            CollectionAssert.AreEqual(Of(effect), _game.Hand(1));
            CollectionAssert.IsEmpty(_game.EffectCards(1));
            CollectionAssert.AreEqual(Of(Jdg), _game.Invocations(1));
            CollectionAssert.AreEqual(pile, _game.Pile(1));
            IsToldOnceThatItStaysInTheHand(effect);
        }

        /// <summary>Not under the return screen: once the phone is back ("Continuer").</summary>
        private void IsToldOnceThatItStaysInTheHand(string title)
        {
            var message = "message \"Attention\": \"" + title + " ne peut plus être jouée : ses conditions ne sont plus remplies. Elle reste dans ta main.\"";
            CollectionAssert.DoesNotContain(_game.Shown, message, "under the return screen");
            _bus.Publish(new ContreHandoffEndedEvent());
            _bus.Publish(new ContreHandoffEndedEvent());
            Assert.AreEqual(1, _game.Shown.Count(line => line == message), string.Join("\n", _game.Shown));
        }

        [Test]
        public void ARefusedCard_IsNotToldOverTheResultOfTheDuel()
        {
            _game.Start(Of("Feuille", "Claquement de doigts", Jdg), Of("Mauvaise traduction"));
            Board(1, Jdg);
            foreach (var title in _game.Hand(1).Except(Of("Feuille", "Claquement de doigts")).ToList()) ToThePile(1, title);
            PutDown("Feuille");
            Play("Mauvaise traduction");
            Play("Claquement de doigts");

            _game.Resolve<JDG.Infrastructure.Services.GameStateService>().SetPhase(Phase.GameOver); // the return screen goes away by itself
            _bus.Publish(new ContreHandoffEndedEvent());

            CollectionAssert.IsEmpty(_game.Shown);
        }

        [Test]
        public void AnEffectCardOnTheHandOfTheOpponent_WhoseLastCardWasTheContre_IsNotPlayed()
        {
            const string Passage = "Passage secret dans le mur du voisin";
            _game.Start(Of(Passage, "Claquement de doigts"), Of("Mauvaise traduction"));
            foreach (var title in _game.Hand(2).Where(each => each != "Mauvaise traduction").ToList()) ToThePile(2, title);

            PutDown(Passage);
            Play("Mauvaise traduction");
            Play("Claquement de doigts");

            CollectionAssert.IsEmpty(_game.Shown);
            CollectionAssert.Contains(_game.Hand(1), Passage);
            CollectionAssert.IsEmpty(_game.EffectCards(1));
        }

        [Test]
        public void AnInvocationThatChangesSide_LeavesTheTwinOfItsNewBoardAsItWas()
        {
            StartTurnThree(Of(Seb, "Hypno-boobs", Karim), Of(Seb, "Salut métalleux"));
            Board(1, Seb, Karim);
            Assert.IsTrue(_game.Equip("Hypno-boobs", 1, Seb));
            Board(2, Seb);

            DeclareAttack(Karim, Seb);
            Play("Salut métalleux");

            CollectionAssert.AreEquivalent(Of(Seb, Karim), _game.Invocations(2));
            Assert.IsTrue(OnBoard(1, Seb).CantBeAttack, "the one that wears Hypno-boobs");
            Assert.IsFalse(OnBoard(2, Seb).CantBeAttack, "the bare one");
        }

        [Test]
        public void TheStarsDaffyEarned_StayWithHimOnTheOtherBoardAndBackHome()
        {
            StartTurnThree(Of("Le Hard Corner", Seb, "Daffy"), Of(Karim, "Salut métalleux"));
            PutDown("Le Hard Corner");
            Board(1, Seb);
            PutDown("Daffy"); // "Oui": Seb Du Grenier is sacrificed
            Board(2, Karim);
            AssertStars(1, "Daffy", 6f, 4f, "under Le Hard Corner");

            DeclareAttack("Daffy", Karim);
            Play("Salut métalleux");

            AssertStars(2, "Daffy", 4.5f, 4.5f, "taken: no field card there");
            _game.EndTurn();
            _game.EndTurn();
            AssertStars(1, "Daffy", 6f, 4f, "back home");
        }

        [Test]
        public void AHalvedAttackAndTheStepOfAnEffectCard_StayWithTheInvocationThatChangesSide()
        {
            StartTurnThree(Of("Mauvais doublage", Remi), Of(Karim, "Salut métalleux"));
            Board(1, Remi);
            Board(2, Karim);
            OnBoard(1, Remi).AttackDivisor = 2f; // as Koaloutre-Ornithambas once it has destroyed a field card
            PutDown("Mauvais doublage");
            AssertStars(1, Remi, 2f, 1.5f, "3/2 halved, then swapped");

            DeclareAttack(Remi, Karim);
            Play("Salut métalleux");

            AssertStars(2, Remi, 2f, 1.5f, "taken in the turn of Mauvais doublage");
            _game.EndTurn();
            AssertStars(2, Remi, 1.5f, 2f, "Mauvais doublage has left");
        }

        [TestCase(Cassette, 0.25f, 0f)]
        [TestCase("Parachute doré", 0f, 0.25f)]
        public void TheHandCounted_IsTheOneOfThePlayerWhoControlsTheInvocation(string equipment, float attack, float defence)
        {
            const string Barry = "Barry Redfield"; // 2.5/2
            void AssertCounted(int holder, string when)
            {
                Assert.AreNotEqual(_game.Hand(1).Length, _game.Hand(2).Length, "setup: the two hands cannot be told apart");
                var held = _game.Hand(holder).Length;
                AssertStars(holder, Barry, 2.5f + attack * held, 2f + defence * held, when);
            }

            StartTurnThree(Of(Barry, equipment), Of(Karim, "Salut métalleux"));
            Board(1, Barry);
            Assert.IsTrue(_game.Equip(equipment, 1, Barry));
            Board(2, Karim);
            ToThePile(1, _game.Hand(1).First());
            ToThePile(1, _game.Hand(1).First());
            DeclareAttack(Barry, Karim);
            Play("Salut métalleux");

            AssertCounted(2, "taken");
            _game.EndTurn();
            AssertCounted(2, "after the draw of the new holder");
            foreach (var title in _game.Hand(2).Take(3)) Bury(2, title);
            AssertCounted(2, "after three discards of the new holder");
            _game.EndTurn();
            AssertCounted(1, "back home");
        }

        [Test]
        public void TheFamilyOfConvocationAuLycee_DoesNotStayOnAnInvocationThatLeftItsBoard()
        {
            StartTurnThree(Of("Le Hard Corner", "Convocation au lycée", Jdg), Of(Karim, "Salut métalleux"));
            PutDown("Le Hard Corner");
            Board(1, Jdg);
            var own = _game.FamiliesOf(1, Jdg);
            PutDown("Convocation au lycée");
            Board(2, Karim);
            AssertStars(1, Jdg, 4.5f, 2.5f, "HardCorner by Convocation au lycée");

            DeclareAttack(Jdg, Karim);
            Play("Salut métalleux");
            CollectionAssert.AreEqual(own, _game.FamiliesOf(2, Jdg));

            _game.Say(false); // Convocation au lycée is not kept
            _game.EndTurn();
            _game.EndTurn();
            CollectionAssert.AreEqual(own, _game.FamiliesOf(1, Jdg));
            AssertStars(1, Jdg, 3f, 3f, "back home, without Convocation au lycée");
        }

        // ---- the official FAQ of 2018 and the authors' videos ------------------------------------------------------

        [Test]
        public void CrotteDeNez_CountsTheInvocationsPutOnTheBoardByAnotherCard()
        {
            _game.Start(Of("Cliché Raciste", "Tentacules", Damage), Of("Crotte de nez"));
            ToThePile(1, "Tentacules");
            PutDown("Cliché Raciste"); // "Oui": Tentacules comes with it
            _window.Close(); // "Passer"
            CollectionAssert.AreEquivalent(Of("Cliché Raciste", "Tentacules"), _game.Invocations(1));

            PutDown(Damage);
            Play("Crotte de nez");

            Assert.AreEqual(24f, _game.Life(1), "3 for each of the two");
        }

        [TestCase(1)]
        [TestCase(2)]
        public void Assist_TheEquipmentGoesBackToTheHandWithTheInvocation(int player)
        {
            const string Salami = "Le salami";
            _game.Start(player == 1 ? Of(Seb, Salami) : Of(Seb), player == 1 ? Of("Assist' !", Karim, Papy) : Of("Assist' !", Karim, Papy, Salami));
            _game.EndTurn();
            Board(1, Seb);
            Board(2, Karim);
            if (player == 1) _game.EndTurn();
            Assert.IsTrue(_game.Equip(Salami, 2, Karim));
            if (player == 2) _game.EndTurn();

            DeclareAttack(Seb, Karim);
            Play("Assist' !", InHand(2, Papy));

            CollectionAssert.Contains(_game.Hand(2), Karim);
            CollectionAssert.Contains(_game.Hand(player), Salami, "the hand of the player who laid it");
            CollectionAssert.DoesNotContain(_game.YellowBin(player), Salami);
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        [Test]
        public void Slime_OnStudioDeScenaristesCanadien_ItsFiveDestructionsStartAgain()
        {
            const string Studio = "Studio de scénaristes Canadien";
            _game.Start(Of(Studio), Of("Slime"));
            var studio = (InGameInvocationCard)InHand(1, Studio);
            studio.IncrementNumberDeaths();

            PutDown(Studio);
            Play("Slime");

            CollectionAssert.Contains(_game.Hand(1), Studio);
            Assert.AreEqual(0, studio.NumberOfDeaths);
        }

        [Test]
        public void DictateurSympa_WhoseSacrificeCanNoLongerBePaid_StaysInTheHand()
        {
            const string Dictateur = "Dictateur Sympa", Claquement = "Claquement de doigts";
            _game.Start(Of(Dictateur, Claquement, Cassette, Karim, Damage), Of("Le cancer"));
            Board(1, Karim);
            Assert.IsTrue(_game.Equip(Cassette, 1, Karim));
            foreach (var title in _game.Hand(1).Except(Of(Dictateur, Claquement, Damage)).ToList()) ToThePile(1, title);
            Assert.AreEqual(3.25f, _game.AttackOf(1, Karim), "setup: 3 once Dictateur Sympa has left the hand");

            PutDown(Dictateur);
            Play("Le cancer");
            Play(Claquement); // one card less in the hand: 2.75

            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
            CollectionAssert.Contains(_game.Hand(1), Dictateur);
            IsToldOnceThatItStaysInTheHand(Dictateur);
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

        private void Bury(int player, string title) => Cards(player).YellowCards.Add(Take(player, title));

        private void ToThePile(int player, string title) => Cards(player).Deck.Add(Take(player, title));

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
            var combat = _game.Resolve<CombatService>();
            combat.Attacker = OnBoard(1, attacker);
            combat.DeclareAttack();
            _gate.Declare(Attacked(attacker, target), result =>
            {
                outcome = result;
                if (result.Cancelled) combat.SpendDeclaredAttack();
            });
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
