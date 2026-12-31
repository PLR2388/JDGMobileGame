using System;
using System.Linq;
using System.Reflection;
using JDG.Application;
using JDG.Application.Services;
using JDG.CardRules;
using JDG.Domain;
using JDG.Infrastructure.Cards;
using NUnit.Framework;
using Services;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// The bonus effect of an invocation: what its own text does. A special summon takes it away until the card leaves the
    /// board (rule sheet); the conditions to stay on the board remain.
    /// </summary>
    [TestFixture]
    public class BonusEffectTests
    {
        private const string Seb = "Seb Du Grenier";              // 3/3 Human
        private const string Karim = "Karim";                     // 2.5/2.5 Human
        private const string Juron = "Enfant De Juron";           // 5/4 Rpg
        private const string Aigle = "L'Aigle De La Nuit";        // 3/2 Comics
        private const string Babs = "Babs";                       // 1/1 Comics
        private const string Soul = "Jean-Marc Soul";             // 1/1
        private const string Studio = "Studio de scénaristes Canadien"; // 1/1
        private const string Sandrine = "Sandrine le porte-manteau extraterrestre"; // 1/1
        private const string Papy = "Papy Grenier";               // 4/2
        private const string Granolax = "Granolax";               // 2/2
        private const string Mecha = "Mecha-Granolax";            // 5/4 Spatial
        private const string Unicorn = "Starlight Unicorn";       // 3.5/4
        private const string Terreur = "Bébé Terreur-Nocturne";
        private const string Plume = "Plume de phénix";
        private const string Youtube = "Youtube Money";
        private const string Tuyau = "Un bon tuyau";
        private const string Culotte = "Petite culotte";          // takes the place of another equipment

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private CardRuleGame _game;
        private ContreBoardAdapter _board;

        [OneTimeSetUp]
        public void CreateGame()
        {
            _game = new CardRuleGame();
            _board = new ContreBoardAdapter(_game.Resolve<ICardCollectionService>(), (EffectCardScreen)_game.Resolve<IEffectCardScreen>(),
                _game.Resolve<CombatService>(), _game.Resolve<IEventBus>());
        }

        [OneTimeTearDown]
        public void DisposeGame()
        {
            _board.Dispose();
            _game.Dispose();
        }

        [TearDown]
        public void NoError()
        {
            CollectionAssert.IsEmpty(_game.Errors);
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        private PlayerCards Cards(int player) =>
            ((PlayerCards[])_game.GetType().GetField("_cards", Private).GetValue(_game))[player - 1];

        private static string[] Of(params string[] titles) => titles;

        private InGameInvocationCard On(int player, string title) => Cards(player).InvocationCards.First(card => card.Title == title);

        private InGameCard Take(int player, string title)
        {
            var cards = Cards(player);
            var card = cards.HandCards.Concat(cards.Deck).First(each => each.Title == title);
            if (!cards.HandCards.Remove(card)) cards.Deck.Remove(card);
            return card;
        }

        // The board as an earlier turn left it: the cards were put down from the hand
        private void Board(int player, params string[] titles)
        {
            foreach (var title in titles) Cards(player).InvocationCards.Add((InGameInvocationCard)Take(player, title));
        }

        private InGameInvocationCard Summon(int player, string title)
        {
            var card = (InGameInvocationCard)Take(player, title);
            _board.SpecialSummon(player == 1 ? CardOwner.Player1 : CardOwner.Player2, card);
            return card;
        }

        private void ToTurnThree()
        {
            _game.EndTurn();
            _game.EndTurn();
        }

        private void PutDown(string title) => Assert.IsTrue(_game.PutDown(title), "put down " + title);

        private void Equip(string equipment, int player, string invocation) =>
            Assert.IsTrue(_game.Equip(equipment, player, invocation), "equip " + equipment + " on " + invocation);

        // Un bon tuyau leaves the invocation, which stays on the board
        private void TakeTheTuyauOff(InGameInvocationCard wearer) => _board.SendToYellowBin(wearer.EquipmentCard);

        private void Attack(string attacker, string target)
        {
            if (_game.Phase == "Choose") _game.NextPhase();
            Assert.IsTrue(_game.Attack(attacker, target), attacker + " attacks " + target);
        }

        private static (float, float) Stars(InGameInvocationCard card) => (card.Attack, card.Defense);

        // ---- special summon: the lasting effects ------------------------------------------------------------------

        [Test]
        public void ASpecialSummon_TakesTheBonusEffectAway_UntilTheCardIsPutDownAgainFromTheHand()
        {
            _game.Start(Of(Plume, Babs, Aigle), Of(Seb));
            Cards(1).YellowCards.Add(Take(1, Babs));
            Board(1, Aigle);

            PutDown(Plume);

            var babs = On(1, Babs);
            Assert.IsFalse(babs.HasBonusEffect);
            Assert.AreEqual((3f, 2f), Stars(On(1, Aigle)), "no half star from Babs");
            Assert.IsFalse(babs.CantBeAttack, "attacked in spite of the other Comics");

            _board.ReturnToHand(babs);
            Assert.IsTrue(babs.HasBonusEffect, "off the board");
            PutDown(Babs);

            Assert.IsTrue(babs.HasBonusEffect);
            Assert.AreEqual((3.5f, 2.5f), Stars(On(1, Aigle)));
            Assert.IsTrue(babs.CantBeAttack);
        }

        [Test]
        public void TheSameCardOnBothBoards_OnlyTheSpecialSummonedOneHasNoBonusEffect()
        {
            _game.Start(Of(Babs, Aigle), Of(Babs, Aigle));
            Board(1, Aigle, Babs);
            Board(2, Aigle);
            Summon(2, Babs);

            Assert.AreEqual((3.5f, 2.5f), Stars(On(1, Aigle)));
            Assert.IsTrue(On(1, Babs).CantBeAttack);
            Assert.AreEqual((3f, 2f), Stars(On(2, Aigle)));
            Assert.IsFalse(On(2, Babs).CantBeAttack);
        }

        [TestCase("David Gnouf", "Rémi")]
        [TestCase("Propriétaire De Fistiland", "Fisti")]
        [TestCase("Dresseur de Bidulmon", "Fourchette")]
        [TestCase("Nounours", "Benzaie jeune")]
        public void AStarBonus_IsLost(string title, string other)
        {
            _game.Start(Of(title, other), Of(title, other));
            Board(1, other, title);
            Board(2, other);

            var card = Summon(2, title);

            Assert.AreEqual((card.BaseAttack, card.BaseDefense), Stars(card));
            Assert.Greater(On(1, title).Attack, card.BaseAttack, "control: put down from the hand");
        }

        [Test]
        public void ABonusGivenByAnotherCard_StaysOnASpecialSummonedOne()
        {
            _game.Start(Of(Babs, Aigle), Of());
            Board(1, Babs);

            Assert.AreEqual((3.5f, 2.5f), Stars(Summon(1, Aigle)));
        }

        [TestCase("L'Elfette", Juron)]
        [TestCase("Sangoku", "Fisti")]
        public void TheActionOfACard_IsLost(string title, string receiver)
        {
            _game.Start(Of(title, receiver), Of());
            Board(1, receiver);

            var card = Summon(1, title);

            Assert.IsFalse(_game.HasAction(title));
            _board.ReturnToHand(card);
            PutDown(title);
            Assert.IsTrue(_game.HasAction(title), "control");
        }

        [Test]
        public void SheikPoint_CannotBeSacrificedForACardOfTheYellowBin()
        {
            _game.Start(Of("Sheik Point", Karim), Of());
            Cards(1).YellowCards.Add(Take(1, Karim));

            Summon(1, "Sheik Point");

            Assert.IsFalse(_game.HasAction("Sheik Point"));
        }

        [TestCase("La Petite Fille", "Joueur Du Grenier")]
        [TestCase("Alpha Man", "Benzaie jeune")]
        [TestCase("Tentacules", "Fourchette")]
        public void ACardThatDrawsTheAttacks_DrawsNoneAnyMore(string title, string other)
        {
            _game.Start(Of(Seb), Of(title, other));
            Board(1, Seb);
            Board(2, other);
            ToTurnThree();

            Summon(2, title);

            CollectionAssert.AreEquivalent(Of(title, other), _game.Targets(Seb));
        }

        [Test]
        public void JeanLouisLaChaussette_IsAttackedAndDestroyed()
        {
            const string chaussette = "Jean-Louis La Chaussette";
            _game.Start(Of(Seb), Of(chaussette));
            Board(1, Seb);
            ToTurnThree();
            Summon(2, chaussette);

            Attack(Seb, chaussette);

            CollectionAssert.Contains(_game.YellowBin(2), chaussette);
        }

        [Test]
        public void Patate_HidesBehindNobody()
        {
            _game.Start(Of(Juron), Of("Patate", Karim));
            Board(1, Juron);
            Board(2, Karim);
            ToTurnThree();
            Summon(2, "Patate");

            Attack(Juron, "Patate");

            CollectionAssert.AreEqual(Of("Patate"), _game.YellowBin(2));
        }

        // Hiding is the ability of Granolax: Starlight Unicorn needs no effect of its own for it
        [TestCase(Granolax, Unicorn, Granolax)]
        [TestCase(Unicorn, Granolax, Unicorn)]
        public void Granolax_HidesBehindStarlightUnicorn_WhenItIsNotTheOneSpecialSummoned(string summoned, string putDown, string destroyed)
        {
            _game.Start(Of(Juron), Of(Granolax, Unicorn));
            Board(1, Juron);
            ToTurnThree();
            Board(2, putDown);
            Summon(2, summoned);

            Attack(Juron, Granolax);

            CollectionAssert.AreEqual(Of(destroyed), _game.YellowBin(2));
        }

        [Test]
        public void MechaGranolax_IsNoLongerImmune()
        {
            _game.Start(Of("Squalala !"), Of(Mecha));
            Summon(2, Mecha);

            PutDown("Squalala !");

            CollectionAssert.Contains(_game.YellowBin(2), Mecha);
        }

        // ---- special summon: the turns ----------------------------------------------------------------------------

        [Test]
        public void BebeTerreurNocturne_SendsNobodyBackAtTheStartOfItsTurns()
        {
            _game.Start(Of(Terreur, Karim), Of(Seb));
            Board(1, Karim);
            Board(2, Seb);
            Summon(1, Terreur);

            ToTurnThree();

            CollectionAssert.AreEquivalent(Of(Karim, Terreur), _game.Invocations(1));
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(2));
        }

        [Test]
        public void StarlightUnicorn_SkipsNoAttack()
        {
            _game.Start(Of(Granolax, Unicorn), Of(Seb));
            Board(1, Granolax);
            Board(2, Seb);
            Summon(1, Unicorn);

            ToTurnThree();

            Assert.IsFalse(On(2, Seb).IsAttackBlocked);
        }

        // ---- special summon: the deaths ---------------------------------------------------------------------------

        [TestCase(Soul)]
        [TestCase(Studio)]
        public void ACardThatComesBackFromItsDestruction_StaysInTheYellowBin(string title)
        {
            _game.Start(Of(Seb), Of(title));
            Board(1, Seb);
            ToTurnThree();
            Summon(2, title);

            Attack(Seb, title);

            CollectionAssert.Contains(_game.YellowBin(2), title);
            CollectionAssert.DoesNotContain(_game.Hand(2), title);
        }

        [Test]
        public void StudioDestroyedAfterASpecialSummon_HasItsFiveLivesOnceFetchedAndPutDownFromTheHand()
        {
            _game.Start(Of("Le mot de passe", Studio), Of());
            var studio = Summon(1, Studio);
            _board.SendToYellowBin(studio);
            CollectionAssert.Contains(_game.YellowBin(1), Studio);
            _game.Choose(Studio);
            PutDown("Le mot de passe");

            for (var life = 1; life < 5; life++)
            {
                Cards(1).HandCards.Remove(studio);
                Cards(1).InvocationCards.Add(studio);
                _board.SendToYellowBin(studio);
                CollectionAssert.Contains(_game.Hand(1), Studio, "destruction " + life);
            }

            Cards(1).HandCards.Remove(studio);
            Cards(1).InvocationCards.Add(studio);
            _board.SendToYellowBin(studio);
            CollectionAssert.Contains(_game.YellowBin(1), Studio, "destruction 5");
        }

        // The effect lost with its last stay does not follow the card out of the yellow bin
        [Test]
        public void SoulFetchedFromTheYellowBin_ComesBackFromADiscard()
        {
            _game.Start(Of("Le mot de passe", Soul), Of());
            var soul = Summon(1, Soul);
            _board.SendToYellowBin(soul);
            _game.Choose(Soul);
            PutDown("Le mot de passe");

            _board.SendToYellowBin(soul);

            CollectionAssert.Contains(_game.Hand(1), Soul);
        }

        [Test]
        public void Sandrine_LeavesAlone()
        {
            _game.Start(Of(Seb), Of(Sandrine));
            Board(1, Seb);
            ToTurnThree();
            Summon(2, Sandrine);

            Attack(Seb, Sandrine);

            CollectionAssert.Contains(_game.YellowBin(2), Sandrine);
            CollectionAssert.Contains(_game.Invocations(1), Seb);
        }

        [Test]
        public void PapyGrenier_LeavesAfterOneTurn_AndGivesNoCard()
        {
            _game.Start(Of(Papy, "La Mort"), Of());
            Cards(1).Deck.Insert(0, Take(1, "La Mort"));
            Summon(1, Papy);

            _game.EndTurn();

            CollectionAssert.Contains(_game.YellowBin(1), Papy);
            CollectionAssert.DoesNotContain(_game.Hand(1), "La Mort");
            Assert.IsFalse(_game.Shown.Any(line => line.Contains("La Mort")), string.Join("\n", _game.Shown));
        }

        [Test]
        public void PapyGrenier_BackOnTheBoardInTheTurnOfTheOpponent_StaysUntilTheEndOfHisNextTurn()
        {
            _game.Start(Of(Papy), Of());
            Board(1, Papy);
            var papy = On(1, Papy);
            _game.EndTurn();
            CollectionAssert.Contains(_game.YellowBin(1), Papy, "setup: his turn is over");

            Cards(1).YellowCards.Remove(papy);
            _board.SpecialSummon(CardOwner.Player1, papy);
            _game.EndTurn();
            CollectionAssert.AreEqual(Of(Papy), _game.Invocations(1), "the turn that ends is not his");

            _game.EndTurn();
            CollectionAssert.IsEmpty(_game.Invocations(1));
        }

        // ---- special summon: the conditions to stay ---------------------------------------------------------------

        [TestCase("Alpha Man")]
        [TestCase("La Petite Fille")]
        [TestCase("L'homme-banane")]
        [TestCase("Moïse, le plus grand de tous les Hébreux")]
        [TestCase("Tentacules")]
        [TestCase(Unicorn)]
        [TestCase("La Mort")]
        public void ACardWithoutWhatItNeeds_LeavesAtTheEndOfTheTurn(string title)
        {
            _game.Start(Of(title), Of());
            Summon(1, title);

            _game.EndTurn();

            CollectionAssert.Contains(_game.YellowBin(1), title);
        }

        // ---- special summon: a change of side is not one, and does not undo one -----------------------------------

        [TestCase(true)]
        [TestCase(false)]
        public void AChangeOfSide_ChangesNothingToTheBonusEffect(bool summoned)
        {
            _game.Start(Of(Youtube, Aigle), Of(Babs));
            Board(1, Aigle);
            if (summoned) Summon(2, Babs);
            else Board(2, Babs);
            var babs = On(2, Babs);

            PutDown(Youtube);
            CollectionAssert.Contains(_game.Invocations(1), Babs);
            Assert.AreEqual(!summoned, babs.HasBonusEffect);
            Assert.AreEqual(summoned ? 3f : 3.5f, On(1, Aigle).Attack);
            _game.EndTurn();

            CollectionAssert.Contains(_game.Invocations(2), Babs);
            Assert.AreEqual(!summoned, babs.HasBonusEffect, "back home");
        }

        // ---- Un bon tuyau: « Annule l'effet bonus de la carte INVOCATION équipée » --------------------------------

        [Test]
        public void UnBonTuyau_OnTheBabsOfTheOpponent_CancelsHerBonusEffectAsLongAsSheWearsIt()
        {
            _game.Start(Of(Tuyau, Babs, Aigle), Of(Babs, Aigle));
            Board(1, Aigle, Babs);
            Board(2, Aigle, Babs);
            var babs = On(2, Babs);
            Assert.AreEqual((3.5f, 2.5f), Stars(On(2, Aigle)), "setup");

            Equip(Tuyau, 2, Babs);

            Assert.IsFalse(babs.HasBonusEffect);
            Assert.AreEqual((3f, 2f), Stars(On(2, Aigle)));
            Assert.IsFalse(babs.CantBeAttack);
            Assert.AreEqual((3.5f, 2.5f), Stars(On(1, Aigle)), "the twin on the other board");
            Assert.IsTrue(On(1, Babs).CantBeAttack, "the twin on the other board");

            TakeTheTuyauOff(babs);

            CollectionAssert.Contains(_game.YellowBin(1), Tuyau);
            Assert.IsTrue(babs.HasBonusEffect);
            Assert.AreEqual((3.5f, 2.5f), Stars(On(2, Aigle)));
            Assert.IsTrue(babs.CantBeAttack);
        }

        [Test]
        public void UnBonTuyau_GivesNoBonusEffectBackToASpecialSummonedInvocation()
        {
            _game.Start(Of(Tuyau, Babs, Aigle), Of());
            Board(1, Aigle);
            var babs = Summon(1, Babs);
            Equip(Tuyau, 1, Babs);

            TakeTheTuyauOff(babs);

            Assert.IsFalse(babs.HasBonusEffect);
            Assert.AreEqual((3f, 2f), Stars(On(1, Aigle)));
            _board.ReturnToHand(babs);
            PutDown(Babs);
            Assert.IsTrue(babs.HasBonusEffect, "nothing of the equipment is left");
        }

        [Test]
        public void UnBonTuyau_ReplacedByAnotherEquipment_CancelsNothingAnyMore()
        {
            _game.Start(Of(Tuyau, Culotte, Babs, Aigle), Of());
            Board(1, Aigle, Babs);
            Equip(Tuyau, 1, Babs);

            Equip(Culotte, 1, Babs);

            CollectionAssert.Contains(_game.YellowBin(1), Tuyau);
            Assert.IsTrue(On(1, Babs).HasBonusEffect);
            Assert.AreEqual((3.5f, 2.5f), Stars(On(1, Aigle)));
        }

        [TestCase(Soul)]
        [TestCase(Studio)]
        public void UnBonTuyau_OnACardThatComesBackFromItsDestruction_ItStaysInTheYellowBin(string title)
        {
            _game.Start(Of(Seb, Tuyau), Of(title));
            Board(1, Seb);
            Board(2, title);
            ToTurnThree();
            Equip(Tuyau, 2, title);

            Attack(Seb, title);

            CollectionAssert.Contains(_game.YellowBin(2), title);
            CollectionAssert.Contains(_game.YellowBin(1), Tuyau);
        }

        [Test]
        public void UnBonTuyau_OnTheSoulThatAnEffectCardDestroys_HeStaysInTheYellowBin()
        {
            _game.Start(Of("Squalala !", Tuyau), Of(Soul));
            Board(2, Soul);
            Equip(Tuyau, 2, Soul);

            PutDown("Squalala !");

            CollectionAssert.Contains(_game.YellowBin(2), Soul);
        }

        [Test]
        public void UnBonTuyau_TakenOffStudio_ItsLivesGoOnWhereTheyWere()
        {
            _game.Start(Of(Tuyau, Studio), Of());
            Board(1, Studio);
            var studio = On(1, Studio);
            for (var death = 0; death < 2; death++) DieAndComeBack();
            Equip(Tuyau, 1, Studio);

            TakeTheTuyauOff(studio);

            Assert.AreEqual(2, studio.NumberOfDeaths);
            for (var death = 2; death < 4; death++) DieAndComeBack();
            _board.SendToYellowBin(studio);
            CollectionAssert.Contains(_game.YellowBin(1), Studio, "the fifth one");

            void DieAndComeBack()
            {
                _board.SendToYellowBin(studio);
                CollectionAssert.Contains(_game.Hand(1), Studio);
                Cards(1).HandCards.Remove(studio);
                Cards(1).InvocationCards.Add(studio);
            }
        }

        [Test]
        public void UnBonTuyau_OnSandrine_SheLeavesAlone()
        {
            _game.Start(Of(Seb, Tuyau), Of(Sandrine));
            Board(1, Seb);
            Board(2, Sandrine);
            ToTurnThree();
            Equip(Tuyau, 2, Sandrine);

            Attack(Seb, Sandrine);

            CollectionAssert.Contains(_game.Invocations(1), Seb);
        }

        [Test]
        public void UnBonTuyau_OnPapyGrenier_HeLeavesAfterHisTurn_AndGivesNoCard()
        {
            _game.Start(Of(Papy, Tuyau, "La Mort"), Of());
            Cards(1).Deck.Insert(0, Take(1, "La Mort"));
            PutDown(Papy);
            Equip(Tuyau, 1, Papy);

            _game.EndTurn();

            CollectionAssert.Contains(_game.YellowBin(1), Papy);
            CollectionAssert.DoesNotContain(_game.Hand(1), "La Mort");
        }

        [Test]
        public void UnBonTuyau_DoesNotFreeACardFromWhatItNeedsToStay()
        {
            _game.Start(Of("Alpha Man", Tuyau), Of());
            Board(1, "Alpha Man");
            Equip(Tuyau, 1, "Alpha Man");

            _game.EndTurn();

            CollectionAssert.Contains(_game.YellowBin(1), "Alpha Man");
        }

        [Test]
        public void UnBonTuyau_OnMechaGranolax_AnEffectCardOfTheOpponentDestroysIt()
        {
            _game.Start(Of("Squalala !", Tuyau), Of(Mecha));
            Board(2, Mecha);
            Equip(Tuyau, 2, Mecha);

            PutDown("Squalala !");

            CollectionAssert.Contains(_game.YellowBin(2), Mecha);
        }

        // The stars and the halves that the text of the card gave it are its bonus effect; what it did when it was put down
        // is not done again
        [TestCase("Daffy", 4.5f, 4.5f)]
        [TestCase("Koaloutre-Ornithambas Lapinzord nain de Californie", 2f, 3.5f)]
        public void UnBonTuyau_TheStarsThatTheTextOfTheCardSet_AreTheBaseOnesAsLongAsItIsWorn(string title, float attack, float defense)
        {
            _game.Start(Of(title, Tuyau), Of());
            Board(1, title);
            var card = On(1, title);
            if (title == "Daffy") card.OwnStars = 4.5f;
            else card.AttackDivisor = 2f;

            Equip(Tuyau, 1, title);
            Assert.AreEqual((card.BaseAttack, card.BaseDefense), Stars(card));

            TakeTheTuyauOff(card);
            Assert.AreEqual((attack, defense), Stars(card));
        }

        [Test]
        public void UnBonTuyau_OnLElfette_HerGiftsAreSuspendedAsLongAsSheWearsIt()
        {
            const string elfette = "L'Elfette"; // 2/2
            _game.Start(Of(elfette, Tuyau, Juron), Of());
            Board(1, elfette, Juron);
            _game.Press("2", "1");
            Assert.IsTrue(_game.UseAction(elfette));
            Assert.AreEqual((7f, 5f), Stars(On(1, Juron)), "setup");

            Equip(Tuyau, 1, elfette);

            Assert.AreEqual((5f, 4f), Stars(On(1, Juron)));
            Assert.AreEqual((2f, 2f), Stars(On(1, elfette)));
            Assert.IsFalse(_game.HasAction(elfette));

            TakeTheTuyauOff(On(1, elfette));

            Assert.AreEqual((7f, 5f), Stars(On(1, Juron)), "the same gifts, with no new question");
            Assert.AreEqual((0f, 1f), Stars(On(1, elfette)));
            Assert.IsTrue(_game.HasAction(elfette), "one star of defence is left");
        }

        // ---- Mecha-Granolax: « insensible aux cartes EFFET jouées par l'adversaire » ------------------------------

        [Test]
        public void LElfette_GivesNoStarToNounours_WhileSheCopiesBenzaieJeune()
        {
            const string elfette = "L'Elfette", nounours = "Nounours", benzaie = "Benzaie jeune";
            _game.Start(Of(elfette, nounours, benzaie, "Forêt des elfes sylvains", "Convocation au lycée"), Of());
            PutDown("Forêt des elfes sylvains"); // Rpg
            Board(1, elfette, nounours, benzaie);
            PutDown("Convocation au lycée");
            CollectionAssert.Contains(_game.FamiliesOf(1, nounours), "Rpg", "setup");

            _game.Choose(benzaie);
            _game.Press("2", "2");
            Assert.IsTrue(_game.UseAction(elfette));

            StringAssert.DoesNotContain(nounours, _game.Shown.Last(line => line.StartsWith("window")), "the copy would replace the stars given");
            Assert.AreEqual(Stars(On(1, benzaie)), Stars(On(1, nounours)));
        }

        private const string Zozan = "Zozan Kebab"; // Spatial, as Mecha-Granolax and Granolax

        private void OnZozan(int player, params string[] titles)
        {
            Cards(player).FieldCard = (InGameFieldCard)Take(player, Zozan);
            Board(player, titles);
        }

        [TestCase("Incendie")]
        [TestCase("Croisement des effluves")]
        [TestCase("Faux raccord")]
        [TestCase("Feuille")]
        public void MechaGranolax_StaysWhenAnEffectCardOfTheOpponentDestroysItsField(string effect)
        {
            _game.Start(Of(effect, Seb, "Fistiland"), Of(Mecha, Granolax, Zozan));
            OnZozan(2, Mecha, Granolax);
            Board(1, Seb);
            if (effect == "Faux raccord")
            {
                Cards(1).Deck.Add(Take(1, "Fistiland"));
                _game.Choose("Fistiland");
                _game.Say(false); // on the side of the opponent
            }
            else if (effect == "Feuille")
            {
                _game.Choose("Fistiland");
                _game.Choose(Zozan);
            }

            PutDown(effect);

            CollectionAssert.Contains(_game.YellowBin(2), Zozan);
            CollectionAssert.AreEqual(Of(Mecha), _game.Invocations(2), "Granolax leaves with the field, as before");
            Assert.AreEqual((5f, 4f), Stars(On(2, Mecha)), "no bonus of a field that is gone");
        }

        [Test]
        public void MechaGranolax_LeavesWithTheFieldThatItsOwnPlayerDestroysWithAnEffectCard()
        {
            _game.Start(Of("Incendie", Mecha, Zozan), Of());
            OnZozan(1, Mecha);

            PutDown("Incendie");

            CollectionAssert.AreEquivalent(Of(Mecha, Zozan), _game.YellowBin(1).Where(title => title != "Incendie"));
        }

        [Test]
        public void MechaGranolax_LeavesWithTheFieldThatAContreCardDestroys()
        {
            _game.Start(Of(), Of(Mecha, Zozan));
            OnZozan(2, Mecha);

            _board.SendToYellowBin(Cards(2).FieldCard);

            CollectionAssert.AreEquivalent(Of(Mecha, Zozan), _game.YellowBin(2));
        }

        [Test]
        public void MechaGranolax_LeavesWithTheFieldThatAnInvocationDestroys()
        {
            const string koaloutre = "Koaloutre-Ornithambas Lapinzord nain de Californie";
            _game.Start(Of(koaloutre, "Fourchette", "Patate"), Of(Mecha, Zozan));
            Board(1, "Fourchette", "Patate");
            OnZozan(2, Mecha);

            PutDown(koaloutre);

            CollectionAssert.AreEquivalent(Of(Mecha, Zozan), _game.YellowBin(2));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MechaGranolaxWithoutItsBonusEffect_LeavesWithItsField(bool summoned)
        {
            _game.Start(Of("Incendie", Tuyau), Of(Mecha, Zozan));
            OnZozan(2);
            if (summoned) Summon(2, Mecha);
            else
            {
                Board(2, Mecha);
                Equip(Tuyau, 2, Mecha);
            }

            PutDown("Incendie");

            CollectionAssert.AreEquivalent(Of(Mecha, Zozan), _game.YellowBin(2));
        }
    }
}
