using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JDG.Application;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.CardRules;
using JDG.Domain.Events;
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
        private const string Magret = "Inspecteur Magret";
        private const string CanardSignal = "Canard-signal";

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

            StringAssert.StartsWith("window \"2 cartes à sacrifier\":", _game.Shown.First(line => line.StartsWith("window")));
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

            StringAssert.StartsWith("window \"1 carte à sacrifier\":", _game.Shown.First(line => line.StartsWith("window")));
            CollectionAssert.AreEquivalent(Of("Prof de SVT"), _game.YellowBin(1));
            CollectionAssert.AreEquivalent(Of(Texas, "Georges Tuséki"), _game.Invocations(1));
        }

        [Test]
        public void MjCorrompu_AsksWhichPile_WithButtonsThatNameIt()
        {
            _game.Start(Of("MJ corrompu"), Of());

            PutDown("MJ corrompu");

            CollectionAssert.Contains(_game.Shown,
                "message \"Choix\": \"Veux-tu voir les cartes de ta pioche ou de celle de ton adversaire ?\" [Ma pioche | Pioche adverse]");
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
        public void LaMort_DestroysTheChosenInvocation()
        {
            const string chaussette = "Jean-Louis La Chaussette";
            _game.Start(Of("La Mort"), Of(chaussette, Karim, Seb));
            FillYellowBin(1, 10);
            Board(2, chaussette, Karim, Seb);
            _game.Choose(Seb);

            PutDown("La Mort");

            CollectionAssert.AreEquivalent(Of(Seb), _game.YellowBin(2));
            CollectionAssert.AreEquivalent(Of(chaussette, Karim), _game.Invocations(2));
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

        // ---- a sacrifice without a choice is told -----------------------------------------------------------------

        private string[] Told() => _game.Shown.Where(line => line.Contains("sacrifiée")).ToArray();

        [Test]
        public void ASacrificeWithoutAChoice_IsToldOnce_WithTheCard()
        {
            _game.Start(Of(Texas, "Georges Tuséki"), Of());
            Board(1, Texas);

            PutDown("Georges Tuséki");

            CollectionAssert.AreEqual(Of("message \"Information\": \"Carte sacrifiée : " + Texas + "\""), Told());
            CollectionAssert.AreEqual(Of("Georges Tuséki"), _game.Invocations(1));
        }

        [Test]
        public void ASacrificeThatWasChosen_IsNotToldAgain()
        {
            _game.Start(Of(Texas, "Henry Potdebeurre", "Georges Tuséki"), Of());
            Board(1, Texas, "Henry Potdebeurre");
            _game.Choose(Texas);

            PutDown("Georges Tuséki");

            CollectionAssert.Contains(_game.YellowBin(1), Texas);
            CollectionAssert.IsEmpty(Told());
        }

        [TestCase("Benzaie", "Benzaie jeune", "Cassette VHS", null)]
        [TestCase("Canardman", Jdg, Canarang, null)]
        [TestCase("Patron D'Infogrames", Seb, "Merde tournoyante en plastique bleu", null)]
        [TestCase("Sailor Justice", "Cliché Raciste", "Merde magique en plastique rose", null)]
        [TestCase("Enfant De Juron", Jdg, null, "Forêt des elfes sylvains")]
        [TestCase("Vieux Sage", Seb, null, "Forêt des elfes sylvains")]
        [TestCase("Henry Potdebeurre", Jdg, null, "Lycée magique Georges Pompidou")]
        [TestCase("Professeur Humblebundledore", Seb, null, "Lycée magique Georges Pompidou")]
        public void ACardSummonedByTheSacrificeOfOneCard_TellsWhich(string card, string sacrificed, string equipment, string field)
        {
            _game.Start(Of(new[] { card, sacrificed, equipment, field }.Where(each => each != null).ToArray()), Of());
            Board(1, sacrificed);
            if (equipment != null) Equip(equipment, 1, sacrificed);
            if (field != null) Cards(1).FieldCard = (InGameFieldCard)Take(1, field);

            PutDown(card);

            CollectionAssert.AreEqual(Of("message \"Information\": \"Carte sacrifiée : " + sacrificed + "\""), Told());
            CollectionAssert.AreEqual(Of(card), _game.Invocations(1));
            CollectionAssert.AreEquivalent(new[] { sacrificed, equipment }.Where(each => each != null), _game.YellowBin(1));
        }

        [Test]
        public void MechaGranolax_TellsThatGranolaxWasSacrificed()
        {
            _game.Start(Of("Mecha-Granolax", "Granolax"), Of());
            Board(1, "Granolax");
            var granolax = Invocation(1, "Granolax");
            Cards(1).InvocationCards.Remove(granolax);
            Cards(1).YellowCards.Add(granolax);
            Cards(1).YellowCards.Remove(granolax);
            Cards(1).InvocationCards.Add(granolax);

            PutDown("Mecha-Granolax");

            CollectionAssert.AreEqual(Of("message \"Information\": \"Carte sacrifiée : Granolax\""), Told());
            CollectionAssert.AreEqual(Of("Mecha-Granolax"), _game.Invocations(1));
            CollectionAssert.AreEqual(Of("Granolax"), _game.YellowBin(1));
        }

        [Test]
        public void TwoCardsSacrificed_AreToldTogether_BeforeTheQuestionOfTheCard()
        {
            _game.Start(Of(Koaloutre, Texas, Karim, "Le grenier"), Of());
            Cards(1).FieldCard = (InGameFieldCard)Take(1, "Le grenier");
            foreach (var title in Of(Texas, Karim))
            {
                Board(1, title);
                Invocation(1, title).Families = new[] { JDG.Domain.Enums.CardFamily.Japan };
            }
            _game.Say(false);

            PutDown(Koaloutre);

            StringAssert.Contains("Cartes sacrifiées : " + Texas + ", " + Karim, _game.Shown[0]);
            StringAssert.Contains("Veux-tu diviser ton attaque", _game.Shown[1]);
        }

        // ---- Papy Grenier leaves, and asks, while the turn is still its player's ----------------------------------

        [Test]
        public void PapyGrenier_LeavesAndAsks_BeforeTheTurnPasses_Once()
        {
            _game.Start(Of("Papy Grenier", "La Mort"), Of());
            PutToTheDeck(1, "La Mort");
            Board(1, "Papy Grenier");

            Field<ITurnService>(_game, "_turns").HandleEndTurn();

            CollectionAssert.IsEmpty(_game.Invocations(1));
            Assert.IsTrue(Cards(1).HandCards.Any(card => card.Title == "La Mort"), string.Join("\n", _game.Shown));
            CollectionAssert.AreEqual(Of("message \"Question\": \"Joueur 1 : Veux-tu chercher directement La Mort dans ta pioche ?\""), _game.Shown);
            Field<ITurnService>(_game, "_turns").OnTurnStart();
            Assert.AreEqual(1, _game.Shown.Length, "asked again when the next turn starts");
        }

        // ---- the last thing of a turn: the cards that cannot stay leave, after everything else that ends with it ---

        private const string Moise = "Moïse, le plus grand de tous les Hébreux"; // needs a Human of its board
        private const string Tentacules = "Tentacules";                          // needs a Japan of its board
        private const string Cliche = "Cliché Raciste";                          // Japan

        [Test]
        public void ACardThatNeededPapyGrenier_LeavesWithTheSameTurn()
        {
            _game.Start(Of("Papy Grenier", Moise), Of());
            Board(1, "Papy Grenier", Moise);

            _game.EndTurn();

            CollectionAssert.IsEmpty(_game.Invocations(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ACardThatNeedsTheFamilyOfConvocationAuLycee_LeavesWithTheTurnThatDoesNotKeepIt(bool isKept)
        {
            _game.Start(Of("Le Japon", "Convocation au lycée", Karim, Tentacules), Of());
            PutDown("Le Japon");
            Board(1, Karim, Tentacules);
            PutDown("Convocation au lycée");
            _game.Say(isKept);

            _game.EndTurn();

            CollectionAssert.AreEqual(isKept ? Of(Karim, Tentacules) : Of(Karim), _game.Invocations(1));
        }

        [Test]
        public void AnInvocationTakenByYoutubeMoney_IsBackBeforeTheCardsThatNeedItLeave()
        {
            _game.Start(Of(Youtube), Of(Cliche, Tentacules));
            Board(2, Cliche, Tentacules);
            _game.Choose(Cliche);
            PutDown(Youtube);
            CollectionAssert.AreEqual(Of(Cliche), _game.Invocations(1));

            _game.EndTurn();

            CollectionAssert.AreEquivalent(Of(Cliche, Tentacules), _game.Invocations(2));
            CollectionAssert.Contains(_game.YellowBin(1), Youtube);
        }

        [Test]
        public void ACardThatNeedsAnInvocationTakenByYoutubeMoney_LeavesWithTheSameTurn()
        {
            _game.Start(Of(Youtube, Tentacules), Of(Cliche));
            Board(1, Tentacules);
            Board(2, Cliche);
            PutDown(Youtube);

            _game.EndTurn();

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.AreEqual(Of(Cliche), _game.Invocations(2));
        }

        [Test]
        public void ACardThatNeedsAFamilyThatFiltreDegueulasseKept_LeavesWithTheTurnWhereItEnds()
        {
            const string filtre = "Filtre dégueulasse FMV";
            _game.Start(Of("Studio de développement", filtre, Bruitages, Moise), Of());
            PutDown("Studio de développement");
            PutDown(filtre);
            Board(1, Bruitages, Moise);

            _game.EndTurn();
            CollectionAssert.AreEqual(Of(filtre), _game.EffectCards(1), "« pour le tour en cours ainsi que pour le tour suivant »");
            CollectionAssert.AreEqual(Of(Bruitages, Moise), _game.Invocations(1));

            _game.EndTurn();
            CollectionAssert.IsEmpty(_game.EffectCards(1));
            CollectionAssert.AreEqual(Of(Bruitages), _game.Invocations(1), Bruitages + " is a Developer again");
        }

        // ---- Sceaux magiques: « tant qu'il n'y a pas d'invocation » (the authors, relayed by a fan forum) ----------

        [TestCase(Karim)] // put down
        [TestCase("Plume de phénix")] // brought back from the yellow bin
        [TestCase(Youtube)] // taken from the other player
        public void SceauxMagiques_LeavesAsSoonAsAnInvocationIsOnItsBoard(string arrival)
        {
            const string seals = "Sceaux magiques";
            _game.Start(Of(seals, Karim, "Plume de phénix", Youtube), Of(Urssaf));
            if (arrival != Karim) Cards(1).YellowCards.Add(Take(1, Karim));
            Board(2, Urssaf);
            int Shields() => _game.Resolve<JDG.Application.Services.IPlayerService>().GetPlayerState(JDG.Domain.CardOwner.Player1).ShieldCount;

            PutDown(seals);
            CollectionAssert.AreEqual(Of(seals), _game.EffectCards(1), "an invocation of the other board changes nothing");
            Assert.AreEqual(3, Shields());

            PutDown(arrival);

            Assert.AreEqual(1, _game.Invocations(1).Length);
            CollectionAssert.DoesNotContain(_game.EffectCards(1), seals);
            Assert.AreEqual(1, _game.YellowBin(1).Count(title => title == seals));
            Assert.AreEqual(0, Shields());
        }

        // ---- Petite portion de riz: « Vos cartes INVOCATION peuvent attaquer 2 fois chacune pendant ce tour » -------

        [TestCase(Karim)] // put down
        [TestCase("Plume de phénix")] // brought back from the yellow bin
        [TestCase(Youtube)] // taken from the other player
        public void PetitePortionDeRiz_AnInvocationThatComesLaterInTheTurn_AttacksTwiceToo(string arrival)
        {
            const string rice = "Petite portion de « riz »";
            _game.Start(Of(rice, Seb, Karim, "Plume de phénix", Youtube), Of(Urssaf));
            ToTurnThree();
            Board(1, Seb);
            if (arrival != Karim) Cards(1).YellowCards.Add(Take(1, Karim));
            if (arrival == Youtube) Board(2, Urssaf);
            PutDown(rice);

            PutDown(arrival);

            var late = arrival == Youtube ? Urssaf : Karim;
            Attack(late, "Player");
            Attack(late, "Player");
            Assert.IsFalse(_game.CanAttack(late), "a third attack");
            if (arrival == Youtube) return;

            _game.EndTurn();
            _game.EndTurn();
            Attack(late, "Player");
            Assert.IsFalse(_game.CanAttack(late), "one attack again in the next turn");
        }

        private void PutToTheDeck(int player, string title) => Cards(player).Deck.Insert(0, Take(player, title));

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

            AssertRefused("Aucune carte n'a été récupérée de la pioche.");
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

        // ---- what the windows say ---------------------------------------------------------------------------------

        private void RequestToPutDown(string title) => Field<IEventBus>(_game, "_bus")
            .Publish(new InvocationCardPlayRequestedEvent { InvocationCard = Take(1, title), Owner = JDG.Domain.CardOwner.Player1 });

        [Test]
        public void AnInvocationThatCannotBePutDown_IsRefusedForTheReasonItHas()
        {
            _game.Start(Of(Karim, BonFlic, JeuPourri, Patate, Texas, Seb), Of());
            Board(1, Karim, BonFlic, JeuPourri, Patate);

            RequestToPutDown(Texas);

            AssertRefused("Tu ne peux pas avoir plus de 4 invocations sur le terrain\xa0!");
            CollectionAssert.DoesNotContain(_game.Invocations(1), Texas);
        }

        [Test]
        public void AnInvocationPutDownOutOfThePhase_IsNotSaidToBeOneTooMany()
        {
            _game.Start(Of(Texas), Of());
            ToTurnThree();
            _game.NextPhase();
            Assert.AreEqual("Attack", _game.Phase, "setup");
            var shown = _game.Shown.Length;

            RequestToPutDown(Texas);

            CollectionAssert.DoesNotContain(_game.Invocations(1), Texas);
            Assert.AreEqual(shown, _game.Shown.Length, _game.Shown.LastOrDefault());
        }

        [TestCase(1, "Veux-tu piocher 1 carte ?")]
        [TestCase(5, "Veux-tu piocher 2 cartes ?")]
        public void Theodule_AsksForTheCardsThePileCanGive(int left, string question)
        {
            _game.Start(Of("Théodule"), Of());
            var pile = Cards(1).Deck;
            while (pile.Count > left) pile.RemoveAt(0);

            PutDown("Théodule");

            Assert.IsTrue(_game.Shown.Any(line => line.EndsWith(": \"" + question + "\"")), string.Join("\n", _game.Shown));
        }

        // The window itself tells how many cards to choose: ChoiceWindow_ConfirmedWithoutItsCards, in the acceptance tests
        [TestCase(6)]
        [TestCase(7)]
        public void BloueTouche_WithoutAChoice_DiscardsNothing(int held)
        {
            _game.Start(Of("Bloue touche"), Of());
            while (Cards(1).HandCards.Count < held + 1) // the card itself leaves the hand
            {
                var top = Cards(1).Deck.Last();
                Cards(1).Deck.Remove(top);
                Cards(1).HandCards.Add(top);
            }
            _game.Choose();

            PutDown("Bloue touche");

            Assert.AreEqual(held, Cards(1).HandCards.Count);
            CollectionAssert.IsEmpty(_game.YellowBin(1));
            Assert.AreEqual(1, _game.Shown.Length, string.Join("\n", _game.Shown));
        }

        [Test]
        public void LeVoisin_NamesTheTwoCardsWithOu()
        {
            _game.Start(Of("Le voisin", Karim, BonFlic, JeuPourri, Patate, Texas, Jdg, Seb), Of());
            _game.Say(false);

            PutDown("Le voisin");

            Assert.IsTrue(_game.Shown.Any(line => line.Contains("Veux-tu invoquer directement")
                && (line.Contains(Jdg + " ou " + Seb) || line.Contains(Seb + " ou " + Jdg))), string.Join("\n", _game.Shown));
        }

        [Test]
        public void InspecteurMagret_BringsCanardSignalFromThePile()
        {
            _game.Start(Of(Magret, CanardSignal), Of());
            Cards(1).Deck.Add(Take(1, CanardSignal));
            CollectionAssert.DoesNotContain(_game.Hand(1), CanardSignal);

            PutDown(Magret);

            CollectionAssert.Contains(_game.Hand(1), CanardSignal);
            CollectionAssert.DoesNotContain(_game.Pile(1), CanardSignal);
        }

        [Test]
        public void InspecteurMagret_CanardSignalIsNotInThePile_NothingIsAsked()
        {
            _game.Start(Of(Magret), Of());

            PutDown(Magret);

            CollectionAssert.AreEqual(Of(Magret), _game.Invocations(1));
            CollectionAssert.IsEmpty(_game.Shown);
        }

        // As the other cards that bring one from the pile: a special summon carries out no bonus effect
        [Test]
        public void InspecteurMagret_SpecialSummoned_BringsNothing()
        {
            _game.Start(Of("Plume de phénix", Magret, CanardSignal), Of());
            Cards(1).Deck.Add(Take(1, CanardSignal));
            Cards(1).YellowCards.Add(Take(1, Magret));

            PutDown("Plume de phénix");

            CollectionAssert.Contains(_game.Invocations(1), Magret);
            CollectionAssert.Contains(_game.Pile(1), CanardSignal);
            Assert.IsFalse(_game.Shown.Any(line => line.Contains(CanardSignal)), string.Join("\n", _game.Shown));
        }

        // Five abilities ask for a family, which the cards of the screen carry out: the registry has no card title for them
        private static readonly string[] Families = { "Spatial", "Wizard", "Comics", "Human", "Japon" };

        [Test]
        public void TheRegisteredAbilities_LookForTitlesThatCardsHave()
        {
            var titles = UnityEngine.Resources.LoadAll<global::Cards.Card>("Cards").Select(card => card.Title).ToList();
            var registry = _game.Resolve<JDG.Application.Abilities.AbilityRegistry>();
            var wanted = new List<string>();
            foreach (var name in registry.GetRegisteredAbilities().ToList())
            {
                var ability = registry.GetAbility(name);
                foreach (var field in ability.GetType().GetFields(Private).Where(each => each.Name.Contains("Card")))
                {
                    var value = field.GetValue(ability);
                    foreach (var title in value as string[] ?? (value is string one ? new[] { one } : new string[0]))
                    {
                        wanted.Add(title);
                        if (!Families.Contains(title)) CollectionAssert.Contains(titles, title, name.ToString());
                    }
                }
            }

            Assert.Greater(wanted.Count, 15, "the check no longer reads the titles");
        }

        [Test]
        public void TheCardSelector_InjectedAgainByTheNextScene_HearsEachSelectionOnce()
        {
            var root = new UnityEngine.GameObject("CardSelector");
            try
            {
                var selector = root.AddComponent<CardSelector>();
                var bus = new JDG.Infrastructure.Events.EventBus();
                var arguments = new[] { Substitute.For<ICardSelectionService>(), bus, Field<object>(_game, "_container") };
                var construct = typeof(CardSelector).GetMethod("Construct");

                construct.Invoke(selector, arguments);
                construct.Invoke(selector, arguments);

                Assert.AreEqual(1, bus.GetSubscriberCount<CardSelectionChangedEvent>());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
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

        // ---- 11. found on 2026-12-31 by comparing the texts with the game -----------------------------------------

        private const string Mecha = "Mecha-Granolax"; // 5/4
        private const string Bruitages = "Jean-Michel Bruitages"; // 3/2.5
        private const string Studio = "Studio de développement";

        private (float, float) StarsOf(int player, string title) => (_game.AttackOf(player, title), _game.DefenseOf(player, title));

        [TestCase("Demi-pizza", "Cassette VHS", 3f)]
        [TestCase("Un délicieux risotto", "Cassette VHS", 5f)]
        [TestCase("Un délicieux risotto", "Parachute doré", 5f)]
        public void AnEffectCardThatSacrifices_CountsTheStarsLeftOnceItHasLeftTheHand(string effect, string equipment, float needed)
        {
            _game.Start(Of(effect, equipment, Karim, Seb, JeuPourri), Of());
            Board(1, Karim);
            Equip(equipment, 1, Karim);
            while (Cards(1).HandCards.Count > 2) Cards(1).Deck.Add(Take(1, _game.Hand(1).First(title => title != effect)));
            var karim = Invocation(1, Karim);
            karim.OwnStars = needed - 0.5f; // and the two cards of the hand
            Cards(1).Deck.Add(Take(1, _game.Hand(1).First(title => title != effect)));
            Cards(1).HandCards.Add(Take(1, JeuPourri)); // the stars are worked out again
            Assert.AreEqual(needed, Math.Max(karim.Attack, karim.Defense), "setup");

            _game.PutDown(effect);

            CollectionAssert.IsEmpty(_game.Shown.Where(line => line.EndsWith(": []")), "nothing can be chosen in this window: it cannot be closed");
            CollectionAssert.Contains(_game.Hand(1), effect);

            Cards(1).HandCards.Add(Take(1, Seb));
            PutDown(effect);
            CollectionAssert.Contains(_game.YellowBin(1), Karim, "it has the stars once the card is on the board");
        }

        [Test]
        public void TwoInvocationsOfTheSameTitleOnABoard_KeepTheirOwnStars()
        {
            _game.Start(Of(Youtube, Seb, "Cassette VHS", "Bolossage gratuit"), Of(Seb));
            Board(1, Seb);
            Board(2, Seb);
            Equip("Cassette VHS", 1, Seb);
            PutDown(Youtube);
            var taken = Cards(1).InvocationCards.Last();
            Assert.AreEqual((3f, 3f), (taken.Attack, taken.Defense), "setup: the one taken wears nothing");

            PutDown("Bolossage gratuit");

            Assert.AreEqual((3f, 3f), (taken.Attack, taken.Defense));
            Assert.AreEqual(3f + 0.25f * _game.Hand(1).Length, Invocation(1, Seb).Attack);
        }

        [TestCase("Squalala !")]
        [TestCase("Feuille")]
        [TestCase(Youtube)]
        [TestCase("Mauvais doublage")]
        [TestCase("Quart de smiley sur la main")]
        [TestCase("Croisement des effluves")]
        public void AnEffectCardOfTheOpponent_DoesNothingToMechaGranolax(string effect)
        {
            _game.Start(Of(effect, Seb), Of(Mecha, Karim));
            Board(1, Seb);
            Board(2, Mecha, Karim);

            PutDown(effect);

            Assert.IsFalse(_game.Shown.Any(line => line.Contains(Mecha)), "offered: " + string.Join(" / ", _game.Shown));
            CollectionAssert.Contains(_game.Invocations(2), Mecha);
            Assert.AreEqual((5f, 4f), StarsOf(2, Mecha));
        }

        [Test]
        public void CroisementDesEffluves_DestroysTheEquipmentOfTheMechaGranolaxOfTheOpponent()
        {
            _game.Start(Of("Croisement des effluves", Seb), Of(Mecha, "Le salami"));
            Board(1, Seb);
            Board(2, Mecha);
            _game.EndTurn();
            Equip("Le salami", 2, Mecha);
            _game.EndTurn();

            PutDown("Croisement des effluves");

            CollectionAssert.AreEqual(Of(Mecha), _game.Invocations(2));
            CollectionAssert.AreEqual(Of("Le salami"), _game.YellowBin(2));
            Assert.AreEqual((5f, 4f), StarsOf(2, Mecha));
        }

        [Test]
        public void MechaGranolaxWhoseEffectsAreCancelled_IsNoLongerImmune()
        {
            _game.Start(Of("Squalala !"), Of(Mecha));
            Board(2, Mecha);
            Invocation(2, Mecha).CancelEffect = true;

            PutDown("Squalala !");

            CollectionAssert.Contains(_game.YellowBin(2), Mecha);
        }

        [TestCase("Feuille")]
        [TestCase(Youtube)]
        [TestCase("Mauvais doublage")]
        [TestCase("Quart de smiley sur la main")]
        public void AnEffectCardThatCouldOnlyActOnTheMechaGranolaxOfTheOpponent_CannotBePutDown(string effect)
        {
            _game.Start(Of(effect), Of(Mecha));
            Board(2, Mecha);

            Assert.IsFalse(_game.CanPutDown(effect));
        }

        [Test]
        public void TheEffectCardsOfItsOwnPlayer_StillActOnMechaGranolax()
        {
            _game.Start(Of("Mauvais doublage", Mecha), Of());
            Board(1, Mecha);

            PutDown("Mauvais doublage");

            Assert.AreEqual((4f, 5f), StarsOf(1, Mecha));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void StudioDeDeveloppement_MakesJeanMichelBruitagesADeveloper_AsLongAsHeStandsOnIt(bool fieldFirst)
        {
            const string gnouf = "David Gnouf"; // 2/2, one more star for each other Developer of the side
            _game.Start(Of(Studio, Bruitages, gnouf), Of());
            Board(1, gnouf);
            if (fieldFirst) PutDown(Studio);
            Board(1, Bruitages);
            if (!fieldFirst) PutDown(Studio);

            CollectionAssert.AreEqual(Of("Developer"), _game.FamiliesOf(1, Bruitages));
            Assert.AreEqual((2.5f, 4f), StarsOf(1, Bruitages), "a Developer loses 0.5 attack and gains 1.5 defence there");
            Assert.AreEqual((2.5f, 4.5f), StarsOf(1, gnouf), "the same, and one star for the other Developer");

            Cards(1).FieldCard = null;

            CollectionAssert.AreEqual(Of("Human"), _game.FamiliesOf(1, Bruitages));
            Assert.AreEqual((3f, 2.5f), StarsOf(1, Bruitages));
            Assert.AreEqual((2f, 2f), StarsOf(1, gnouf));
        }

        [Test]
        public void StudioDeDeveloppement_WhoseEffectsAreCancelled_LeavesJeanMichelBruitagesHisFamily()
        {
            _game.Start(Of(Studio, Bruitages, "Filtre dégueulasse FMV"), Of());
            Board(1, Bruitages);
            PutDown(Studio);
            CollectionAssert.AreEqual(Of("Developer"), _game.FamiliesOf(1, Bruitages));

            PutDown("Filtre dégueulasse FMV");

            CollectionAssert.AreEqual(Of("Human"), _game.FamiliesOf(1, Bruitages));
        }

        [Test]
        public void Fatalite_LetsOneInvocationAttackThePlayer_TheOthersAttackAsUsual()
        {
            _game.Start(Of("Fatalité", Karim, Seb), Of(JeuPourri));
            Board(1, Karim, Seb);
            Board(2, JeuPourri);
            ToTurnThree();
            _game.Resolve<IPlayerService>().SetHealth(JDG.Domain.CardOwner.Player2, 4.5f);
            PutDown("Fatalité");
            CollectionAssert.AreEquivalent(Of(JeuPourri, "Player"), _game.Targets(Seb), "any invocation may be the one");

            Attack(Karim, "Player");

            Assert.AreEqual(2f, _game.Life(2));
            CollectionAssert.AreEqual(Of(JeuPourri), _game.Targets(Seb));
            CollectionAssert.AreEquivalent(Of(JeuPourri, "Player"), _game.Targets(Karim), "the one of Fatalité, were it to attack twice");
        }

        // The life stars are not another card: « ne peuvent pas attaquer d'autre carte que celle-ci » does not protect them
        [TestCase("Alpha Man")]
        [TestCase("La Petite Fille")]
        [TestCase("Tentacules")]
        public void Fatalite_AttacksThePlayer_OverACardThatDrawsTheAttacks(string title)
        {
            _game.Start(Of("Fatalité", Karim, Seb), Of(title, JeuPourri));
            Board(1, Karim, Seb);
            ToTurnThree();
            Board(2, title, JeuPourri);
            _game.Resolve<IPlayerService>().SetHealth(JDG.Domain.CardOwner.Player2, 4.5f);
            CollectionAssert.AreEqual(Of(title), _game.Targets(Karim), "without Fatalité");
            PutDown("Fatalité");
            CollectionAssert.AreEquivalent(Of(title, "Player"), _game.Targets(Karim));

            Attack(Karim, "Player");

            Assert.AreEqual(2f, _game.Life(2));
            CollectionAssert.AreEqual(Of(title), _game.Targets(Seb), "Fatalité is for one invocation");
        }

        // ---- 12. the official FAQ of 2018 and the authors' videos -------------------------------------------------

        private const string Dresseur = "Dresseur de Bidulmon"; // 2/2, Japan
        private const string Elfette = "L'Elfette"; // 2/2, Rpg
        private const string Pyro = "Le Pyro-Barbare"; // Rpg
        private const string Urssaf = "Captain URSSAF"; // 3/2, Comics
        private const string Sandrine = "Sandrine le porte-manteau extraterrestre"; // 1/1
        private const string Turbo = "Turbo Cradozaure";
        private const string Scenaristes = "Studio de scénaristes Canadien"; // 1/1

        private void Leaves(int player, InGameInvocationCard card)
        {
            Cards(player).InvocationCards.Remove(card);
            Cards(card.CardOwner == JDG.Domain.CardOwner.Player1 ? 1 : 2).YellowCards.Add(card);
        }

        [TestCase("Alpha Man", "Benzaie jeune")]
        [TestCase("La Petite Fille", Jdg)]
        [TestCase("Starlight Unicorn", "Granolax")]
        [TestCase("L'homme-banane", Urssaf)]
        public void LeTerrain_IsBothBoards_ForACardThatNeedsAnother(string card, string needed)
        {
            _game.Start(Of(card), Of(needed));
            Board(2, needed);

            PutDown(card);
            _game.EndTurn();
            CollectionAssert.Contains(_game.Invocations(1), card, "what it needs is on the other board");
            _game.EndTurn();
            CollectionAssert.Contains(_game.Invocations(1), card, "at the start of the turn of its player");

            Leaves(2, Invocation(2, needed));
            _game.EndTurn();
            CollectionAssert.DoesNotContain(_game.Invocations(1), card);
        }

        [TestCase("Tentacules", "Cliché Raciste", null)] // « sur votre terrain »
        [TestCase("Henry Potdebeurre", Jdg, "Lycée magique Georges Pompidou")] // « en sacrifiant »
        public void VotreTerrain_IsOneBoard_ForACardThatNeedsAnother(string card, string needed, string field)
        {
            _game.Start(Of(card, field ?? JeuPourri), Of(needed));
            if (field != null) Cards(1).FieldCard = (InGameFieldCard)Take(1, field);
            Board(2, needed);

            Assert.IsFalse(_game.CanPutDown(card));
        }

        [Test]
        public void LeTerrain_IsBothBoards_ForDresseurDeBidulmon()
        {
            _game.Start(Of(Dresseur, "Fourchette"), Of(Patate));
            Board(1, Dresseur, "Fourchette");
            Assert.AreEqual((3f, 3f), StarsOf(1, Dresseur));

            Board(2, Patate);
            Assert.AreEqual((4f, 4f), StarsOf(1, Dresseur));

            Leaves(2, Invocation(2, Patate));
            Assert.AreEqual((3f, 3f), StarsOf(1, Dresseur));
        }

        [Test]
        public void LeTerrain_IsBothBoards_ForNounours()
        {
            _game.Start(Of("Nounours"), Of("Benzaie jeune", "Le Hard Corner"));
            Board(1, "Nounours");
            Board(2, "Benzaie jeune");
            Assert.AreEqual((2.5f, 2.5f), StarsOf(1, "Nounours"));

            Cards(2).FieldCard = (InGameFieldCard)Take(2, "Le Hard Corner");
            Assert.AreEqual((4f, 2f), StarsOf(1, "Nounours"), "the stars Benzaie jeune has now");

            Leaves(2, Invocation(2, "Benzaie jeune"));
            Assert.AreEqual((1f, 1f), StarsOf(1, "Nounours"));
        }

        [TestCase(Elfette, Pyro)]
        [TestCase("Sangoku", "Fisti")]
        public void LeTerrain_IsBothBoards_ForTheStarsAnInvocationGives(string giver, string receiver)
        {
            _game.Start(Of(giver), Of(receiver));
            Board(1, giver);
            Board(2, receiver);
            var (attack, defence) = StarsOf(2, receiver);

            Assert.IsTrue(_game.UseAction(giver), "nobody to give the stars to");

            Assert.AreEqual((attack + 2f, defence + 2f), StarsOf(2, receiver));
            Assert.AreEqual((0f, 0f), StarsOf(1, giver));
            Leaves(1, Invocation(1, giver));
            Assert.AreEqual((attack, defence), StarsOf(2, receiver), "given back when the giver is destroyed");
        }

        [Test]
        public void TheStarsGiven_AreStillGivenWhenTheGiverChangesSide()
        {
            _game.Start(Of(Youtube), Of(Elfette, Pyro));
            Board(2, Elfette, Pyro);
            var (attack, defence) = StarsOf(2, Pyro);
            _game.EndTurn();
            Assert.IsTrue(_game.UseAction(Elfette));
            _game.EndTurn();

            _game.Choose(Elfette);
            PutDown(Youtube);

            Assert.AreEqual((0f, 0f), StarsOf(1, Elfette));
            Assert.AreEqual((attack + 2f, defence + 2f), StarsOf(2, Pyro));
        }

        [Test]
        public void TheStarsGiven_StayWithTheInvocationThatGotThem()
        {
            _game.Start(Of(Elfette, Pyro, Youtube), Of(Pyro));
            Board(1, Elfette, Pyro);
            Board(2, Pyro);
            var (attack, defence) = StarsOf(1, Pyro);
            var own = Invocation(1, Pyro);
            _game.Choose(Pyro);
            Assert.IsTrue(_game.UseAction(Elfette));
            PutDown(Youtube);
            var twin = Cards(1).InvocationCards.Last();
            Assert.AreEqual((attack + 2f, defence + 2f), (own.Attack, own.Defense));
            Assert.AreEqual((attack, defence), (twin.Attack, twin.Defense));

            Leaves(1, own);

            Assert.AreEqual((attack, defence), (twin.Attack, twin.Defense), "the other one of the same title got nothing");
        }

        [Test]
        public void TheStarsGiven_AreSharedBetweenSeveralInvocations_InSeveralGoes()
        {
            _game.Start(Of(Elfette, Pyro), Of(Juron));
            Board(1, Elfette, Pyro);
            Board(2, Juron);
            var pyro = StarsOf(1, Pyro);
            var juron = StarsOf(2, Juron);

            _game.Choose(Pyro);
            _game.Press("1", "0");
            Assert.IsTrue(_game.UseAction(Elfette));

            Assert.IsTrue(_game.Shown.Any(line => line.Contains("[2 | 1 | 0]")), string.Join("\n", _game.Shown));
            Assert.AreEqual((pyro.Item1 + 1f, pyro.Item2), StarsOf(1, Pyro));
            Assert.AreEqual((1f, 2f), StarsOf(1, Elfette));

            ToTurnThree();
            _game.Choose(Juron);
            _game.Press("1", "2");
            Assert.IsTrue(_game.UseAction(Elfette), "stars left, on a later turn");

            Assert.IsTrue(_game.Shown.Any(line => line.Contains("[1 | 0]")), string.Join("\n", _game.Shown));
            Assert.AreEqual((juron.Item1 + 1f, juron.Item2 + 2f), StarsOf(2, Juron));
            Assert.AreEqual((pyro.Item1 + 1f, pyro.Item2), StarsOf(1, Pyro));
            Assert.AreEqual((0f, 0f), StarsOf(1, Elfette));
            Assert.IsFalse(_game.UseAction(Elfette), "nothing left to give");

            Leaves(1, Invocation(1, Elfette));

            Assert.AreEqual(pyro, StarsOf(1, Pyro));
            Assert.AreEqual(juron, StarsOf(2, Juron));
        }

        [Test]
        public void TheStarsGiven_ToAnInvocationThatLeavesTheBoard_AreLost_EvenWhenItComesBack()
        {
            const string soul = "Jean-Marc Soul"; // 1/1, Rpg: back to the hand each time
            _game.Start(Of(Elfette, soul), Of());
            Board(1, Elfette, soul);
            _game.Press("1", "1");
            Assert.IsTrue(_game.UseAction(Elfette));
            Assert.AreEqual((2f, 2f), StarsOf(1, soul));

            Leaves(1, Invocation(1, soul));
            CollectionAssert.Contains(_game.Hand(1), soul);
            PutDown(soul);

            Assert.AreEqual((1f, 1f), StarsOf(1, soul));
            Assert.AreEqual((1f, 1f), StarsOf(1, Elfette), "it does not get them back");
            _game.Press("1", "1");
            Assert.IsTrue(_game.UseAction(Elfette), "it can give the ones left");
            Assert.AreEqual((2f, 2f), StarsOf(1, soul));
        }

        [Test]
        public void TheStarsGiven_AreKeptByAReceiverThatChangesSide()
        {
            _game.Start(Of(Youtube), Of(Pyro, Elfette));
            Board(2, Elfette, Pyro);
            var (attack, defence) = StarsOf(2, Pyro);
            _game.EndTurn();
            _game.Press("2", "1");
            Assert.IsTrue(_game.UseAction(Elfette));
            _game.EndTurn();

            _game.Choose(Pyro);
            PutDown(Youtube);

            Assert.AreEqual((attack + 2f, defence + 1f), StarsOf(1, Pyro));
        }

        [Test]
        public void TheStarsGiven_NoneAtAll_ChangesNothing()
        {
            _game.Start(Of(Elfette, Pyro), Of());
            Board(1, Elfette, Pyro);
            var before = StarsOf(1, Pyro);
            _game.Press("0", "0");

            Assert.IsTrue(_game.UseAction(Elfette));

            Assert.AreEqual(before, StarsOf(1, Pyro));
            Assert.AreEqual((2f, 2f), StarsOf(1, Elfette));
            Assert.IsTrue(_game.UseAction(Elfette), "it still has them all");
        }

        [Test]
        public void AnInvocationOfTheSameTitle_IsAnotherCard()
        {
            const string gnouf = "David Gnouf"; // 2/2, one more star for each other Developer of the side
            _game.Start(Of(gnouf, Youtube), Of(gnouf));
            Board(1, gnouf);
            Board(2, gnouf);

            PutDown(Youtube);

            CollectionAssert.AreEqual(new[] { 3f, 3f }, Cards(1).InvocationCards.Select(card => card.Attack));
        }

        [TestCase("Jean-Louis La Chaussette", null)]
        [TestCase(Karim, "Hypno-boobs")]
        public void LaMort_DestroysAnInvocationThatNoInvocationCanAttack(string target, string equipment)
        {
            _game.Start(Of("La Mort", equipment ?? Seb), Of(target));
            FillYellowBin(1, 10);
            Board(2, target);
            if (equipment != null) Equip(equipment, 2, target);

            PutDown("La Mort");

            CollectionAssert.AreEqual(Of(target), _game.YellowBin(2));
        }

        [TestCase(Urssaf)] // 3 against 1
        [TestCase("Frangipanus")] // 1 against 1: saved from the fight and from Sandrine together
        public void SandrineDestroyed_TakesTurboCradozaure_InThePlaceOfTheAttackerThatWearsIt(string attacker)
        {
            _game.Start(Of(attacker, Turbo), Of(Sandrine));
            Board(1, attacker);
            Board(2, Sandrine);
            Equip(Turbo, 1, attacker);
            ToTurnThree();

            Attack(attacker, Sandrine);

            CollectionAssert.AreEqual(Of(Sandrine), _game.YellowBin(2));
            CollectionAssert.AreEqual(Of(attacker), _game.Invocations(1));
            CollectionAssert.AreEqual(Of(Turbo), _game.YellowBin(1));
        }

        [Test]
        public void SandrineDestroyedInHerAttack_TakesTurboCradozaure_InThePlaceOfTheDefenderThatWearsIt()
        {
            _game.Start(Of(Sandrine, Turbo), Of(Karim));
            Board(1, Sandrine);
            Board(2, Karim);
            Equip(Turbo, 2, Karim);
            ToTurnThree();

            Attack(Sandrine, Karim);

            CollectionAssert.AreEqual(Of(Sandrine, Turbo), _game.YellowBin(1).OrderBy(title => title));
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(2));
        }

        private void Destroyed(int player, string title, int times)
        {
            for (var i = 0; i < times; i++)
            {
                Leaves(player, Invocation(player, title));
                CollectionAssert.Contains(_game.Hand(player), title, "back in the hand after destruction " + (i + 1));
                Board(player, title);
            }
        }

        [Test]
        public void StudioDeScenaristes_SentBackToTheHandByAnotherCard_IsDestroyedFiveTimesAgain()
        {
            _game.Start(Of(Scenaristes, Terreur), Of());
            Board(1, Scenaristes);
            Destroyed(1, Scenaristes, 4);

            PutDown(Terreur);
            CollectionAssert.Contains(_game.Hand(1), Scenaristes);
            Board(1, Scenaristes);

            Destroyed(1, Scenaristes, 4);
            Leaves(1, Invocation(1, Scenaristes));
            CollectionAssert.Contains(_game.YellowBin(1), Scenaristes);
        }

        [Test]
        public void StudioDeScenaristes_ThatChangesSide_KeepsItsCount()
        {
            _game.Start(Of(Youtube), Of(Scenaristes));
            Board(2, Scenaristes);
            Destroyed(2, Scenaristes, 4);

            PutDown(Youtube);
            Leaves(1, Invocation(1, Scenaristes));

            CollectionAssert.Contains(_game.YellowBin(2), Scenaristes, "the fifth");
        }

        [Test]
        public void ManiabilitePourrie_DoesNotStopTheMechaGranolaxOfTheOpponent()
        {
            _game.Start(Of("Maniabilité pourrie"), Of(Mecha, Karim));
            Board(2, Mecha, Karim);
            ToTurnThree();
            PutDown("Maniabilité pourrie");
            _game.EndTurn();

            _game.NextPhase();

            Assert.AreEqual("Attack", _game.Phase);
            Assert.AreEqual(2, _game.CurrentPlayer);
            Assert.IsTrue(_game.CanAttack(Mecha));
            Assert.IsFalse(_game.CanAttack(Karim));
        }

        [Test]
        public void AnInvocationTakenByYoutubeMoney_IsJudgedOnTheBoardItGoesHomeTo()
        {
            const string kechua = "Kechua";
            _game.Start(Of(Youtube), Of(kechua, Moise));
            Board(2, kechua, Moise);
            _game.Choose(Moise);
            PutDown(Youtube);
            var taken = Invocation(1, Moise); // on a board without another Human

            _game.EndTurn();

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.AreEquivalent(Of(kechua, Moise), _game.Invocations(2));
            Assert.IsFalse(taken.IsControlled);
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        [Test]
        public void ConvocationAuLycee_TheBonusThatCountsAFamilyFollowsAtOnce()
        {
            const string owner = "Propriétaire De Fistiland"; // 2/2
            _game.Start(Of(owner, Karim, Seb, JeuPourri, "Fistiland", "Convocation au lycée"), Of());
            Cards(1).FieldCard = (InGameFieldCard)Take(1, "Fistiland");
            Board(1, owner, Karim, Seb, JeuPourri);
            Assert.AreEqual((2f, 2f), StarsOf(1, owner));

            PutDown("Convocation au lycée");

            Assert.AreEqual((5f, 5f), StarsOf(1, owner));
        }

        [Test]
        public void ACardFetchedFromTheYellowBin_CountsInTheHandAtOnce()
        {
            const string owner = "Propriétaire De Fistiland", parachute = "Parachute doré";
            _game.Start(Of(Karim, owner, "Fistiland", parachute), Of());
            Cards(1).FieldCard = (InGameFieldCard)Take(1, "Fistiland");
            Board(1, Karim);
            Equip(parachute, 1, Karim);
            Cards(1).YellowCards.Add(Take(1, owner));
            _game.EndTurn();
            _game.Say(true);
            _game.Choose(owner);

            _game.EndTurn();

            CollectionAssert.Contains(_game.Hand(1), owner, string.Join("\n", _game.Shown));
            Assert.AreEqual(2.5f + 0.25f * _game.Hand(1).Length, _game.DefenseOf(1, Karim));
        }

        [Test]
        public void DictateurSympa_NeedsAnInvocationOfThreeStarsOnceItHasLeftTheHand()
        {
            const string dictateur = "Dictateur Sympa";
            _game.Start(Of(dictateur, "Cassette VHS", Karim, Seb), Of());
            Board(1, Karim);
            Equip("Cassette VHS", 1, Karim);
            while (Cards(1).HandCards.Count > 2) Cards(1).Deck.Add(Take(1, _game.Hand(1).First(title => title != dictateur)));
            Assert.AreEqual(3f, _game.AttackOf(1, Karim), "setup: 2.5 and the two cards of the hand");

            _game.PutDown(dictateur);
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1), "put down without its sacrifice");

            Cards(1).HandCards.Add(Take(1, Seb));
            PutDown(dictateur);
            CollectionAssert.Contains(_game.YellowBin(1), Karim);
        }

        [Test]
        public void StudioDeScenaristes_FetchedFromTheYellowBin_IsDestroyedFiveTimesAgain()
        {
            _game.Start(Of(Scenaristes, "Le mot de passe"), Of());
            Board(1, Scenaristes);
            Destroyed(1, Scenaristes, 4);
            Leaves(1, Invocation(1, Scenaristes));
            CollectionAssert.Contains(_game.YellowBin(1), Scenaristes, "setup: the fifth");

            _game.Choose(Scenaristes);
            PutDown("Le mot de passe");
            Board(1, Scenaristes);

            Destroyed(1, Scenaristes, 4);
        }

        [Test]
        public void CroisementDesEffluves_DestroysTurboCradozaureAndTheField_MechaGranolaxStays()
        {
            const string zozan = "Zozan Kebab"; // Spatial, as Mecha-Granolax
            _game.Start(Of("Croisement des effluves", Seb), Of(Mecha, Turbo, zozan));
            Board(1, Seb);
            Board(2, Mecha);
            Cards(2).FieldCard = (InGameFieldCard)Take(2, zozan);
            _game.EndTurn();
            Equip(Turbo, 2, Mecha);
            _game.EndTurn();

            PutDown("Croisement des effluves");

            CollectionAssert.AreEqual(Of(Mecha), _game.Invocations(2));
            CollectionAssert.AreEquivalent(Of(Turbo, zozan), _game.YellowBin(2));
        }

        [Test]
        public void BebeTerreurNocturne_SendsBackTheOneOfTheOtherPlayer()
        {
            _game.Start(Of(Terreur), Of(Terreur));
            PutDown(Terreur);
            _game.EndTurn();

            PutDown(Terreur);

            CollectionAssert.Contains(_game.Hand(1), Terreur);
            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.AreEqual(Of(Terreur), _game.Invocations(2));
        }

        [Test]
        public void BebeTerreurNocturne_SendsBackTheOneOfTheOtherPlayer_AtTheStartOfItsTurn()
        {
            _game.Start(Of(Terreur), Of(Terreur));
            Board(1, Terreur);
            Board(2, Terreur);

            _game.EndTurn();

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.AreEqual(Of(Terreur), _game.Invocations(2));
        }

        [Test]
        public void AnInvocationOfTheOtherBoard_DoesNotAttackBecauseItsTwinIsOnThisOne()
        {
            _game.Start(Of(Karim), Of(Karim));
            Board(1, Karim);
            Board(2, Karim);
            ToTurnThree();
            _game.NextPhase();
            var combat = _game.Resolve<ICombatService>();

            combat.Attacker = Invocation(1, Karim);
            Assert.IsTrue(combat.CanAttackerAttack());
            combat.Attacker = Invocation(2, Karim);
            Assert.IsFalse(combat.CanAttackerAttack());
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MechaGranolax_TakesTheGranolaxBroughtBackFromTheYellowBin_NotItsTwin(bool twinFirst)
        {
            const string granolax = "Granolax";
            _game.Start(Of(Youtube, granolax, Mecha), Of(granolax));
            Board(2, granolax);
            if (!twinFirst) Board(1, granolax);
            PutDown(Youtube); // the twin, which never died
            if (twinFirst) Board(1, granolax);
            var back = Cards(1).InvocationCards.Single(card => card.CardOwner == JDG.Domain.CardOwner.Player1);
            back.IncrementNumberDeaths();

            PutDown(Mecha);

            Assert.IsFalse(_game.Shown.Any(line => line.StartsWith("window") && line.Contains("Granolax, Granolax")), string.Join("\n", _game.Shown));
            CollectionAssert.DoesNotContain(Cards(1).InvocationCards, back);
            CollectionAssert.AreEquivalent(Of(granolax, Mecha), _game.Invocations(1));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void MJCorrompu_ShowsThePileThatHoldsCards_WhenTheOtherIsEmpty(int empty)
        {
            _game.Start(Of("MJ corrompu"), Of());
            Cards(empty).Deck.Clear();
            var top = _game.Pile(3 - empty).Reverse().Take(5).ToArray();

            _game.Say(empty == 1); // the empty pile, were it offered
            PutDown("MJ corrompu");

            var shown = _game.Shown.Single(); // no question before the window
            StringAssert.StartsWith("window", shown);
            CollectionAssert.IsEmpty(top.Where(title => !shown.Contains(title)), shown);
        }

        // ---- 13. the last card of the pile (rule sheet) -----------------------------------------------------------

        private void Lives(float one, float two)
        {
            _game.Resolve<IPlayerService>().SetHealth(JDG.Domain.CardOwner.Player1, one);
            _game.Resolve<IPlayerService>().SetHealth(JDG.Domain.CardOwner.Player2, two);
        }

        [TestCase(12f, 11.5f, JDG.Domain.CardOwner.Player1)]
        [TestCase(11.5f, 12f, JDG.Domain.CardOwner.Player2)]
        [TestCase(12f, 12f, JDG.Domain.CardOwner.NotDefined)]
        public void EmptyPile_TheDuelEndsWithTheTurn_ForThePlayerWithTheMostLife(float one, float two, JDG.Domain.CardOwner winner)
        {
            _game.Start(Of(), Of());
            Lives(one, two);
            Cards(1).Deck.Clear();

            _game.EndTurn();

            Assert.AreEqual("GameOver", _game.Phase);
            Assert.AreEqual(1, _game.CurrentPlayer, "the turn of the other player started");
            Assert.AreEqual(winner, _game.Winner);
        }

        [Test]
        public void EmptyPileAtTheStartOfATurn_NothingIsDrawn_AndTheTurnIsPlayed()
        {
            _game.Start(Of(), Of(Karim));
            Lives(10f, 20f);
            Cards(2).Deck.Clear();
            var hand = _game.Hand(2);

            _game.EndTurn();

            Assert.AreEqual((2, "Choose"), (_game.CurrentPlayer, _game.Phase));
            CollectionAssert.AreEqual(hand, _game.Hand(2));
            PutDown(Karim);

            _game.EndTurn();

            Assert.AreEqual("GameOver", _game.Phase);
            Assert.AreEqual(JDG.Domain.CardOwner.Player2, _game.Winner);
        }

        [Test]
        public void ACardBackOnThePile_DelaysTheEndOfTheDuelToTheTurnWhereItIsDrawn()
        {
            _game.Start(Of(Karim), Of());
            Cards(1).Deck.Clear();
            Cards(1).Deck.Add(Take(1, Karim)); // Steelbook vide

            _game.EndTurn();
            Assert.AreEqual((2, "Choose"), (_game.CurrentPlayer, _game.Phase));
            _game.EndTurn();
            Assert.AreEqual((1, "Choose"), (_game.CurrentPlayer, _game.Phase));
            CollectionAssert.Contains(_game.Hand(1), Karim);

            _game.EndTurn();
            Assert.AreEqual("GameOver", _game.Phase);
        }

        [Test]
        public void TheLastCardFetchedWhenTheTurnEnds_EndsTheDuelWithThatTurn()
        {
            _game.Start(Of("Papy Grenier", "La Mort"), Of());
            Board(1, "Papy Grenier");
            var last = Take(1, "La Mort");
            Cards(1).Deck.Clear();
            Cards(1).Deck.Add(last);

            _game.EndTurn(); // Papy Grenier leaves, and La Mort goes from the pile to the hand

            CollectionAssert.Contains(_game.Hand(1), "La Mort", string.Join("\n", _game.Shown));
            Assert.AreEqual((1, "GameOver"), (_game.CurrentPlayer, _game.Phase));
        }
    }
}
