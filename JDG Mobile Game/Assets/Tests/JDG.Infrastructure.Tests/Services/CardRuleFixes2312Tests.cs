using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.CardRules;
using JDG.Infrastructure.Cards;
using NSubstitute;
using NUnit.Framework;
using Services;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// The card rules fixed on 2026-12-23 (fa649115..8abc27f4), each played through the game services of CardRuleGame.
    /// </summary>
    [TestFixture]
    public class CardRuleFixes2312Tests
    {
        private const string Seb = "Seb Du Grenier";
        private const string Jdg = "Joueur Du Grenier";
        private const string Karim = "Karim";
        private const string Texas = "Texas Granger";
        private const string Juron = "Enfant De Juron";
        private const string BonFlic = "Bon flic";
        private const string JeuPourri = "Jeu pourri";
        private const string Patate = "Patate";
        private const string Terreur = "Bébé Terreur-Nocturne";
        private const string Youtube = "Youtube Money";
        private const string Cicatrice = "Cicatrice maudite";
        private const string Bionique = "Main bionique";
        private const string Canarang = "Canarang";
        private const string Zozan = "Zozan Kebab";
        private const string Koaloutre = "Koaloutre-Ornithambas Lapinzord nain de Californie";

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private CardRuleGame _game;

        [OneTimeSetUp]
        public void CreateGame() => _game = new CardRuleGame();

        [OneTimeTearDown]
        public void DisposeGame() => _game.Dispose();

        [TearDown]
        public void NoError() => CollectionAssert.IsEmpty(_game.Errors);

        private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);

        private PlayerCards Cards(int player) => Field<PlayerCards[]>(_game, "_cards")[player - 1];

        private static string[] Of(params string[] titles) => titles;

        private InGameInvocationCard Invocation(int player, string title) => Cards(player).InvocationCards.First(card => card.Title == title);

        private InGameCard Take(int player, string title)
        {
            var cards = Cards(player);
            var card = cards.HandCards.Concat(cards.Deck).First(each => each.Title == title);
            if (!cards.HandCards.Remove(card)) cards.Deck.Remove(card);
            return card;
        }

        // The board as an earlier turn left it: the cards are laid with nothing asked
        private void Board(int player, params string[] titles)
        {
            foreach (var title in titles) Cards(player).InvocationCards.Add((InGameInvocationCard)Take(player, title));
        }

        // Nobody attacks on the first turn of the game: player one's second turn
        private void ToTurnThree()
        {
            _game.EndTurn();
            _game.EndTurn();
        }

        private void PutDown(string title) => Assert.IsTrue(_game.PutDown(title), "put down " + title);

        private void Equip(string equipment, int player, string invocation) =>
            Assert.IsTrue(_game.Equip(equipment, player, invocation), "equip " + equipment + " on " + invocation);

        private void Attack(string attacker, string target)
        {
            if (_game.Phase == "Choose") _game.NextPhase();
            Assert.IsTrue(_game.Attack(attacker, target), attacker + " attacks " + target);
        }

        private bool CanAttackNow(string invocation)
        {
            if (_game.Phase == "Choose") _game.NextPhase();
            return _game.CanAttack(invocation);
        }

        // ---- 1. an equipment leaves the board with its invocation, to the yellow bin of its owner -----------------

        [Test]
        public void AnEquipmentOnAnInvocationThatDiesInAFight_GoesToTheBinOfTheEquipmentOwner()
        {
            _game.Start(Of(Seb, "Deltaplane"), Of(Karim));
            ToTurnThree();
            Board(2, Karim);
            PutDown(Seb);
            Equip("Deltaplane", 2, Karim);

            Attack(Seb, Karim);

            CollectionAssert.Contains(_game.YellowBin(2), Karim);
            CollectionAssert.Contains(_game.YellowBin(1), "Deltaplane");
            CollectionAssert.DoesNotContain(_game.YellowBin(2), "Deltaplane");
        }

        [Test]
        public void ASacrificedInvocation_LeavesItsEquipmentInTheYellowBin()
        {
            _game.Start(Of(Texas, Bionique, "Georges Tuséki"), Of());
            Board(1, Texas);
            Equip(Bionique, 1, Texas);

            PutDown("Georges Tuséki");

            CollectionAssert.Contains(_game.YellowBin(1), Texas);
            CollectionAssert.Contains(_game.YellowBin(1), Bionique);
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        [Test]
        public void ASacrificedInvocationWearingAnEquipmentOfTheOpponent_SendsItToTheOpponentsBin()
        {
            _game.Start(Of(Texas, "Georges Tuséki"), Of("Hypno-boobs"));
            Board(1, Texas);
            var texas = Invocation(1, Texas);
            _game.EndTurn();
            Equip("Hypno-boobs", 1, Texas);
            Assert.IsTrue(texas.CantBeAttack, "protected by the equipment");
            _game.EndTurn();

            PutDown("Georges Tuséki");

            CollectionAssert.Contains(_game.YellowBin(1), Texas);
            CollectionAssert.Contains(_game.YellowBin(2), "Hypno-boobs");
            CollectionAssert.DoesNotContain(_game.YellowBin(1), "Hypno-boobs");
            Assert.IsNull(texas.EquipmentCard);
            Assert.IsFalse(texas.CantBeAttack, "protection of the lost equipment");
        }

        [Test]
        public void AnInvocationDestroyedByLaMort_LeavesItsEquipmentInTheBinOfTheEquipmentOwner()
        {
            _game.Start(Of("La Mort", Bionique), Of(Karim));
            FillYellowBin(1, 10);
            Board(2, Karim);
            Equip(Bionique, 2, Karim);

            PutDown("La Mort");

            CollectionAssert.Contains(_game.YellowBin(2), Karim);
            CollectionAssert.Contains(_game.YellowBin(1), Bionique);
        }

        [Test]
        public void BabsKeepsTheProtectionOfHypnoBoobs_WhenTheBoardChanges()
        {
            _game.Start(Of("Babs", "Hypno-boobs", Karim), Of());
            Board(1, "Babs");
            Equip("Hypno-boobs", 1, "Babs");

            PutDown(Karim);

            Assert.IsTrue(Invocation(1, "Babs").CantBeAttack);
        }

        // ---- 2. a dead invocation gets back what its equipment had changed -------------------------------------------

        [Test]
        public void AnInvocationThatDiesInAFight_LosesTheDirectAttackOfItsEquipment()
        {
            _game.Start(Of(Karim, Canarang, "Plume de phénix"), Of(Juron));
            ToTurnThree();
            Board(2, Juron);
            PutDown(Karim);
            Equip(Canarang, 1, Karim);
            var karim = Invocation(1, Karim);
            Assert.IsTrue(karim.CanDirectAttack, "Canarang gives the direct attack");

            Attack(Karim, Juron);

            CollectionAssert.Contains(_game.YellowBin(1), Karim);
            CollectionAssert.Contains(_game.YellowBin(1), Canarang);
            Assert.IsFalse(karim.CanDirectAttack);
            Assert.IsNull(karim.EquipmentCard);

            _game.EndTurn();
            _game.EndTurn();
            _game.Choose(Karim);
            PutDown("Plume de phénix");
            CollectionAssert.Contains(_game.Invocations(1), Karim);
            _game.NextPhase();
            CollectionAssert.DoesNotContain(_game.Targets(Karim), "Player", "back on the board");
        }

        // ---- 3. the cards that ask for a sacrifice, and what they do next -----------------------------------------

        [Test]
        public void DictateurSympa_SacrificesTheChosenInvocationAndLaysAFieldCardOfThePile()
        {
            _game.Start(Of("Dictateur Sympa", Seb, Jdg, Karim, BonFlic, JeuPourri, "Le Japon", Zozan), Of());
            Board(1, Seb, Jdg);
            _game.Choose(Jdg);
            _game.Choose(Zozan);

            PutDown("Dictateur Sympa");

            CollectionAssert.Contains(_game.YellowBin(1), Jdg);
            CollectionAssert.Contains(_game.Invocations(1), Seb);
            Assert.AreEqual(Zozan, _game.FieldCard(1));
            CollectionAssert.DoesNotContain(_game.Pile(1), Zozan);
        }

        [Test]
        public void JeanClaude_SacrificesTheTwoChosenDevelopers()
        {
            _game.Start(Of("Jean-Claude", "Rémi", "Jérôme", "Jean-Philippe Hardfist"), Of());
            Board(1, "Rémi", "Jérôme", "Jean-Philippe Hardfist");
            _game.Choose("Jérôme", "Jean-Philippe Hardfist");

            PutDown("Jean-Claude");

            CollectionAssert.AreEquivalent(Of("Jérôme", "Jean-Philippe Hardfist"), _game.YellowBin(1));
            CollectionAssert.AreEquivalent(Of("Rémi", "Jean-Claude"), _game.Invocations(1));
        }

        [Test]
        public void JeanGuy_SacrificesTheTwoChosenHardCorners()
        {
            _game.Start(Of("Jean-Guy", "Petite caille", "Daffy", "Nounours", "Le salami", Bionique), Of());
            Board(1, "Petite caille", "Daffy", "Nounours");
            Equip("Le salami", 1, "Daffy");
            Equip(Bionique, 1, "Nounours");
            _game.Choose("Daffy", "Nounours");

            PutDown("Jean-Guy");

            CollectionAssert.IsSupersetOf(_game.YellowBin(1), Of("Daffy", "Nounours", "Le salami", Bionique));
            CollectionAssert.AreEquivalent(Of("Petite caille", "Jean-Guy"), _game.Invocations(1));
        }

        [Test]
        public void Koaloutre_SacrificesTwoChosenJapanesesAndDestroysAFieldForHalfItsAttack()
        {
            const string ghost = "Fantôme De Japonaise";
            const string raciste = "Cliché Raciste";
            _game.Start(Of(Koaloutre, Patate, ghost, raciste), Of(Zozan));
            ToTurnThree();
            Board(1, Patate, ghost, raciste);
            Cards(2).FieldCard = (InGameFieldCard)Take(2, Zozan);
            _game.Choose(ghost, raciste);

            PutDown(Koaloutre);

            CollectionAssert.AreEquivalent(Of(ghost, raciste), _game.YellowBin(1));
            Assert.IsNull(_game.FieldCard(2));
            CollectionAssert.Contains(_game.YellowBin(2), Zozan);
            Assert.AreEqual(2f, _game.AttackOf(1, Koaloutre));
            Assert.IsFalse(CanAttackNow(Koaloutre), "it skips its attack");
            _game.EndTurn();
            _game.EndTurn();
            Assert.IsTrue(CanAttackNow(Koaloutre), "control: it attacks at the next turn");
        }

        [Test]
        public void Lolhitler_SacrificesTwoChosenIncarnationsAndDestroysAFieldForHalfItsDefence()
        {
            const string archibald = "Archibald Von Grenier";
            const string chirac = "Jacques Chirac en 3D";
            _game.Start(Of("Lolhitler", archibald, chirac, JeuPourri), Of(Zozan));
            ToTurnThree();
            Board(1, archibald, chirac, JeuPourri);
            Cards(2).FieldCard = (InGameFieldCard)Take(2, Zozan);
            _game.Choose(chirac, JeuPourri);

            PutDown("Lolhitler");

            CollectionAssert.AreEquivalent(Of(chirac, JeuPourri), _game.YellowBin(1));
            Assert.IsNull(_game.FieldCard(2));
            CollectionAssert.Contains(_game.YellowBin(2), Zozan);
            Assert.AreEqual(2f, _game.DefenseOf(1, "Lolhitler"));
            Assert.IsFalse(CanAttackNow("Lolhitler"), "it skips its attack");
            _game.EndTurn();
            _game.EndTurn();
            Assert.IsTrue(CanAttackNow("Lolhitler"), "control: it attacks at the next turn");
        }

        [Test]
        public void GeorgesTuseki_SacrificesTheChosenWizard()
        {
            _game.Start(Of("Georges Tuséki", Texas, "Prof de SVT"), Of());
            Board(1, Texas, "Prof de SVT");
            _game.Choose("Prof de SVT");

            PutDown("Georges Tuséki");

            CollectionAssert.AreEquivalent(Of("Prof de SVT"), _game.YellowBin(1));
            CollectionAssert.AreEquivalent(Of(Texas, "Georges Tuséki"), _game.Invocations(1));
        }

        [Test]
        public void Benzaie_SacrificesBenzaieJeuneWearingTheCassette()
        {
            _game.Start(Of("Benzaie", "Benzaie jeune", "Cassette VHS"), Of());
            Board(1, "Benzaie jeune");
            Equip("Cassette VHS", 1, "Benzaie jeune");

            PutDown("Benzaie");

            CollectionAssert.AreEquivalent(Of("Benzaie jeune", "Cassette VHS"), _game.YellowBin(1));
            CollectionAssert.AreEquivalent(Of("Benzaie"), _game.Invocations(1));
        }

        [Test]
        public void AlphaV_SacrificesArchibaldAndTakesASpatialCardFromThePile()
        {
            const string archibald = "Archibald Von Grenier";
            const string omega = "Amiral Oméga 3";
            _game.Start(Of("Alpha V De Gelganech", archibald, Zozan, Karim, BonFlic, JeuPourri, "Frangipanus", omega), Of());
            Board(1, archibald);
            Cards(1).FieldCard = (InGameFieldCard)Take(1, Zozan);
            _game.Choose(omega);

            PutDown("Alpha V De Gelganech");

            CollectionAssert.Contains(_game.YellowBin(1), archibald);
            CollectionAssert.Contains(_game.Hand(1), omega);
            CollectionAssert.DoesNotContain(_game.Pile(1), omega);
        }

        private void FillYellowBin(int player, int count)
        {
            var cards = Cards(player);
            foreach (var card in cards.Deck.OfType<InGameInvocationCard>().Take(count).ToList())
            {
                cards.Deck.Remove(card);
                cards.YellowCards.Add(card);
            }
        }

        [Test]
        public void LaMort_DestroysTheChosenInvocationAndSparesTheOneNoInvocationCanDestroy()
        {
            const string chaussette = "Jean-Louis La Chaussette";
            _game.Start(Of("La Mort"), Of(chaussette, Karim, Seb));
            FillYellowBin(1, 10);
            Board(2, chaussette, Karim, Seb);
            _game.Choose(Seb);

            PutDown("La Mort");

            CollectionAssert.AreEquivalent(Of(Seb), _game.YellowBin(2));
            CollectionAssert.AreEquivalent(Of(chaussette, Karim), _game.Invocations(2));
            Assert.IsFalse(_game.Shown.Any(line => line.StartsWith("window") && line.Contains(chaussette)), string.Join("\n", _game.Shown));
        }

        [Test]
        public void StarlightUnicorn_SkipsTheAttackOfOneOpposingInvocationEachTurn()
        {
            _game.Start(Of("Granolax", "Starlight Unicorn"), Of(Karim, Seb));
            Board(1, "Granolax");
            Board(2, Karim, Seb);
            _game.Choose(Seb);
            PutDown("Starlight Unicorn");

            _game.EndTurn();

            Assert.IsFalse(CanAttackNow(Seb), "the chosen one, on the turn after it was chosen");
            Assert.IsTrue(CanAttackNow(Karim), "the other one");

            _game.Choose(Karim);
            _game.EndTurn();
            _game.EndTurn();

            Assert.IsFalse(CanAttackNow(Karim), "chosen at the next turn of Starlight Unicorn");
            Assert.IsTrue(CanAttackNow(Seb), "no longer chosen");
        }

        // ---- 4. a new stay on the board, a new right to attack ----------------------------------------------------

        [Test]
        public void AnInvocationThatAttackedAndWentBackToTheHand_CanAttackWhenPutDownAgain()
        {
            _game.Start(Of(Seb), Of(Terreur));
            ToTurnThree();
            PutDown(Seb);
            Attack(Seb, "Player");
            _game.EndTurn();
            PutDown(Terreur);
            CollectionAssert.Contains(_game.Hand(1), Seb);
            _game.EndTurn();

            PutDown(Seb);

            Assert.IsTrue(CanAttackNow(Seb));
        }

        [Test]
        public void AnInvocationThatAttackedAndWentBackToTheHandTheSameTurn_CanAttackWhenPutDownAgain()
        {
            _game.Start(Of(Seb, Terreur), Of());
            ToTurnThree();
            PutDown(Seb);
            var seb = Invocation(1, Seb);
            seb.AttackTurnDone();
            seb.BlockAttack();
            PutDown(Terreur);
            CollectionAssert.Contains(_game.Hand(1), Seb);

            PutDown(Seb);

            Assert.IsTrue(CanAttackNow(Seb));
        }

        [Test]
        public void AnInvocationThatComesBackFromTheOpponentsControl_CanAttackAgainstCicatriceMaudite()
        {
            _game.Start(Of(Seb), Of(Karim, Cicatrice, Youtube));
            Board(1, Seb);
            Board(2, Karim);
            _game.EndTurn();
            Equip(Cicatrice, 2, Karim);
            PutDown(Youtube);
            CollectionAssert.Contains(_game.Invocations(2), Seb);
            _game.EndTurn();

            CollectionAssert.Contains(_game.Invocations(1), Seb);
            Assert.IsTrue(CanAttackNow(Seb));
        }

        // ---- 5. being taken is not a summon -----------------------------------------------------------------------

        [Test]
        public void TheInvocationTakenWithYoutubeMoney_CanAttackThisTurnAgainstCicatriceMaudite()
        {
            _game.Start(Of(Youtube, Jdg), Of(Seb, Karim, Cicatrice));
            Board(2, Seb, Karim);
            _game.EndTurn();
            Equip(Cicatrice, 2, Karim);
            _game.EndTurn();
            PutDown(Jdg);
            _game.Choose(Seb);

            PutDown(Youtube);

            CollectionAssert.Contains(_game.Invocations(1), Seb);
            Assert.IsTrue(CanAttackNow(Seb), "taken");
            Assert.IsFalse(CanAttackNow(Jdg), "control: summoned this turn");
        }

        // ---- 6. an invocation held by the opponent dies in the bin of its owner -----------------------------------

        private void TakeControl(string invocation, params string[] hand)
        {
            _game.Start(Of(new[] { Youtube }.Concat(hand).ToArray()), Of(invocation, Juron));
            Board(2, invocation, Juron);
            ToTurnThree();
            _game.Choose(invocation);
            PutDown(Youtube);
            CollectionAssert.Contains(_game.Invocations(1), invocation);
        }

        private void DiedAtHome(string invocation)
        {
            CollectionAssert.Contains(_game.YellowBin(2), invocation);
            CollectionAssert.DoesNotContain(_game.YellowBin(1), invocation);
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        [Test]
        public void AHeldInvocationThatDiesInAFight_GoesToTheBinOfItsOwner()
        {
            TakeControl(Seb);

            Attack(Seb, Juron);

            DiedAtHome(Seb);
        }

        [Test]
        public void AHeldInvocationThatIsSacrificed_GoesToTheBinOfItsOwner()
        {
            TakeControl(Texas, "Georges Tuséki");

            PutDown("Georges Tuséki");

            DiedAtHome(Texas);
        }

        [Test]
        public void AHeldInvocationDestroyedByACardEffect_GoesToTheBinOfItsOwner()
        {
            TakeControl(Seb, "Feuille", Karim);
            _game.Choose(Karim);
            _game.Choose(Seb);

            PutDown("Feuille");

            DiedAtHome(Seb);
        }

        // ---- 7. Patate: the defending player chooses its protector ------------------------------------------------

        [Test]
        public void Patate_IsProtectedByTheCardTheDefenderChooses()
        {
            _game.Start(Of(Juron), Of(Patate, JeuPourri, BonFlic));
            Board(2, Patate, JeuPourri, BonFlic);
            ToTurnThree();
            Board(1, Juron);
            _game.Choose(BonFlic);

            Attack(Juron, Patate);

            CollectionAssert.AreEquivalent(Of(BonFlic), _game.YellowBin(2));
            CollectionAssert.AreEquivalent(Of(Patate, JeuPourri), _game.Invocations(2));
        }

        [Test]
        public void PatateAttack_WaitsForTheChoiceAndKeepsItsTwoSides()
        {
            // Its own game: the window of the protector is held open
            var shared = _game;
            _game = new CardRuleGame();
            try
            {
                _game.Start(Of(Juron, Karim), Of(Patate, JeuPourri, BonFlic));
                Board(2, Patate, JeuPourri, BonFlic);
                ToTurnThree();
                Board(1, Juron, Karim);
                var combat = Field<CombatService>(_game, "_combat");
                var screen = Field<IInvocationCardScreen>(combat, "_invocationCardScreen");
                var dialogs = Substitute.For<IDialogService>();
                CardSelectorOptions window = null;
                dialogs.When(d => d.ShowCardSelector(Arg.Any<object>(), Arg.Any<CardSelectorOptions>()))
                    .Do(call => window = call.Arg<CardSelectorOptions>());
                screen.GetType().GetField("_dialogs", Private).SetValue(screen, dialogs);

                Attack(Juron, Patate);

                Assert.IsTrue(combat.IsAttackPending);
                CollectionAssert.AreEquivalent(Of(JeuPourri, BonFlic), window.Cards.Cast<IInGameCard>().Select(c => c.Title));
                window.OnOkSingle(null);
                Assert.IsTrue(combat.IsAttackPending, "Ok with nothing chosen resolves no attack");
                CollectionAssert.IsEmpty(_game.YellowBin(2));

                var protector = Invocation(2, BonFlic);
                combat.Attacker = Invocation(1, Karim);
                _game.EndTurn();
                var life1 = _game.Life(1);
                var life2 = _game.Life(2);
                window.OnOkSingle(protector);

                Assert.AreEqual(life1, _game.Life(1), "the attacker loses nothing");
                Assert.AreEqual(life2 - 2f, _game.Life(2), "5 ATK against 3 DEF, taken by the defending player");

                Assert.IsFalse(combat.IsAttackPending);
                CollectionAssert.AreEquivalent(Of(BonFlic), _game.YellowBin(2));
                CollectionAssert.IsEmpty(_game.YellowBin(1));
                Assert.AreEqual(Juron, combat.Attacker.Title);
                CollectionAssert.IsEmpty(_game.Errors);
            }
            finally
            {
                _game.Dispose();
                _game = shared;
            }
        }

        // ---- 8. Canardman -----------------------------------------------------------------------------------------

        [Test]
        public void Canardman_IsSummonedBySacrificingJoueurDuGrenierWearingCanarang()
        {
            _game.Start(Of("Canardman", Jdg, Canarang), Of());
            Board(1, Jdg);
            Assert.IsFalse(_game.CanPutDown("Canardman"), "without the Canarang");
            Equip(Canarang, 1, Jdg);
            var jdg = Invocation(1, Jdg);

            PutDown("Canardman");

            CollectionAssert.AreEquivalent(Of("Canardman"), _game.Invocations(1));
            CollectionAssert.AreEquivalent(Of(Jdg, Canarang), _game.YellowBin(1));
            Assert.IsFalse(jdg.CanDirectAttack, "direct attack of the lost Canarang");
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        // ---- 9. a choice window opened by an invocation can be refused --------------------------------------------

        // An empty choice is "Non": the last dialog is then the information message of the window
        private void AssertRefused(string message) =>
            StringAssert.EndsWith(": \"" + message + "\"", _game.Shown.Last(), string.Join("\n", _game.Shown));

        [Test]
        public void DictateurSympa_TheFieldCardChoiceCanBeRefused()
        {
            _game.Start(Of("Dictateur Sympa", Seb, Jdg, Karim, BonFlic, JeuPourri, "Le Japon", Zozan), Of());
            Board(1, Seb, Jdg);
            _game.Choose(Jdg);
            _game.Choose();

            PutDown("Dictateur Sympa");

            AssertRefused("Aucune carte terrain n'a été posée.");
            Assert.IsNull(_game.FieldCard(1));
        }

        [Test]
        public void LaMort_TheDestructionCanBeRefused()
        {
            _game.Start(Of("La Mort"), Of(Karim, Seb));
            FillYellowBin(1, 10);
            Board(2, Karim, Seb);
            _game.Choose();

            PutDown("La Mort");

            AssertRefused("Aucune carte n'a été détruite.");
            CollectionAssert.AreEquivalent(Of(Karim, Seb), _game.Invocations(2));
        }

        [Test]
        public void StarlightUnicorn_TheSkippedAttackCanBeRefused()
        {
            _game.Start(Of("Granolax", "Starlight Unicorn"), Of(Karim, Seb));
            Board(1, "Granolax");
            Board(2, Karim, Seb);
            _game.Choose();

            PutDown("Starlight Unicorn");

            AssertRefused("Aucune carte n'a perdu sa capacité d'attaque.");
        }

        [Test]
        public void LeVoisin_TheInvocationChoiceCanBeRefused()
        {
            _game.Start(Of("Le voisin", Karim, BonFlic, JeuPourri, Patate, Texas, Jdg, Seb), Of());
            _game.Choose();

            PutDown("Le voisin");

            AssertRefused("Aucune carte n'a été invoquée.");
            CollectionAssert.AreEquivalent(Of("Le voisin"), _game.Invocations(1));
        }

        [Test]
        public void ManuelFerrara_TheEquipmentChoiceCanBeRefused()
        {
            _game.Start(Of("Manuel Ferrara", Karim, BonFlic, JeuPourri, Patate, Texas, Bionique), Of());
            _game.Choose();

            PutDown("Manuel Ferrara");

            AssertRefused("Aucune carte n'a été récupérée du deck.");
            CollectionAssert.Contains(_game.Pile(1), Bionique);
        }

        [Test]
        public void SheikPoint_TheReturnFromTheYellowBinCanBeRefused()
        {
            _game.Start(Of("Sheik Point"), Of());
            Board(1, "Sheik Point");
            FillYellowBin(1, 3);
            _game.Choose();

            Assert.IsTrue(_game.UseAction("Sheik Point"), "the action of Sheik Point");

            AssertRefused("Aucune carte n'a été invoquée.");
            CollectionAssert.Contains(_game.Invocations(1), "Sheik Point");
        }

        // ---- 10. Convocation au lycée loses its field card --------------------------------------------------------

        [Test]
        public void ConvocationAuLycee_WhenTheFieldCardIsDestroyed_GivesBackTheOwnFamilies()
        {
            const string convocation = "Convocation au lycée";
            _game.Start(Of("Le Japon", convocation, Seb), Of());
            Board(1, Seb);
            var own = _game.FamiliesOf(1, Seb);
            PutDown("Le Japon");
            PutDown(convocation);
            CollectionAssert.AreNotEquivalent(own, _game.FamiliesOf(1, Seb), "the family of the field card was given");

            Cards(1).FieldCard = null;

            CollectionAssert.AreEquivalent(own, _game.FamiliesOf(1, Seb));
        }
    }
}
