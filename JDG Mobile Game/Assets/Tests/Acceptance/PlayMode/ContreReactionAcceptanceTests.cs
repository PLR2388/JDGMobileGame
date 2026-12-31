using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// The Contre cards in Game.unity, two players: the pass-the-phone screen, the picker, the turn and the board, as
    /// docs/features/contre-hot-seat.md says. Each set-up removes every Contre card from hands and piles, then puts in the
    /// hands the ones of the case, so that no test depends on the draw. Game types are reached by name and reflection.
    /// </summary>
    [TestFixture]
    public class ContreReactionAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const string PosePhase = "Phase de pose";
        private const string Vanilla = "Jeu pourri"; // no ability: its attack and defense are set by each case
        private const string Patate = "Patate";
        private const string BonFlic = "Bon flic";
        private const string JeanMarc = "Jean-Marc Soul";
        private const string Segpa = "Classe de Segpa";
        private const string Canard = "Canard-signal";
        private const string Cependant = "Cependant !";
        private const string Sauvegarde = "Sauvegarde effacée";
        private const string Repop = "Repop";
        private const string TripleDwa = "Le triple dwa";
        private const string Slime = "Slime";
        private const string Traduction = "Mauvaise traduction";
        private const string Revers = "Revers du droit";
        private const string Claquement = "Claquement de doigts";
        private const string Crotte = "Crotte de nez";
        private const string Cancer = "Le cancer";
        private const string Hitbox = "Hitbox buguée";
        private const string Kenavo = "Kenavo !";
        private const string Bolossage = "Bolossage gratuit";
        private const string Torture = "Torture Ninja";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private object _container, _factory, _pool, _bus, _state, _combat, _loop, _menu, _input, _localization;
        private Type _factoryType, _poolType;
        private object _one, _two, _lifeOne, _lifeTwo, _ownerOne, _ownerTwo;
        private Component _prompt, _picker;
        private Object[] _assets;

        [SetUp]
        public void SetUp() => LogAssert.ignoreFailingMessages = true; // only the state of the game is judged

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Attack declared
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_01_AttackDeclared_ClasseDeSegpa_NoDamage_AttackPhaseEnds_TurnPassesOnce()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var segpa = Hold(Segpa, true);
            var attacker = Board(Vanilla, false, 3f);
            var turn = TurnNumber();
            var (deckOne, deckTwo) = (List(_one, "Deck").Count, List(_two, "Deck").Count);

            yield return DeclareAttack(attacker, null);
            CheckReactScreen(1);
            Assert.AreEqual(30f, Life(_lifeOne), "damage before the answer");

            yield return SeeCards();
            CollectionAssert.AreEqual(new[] { Segpa }, PickerTitles(), "cards of the picker");
            yield return Tap(Segpa);
            CheckReturnScreen(1);
            yield return Continue();
            yield return new WaitForSeconds(3f);

            Assert.AreEqual(30f, Life(_lifeOne), "damage of a cancelled attack");
            Assert.IsTrue(IsTurnOfPlayerOne(), "the turn did not pass");
            Assert.AreEqual(turn + 2, TurnNumber(), "turn number");
            Assert.AreEqual(PosePhase, RoundText());
            Assert.AreEqual(deckOne - 1, List(_one, "Deck").Count, "player one draws once");
            Assert.AreEqual(deckTwo, List(_two, "Deck").Count, "player two does not draw");
            Assert.IsTrue(List(_one, "YellowCards").Contains(segpa), "Classe de Segpa in the yellow bin");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_02_AttackDeclared_Passer_ReturnScreen_ThenDamageAsWithoutContre()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var segpa = Hold(Segpa, true);
            var attacker = Board(Vanilla, false, 3f);

            yield return DeclareAttack(attacker, null);
            CheckReactScreen(1);
            Assert.AreEqual(30f, Life(_lifeOne), "damage before the answer");
            Assert.IsFalse(CanPressNext(), "next phase button under the overlay");
            Publish("BackButtonPressedEvent");
            yield return Frames(3);
            Assert.IsFalse(AnyWindow(), "Back opens nothing under the overlay");
            Assert.IsTrue(OverlayVisible());

            yield return Press("Secondary", "Passer");
            CheckReturnScreen(2);
            yield return Continue();

            Assert.AreEqual(27f, Life(_lifeOne), "damage after Passer");
            Assert.IsTrue(List(_one, "HandCards").Contains(segpa), "the card stays in the hand");
            Assert.IsFalse(IsTurnOfPlayerOne(), "the turn stays");
            Assert.IsTrue(CanPressNext(), "next phase button back");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_03_DirectAttack_CanardSignal_Retour_ThenTheChosenInvocationTakesTheAttack()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var blocker = ToHand("Henry Potdebeurre", true); // 4/5: a special summon leaves an invocation its base stars only
            Hold(Canard, true);
            var attacker = Board(Vanilla, false, 3f);

            yield return DeclareAttack(attacker, null);
            CheckReactScreen(1);
            yield return SeeCards();
            yield return Tap(Canard);
            Assert.IsTrue(PickerSlots().Any(slot => ReferenceEquals(slot.Card, blocker)), "second step lists the invocation of the hand");
            Assert.IsFalse(PickerTitles().Contains(Canard), "second step does not list the Contre card");

            yield return Retour();
            CollectionAssert.AreEqual(new[] { Canard }, PickerTitles(), "Retour goes back to the Contre cards");

            yield return Tap(Canard);
            yield return TapCard(blocker);
            CheckReturnScreen(2);
            yield return Continue();

            Assert.IsTrue(List(_one, "InvocationCards").Contains(blocker), "the invocation is on the board");
            Assert.AreEqual(30f, Life(_lifeOne), "the invocation takes the attack instead of the player");
            // 3 of attack against 5 of defense: the attacker dies and its player loses the difference
            Assert.IsTrue(List(_two, "YellowCards").Contains(attacker), "the attack reaches the invocation");
            Assert.AreEqual(28f, Life(_lifeTwo));
            Assert.IsTrue(List(_one, "YellowCards").Cast<object>().Any(card => TitleOf(card) == Canard), "Canard-signal spent");
            Assert.IsFalse(IsTurnOfPlayerOne());
        }

        // ------------------------------------------------------------------------------------------------------------
        // Life lost
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_04_DirectHit_Cependant_OpensAfterTheDamage_AndAddsTwiceTheLifeLost()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            SetLife(_lifeOne, 20f);
            Hold(Cependant, true);
            var attacker = Board(Vanilla, false, 3f);

            yield return DeclareAttack(attacker, null);
            CheckReactScreen(1);
            Assert.AreEqual(17f, Life(_lifeOne), "the window opens after the damage");
            yield return SeeCards();
            yield return Tap(Cependant);
            yield return Continue();

            Assert.AreEqual(23f, Life(_lifeOne), "twice the life lost is added");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_05a_Bolossage_SomeLifeLeft_OffersCependant_CardOnTheBoard()
        {
            yield return EnterGame();
            yield return GoToTurn(false);
            SetLife(_lifeOne, 20f);
            Hold(Cependant, true);
            Board(Vanilla, false, 1f);
            var effect = ToHand(Bolossage, false, "Effect");

            yield return PutDown(effect);
            CheckReactScreen(1);
            Assert.IsTrue(List(_two, "EffectCards").Contains(effect), "the effect card is on its board");
            Assert.AreEqual(17.5f, Life(_lifeOne));
            yield return SeeCards();
            CollectionAssert.AreEqual(new[] { Cependant }, PickerTitles());
            yield return Tap(Cependant);
            yield return Continue();

            Assert.AreEqual(22.5f, Life(_lifeOne), "twice the life lost is added");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_05b_TortureNinja_SomeLifeLeft_OffersSauvegardeEffacee()
        {
            yield return EnterGame();
            yield return GoToTurn(false);
            SetLife(_lifeOne, 20f);
            var save = Hold(Sauvegarde, true);
            var lost = List(_one, "HandCards").Count;
            var effect = ToHand(Torture, false, "Effect");

            yield return PutDown(effect);
            CheckReactScreen(1);
            Assert.IsTrue(List(_two, "EffectCards").Contains(effect), "the effect card is on its board");
            Assert.AreEqual(20f - lost, Life(_lifeOne));
            yield return SeeCards();
            CollectionAssert.AreEqual(new[] { Sauvegarde }, PickerTitles());
            yield return TapCard(save);
            yield return Continue();

            Assert.AreEqual(20f, Life(_lifeOne), "the life lost is given back");
            Assert.IsTrue(List(_two, "YellowCards").Contains(effect), "the card played this turn goes to the yellow bin");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_05c_Bolossage_LastLife_OnlyCependant_DuelEndsWithTheCardOnItsBoard()
        {
            yield return EnterGame();
            yield return GoToTurn(false);
            SetLife(_lifeOne, 2f);
            var card = Hold(Cependant, true);
            Board(Vanilla, false, 1f);
            var effect = ToHand(Bolossage, false, "Effect");

            yield return PutDown(effect);
            yield return new WaitForSeconds(1f);

            Assert.IsFalse(OverlayVisible(), "no reaction is offered");
            Assert.IsTrue(List(_one, "HandCards").Contains(card));
            Assert.IsTrue(List(_two, "EffectCards").Contains(effect), "the effect card is on its board");
            Assert.AreEqual("GameOver", Phase(), "the duel ends");
            Assert.AreEqual(1, Messages(Winner(false)).Count, "the winner is told");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_05d_Bolossage_LastLife_SauvegardeEffacee_TheDuelGoesOn()
        {
            yield return EnterGame();
            yield return GoToTurn(false);
            SetLife(_lifeOne, 2f);
            Hold(Cependant, true);
            var save = Hold(Sauvegarde, true);
            Board(Vanilla, false, 1f);
            var effect = ToHand(Bolossage, false, "Effect");

            yield return PutDown(effect);
            yield return new WaitForSeconds(1f);
            CheckReactScreen(1);
            Assert.AreEqual(0f, Life(_lifeOne));
            Assert.AreEqual("Choose", Phase(), "the end of the duel waits for the answer");
            yield return SeeCards();
            CollectionAssert.AreEqual(new[] { Sauvegarde }, PickerTitles(), "Cependant ! cannot save the duel");
            yield return TapCard(save);
            yield return Continue();
            yield return new WaitForSeconds(1f);

            Assert.AreEqual(2f, Life(_lifeOne), "the 2 stars really lost are given back");
            Assert.AreEqual("Choose", Phase(), "the duel goes on");
            Assert.AreEqual(0, Messages(Winner(false)).Count);
            Assert.IsTrue(CanPressNext(), "the turn goes on");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_05e_DirectHit_LastLife_Passer_TheDuelEnds_NothingCoversTheResult()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            SetLife(_lifeOne, 3f);
            var card = Hold(Sauvegarde, true);
            var attacker = Board(Vanilla, false, 3f);

            yield return DeclareAttack(attacker, null);
            CheckReactScreen(1);
            Assert.AreEqual("Attack", Phase(), "the end of the duel waits for the answer");
            yield return Press("Secondary", "Passer");
            yield return new WaitForSeconds(1f);

            Assert.AreEqual("GameOver", Phase(), "the duel ends");
            Assert.IsFalse(OverlayVisible(), "nothing covers the result");
            Assert.AreEqual(1, Messages(Winner(false)).Count, "the winner is told");
            Assert.IsTrue(List(_one, "HandCards").Contains(card));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_05f_AFightTakesTheLastLife_OnlyRepopInTheHand_TheDuelEndsOnce()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            SetLife(_lifeOne, 3f);
            var defender = Board(Vanilla, true, 1f);
            var attacker = Board(Vanilla, false, 5f);
            Hold(Repop, true);

            yield return DeclareAttack(attacker, defender);
            yield return new WaitForSeconds(1f);

            Assert.AreEqual("GameOver", Phase(), "Repop does not hold the end of the duel");
            Assert.IsFalse(OverlayVisible(), "nothing covers the result");
            Assert.AreEqual(1, Messages(Winner(false)).Count, "the winner is told once");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Card died, no valid target
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_06_InvocationDiesInAFight_Repop_ComesBack()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var defender = Board(Vanilla, true, 1f);
            var attacker = Board(Vanilla, false, 5f);
            Hold(Repop, true);

            yield return DeclareAttack(attacker, defender);
            CheckReactScreen(1);
            Assert.IsTrue(List(_one, "YellowCards").Contains(defender), "the invocation died");
            yield return SeeCards();
            yield return Tap(Repop);
            yield return Continue();

            Assert.IsTrue(List(_one, "InvocationCards").Contains(defender), "the invocation comes back");
            Assert.IsFalse(List(_one, "YellowCards").Contains(defender));
        }

        /// <summary>
        /// The case of the document: Jean-Marc Soul goes back to the hand by itself. His death ability runs before the
        /// window is offered, so Repop has nothing to act on and is not offered: no warning can be reached that way.
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator test_07_JeanMarcSoulDies_RepopNotOffered_GameGoesOn()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var defender = Board(JeanMarc, true);
            var attacker = Board(Vanilla, false, 5f);
            var repop = Hold(Repop, true);

            yield return DeclareAttack(attacker, defender);
            yield return Frames(5);

            Assert.IsTrue(List(_one, "HandCards").Contains(defender), "Jean-Marc Soul is back in the hand");
            Assert.IsFalse(OverlayVisible(), "Repop is not offered: it has nothing to act on");
            Assert.IsTrue(List(_one, "HandCards").Contains(repop), "Repop stays in the hand");
            Assert.IsTrue(CanPressNext(), "the game goes on");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Turn flow
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_08_TurnEndsWhileTheWindowIsOpen_WindowCloses_CardKept_AttackDropped_OneTurn()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var segpa = Hold(Segpa, true);
            var attacker = Board(Vanilla, false, 3f);
            var turn = TurnNumber();
            var (deckOne, deckTwo) = (List(_one, "Deck").Count, List(_two, "Deck").Count);

            yield return DeclareAttack(attacker, null);
            CheckReactScreen(1);
            yield return SeeCards();
            // The button is off under the window: what it does is called directly, as a timer would
            Invoke(_loop, "GoToNextPhase");
            yield return Frames(5);

            Assert.IsFalse(WindowOpen(), "the window closes");
            Assert.IsFalse(PickerVisible(), "the picker closes");
            CheckReturnScreen(1);
            yield return Continue();
            yield return new WaitForSeconds(3f);

            Assert.AreEqual(30f, Life(_lifeOne), "the declared attack is dropped");
            Assert.IsTrue(List(_one, "HandCards").Contains(segpa), "the held Contre stays in the hand");
            Assert.IsTrue(IsTurnOfPlayerOne());
            Assert.AreEqual(turn + 2, TurnNumber(), "the turn passes once");
            Assert.AreEqual(deckOne - 1, List(_one, "Deck").Count);
            Assert.AreEqual(deckTwo, List(_two, "Deck").Count);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_09_EndOfTurn_LeTripleDwa_InvocationComesBack_ThenTheTurnPassesOnce()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var defender = Board(Vanilla, true, 1f);
            var attacker = Board(Vanilla, false, 5f);
            var secondDefender = Board(BonFlic, true, 1f);
            var secondAttacker = Board(Vanilla, false, 5f);
            var dwa = Hold(TripleDwa, true);
            var turn = TurnNumber();

            yield return DeclareAttack(attacker, defender);
            yield return DeclareAttack(secondAttacker, secondDefender);
            Assert.IsTrue(List(_one, "YellowCards").Contains(defender) && List(_one, "YellowCards").Contains(secondDefender),
                "setup: the two invocations died");
            Assert.IsFalse(OverlayVisible(), "no window before the end of the turn");

            yield return PressNext();
            CheckReactScreen(1);
            Assert.IsFalse(IsTurnOfPlayerOne(), "the turn waits for the answer");
            var deckOne = List(_one, "Deck").Count;
            yield return SeeCards();
            yield return TapCard(dwa);
            CheckReturnScreen(1);
            yield return Continue();
            yield return new WaitForSeconds(3f);

            Assert.IsTrue(List(_one, "InvocationCards").Contains(defender), "the first invocation comes back");
            Assert.IsTrue(List(_one, "InvocationCards").Contains(secondDefender), "the second one too");
            Assert.IsTrue(IsTurnOfPlayerOne());
            Assert.AreEqual(turn + 2, TurnNumber(), "the turn passes once");
            Assert.AreEqual(deckOne - 1, List(_one, "Deck").Count);
        }

        // ------------------------------------------------------------------------------------------------------------
        // A card about to be played
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(300000)]
        public IEnumerator test_10a_Slime_CardStaysInHand_AndCannotBePlayedBeforeTheNextTurn()
        {
            yield return EnterGame();
            Hold(Slime, false);
            var played = ToHand(Vanilla, true);

            yield return PutDown(played);
            CheckReactScreen(2);
            yield return SeeCards();
            yield return Tap(Slime);
            yield return Continue();

            Assert.IsTrue(List(_one, "HandCards").Contains(played), "the card stays in the hand");
            Assert.IsFalse(List(_one, "InvocationCards").Contains(played), "the card did not act");

            yield return PutDown(played);
            var warning = Text("WARNING_CONTRE_PLAY_FORBIDDEN_MESSAGE");
            Assert.AreEqual(1, Messages(warning).Count, "\"Poser la carte\" shows the warning");
            Assert.IsFalse(OverlayVisible());
            Assert.IsFalse(List(_one, "InvocationCards").Contains(played));
            yield return PressOk(warning);

            yield return GoToTurn(false);
            yield return GoToTurn(true);
            RemoveContres();
            yield return PutDown(played);
            Assert.IsTrue(List(_one, "InvocationCards").Contains(played), "it can be played at the next turn");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_10b_MauvaiseTraduction_EffectCardInTheYellowBin_AndDidNotAct()
        {
            yield return EnterGame();
            Hold(Traduction, false);
            Board(Vanilla, true, 1f);
            var effect = ToHand(Bolossage, true, "Effect");

            yield return PutDown(effect);
            CheckReactScreen(2);
            yield return SeeCards();
            yield return Tap(Traduction);
            yield return Continue();

            Assert.IsTrue(List(_one, "YellowCards").Contains(effect), "the card is in the yellow bin");
            Assert.IsFalse(List(_one, "EffectCards").Contains(effect));
            Assert.IsFalse(List(_one, "HandCards").Contains(effect));
            Assert.AreEqual(30f, Life(_lifeTwo), "the card did not act");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Chain
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_11a_Revers_AnsweredByClaquement_TheAttackGoesOn()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var revers = Hold(Revers, true);
            var claquement = Hold(Claquement, false);
            var attacker = Board(Vanilla, false, 3f);

            yield return ReversThenClaquement(attacker, null);

            Assert.AreEqual(27f, Life(_lifeOne), "the attack goes on");
            Assert.AreEqual(30f, Life(_lifeTwo), "Revers du droit does not act");
            Assert.IsTrue(List(_one, "YellowCards").Contains(revers));
            Assert.IsTrue(List(_two, "YellowCards").Contains(claquement));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_11b_Patate_ReversAnsweredByClaquement_TheProtectorCanBeChosen()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var patate = Board(Patate, true);
            var protector = Board(Vanilla, true); // 3.5 of defense, more than Patate
            var other = Board(BonFlic, true);
            Hold(Revers, true);
            Hold(Claquement, false);
            var attacker = Board(Vanilla, false, 5f);
            foreach (var card in new[] { patate, protector, other }) ShowInPool(card);

            yield return ReversThenClaquement(attacker, patate);
            yield return Frames(5);

            var window = FindWindow();
            Assert.IsNotNull(window, "the choice of the protector is shown");
            var slot = Slots(window).FirstOrDefault(each => ReferenceEquals(each.Card, protector)).Slot;
            Assert.IsNotNull(slot, "the protector is listed");
            // A box left by the chain may cover the choice: it is answered first, as the player would have to
            var note = "";
            var noEffect = Text("WARNING_CONTRE_NO_EFFECT_MESSAGE");
            if (Messages(noEffect).Count > 0 && !IsOnTop(slot))
            {
                note = " (after the OK of the \"no effect\" box that covered it)";
                yield return PressOk(noEffect);
            }

            Assert.IsTrue(IsOnTop(slot), "the choice can be touched" + note);
            yield return Choose(window, protector);

            Assert.IsTrue(List(_one, "YellowCards").Contains(protector), "the protector takes the attack" + note);
            Assert.IsTrue(List(_one, "InvocationCards").Contains(patate));
            Assert.IsTrue(CanPressNext(), "the turn goes on");
        }

        /// <summary>The document gives the "no effect" warning for a Contre card without a valid target only.</summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator test_11c_Claquement_CancelsRevers_NoNoEffectWarning()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            Hold(Revers, true);
            Hold(Claquement, false);
            var attacker = Board(Vanilla, false, 3f);

            yield return ReversThenClaquement(attacker, null);

            Assert.AreEqual(0, Messages(Text("WARNING_CONTRE_NO_EFFECT_MESSAGE")).Count,
                "\"no effect\" warning after a successful Claquement de doigts");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Under the overlay
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_12_UnderTheOverlay_NoHandCard_NoNextPhase_NoTouch_NoBack_AllBackAfterContinuer()
        {
            yield return EnterGame();
            Hold(Slime, false);
            var onBoard = Board(Vanilla, true, 1f);
            var played = ToHand(Vanilla, true);
            Assert.IsTrue(CanPressNext(), "setup: next phase button");
            Invoke(_menu, "ClickHandCard");
            yield return Frames(10);
            var hand = (GameObject)Field(_menu, "handScreen");
            var places = hand.GetComponentsInChildren(FindType("CardDisplay")).Cast<Component>()
                .Select(each => Center((RectTransform)each.transform)).Where(Screen.safeArea.Contains).ToList();
            Assert.IsNotEmpty(places, "setup: hand cards on screen");

            yield return PutDown(played);
            CheckReactScreen(2);
            yield return Frames(2);

            var overlay = ((GameObject)Field(_prompt, "_overlay")).transform;
            for (var x = 0.05f; x < 1f; x += 0.15f)
            for (var y = 0.05f; y < 1f; y += 0.15f)
                places.Add(new Vector2(x * Screen.width, y * Screen.height));
            foreach (var place in places) Assert.IsTrue(TopAt(place)?.transform.IsChildOf(overlay) == true, $"not covered at {place}");
            Assert.AreEqual(1f, overlay.GetComponent<Image>().color.a, "the overlay is opaque");
            Assert.IsFalse(PickerVisible());
            Assert.IsFalse(CanPressNext(), "next phase button");
            Assert.IsTrue((bool)Field(_input, "isTouchDetectionDisabled"), "board touch");
            Publish("BackButtonPressedEvent");
            yield return Frames(3);
            Assert.IsFalse(AnyWindow(), "Back opens nothing");
            Assert.IsTrue(hand.activeSelf, "Back closes nothing");

            yield return Press("Secondary", "Passer");
            yield return Continue();

            if (hand.activeSelf) Invoke(_menu, "ClickHandCard"); // the open hand hides the button by itself
            yield return Frames(2);
            Assert.IsTrue(CanPressNext(), "next phase button back");
            Assert.IsFalse((bool)Field(_input, "isTouchDetectionDisabled"), "board touch back");
            yield return TouchBoardCard(onBoard);
            Assert.IsTrue(InvocationMenu().activeSelf, "the touch opens the menu of the card again");
        }

        // ------------------------------------------------------------------------------------------------------------
        // A new duel
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(300000)]
        public IEnumerator test_13_CrotteDeNezEndsTheDuel_ANewDuelGetsNothingOfTheFirst()
        {
            yield return EnterGame();
            SetLife(_lifeOne, 3f);
            Hold(Crotte, false);
            var played = ToHand(Vanilla, true);

            yield return PutDown(played);
            CheckReactScreen(2);
            yield return SeeCards();
            yield return Tap(Crotte);
            yield return Frames(5);

            Assert.AreEqual("GameOver", Phase(), "the duel ends");
            if (OverlayVisible()) yield return Continue();
            yield return PressOk(Winner(false));

            yield return EnterFromMenu();
            yield return new WaitForSeconds(2f);

            Assert.IsFalse(OverlayVisible(), "no overlay");
            Assert.IsFalse(WindowOpen(), "no reaction window");
            Assert.IsFalse(AnyWindow(), "no message");
            Assert.AreEqual(30f, Life(_lifeOne));
            Assert.AreEqual(30f, Life(_lifeTwo));
            Assert.AreEqual(0, List(_one, "InvocationCards").Count + List(_two, "InvocationCards").Count, "boards empty");
            RemoveContres();
            yield return GoToTurn(false);
            yield return GoToTurn(true);
            Assert.AreEqual(30f, Life(_lifeOne));
            Assert.AreEqual(30f, Life(_lifeTwo));
            Assert.AreEqual(0, List(_one, "InvocationCards").Count + List(_two, "InvocationCards").Count);
        }

        /// <summary>"The phase, the turn or the game ended meanwhile: the card stays in the hand".</summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator test_13b_CrotteDeNezTakesTheLastLife_TheCardBeingPlayedStaysInTheHand()
        {
            yield return EnterGame();
            SetLife(_lifeOne, 3f);
            Hold(Crotte, false);
            var played = ToHand(Vanilla, true);

            yield return PutDown(played);
            yield return SeeCards();
            yield return Tap(Crotte);
            yield return Frames(5);

            Assert.AreEqual("GameOver", Phase(), "the duel ends");
            Assert.IsFalse(List(_one, "InvocationCards").Contains(played), "the card is not put down");
            Assert.IsTrue(List(_one, "HandCards").Contains(played), "the card stays in the hand");
        }

        // ------------------------------------------------------------------------------------------------------------
        // What a Contre card does to the player whose turn it is
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_14_OwnTurn_LeCancerOnTheInvocationOfCanardSignal_AfterTheReturnScreen_TheAttackGoesOn()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var blocker = ToHand(Vanilla, true);
            Hold(Canard, true);
            var cancer = Hold(Cancer, false);
            var attacker = Board(Vanilla, false, 3f);

            yield return DeclareAttack(attacker, null);
            CheckReactScreen(1);
            yield return SeeCards();
            yield return Tap(Canard);
            yield return TapCard(blocker);
            CheckReturnScreen(2);
            Assert.AreEqual(30f, Life(_lifeOne), "the attack still waits");

            yield return Continue();
            CheckReactScreen(2);
            StringAssert.DoesNotContain("Passe-lui", MessageOnScreen(), "player two has the phone");
            StringAssert.Contains(Vanilla, MessageOnScreen(), "the invocation that arrived is named");
            Assert.IsFalse(CanPressNext(), "next phase button");
            yield return SeeCards();
            CollectionAssert.AreEqual(new[] { Cancer }, PickerTitles());
            yield return Tap(Cancer);
            CheckReturnScreen(2);
            StringAssert.DoesNotContain("Rends", MessageOnScreen(), "player two has the phone");
            yield return Continue();

            Assert.IsTrue(List(_one, "YellowCards").Contains(blocker), "the invocation of Canard-signal is in the yellow bin");
            Assert.IsTrue(List(_two, "YellowCards").Contains(cancer));
            Assert.AreEqual(27f, Life(_lifeOne), "nothing stands in the way any more");
            Assert.IsFalse(IsTurnOfPlayerOne());
            Assert.IsTrue(CanPressNext(), "the turn goes on");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_15a_OwnTurn_HitboxTakesTheLastLife_SauvegardeEffacee_TheDuelGoesOn()
        {
            yield return EnterGame();
            yield return LastLifeTakenByHitbox();

            yield return Continue();
            CheckReactScreen(2);
            yield return SeeCards();
            yield return Tap(Sauvegarde);
            CheckReturnScreen(2);
            yield return Continue();
            yield return Frames(5);

            Assert.AreEqual("Attack", Phase(), "the duel goes on");
            Assert.AreEqual(2f, Life(_lifeTwo));
            Assert.AreEqual(30f, Life(_lifeOne), "the attack was cancelled");
            Assert.IsTrue(CanPressNext());
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_15b_OwnTurn_HitboxTakesTheLastLife_Passer_TheDuelEnds()
        {
            yield return EnterGame();
            yield return LastLifeTakenByHitbox();

            yield return Continue();
            CheckReactScreen(2);
            yield return Press("Secondary", "Passer");
            yield return new WaitForSeconds(1f);

            Assert.AreEqual("GameOver", Phase());
            Assert.IsFalse(OverlayVisible(), "nothing covers the result");
            Assert.AreEqual(1, Messages(Winner(true)).Count);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_16_KenavoOnPatate_ThePhoneGoesToHerPlayer_WhoChoosesTheProtector()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var striker = Board(Vanilla, true, 5f);
            Hold(Kenavo, true);
            var attacker = Board(Vanilla, false, 1f);
            var patate = Board(Patate, false);
            var protector = Board(BonFlic, false, 3f);
            var strongest = Board(JeanMarc, false, 4f);

            yield return DeclareAttack(attacker, striker);
            CheckReactScreen(1);
            yield return SeeCards();
            yield return Tap(Kenavo);
            yield return TapCard(patate);
            CheckReactScreen(2);
            StringAssert.Contains("Passe-lui le téléphone", MessageOnScreen());
            Assert.IsFalse(((GameObject)Field(_prompt, "_overlay")).transform.Find("Secondary").gameObject.activeSelf, "\"Passer\"");

            yield return SeeCards();
            CollectionAssert.AreEquivalent(new[] { BonFlic, JeanMarc }, PickerTitles());
            yield return TapCard(protector);
            CheckReturnScreen(2);
            yield return Continue();

            Assert.IsTrue(List(_two, "YellowCards").Contains(protector), "the chosen protector takes the attack");
            Assert.IsTrue(List(_two, "InvocationCards").Contains(patate));
            Assert.IsTrue(List(_two, "InvocationCards").Contains(strongest));
            Assert.IsTrue(List(_two, "YellowCards").Contains(attacker), "the attack goes on: 1 against 5");
            Assert.IsTrue(CanPressNext(), "the turn goes on");
        }

        // ------------------------------------------------------------------------------------------------------------
        // A card that can no longer act, an attack that is spent
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_17_Feuille_WhoseDiscardWasTheClaquement_StaysInTheHand_ToldAfterContinuer_TheTurnGoesOn()
        {
            yield return EnterGame();
            var invocation = Board(Vanilla, true);
            Hold(Traduction, false);
            var hand = List(_one, "HandCards");
            while (hand.Count > 0) hand.RemoveAt(hand.Count - 1);
            Hold(Claquement, true);
            var feuille = ToHand("Feuille", true, "Effect");

            yield return PutDown(feuille);
            CheckReactScreen(2);
            yield return SeeCards();
            yield return Tap(Traduction);
            CheckReactScreen(1);
            yield return SeeCards();
            yield return Tap(Claquement);
            CheckReturnScreen(1);
            Assert.IsFalse(AnyWindow(), "a window under the return screen");
            const string stays = "Feuille ne peut plus être jouée : ses conditions ne sont plus remplies. Elle reste dans ta main.";
            yield return PastTheDoubleTap();
            ((GameObject)Field(_prompt, "_overlay")).GetComponentsInChildren<Button>().First(each => each.name == "Primary").onClick.Invoke();
            OkOf(stays).onClick.Invoke(); // the second tap of a double tap on "Continuer"
            yield return Frames(5);
            Assert.AreEqual(1, Messages(stays).Count, "a double tap on \"Continuer\" closes the message before it is read");
            yield return PastTheDoubleTap();
            yield return PressOk(stays);
            yield return Frames(5);

            Assert.IsFalse(AnyWindow(), "a window asks to discard a card of an empty hand");
            CollectionAssert.AreEqual(new[] { feuille }, hand);
            Assert.AreEqual(0, List(_one, "EffectCards").Count);
            Assert.IsTrue(List(_one, "InvocationCards").Contains(invocation));
            Assert.IsTrue(CanPressNext(), "the turn goes on");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_18_Fatalite_TheDirectAttackCancelledByHitbox_IsTheOnlyOne()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            SetLife(_lifeOne, 4f);
            Board(Patate, true); // no direct attack without Fatalité
            Hold(Hitbox, true);
            List(_two, "EffectCards").Add(NewCard("Fatalité", false, "Effect"));
            var first = Board(Vanilla, false, 1f);
            var second = Board(BonFlic, false, 1f);

            yield return DeclareAttack(first, null);
            CheckReactScreen(1);
            yield return SeeCards();
            yield return Tap(Hitbox);
            yield return Continue();
            Assert.AreEqual(4f, Life(_lifeOne), "the attack was cancelled");

            _combat.GetType().GetProperty("Attacker").SetValue(_combat, second);
            var targets = ((IEnumerable)Invoke(_combat, "BuildValidTargets")).Cast<object>().Select(TitleOf).ToArray();
            CollectionAssert.AreEqual(new[] { Patate }, targets, "Fatalité lets one invocation attack the player");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_19_ManiabilitePourrie_MechaGranolaxHasHerAttackPhase_AndNobodyElse()
        {
            yield return EnterGame();
            yield return GoToTurn(false);
            Board(Vanilla, true);
            var mecha = Board("Mecha-Granolax", false);
            var other = Board(BonFlic, false);
            Invoke(Resolve("JDG.Application.Services.IPlayerService"), "EnableBlockAttack", _ownerTwo); // Maniabilité pourrie

            yield return PressNext();

            Assert.AreEqual("Attack", Phase());
            Assert.IsFalse(IsTurnOfPlayerOne());
            foreach (var (card, can) in new[] { (mecha, true), (other, false) })
            {
                _combat.GetType().GetProperty("Attacker").SetValue(_combat, card);
                Assert.AreEqual(can, Invoke(_combat, "CanAttackerAttack"), TitleOf(card));
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_20_EmptyPile_TheDuelEndsOnce_AfterTheWindowOfTheEndOfTheTurn()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var defender = Board(Vanilla, true, 1f);
            var attacker = Board(Vanilla, false, 5f);
            Hold(TripleDwa, true);
            yield return DeclareAttack(attacker, defender);
            List(_two, "Deck").Clear();

            yield return PressNext();
            CheckReactScreen(1);
            Assert.AreEqual("End", Phase(), "the end of the duel waits for the answer");
            Assert.AreEqual(0, Messages(Winner(false)).Count);
            yield return Press("Secondary", "Passer");
            yield return new WaitForSeconds(1f);

            Assert.AreEqual("GameOver", Phase());
            Assert.IsFalse(IsTurnOfPlayerOne(), "the turn passed behind the end of the duel");
            Assert.IsFalse(OverlayVisible(), "nothing covers the result");
            Assert.AreEqual(1, Messages(Winner(false)).Count, "the winner is told once");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_21_EmptyPile_StarlightUnicornAsksAtTheStartOfTheTurn_WithoutTheResultOfTheDuel()
        {
            yield return EnterGame();
            yield return GoToTurn(true);
            Board(Vanilla, true);
            Board("Granolax", false);
            Board("Starlight Unicorn", false);
            List(_two, "Deck").Clear();

            yield return PressNext();
            yield return new WaitForSeconds(1f);

            Assert.AreEqual(1, Messages(Text("QUESTION_SKIP_OPPONENT_ATTACK_MESSAGE")).Count, "setup: Starlight Unicorn asks nothing");
            Assert.AreEqual(0, Messages(Winner(true)).Count + Messages(Winner(false)).Count + Messages(Text("GAME_OVER_DRAW_MESSAGE")).Count, "the result is told behind a question");
            Assert.AreEqual("Choose", Phase());
            Assert.IsFalse(IsTurnOfPlayerOne());
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_22_BloueTouche_RepopDiscardedWithAnInvocation_NobodyIsAsked_TheTurnGoesOn()
        {
            yield return EnterGame();
            foreach (var side in new[] { _one, _two })
            {
                var hand = List(side, "HandCards");
                while (hand.Count > 0) hand.RemoveAt(hand.Count - 1);
            }
            var discarded = new[] { ToHand("Professeur Rogue-Like", false), Hold("Repop", false), ToHand("Sceaux magiques", false, "Effect") };
            for (var kept = 0; kept < 5; kept++) ToHand(Vanilla, false);
            foreach (var card in List(_two, "HandCards").Cast<object>().ToList()) ShowInPool(card);

            yield return PutDown(ToHand("Bloue touche", true, "Effect"));
            yield return WaitUntil(() => FindWindow() != null);
            yield return Choose(FindWindow(), discarded);
            yield return Frames(5);

            Assert.IsFalse(OverlayVisible(), "Repop is offered from the yellow bin");
            CollectionAssert.AreEquivalent(discarded, List(_two, "YellowCards"));
            Assert.AreEqual(5, List(_two, "HandCards").Count);
            Assert.AreEqual(0, List(_two, "InvocationCards").Count);
            Assert.IsTrue(CanPressNext(), "the turn goes on");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_23_BlagueInterdite_NobodyIsAskedUntilTheTurnIsOver()
        {
            yield return EnterGame();
            yield return GoToTurn(false);
            var contres = new[] { Traduction, Segpa, TripleDwa }.Select(title => Hold(title, true)).ToList();
            var blague = ToHand("Blague interdite", false, "Effect");

            yield return PutDown(blague);
            Assert.IsFalse(OverlayVisible(), "Mauvaise traduction is offered");
            Assert.IsTrue(List(_two, "EffectCards").Contains(blague), "the card is on the board");

            yield return PressNext();
            var defender = Board(Vanilla, true, 1f);
            yield return DeclareAttack(Board(Vanilla, false, 5f), defender);
            Assert.IsFalse(OverlayVisible(), "Classe de Segpa is offered");
            Assert.IsTrue(List(_one, "YellowCards").Contains(defender), "the attack goes on at once");

            yield return PressNext();
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(OverlayVisible(), "Le triple dwa is offered");
            Assert.IsTrue(IsTurnOfPlayerOne(), "the turn passes");
            Assert.IsTrue(contres.All(List(_one, "HandCards").Contains), "the Contre cards stay in the hand");
            Assert.IsTrue(List(_two, "YellowCards").Contains(blague), "the card leaves with its turn");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_24a_EndOfOnesOwnTurn_LeTripleDwa_TheInvocationComesBack_ThenTheTurnPassesOnce()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var defender = Board(Vanilla, true, 5f);
            var attacker = Board(Vanilla, false, 1f);
            Hold(TripleDwa, false);
            var turn = TurnNumber();
            yield return DeclareAttack(attacker, defender);
            Assert.IsTrue(List(_two, "YellowCards").Contains(attacker), "setup: the attacker died");
            Assert.IsFalse(OverlayVisible(), "no window before the end of the turn");

            yield return PressNext();
            CheckReactScreen(2);
            StringAssert.DoesNotContain("Passe-lui", MessageOnScreen(), "player two has the phone");
            StringAssert.Contains("Ton tour se termine", MessageOnScreen());
            Assert.IsFalse(IsTurnOfPlayerOne(), "the turn waits for the answer");
            yield return SeeCards();
            CollectionAssert.AreEqual(new[] { TripleDwa }, PickerTitles());
            yield return Tap(TripleDwa);
            yield return new WaitForSeconds(1f);
            CheckReturnScreen(1);
            yield return Continue();

            Assert.IsTrue(List(_two, "InvocationCards").Contains(attacker), "the invocation comes back");
            Assert.IsTrue(IsTurnOfPlayerOne());
            Assert.AreEqual(turn + 2, TurnNumber(), "the turn passes once");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_24b_EndOfTheTurn_BothHoldLeTripleDwa_TheOtherPlayerIsAskedFirst()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var strong = Board(Vanilla, true, 5f);
            var weak = Board(BonFlic, true, 1f);
            var loser = Board(Vanilla, false, 1f);
            var winner = Board(BonFlic, false, 5f);
            Hold(TripleDwa, true);
            Hold(TripleDwa, false);
            yield return DeclareAttack(loser, strong);
            yield return DeclareAttack(winner, weak);

            yield return PressNext();
            CheckReactScreen(1);
            yield return Press("Secondary", "Passer");
            yield return new WaitForSeconds(1f);
            CheckReturnScreen(2);
            Assert.IsFalse(IsTurnOfPlayerOne(), "the turn waits for the second answer");
            yield return Continue();
            CheckReactScreen(2);
            yield return SeeCards();
            yield return Tap(TripleDwa);
            yield return new WaitForSeconds(1f);

            Assert.IsTrue(List(_two, "InvocationCards").Contains(loser), "the invocation of the player whose turn ended comes back");
            Assert.IsFalse(List(_one, "InvocationCards").Contains(weak), "player one passed");
            Assert.IsTrue(IsTurnOfPlayerOne());
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_25_SalutMetalleux_TakesACombinedAttacker_TheOneThatStaysHasNoAttackLeft()
        {
            yield return EnterGame();
            yield return PlayerTwoAttackPhase();
            var target = Board(BonFlic, true, 1f);
            Hold("Salut métalleux", true);
            var attacker = Board(Vanilla, false, 2f);
            var other = Board(BonFlic, false, 2f);
            Set(attacker, "CombinedWith", other);
            Set(other, "CombinedWith", attacker);

            yield return DeclareAttack(attacker, target);
            CheckReactScreen(1);
            yield return SeeCards();
            yield return Tap("Salut métalleux");
            yield return Continue();

            Assert.IsTrue(List(_one, "InvocationCards").Contains(attacker), "setup: taken");
            Assert.IsTrue(List(_two, "InvocationCards").Contains(other), "setup: the other half stays");
            Assert.IsFalse((bool)Invoke(other, "CanAttack"), "the attack of the two was one");
        }

        private IEnumerator LastLifeTakenByHitbox()
        {
            yield return PlayerTwoAttackPhase();
            SetLife(_lifeTwo, 2f);
            Hold(Hitbox, true);
            Hold(Sauvegarde, false);
            var attacker = Board(Vanilla, false, 3f);

            yield return DeclareAttack(attacker, null);
            CheckReactScreen(1);
            yield return SeeCards();
            yield return Tap(Hitbox);
            yield return Frames(5);
            Assert.AreEqual(0f, Life(_lifeTwo));
            Assert.AreEqual("Attack", Phase(), "the duel waits for the answer");
            CheckReturnScreen(2);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Gestures
        // ------------------------------------------------------------------------------------------------------------

        private IEnumerator ReversThenClaquement(object attacker, object target)
        {
            yield return DeclareAttack(attacker, target);
            CheckReactScreen(1);
            yield return SeeCards();
            yield return Tap(Revers);
            CheckReactScreen(2);
            yield return SeeCards();
            yield return Tap(Claquement);
            Assert.IsFalse(WindowOpen(), "the chain is over");
            yield return Continue();
        }

        /// <summary>"Attaquer" of the invocation menu, then the target of the window; a null target is player one.</summary>
        private IEnumerator DeclareAttack(object attacker, object target)
        {
            if (target == null) target = _one.GetType().GetField("Player").GetValue(_one); // the game lists it itself
            else ShowInPool(target);
            _combat.GetType().GetProperty("Attacker").SetValue(_combat, attacker);
            Invoke(_loop, "DisplayAvailableOpponent");
            yield return WaitUntil(() => FindWindow() != null);
            var window = FindWindow();
            Assert.IsNotNull(window, "setup: no target window");
            yield return Frames(2);
            yield return Choose(window, target);
        }

        private IEnumerator Choose(Component window, params object[] cards)
        {
            foreach (var card in cards)
            {
                var slot = Slots(window).FirstOrDefault(each => ReferenceEquals(each.Card, card) || TitleOf(each.Card) == TitleOf(card)).Slot;
                Assert.IsNotNull(slot, $"setup: {TitleOf(card)} not listed");
                ExecuteEvents.Execute<IPointerClickHandler>(slot, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                yield return Frames(2);
            }

            var buttons = OkButtonOf(window).transform.parent.GetComponentsInChildren<Button>();
            buttons.First(button => button.name is "OkButton" or "PositiveButton").onClick.Invoke();
            yield return Frames(3);
        }

        /// <summary>A card of the hand is touched, then "Poser la carte" is pressed.</summary>
        private IEnumerator PutDown(object card)
        {
            var type = FindType("JDG.Domain.Events.InGameCardClickedEvent");
            var clicked = Activator.CreateInstance(type);
            type.GetField("Card").SetValue(clicked, card);
            Publish(clicked);
            yield return Frames(2);
            Invoke(_menu, "ClickPutCard");
            yield return Frames(5);
        }

        private IEnumerator PressNext()
        {
            yield return new WaitForSeconds(0.6f); // a second press at once counts as a double tap
            Assert.IsTrue(PressNextRound(), "setup: no next phase button");
            yield return new WaitForSeconds(1f);
        }

        private IEnumerator GoToTurn(bool playerOne)
        {
            for (var press = 0; press < 8 && !(IsTurnOfPlayerOne() == playerOne && RoundText() == PosePhase); press++)
                yield return PressNext();
            Assert.IsTrue(IsTurnOfPlayerOne() == playerOne && RoundText() == PosePhase, "setup: turn not reached");
            RemoveContres();
        }

        private IEnumerator PlayerTwoAttackPhase()
        {
            yield return GoToTurn(false);
            yield return PressNext();
            Assert.AreEqual("Attack", Phase(), "setup: attack phase");
        }

        private IEnumerator SeeCards()
        {
            yield return Press("Primary", "Voir mes cartes");
            Assert.IsTrue(PickerVisible(), "the picker is shown");
        }

        private IEnumerator Continue() => Press("Primary", "Continuer");

        /// <summary>A screen of a reaction does not take a tap that comes just after it appeared: the second one of a double tap.</summary>
        private static IEnumerator PastTheDoubleTap() { yield return new WaitForSecondsRealtime(0.5f); }

        private IEnumerator Press(string name, string label)
        {
            yield return PastTheDoubleTap();
            Assert.IsTrue(OverlayVisible(), $"\"{label}\": no overlay");
            var button = ((GameObject)Field(_prompt, "_overlay")).GetComponentsInChildren<Button>().First(each => each.name == name);
            Assert.AreEqual(label, TextOf(button.gameObject));
            button.onClick.Invoke();
            yield return Frames(3);
        }

        private IEnumerator Tap(string title)
        {
            var slot = PickerSlots().FirstOrDefault(each => TitleOf(each.Card) == title);
            Assert.IsNotNull(slot.Slot, $"picker: {title} not offered");
            yield return TapSlot(slot.Slot);
        }

        private IEnumerator TapCard(object card)
        {
            var slot = PickerSlots().FirstOrDefault(each => ReferenceEquals(each.Card, card));
            Assert.IsNotNull(slot.Slot, $"picker: {TitleOf(card)} not offered");
            yield return TapSlot(slot.Slot);
        }

        private IEnumerator TapSlot(GameObject slot)
        {
            yield return PastTheDoubleTap();
            var finger = new PointerEventData(EventSystem.current);
            ExecuteEvents.Execute(slot, finger, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(slot, finger, ExecuteEvents.pointerUpHandler);
            yield return Frames(3);
        }

        private IEnumerator Retour()
        {
            yield return PastTheDoubleTap();
            ((Button)Field(_picker, "cancelButton")).onClick.Invoke();
            yield return Frames(3);
        }

        private IEnumerator TouchBoardCard(object card)
        {
            var type = FindType("IRaycastService");
            var stub = typeof(DispatchProxy).GetMethods().Single(method => method.Name == "Create" && method.IsGenericMethodDefinition)
                .MakeGenericMethod(type, typeof(TouchedCard)).Invoke(null, null);
            ((TouchedCard)stub).Card = card;
            FindType("GameLoop").GetField("_raycastService", AnyInstance).SetValue(_loop, stub);
            Publish("TouchStartedEvent");
            yield return Frames(3);
        }

        public class TouchedCard : DispatchProxy
        {
            public object Card;

            protected override object Invoke(MethodInfo method, object[] arguments) =>
                method.ReturnType == typeof(bool) ? false : method.Name == "GetTouchedFaceDownCard" ? null : Card;
        }

        private static Button OkOf(string message)
        {
            var description = Messages(message).FirstOrDefault();
            Assert.IsNotNull(description, $"no message \"{message}\"");
            Button ok = null;
            for (var parent = description.transform.parent; parent != null && ok == null; parent = parent.parent)
                ok = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(button => button.name == "OkButton");
            return ok;
        }

        private IEnumerator PressOk(string message)
        {
            OkOf(message).onClick.Invoke();
            yield return WaitUntil(() => Messages(message).Count == 0);
            yield return Frames(3);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Cards
        // ------------------------------------------------------------------------------------------------------------

        private object NewCard(string name, bool playerOne, string kind)
        {
            var asset = _assets.FirstOrDefault(each => Flat(each.name) == Flat(name));
            Assert.IsNotNull(asset, $"setup: no card {name}");
            return _factoryType.GetMethod($"Create{kind}Card").Invoke(_factory, new[] { asset, playerOne ? _ownerOne : _ownerTwo });
        }

        private object ToHand(string name, bool playerOne, string kind = "Invocation")
        {
            var card = NewCard(name, playerOne, kind);
            List(playerOne ? _one : _two, "HandCards").Add(card);
            return card;
        }

        private object Hold(string contre, bool playerOne) => ToHand(contre, playerOne, "");

        /// <summary>An invocation added to a board without being played, with its own stars or those of the case.</summary>
        private object Board(string name, bool playerOne, float? stars = null)
        {
            var card = NewCard(name, playerOne, "Invocation");
            if (stars.HasValue) Stars(card, stars.Value);
            List(playerOne ? _one : _two, "InvocationCards").Add(card);
            return card;
        }

        // OwnStars is what the game works Attack and Defense out again from
        private static void Stars(object card, float stars)
        {
            foreach (var name in new[] { "OwnStars", "Attack", "Defense" }) Set(card, name, stars);
        }

        private void RemoveContres()
        {
            foreach (var side in new[] { _one, _two })
            foreach (var area in new[] { "HandCards", "Deck" })
            {
                var list = List(side, area);
                for (var index = list.Count - 1; index >= 0; index--)
                    if (list[index].GetType().GetProperty("Type").GetValue(list[index]).ToString() == "Contre")
                        list.RemoveAt(index);
            }
        }

        /// <summary>Makes the pooled object of a card show this very card, so that a choice window lists it.</summary>
        private void ShowInPool(object card)
        {
            var get = _poolType.GetMethod("GetPooledObject");
            var pooled = get.Invoke(_pool, new[] { card }) as GameObject;
            if (pooled == null)
            {
                _poolType.GetMethod("AddCardToPool").Invoke(_pool, new[] { card });
                pooled = get.Invoke(_pool, new[] { card }) as GameObject;
            }

            var display = pooled == null ? null : pooled.GetComponent(FindType("CardDisplay"));
            var property = display == null ? null : display.GetType().GetProperty("InGameCard");
            if (property != null && !ReferenceEquals(property.GetValue(display), card)) property.SetValue(display, card);
        }

        // ------------------------------------------------------------------------------------------------------------
        // What the screen and the game say
        // ------------------------------------------------------------------------------------------------------------

        private bool OverlayVisible() => (bool)Property(_prompt, "IsOverlayVisible");

        private string MessageOnScreen() => TextOf(((GameObject)Field(_prompt, "_overlay")).transform.Find("Message").gameObject);

        private void CheckReactScreen(int player)
        {
            Assert.IsTrue(OverlayVisible() && (bool)Property(_prompt, "IsReactScreen"), $"no reaction screen for player {player}");
            StringAssert.Contains($"Joueur {player}", MessageOnScreen());
        }

        private void CheckReturnScreen(int player)
        {
            Assert.IsTrue(OverlayVisible() && !(bool)Property(_prompt, "IsReactScreen"), "no return screen");
            Assert.IsFalse(CanPressNext(), "next phase button under the return screen");
            StringAssert.Contains($"Joueur {player}", MessageOnScreen());
        }

        private bool PickerVisible() => ((GameObject)Field(_picker, "panelRoot")).activeInHierarchy;

        private List<(GameObject Slot, object Card)> PickerSlots() =>
            ((List<GameObject>)Field(_picker, "_spawnedSlots")).Where(slot => slot != null)
                .Select(slot => slot.GetComponentInChildren(FindType("CardDisplay")))
                .Select(display => (display.gameObject, Property(display, "InGameCard"))).ToList();

        private string[] PickerTitles() => PickerSlots().Select(slot => TitleOf(slot.Card)).ToArray();

        private bool WindowOpen() => (bool)Property(Resolve("JDG.Application.Abilities.Contre.IContreReactionWindowService"), "IsOpen");

        private static bool AnyWindow() => (bool)FindType("OpenDialogWindow").GetProperty("AnyOpen").GetValue(null);

        private float Life(object status) => (float)Invoke(status, "GetCurrentHealth");

        private void SetLife(object status, float life)
        {
            Invoke(status, "ChangePv", life - Life(status));
            Assert.AreEqual(life, Life(status), "setup: life");
        }

        private string Phase() => Property(_state, "CurrentPhase").ToString();

        // Goes up by two at each change of turn (GameStateService.HandleEndTurn, then GameLoop.Draw, both start a new turn)
        private int TurnNumber() => (int)Property(_state, "TurnNumber");

        private bool IsTurnOfPlayerOne() => Property(_state, "CurrentPlayer")
            .Equals(FindType("JDG.Domain.ValueObjects.PlayerId").GetProperty("Player1").GetValue(null));

        private string Text(string key)
        {
            var type = FindType("LocalizationKeys");
            var method = _localization.GetType().GetMethod("GetLocalizedValue", new[] { type });
            return (string)method.Invoke(_localization, new[] { Enum.Parse(type, key) });
        }

        private string Winner(bool playerOne) =>
            string.Format(Text("GAME_OVER_WINNER_MESSAGE"), Text(playerOne ? "PLAYER_ONE" : "PLAYER_TWO"));

        private static List<Component> Messages(string text) =>
            Object.FindObjectsByType(FindType("TMPro.TMP_Text"), FindObjectsSortMode.None).Cast<Component>()
                .Where(each => each.name == "DescriptionText" && each.gameObject.activeInHierarchy
                    && Flat(Property(each, "text") as string ?? "").Trim() == Flat(text).Trim())
                .ToList();

        private static string TextOf(GameObject root)
        {
            var label = root.GetComponentInChildren(FindType("TMPro.TMP_Text"));
            return label == null ? "" : (string)Property(label, "text");
        }

        private static Vector2 Center(RectTransform rect) =>
            RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));

        private static GameObject TopAt(Vector2 place)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = place }, hits);
            return hits.Count == 0 ? null : hits[0].gameObject;
        }

        private static bool IsOnTop(GameObject slot)
        {
            var top = TopAt(Center((RectTransform)slot.transform));
            return top != null && top.transform.IsChildOf(slot.transform);
        }

        private GameObject InvocationMenu() =>
            (GameObject)Field(Object.FindFirstObjectByType(FindType("InvocationMenuManager")), "invocationMenu");

        private static Component FindWindow() =>
            Object.FindObjectsByType(FindType("DisplayCards"), FindObjectsSortMode.None).OfType<Component>()
                .FirstOrDefault(each => each.gameObject.activeInHierarchy && OkButtonOf(each) != null);

        private static Button OkButtonOf(Component displayCards)
        {
            var parent = displayCards.transform.parent;
            for (var level = 0; level < 3 && parent != null; level++, parent = parent.parent)
            {
                var ok = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(button => button.name == "OkButton");
                if (ok != null) return ok;
            }

            return null;
        }

        private static List<(GameObject Slot, object Card)> Slots(Component displayCards) =>
            displayCards.transform.Cast<Transform>().Where(child => child.gameObject.activeSelf)
                .Select(child => (child.gameObject, child.GetComponent(FindType("CardDisplay"))))
                .Where(each => each.Item2 != null)
                .Select(each => (each.Item1, Property(each.Item2, "InGameCard"))).ToList();

        // ------------------------------------------------------------------------------------------------------------
        // Entering the game
        // ------------------------------------------------------------------------------------------------------------

        private IEnumerator EnterGame()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single); // goes to the menu by itself
                yield return EnterFromMenu();
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private IEnumerator EnterFromMenu()
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                yield return WaitForStableScene("MainScreen");
                foreach (var label in new[] { "Jouer", "Deux joueurs" }) yield return Click(label);
                UnityEngine.Random.InitState(20261216); // the same random decks at each run
                yield return Click("Aléatoire");
                yield return WaitForScene("Game");
                yield return new WaitForSeconds(3f); // the cards are dealt
                for (var press = 0; press < 4 && RoundText() != PosePhase; press++)
                {
                    PressNextRound();
                    yield return new WaitForSeconds(1f);
                }

                Assert.AreEqual(PosePhase, RoundText(), "setup: pose phase");
                Bind();
                if (!IsTurnOfPlayerOne()) yield return GoToTurn(true);
                RemoveContres();
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private void Bind()
        {
            var scopeType = FindType("GameSceneScope");
            _container = Property(Object.FindFirstObjectByType(scopeType), "Container");
            _factoryType = FindType("ICardFactory");
            _poolType = FindType("ICardPoolService");
            _factory = Resolve("ICardFactory");
            _pool = Resolve("ICardPoolService");
            _bus = Resolve("JDG.Application.IEventBus");
            _state = Resolve("GameStateService");
            _combat = Resolve("JDG.Application.Services.ICombatService");
            _localization = Resolve("ILocalizationService");
            _ownerOne = Enum.Parse(FindType("JDG.Domain.CardOwner"), "Player1");
            _ownerTwo = Enum.Parse(FindType("JDG.Domain.CardOwner"), "Player2");
            _loop = Object.FindFirstObjectByType(FindType("GameLoop"));
            _menu = Object.FindFirstObjectByType(FindType("InGameMenuScript"));
            _input = Field(_loop, "_inputManager");
            _prompt = (Component)Object.FindFirstObjectByType(FindType("ContreReactionPromptPresenter"), FindObjectsInactive.Include);
            _picker = (Component)Object.FindFirstObjectByType(FindType("ContreCardPickerPresenter"), FindObjectsInactive.Include);
            var players = Object.FindObjectsByType(FindType("PlayerCards"), FindObjectsSortMode.None);
            _one = players.First(each => (bool)Property(each, "IsPlayerOne"));
            _two = players.First(each => !(bool)Property(each, "IsPlayerOne"));
            var lives = Object.FindObjectsByType(FindType("PlayerStatus"), FindObjectsSortMode.None);
            _lifeOne = lives.First(each => (bool)Field(each, "isP1"));
            _lifeTwo = lives.First(each => !(bool)Field(each, "isP1"));
            _assets = Resources.LoadAll<ScriptableObject>("Cards");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------------------------------------------------

        private void Publish(string name) => Publish(Activator.CreateInstance(FindType("JDG.Domain.Events." + name)));

        private void Publish(object message) =>
            _bus.GetType().GetMethods().First(method => method.Name == "Publish" && method.IsGenericMethodDefinition)
                .MakeGenericMethod(message.GetType()).Invoke(_bus, new[] { message });

        private static object Invoke(object target, string name, params object[] arguments)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var method = type.GetMethods(AnyInstance | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(each => each.Name == name && each.GetParameters().Length == arguments.Length);
                if (method != null) return method.Invoke(target, arguments);
            }

            throw new MissingMethodException(target.GetType().Name, name);
        }

        private static object Field(object target, string name)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, AnyInstance | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(target);
            }

            throw new MissingFieldException(target.GetType().Name, name);
        }

        private static object Property(object target, string name) => target.GetType().GetProperty(name).GetValue(target);

        private static void Set(object target, string name, object value) => target.GetType().GetProperty(name).SetValue(target, value);

        private static IList List(object side, string field) => (IList)side.GetType().GetField(field).GetValue(side);

        private static string TitleOf(object card) => card == null ? "" : Property(card, "Title") as string ?? "";

        private static string Flat(string text) =>
            new string(text.Normalize(System.Text.NormalizationForm.FormC).Select(letter => char.IsWhiteSpace(letter) ? ' ' : letter).ToArray());

        private object Resolve(string typeName)
        {
            var type = FindType(typeName);
            var resolve = _container.GetType().GetInterfaces().Concat(new[] { _container.GetType() })
                .SelectMany(each => each.GetMethods(AnyInstance))
                .FirstOrDefault(method => method.Name.EndsWith("Resolve", StringComparison.Ordinal)
                    && method.GetParameters().Length > 0 && method.GetParameters()[0].ParameterType == typeof(Type)
                    && method.GetParameters().Skip(1).All(parameter => parameter.IsOptional));
            if (resolve != null)
                return resolve.Invoke(_container, resolve.GetParameters().Select(p => p.IsOptional ? Type.Missing : type).ToArray());

            return FindType("VContainer.ObjectResolverExtensions").GetMethods()
                .First(method => method.Name == "Resolve" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1)
                .MakeGenericMethod(type).Invoke(null, new[] { _container });
        }

        private static IEnumerator Frames(int count)
        {
            for (var frame = 0; frame < count; frame++) yield return null;
        }

        private static IEnumerator WaitUntil(Func<bool> condition)
        {
            var until = Time.realtimeSinceStartup + 10f;
            while (!condition() && Time.realtimeSinceStartup < until) yield return null;
        }

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            yield return Frames(30);
        }

        /// <summary>The menu may be loaded more than once: it is loaded when the same scene stays two seconds.</summary>
        private static IEnumerator WaitForStableScene(string name)
        {
            yield return WaitForScene(name);
            var handle = SceneManager.GetActiveScene().handle;
            var stableUntil = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < stableUntil)
            {
                yield return null;
                var scene = SceneManager.GetActiveScene();
                if (scene.handle == handle && scene.name == name) continue;

                handle = scene.handle;
                stableUntil = Time.realtimeSinceStartup + 2f;
                if (scene.name != name) yield return WaitForScene(name);
            }
        }

        private static IEnumerator Click(string label)
        {
            var until = Time.realtimeSinceStartup + 5f;
            Button button = null;
            while (button == null)
            {
                button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                    .FirstOrDefault(each => each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                        .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() == label));
                if (button != null || Time.realtimeSinceStartup >= until) break;
                yield return null;
            }

            Assert.IsNotNull(button, $"setup: no button {label}");
            button.onClick.Invoke();
            yield return new WaitForSeconds(1f);
        }

        private static Button NextButton() => Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .FirstOrDefault(each => each.isActiveAndEnabled && each.interactable && Enumerable
                .Range(0, each.onClick.GetPersistentEventCount())
                .Any(index => each.onClick.GetPersistentMethodName(index) == "NextRound"));

        private static bool CanPressNext() => NextButton() != null;

        private static bool PressNextRound()
        {
            var button = NextButton();
            if (button == null) return false;
            button.onClick.Invoke();
            return true;
        }

        private static string RoundText()
        {
            var type = FindType("RoundDisplayManager");
            var manager = Object.FindFirstObjectByType(type);
            var label = manager == null ? null : Field(manager, "roundText");
            return label == null ? "" : ((string)Property(label, "text")).Trim();
        }

        private static Type FindType(string name)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException error)
                {
                    types = error.Types.Where(type => type != null).ToArray();
                }

                var found = types.FirstOrDefault(type => type.FullName == name || type.Name == name);
                if (found != null) return found;
            }

            return null;
        }
    }
}
