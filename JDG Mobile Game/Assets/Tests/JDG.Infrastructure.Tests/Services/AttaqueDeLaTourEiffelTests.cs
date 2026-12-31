using System;
using System.Linq;
using System.Reflection;
using JDG.CardRules;
using JDG.Infrastructure.Cards;
using NUnit.Framework;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// Attaque de la tour Eiffel: two invocations of the board of its player count as one card until the turn ends. They keep
    /// their places and show the sum of their stars; what a Contre card does to them is in <see cref="ContreCardsTests"/>.
    /// </summary>
    [TestFixture]
    public class AttaqueDeLaTourEiffelTests
    {
        private const string Eiffel = "Attaque de la tour Eiffel";
        private const string Seb = "Seb Du Grenier";         // 3/3
        private const string Karim = "Karim";                // 2.5/2.5
        private const string Voisin = "Le voisin";           // 1.5/2
        private const string JeuPourri = "Jeu pourri";       // 1.5/3.5
        private const string Tentacules = "Tentacules";      // 2.5/4
        private const string Soul = "Jean-Marc Soul";        // 1/1, back in the hand each time it is sent to the yellow bin
        private const string Studio = "Studio de scénaristes Canadien"; // 1/1, must be destroyed five times
        private const string Sandrine = "Sandrine le porte-manteau extraterrestre"; // 1/1, takes with her the invocation that destroys her
        private const string Papy = "Papy Grenier";          // 4/2, stays one turn
        private const string Chaussette = "Jean-Louis La Chaussette"; // 1/1, no invocation can attack or destroy it
        private const string Turbo = "Turbo Cradozaure";     // leaves in the place of the invocation that wears it
        private const string Feuille = "Feuille";            // a card of the hand discarded, a card of a board destroyed
        private const string Rice = "Petite portion de « riz »"; // the invocations of its player attack twice this turn

        private CardRuleGame _game;

        [OneTimeSetUp]
        public void CreateGame() => _game = new CardRuleGame();

        [OneTimeTearDown]
        public void DisposeGame() => _game.Dispose();

        [TearDown]
        public void NoError()
        {
            CollectionAssert.IsEmpty(_game.Errors);
            CollectionAssert.IsEmpty(_game.Misplaced());
        }

        [Test]
        public void ItNeedsTwoInvocationsOnTheBoardOfItsPlayer()
        {
            _game.Start(Of(Eiffel, Karim, Seb), Of(Voisin));
            Assert.IsFalse(_game.CanPutDown(Eiffel));
            Board(1, Karim);
            Board(2, Voisin);
            Assert.IsFalse(_game.CanPutDown(Eiffel), "the invocations of the other player do not count");

            Board(1, Seb);
            Assert.IsTrue(_game.CanPutDown(Eiffel));
        }

        [Test]
        public void TheTwoChosenShowTheSumOfTheirStars_UntilTheTurnEnds()
        {
            _game.Start(Of(Eiffel, Karim, Seb, Voisin), Of());
            Board(1, Karim, Seb, Voisin);

            Combine(Seb, Karim);

            StringAssert.StartsWith("window \"Choisis les 2 invocations à combiner\"", _game.Shown.Last());
            CollectionAssert.AreEqual(Of(Karim, Seb, Voisin), _game.Invocations(1), "they stay in their places");
            AssertStars(Seb, 5.5f, 5.5f);
            AssertStars(Karim, 5.5f, 5.5f);
            AssertStars(Voisin, 1.5f, 2f);

            _game.EndTurn();

            AssertStars(Seb, 3f, 3f);
            AssertStars(Karim, 2.5f, 2.5f);
            CollectionAssert.Contains(_game.YellowBin(1), Eiffel);
        }

        [Test]
        public void AChangeOfTheStarsOfOne_IsFollowedByBoth()
        {
            _game.Start(Of(Eiffel, Karim, Seb, "Merde magique en plastique rose"), Of()); // +1/+1
            Board(1, Karim, Seb);
            Combine(Seb, Karim);

            Assert.IsTrue(_game.Equip("Merde magique en plastique rose", 1, Karim));

            AssertStars(Seb, 6.5f, 6.5f);
            AssertStars(Karim, 6.5f, 6.5f);
            _game.EndTurn();
            AssertStars(Seb, 3f, 3f);
            AssertStars(Karim, 3.5f, 3.5f);
        }

        [Test]
        public void TheAttackOfOne_IsWithTheSum_CostsLifeOnce_AndSpendsTheAttackOfBoth()
        {
            StartTurnThree(Of(Eiffel, Karim, Seb), Of(JeuPourri, Voisin));
            Board(1, Karim, Seb);
            Board(2, JeuPourri, Voisin);
            Combine(Seb, Karim);

            Attack(Seb, JeuPourri);

            Assert.AreEqual(28f, _game.Life(2), "5.5 against 3.5");
            CollectionAssert.AreEqual(Of(Voisin), _game.Invocations(2));
            Assert.IsFalse(_game.CanAttack(Seb));
            Assert.IsFalse(_game.CanAttack(Karim));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WithPetitePortionDeRiz_TheTwoAttackTwiceTogether(bool riceFirst)
        {
            StartTurnThree(Of(Eiffel, Karim, Seb, Rice), Of());
            Board(1, Karim, Seb);
            if (riceFirst) PutDown(Rice);
            Combine(Seb, Karim);
            if (!riceFirst) PutDown(Rice);

            Attack(Seb, "Player");
            Attack(Karim, "Player");

            Assert.AreEqual(19f, _game.Life(2));
            Assert.IsFalse(_game.CanAttack(Seb));
            Assert.IsFalse(_game.CanAttack(Karim));
        }

        [Test]
        public void ALostFight_DestroysBoth_AndCostsLifeOnce()
        {
            StartTurnThree(Of(Eiffel, Voisin, JeuPourri), Of(Tentacules));
            Board(1, Voisin, JeuPourri);
            Board(2, Tentacules);
            Combine(Voisin, JeuPourri);

            Attack(Voisin, Tentacules);

            Assert.AreEqual(29f, _game.Life(1), "3 against 4");
            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of(Voisin, JeuPourri), _game.YellowBin(1));
            CollectionAssert.AreEqual(Of(Tentacules), _game.Invocations(2));
        }

        [Test]
        public void SandrineDestroyedWithTheOther_TakesTheInvocationThatDestroyedThem()
        {
            StartTurnThree(Of(Eiffel, Sandrine, Voisin), Of(Tentacules));
            Board(1, Sandrine, Voisin);
            Board(2, Tentacules);
            Combine(Sandrine, Voisin);

            Attack(Voisin, Tentacules);

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.IsEmpty(_game.Invocations(2));
        }

        [TestCase(Karim)]
        [TestCase(Seb)]
        public void SandrineDestroyedByTheTwo_TakesThemOnce_TurboCradozaureSavesTheOneThatWearsIt(string attacker)
        {
            StartTurnThree(Of(Eiffel, Karim, Seb, "Turbo Cradozaure"), Of(Sandrine));
            Board(1, Karim, Seb);
            Board(2, Sandrine);
            Assert.IsTrue(_game.Equip("Turbo Cradozaure", 1, Seb));
            Combine(Karim, Seb);

            Attack(attacker, Sandrine);

            CollectionAssert.IsEmpty(_game.Invocations(2));
            CollectionAssert.AreEqual(Of(Seb), _game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of(Karim, "Turbo Cradozaure"), _game.YellowBin(1));
        }

        [Test]
        public void OneDestroyedByAnEffectCard_TakesTheOther_EachToTheYellowBinOfItsOwner()
        {
            _game.Start(Of(Eiffel, "Youtube Money", Feuille, Karim, Seb), Of(Voisin));
            Board(1, Karim);
            Board(2, Voisin);
            PutDown("Youtube Money");
            Combine(Karim, Voisin);

            Destroy(Voisin, Seb);

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.Contains(_game.YellowBin(1), Karim);
            CollectionAssert.Contains(_game.YellowBin(2), Voisin);
            _game.EndTurn();
            CollectionAssert.IsEmpty(_game.Invocations(2), "nothing left to give back");
        }

        [Test]
        public void OneSacrificed_TakesTheOther()
        {
            _game.Start(Of(Eiffel, "Demi-pizza", Karim, Voisin), Of()); // the sacrifice of an invocation of 3 stars
            Board(1, Karim, Voisin);
            Assert.IsFalse(_game.CanPutDown("Demi-pizza"), "2.5 and 1.5");
            Combine(Karim, Voisin);

            _game.Choose(Karim);
            PutDown("Demi-pizza");

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of(Karim, Voisin), _game.YellowBin(1));
        }

        [Test]
        public void OneThatComesBackToTheHand_GoesThere_AndTheOtherIsDestroyed([Values(Studio, Soul)] string back, [Values] bool isItChosen)
        {
            _game.Start(Of(Eiffel, Feuille, back, Karim, Seb), Of());
            Board(1, back, Karim);
            Combine(back, Karim);

            Destroy(isItChosen ? back : Karim, Seb);

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.Contains(_game.Hand(1), back);
            CollectionAssert.Contains(_game.YellowBin(1), Karim);
        }

        [Test]
        public void TheSacrificedOneThatComesBackToTheHand_TakesTheOther()
        {
            _game.Start(Of(Eiffel, "Demi-pizza", Karim, Soul), Of()); // the sacrifice of an invocation of 3 stars
            Board(1, Karim, Soul);
            Combine(Karim, Soul);

            _game.Choose(Soul);
            PutDown("Demi-pizza");

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.Contains(_game.Hand(1), Soul);
            CollectionAssert.Contains(_game.YellowBin(1), Karim);
        }

        [Test]
        public void StudioDeScenaristes_LosesOneOfItsFiveLivesWithTheOther()
        {
            _game.Start(Of(Eiffel, Feuille, Studio, Karim, Seb), Of());
            Board(1, Studio, Karim);
            Combine(Studio, Karim);

            Destroy(Karim, Seb);

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.Contains(_game.Hand(1), Studio);
            Assert.AreEqual(1, ((InGameInvocationCard)Cards(1).HandCards.First(card => card.Title == Studio)).NumberOfDeaths);
        }

        [Test]
        public void OneSavedByTurboCradozaure_StaysAlone([Values] bool isItChosen)
        {
            _game.Start(Of(Eiffel, Feuille, Karim, Seb, Turbo), Of());
            Board(1, Karim, Seb);
            Assert.IsTrue(_game.Equip(Turbo, 1, Karim));
            Combine(Karim, Seb);

            Destroy(isItChosen ? Karim : Seb, _game.Hand(1).First(title => title != Feuille));

            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
            AssertStars(Karim, 2.5f, 2.5f);
            CollectionAssert.IsSubsetOf(Of(Seb, Turbo), _game.YellowBin(1));
        }

        [Test]
        public void EverythingDestroyed_TurboCradozaureSavesTheOneThatWearsIt([Values] bool isItFirst,
            [Values("Croisement des effluves", "Le grenier")] string cause)
        {
            _game.Start(Of(Eiffel, Feuille, cause, Turbo, Voisin, Karim, Seb), Of());
            if (cause == "Le grenier") PutDown(cause); // it takes every invocation of its side with it
            Board(1, isItFirst ? Of(Karim, Seb) : Of(Seb, Karim));
            Assert.IsTrue(_game.Equip(Turbo, 1, Karim));
            Combine(Karim, Seb);

            if (cause == "Le grenier") Destroy(cause, Voisin);
            else
            {
                Board(1, Voisin);
                _game.Choose(Voisin); // sacrificed
                PutDown(cause);
            }

            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of(Seb, Turbo), _game.YellowBin(1));
        }

        [TestCase(Chaussette)]
        [TestCase(Karim)]
        public void ALostFight_LeavesTheOneThatNoInvocationCanDestroy(string attacker)
        {
            StartTurnThree(Of(Eiffel, Chaussette, Karim), Of(Tentacules));
            Board(1, Chaussette, Karim);
            Board(2, Tentacules);
            Combine(Chaussette, Karim);

            Attack(attacker, Tentacules);

            Assert.AreEqual(29.5f, _game.Life(1), "3.5 against 4");
            CollectionAssert.AreEqual(Of(Chaussette), _game.Invocations(1));
            AssertStars(Chaussette, 1f, 1f);
            CollectionAssert.Contains(_game.YellowBin(1), Karim);
        }

        [Test]
        public void ALostFight_ThatDestroysNeither_LeavesThemCombined()
        {
            StartTurnThree(Of(Eiffel, Chaussette, Voisin, "Hypno-boobs"), Of(Tentacules));
            Board(1, Chaussette, Voisin);
            Board(2, Tentacules);
            Assert.IsTrue(_game.Equip("Hypno-boobs", 1, Voisin));
            Combine(Chaussette, Voisin);
            var attack = _game.AttackOf(1, Voisin);
            Assert.Less(attack, 4f, "setup: the fight is lost");

            Attack(Voisin, Tentacules);

            CollectionAssert.AreEqual(Of(Chaussette, Voisin), _game.Invocations(1));
            Assert.AreEqual(26f + attack, _game.Life(1));
            Assert.AreEqual(attack, _game.AttackOf(1, Chaussette), "still the sum");
        }

        [TestCase(Voisin)]
        [TestCase(JeuPourri)]
        public void ALostFight_OneSavedByTurboCradozaure_CostsTheLifeOfTheOther(string attacker)
        {
            StartTurnThree(Of(Eiffel, Voisin, JeuPourri, Turbo), Of(Tentacules));
            Board(1, Voisin, JeuPourri);
            Board(2, Tentacules);
            Assert.IsTrue(_game.Equip(Turbo, 1, Voisin));
            Combine(Voisin, JeuPourri);

            Attack(attacker, Tentacules);

            Assert.AreEqual(29f, _game.Life(1), "3 against 4");
            CollectionAssert.AreEqual(Of(Voisin), _game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of(JeuPourri, Turbo), _game.YellowBin(1));
        }

        [Test]
        public void EverythingDestroyed_TheOneThatComesBackToTheHandIsDestroyedOnce()
        {
            _game.Start(Of(Eiffel, "Croisement des effluves", Karim, Soul, Voisin), Of());
            Board(1, Karim, Soul, Voisin);
            Combine(Karim, Soul);

            _game.Choose(Voisin);
            PutDown("Croisement des effluves");

            CollectionAssert.IsEmpty(_game.Invocations(1));
            Assert.AreEqual(1, _game.Hand(1).Count(title => title == Soul));
            CollectionAssert.DoesNotContain(_game.YellowBin(1), Soul);
        }

        [Test]
        public void TheFieldCardThatTakesBoth_TakesTheOneThatComesBackToTheHandOnce()
        {
            _game.Start(Of(Eiffel, Feuille, "Le grenier", Karim, Soul), Of()); // Le grenier takes every invocation of its side with it
            PutDown("Le grenier");
            Board(1, Karim, Soul);
            Combine(Karim, Soul);

            Destroy("Le grenier", _game.Hand(1).First(title => title != Feuille));

            CollectionAssert.IsEmpty(_game.Invocations(1));
            Assert.AreEqual(1, _game.Hand(1).Count(title => title == Soul));
        }

        [Test]
        public void TheCombinationIsOverBeforeTheCardsOfTheEndOfTheTurnLeave()
        {
            _game.Start(Of(Eiffel, Papy, Karim), Of());
            Board(1, Papy, Karim);
            Combine(Papy, Karim);

            _game.EndTurn();

            CollectionAssert.Contains(_game.YellowBin(1), Papy);
            CollectionAssert.AreEqual(Of(Karim), _game.Invocations(1));
        }

        [Test]
        public void TheEffectCardDestroyedInItsTurn_EndsTheCombination()
        {
            _game.Start(Of(Eiffel, Feuille, Karim, Seb, Voisin), Of());
            Board(1, Karim, Seb);
            Combine(Karim, Seb);

            Destroy(Eiffel, Voisin);

            AssertStars(Karim, 2.5f, 2.5f);
            AssertStars(Seb, 3f, 3f);
        }

        [Test]
        public void APartnerWithoutBonusEffect_GivesItsBaseStars_AndItsTextIsNotCarriedOut()
        {
            StartTurnThree(Of(Eiffel, Sandrine, Voisin, "Un bon tuyau"), Of(Tentacules));
            Board(1, Sandrine, Voisin);
            Board(2, Tentacules);
            Assert.IsTrue(_game.Equip("Un bon tuyau", 1, Sandrine));
            Combine(Sandrine, Voisin);
            AssertStars(Voisin, 2.5f, 3f);

            Attack(Voisin, Tentacules);

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.AreEqual(Of(Tentacules), _game.Invocations(2), "Sandrine takes nobody with her");
        }

        [TestCase(true)] // Mecha-Granolax ignores the effect cards of the opponent only
        [TestCase(false)]
        public void MechaGranolax_IsDestroyedWithTheOther_AndTheOtherWithHim(bool isHeChosen)
        {
            const string mecha = "Mecha-Granolax";
            _game.Start(Of(Eiffel, Feuille, mecha, Karim, Seb), Of());
            Board(1, mecha, Karim);
            Combine(mecha, Karim);

            Destroy(isHeChosen ? mecha : Karim, Seb);

            CollectionAssert.IsEmpty(_game.Invocations(1));
            CollectionAssert.IsSubsetOf(Of(mecha, Karim), _game.YellowBin(1));
        }

        [Test]
        public void MechaGranolax_OnceTheCombinationIsOver_StaysWhenTheOpponentDestroysTheOther()
        {
            const string mecha = "Mecha-Granolax";
            _game.Start(Of(Eiffel, mecha, Karim), Of(Feuille, Seb));
            Board(1, mecha, Karim);
            Combine(mecha, Karim);
            _game.EndTurn();

            Destroy(Karim, Seb);

            CollectionAssert.AreEqual(Of(mecha), _game.Invocations(1));
        }

        [TestCase(Voisin)]
        [TestCase(Sandrine)]
        public void WithFataliteAndPetitePortionDeRiz_EitherHalfAttacksThePlayerAgain(string second)
        {
            const string fatalite = "Fatalité";
            StartTurnThree(Of(Eiffel, Voisin, Sandrine, Rice, fatalite), Of(JeuPourri));
            Board(1, Voisin, Sandrine);
            Board(2, JeuPourri);
            _game.Resolve<JDG.Application.Services.IPlayerService>().SetHealth(JDG.Domain.CardOwner.Player2, 4.5f); // Fatalité needs less than 5
            PutDown(Rice);
            PutDown(fatalite);
            Combine(Voisin, Sandrine);

            Attack(Voisin, "Player");
            Assert.AreEqual(2f, _game.Life(2), "2.5 together");
            Attack(second, "Player");

            Assert.AreEqual(0f, _game.Life(2));
        }

        // ---- the game ---------------------------------------------------------------------------------------------

        private static string[] Of(params string[] titles) => titles;

        private PlayerCards Cards(int player) =>
            ((PlayerCards[])typeof(CardRuleGame).GetField("_cards", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_game))[player - 1];

        // Nobody attacks on the first turn of the game: player one's second turn
        private void StartTurnThree(string[] p1, string[] p2)
        {
            _game.Start(p1, p2);
            _game.EndTurn();
            _game.EndTurn();
        }

        // The board as an earlier turn left it: the cards are laid with nothing asked
        private void Board(int player, params string[] titles)
        {
            var cards = Cards(player);
            foreach (var title in titles)
            {
                var card = cards.HandCards.Concat(cards.Deck).First(each => each.Title == title);
                if (!cards.HandCards.Remove(card)) cards.Deck.Remove(card);
                cards.InvocationCards.Add((InGameInvocationCard)card);
            }
        }

        private void PutDown(string title) => Assert.IsTrue(_game.PutDown(title), "put down " + title);

        private void Combine(string one, string two)
        {
            _game.Choose(one, two);
            PutDown(Eiffel);
        }

        private void Destroy(string title, string discarded)
        {
            _game.Choose(discarded);
            _game.Choose(title);
            PutDown(Feuille);
        }

        private void Attack(string attacker, string target)
        {
            if (_game.Phase == "Choose") _game.NextPhase();
            Assert.IsTrue(_game.Attack(attacker, target), attacker + " attacks " + target);
        }

        private void AssertStars(string title, float attack, float defense) =>
            Assert.AreEqual((attack, defense), (_game.AttackOf(1, title), _game.DefenseOf(1, title)), title);
    }
}
