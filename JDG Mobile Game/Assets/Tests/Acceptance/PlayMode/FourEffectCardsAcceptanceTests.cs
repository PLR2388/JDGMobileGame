using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    /// F64: Bloue touche, Quart de smiley sur la main, Filtre dégueulasse FMV and Convocation au lycée do what their text
    /// says. The game is entered through its menu (two players, random decks), the cards are put on the board the way the
    /// game puts them (the card factory and the card placement service of the scene), an effect card is looked at (the event
    /// a tap on a card publishes) and put down (the method the button "Poser la carte" calls), a window is answered by taps
    /// and OkButton, a question by the click of its button, an attack is the combat service's, a turn start is a press of
    /// "Suivant". Game types are reached by reflection, by type name, so that this file compiles before the feature exists.
    /// </summary>
    [TestFixture]
    public class FourEffectCardsAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const float WindowTimeoutSeconds = 10f;
        private const float QuestionTimeoutSeconds = 4f;
        private const float SettleSeconds = 4f;
        private const int MaxNextRoundPresses = 4;
        private const int MaxTurnPresses = 8;
        private const string PosePhase = "Phase de pose";
        private const string BloueTouche = "Bloue touche";
        private const string QuartDeSmiley = "Quart de smiley sur la main";
        private const string FiltreFmv = "Filtre dégueulasse FMV";
        private const string Convocation = "Convocation au lycée";
        private const string Fantome = "Fantôme De Japonaise";
        private const string JeuPourri = "Jeu pourri";
        private const string CaptainUrssaf = "Captain URSSAF";
        private const string LeJapon = "Le Japon";
        private const string LeGrenier = "Le grenier";
        private const string QuestionText =
            "Veux-tu continuer d'appliquer la famille du terrain aux cartes INVOCATION sur le terrain pour 0,5 étoile ?";
        private const string WindowTitleOfPlayerTwo = "Le joueur 2 doit enlever 2 cartes de sa main";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PlacementType, PoolType, BusType, DrawType, CombatType;
            public object Factory, Placement, Pool, Bus, Draw, Combat, State;
            public object PlayerOne, PlayerTwo, StatusOne, StatusTwo, Menu, OwnerOne, OwnerTwo;
            public Transform Canvas;
            public Object[] Assets;
        }

        private Game _game;
        private bool _clicked;
        private bool _turnReached;
        private bool _placed;
        private object _card;
        private Component _window;
        private List<Component> _questions = new List<Component>();

        [SetUp]
        public void SetUp()
        {
            // Only the state of the game is judged: the noise the legacy code logs is not what these tests are about.
            LogAssert.ignoreFailingMessages = true;
            _game = null;
            _card = null;
            _window = null;
            _placed = false;
            _questions = new List<Component>();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // F64.1: Bloue touche
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f64_1_BloueTouche_BringsBothHandsToFive_WithoutCountingItself()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                // Player one: 3 cards and Bloue touche. Player two: 7 cards.
                SetHand(_game.PlayerTwo, 7);
                SetHand(_game.PlayerOne, 3);
                var handTwo = ListOf(_game.PlayerTwo, "HandCards").Cast<object>().ToList();
                foreach (var card in handTwo) ShowInPool(card);  // the window lists the very cards of the hand

                yield return LookAtNewEffectCard(BloueTouche, failures);
                if (_card != null)
                {
                    var bloue = _card;
                    var pileOne = ListOf(_game.PlayerOne, "Deck").Count;
                    yield return ClickPutCard();

                    var moment = $"{BloueTouche} put down";
                    yield return WaitUntil(() => ListOf(_game.PlayerOne, "HandCards").Count == 5, SettleSeconds);
                    CheckCount(moment, true, "hand", "HandCards", 5, failures);
                    CheckCount(moment, true, "pile", "Deck", pileOne - 2, failures);
                    if (ListOf(_game.PlayerOne, "HandCards").Contains(bloue)) failures.Add($"{BloueTouche}: still in the hand of player one");
                    if (!ListOf(_game.PlayerOne, "EffectCards").Contains(bloue)) failures.Add($"{BloueTouche}: not in the effect cards of player one");

                    // Player two holds 7 cards: a window asks for 2 of them.
                    yield return WaitForWindow(BloueTouche, failures);
                    if (_window != null)
                    {
                        CheckWindowTitle(BloueTouche, WindowTitleOfPlayerTwo, failures);
                        CheckWindowOrder(BloueTouche, handTwo, failures);
                        yield return ChooseFirst(BloueTouche, 2, failures);

                        yield return WaitUntil(() => ListOf(_game.PlayerTwo, "HandCards").Count == 5, SettleSeconds);
                        CheckCount(moment, false, "hand", "HandCards", 5, failures);
                        for (var index = 0; index < 2; index++)
                        {
                            var card = handTwo[index];
                            if (!ListOf(_game.PlayerTwo, "YellowCards").Contains(card)) failures.Add($"{TitleOf(card)}: not in the yellow bin of player two");
                            if (ListOf(_game.PlayerTwo, "HandCards").Contains(card)) failures.Add($"{TitleOf(card)}: still in the hand of player two");
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f64_1_BloueTouche_DrawsForTheOpponentBelowFive()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                // Player one: 5 cards and Bloue touche. Player two: 2 cards.
                SetHand(_game.PlayerTwo, 2);
                SetHand(_game.PlayerOne, 5);

                yield return LookAtNewEffectCard(BloueTouche, failures);
                if (_card != null)
                {
                    var pileTwo = ListOf(_game.PlayerTwo, "Deck").Count;
                    yield return ClickPutCard();

                    var moment = $"{BloueTouche} put down";
                    yield return WaitUntil(() => ListOf(_game.PlayerTwo, "HandCards").Count == 5, SettleSeconds);
                    CheckCount(moment, false, "hand", "HandCards", 5, failures);
                    CheckCount(moment, false, "pile", "Deck", pileTwo - 3, failures);
                    CheckCount(moment, true, "hand", "HandCards", 5, failures);

                    yield return new WaitForSeconds(1f);
                    if (FindWindow() != null) failures.Add($"{BloueTouche}: a choice window opened, expected none");
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F64.2: Quart de smiley sur la main
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f64_2_QuartDeSmiley_HalvesTheOpponentDefenseForTheTurn()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                // Two invocations of player two, put on its board as they are; one invocation of player one, put down.
                var jeu = NewCard("Invocation", JeuPourri, false, failures, toHand: false);
                var other = NewCard("Invocation", Fantome, false, failures, toHand: false);
                if (jeu != null) ListOf(_game.PlayerTwo, "InvocationCards").Add(jeu);
                if (other != null) ListOf(_game.PlayerTwo, "InvocationCards").Add(other);
                yield return PutInvocation(Fantome, true, failures);
                var mine = _card;

                yield return PutDownEffect(QuartDeSmiley, failures);
                var quart = _card;
                if (quart != null && !_placed) failures.Add($"{QuartDeSmiley}: not placed");
                if (jeu != null && other != null && mine != null)
                {
                    var moment = $"{QuartDeSmiley} put down";
                    yield return WaitUntil(() => Mathf.Approximately(StatOf(jeu, "GetCurrentDefense"), 1.75f), SettleSeconds);
                    CheckStat(moment, jeu, "defence", 1.75f, failures);
                    CheckStat(moment, other, "defence", 1f, failures);
                    CheckStat(moment, mine, "defence", 2f, failures);

                    // Fantôme De Japonaise (attack 3) destroys Jeu pourri.
                    yield return Attack(mine, jeu);
                    yield return WaitUntil(() => ListOf(_game.PlayerTwo, "YellowCards").Contains(jeu), SettleSeconds);
                    if (!ListOf(_game.PlayerTwo, "YellowCards").Contains(jeu)) failures.Add($"{JeuPourri}: not in the yellow bin of player two");
                    if (ListOf(_game.PlayerTwo, "InvocationCards").Contains(jeu)) failures.Add($"{JeuPourri}: still in the invocations of player two");

                    // The effect lasts for the turn: at the start of the next turn the defence is back and the card is in the bin.
                    yield return GoToTurn(false, "turn of player two", null, failures);
                    if (_turnReached)
                    {
                        CheckStat("start of the turn of player two", other, "defence", 2f, failures);
                        CheckLeft(QuartDeSmiley, quart, true, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F64.3: Filtre dégueulasse FMV
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(300000)]
        public IEnumerator test_f64_3_FiltreDegueulasseFmv_CancelsTheFieldCardsForThisTurnAndTheNext()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var first = _card;
                yield return PutField(LeJapon, failures);
                if (first != null && _card != null)
                {
                    CheckStat($"{LeJapon} put down", first, "attack", 4f, failures);

                    yield return PutDownEffect(FiltreFmv, failures);
                    var filtre = _card;
                    if (filtre != null && !_placed) failures.Add($"{FiltreFmv}: not placed");
                    yield return WaitUntil(() => Mathf.Approximately(StatOf(first, "GetCurrentAttack"), 3f), SettleSeconds);
                    CheckStat($"{FiltreFmv} put down", first, "attack", 3f, failures);

                    // An invocation put down while the card is on the board gets no bonus.
                    yield return PutInvocation(Fantome, true, failures);
                    var second = _card;
                    if (second != null) CheckStat($"{Fantome} put down", second, "attack", 3f, failures);

                    // The cancel still holds during the next turn, which is the opponent's.
                    yield return GoToTurn(false, "turn of player two", null, failures);
                    if (_turnReached)
                    {
                        var moment = "start of the turn of player two";
                        CheckStat(moment, first, "attack", 3f, failures);
                        if (second != null) CheckStat(moment, second, "attack", 3f, failures);
                        if (filtre != null && !ListOf(_game.PlayerOne, "EffectCards").Contains(filtre)) failures.Add($"{FiltreFmv}: not in the effect cards of player one");

                        // At the start of the next turn of its owner the card leaves and the bonus is back.
                        yield return GoToTurn(true, "next turn of player one", null, failures);
                        if (_turnReached)
                        {
                            moment = "start of the next turn of player one";
                            yield return WaitUntil(() => Mathf.Approximately(StatOf(first, "GetCurrentAttack"), 4f), SettleSeconds);
                            CheckStat(moment, first, "attack", 4f, failures);
                            if (second != null) CheckStat(moment, second, "attack", 4f, failures);
                            if (filtre != null) CheckLeft(FiltreFmv, filtre, true, failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f64_3_FiltreDegueulasseFmv_CancelsTheSecondDrawOfLeGrenier()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeGrenier, failures);
                if (_card != null)
                {
                    yield return PutDownEffect(FiltreFmv, failures);
                    if (_card != null && !_placed) failures.Add($"{FiltreFmv}: not placed");

                    var hand = ListOf(_game.PlayerOne, "HandCards").Count;
                    var pile = ListOf(_game.PlayerOne, "Deck").Count;
                    Call(_game.DrawType, _game.Draw, "DrawCard");
                    yield return Frames(2);
                    yield return new WaitForSeconds(0.5f);

                    var grew = ListOf(_game.PlayerOne, "HandCards").Count - hand;
                    var shrank = pile - ListOf(_game.PlayerOne, "Deck").Count;
                    if (grew != 1) failures.Add($"{FiltreFmv}, then {LeGrenier}: hand grew by {grew}, expected 1");
                    if (shrank != 1) failures.Add($"{FiltreFmv}, then {LeGrenier}: pile shrank by {shrank}, expected 1");
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F64.4: Convocation au lycée
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(300000)]
        public IEnumerator test_f64_4_ConvocationAuLycee_GivesTheFieldFamilyAndAsksAtTheEndOfEachTurnOfItsOwner()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeJapon, failures);
                var field = _card;
                yield return PutInvocation(CaptainUrssaf, true, failures);
                var captain = _card;
                if (field != null && captain != null)
                {
                    CheckStat($"{CaptainUrssaf} put down", captain, "attack", 3f, failures);

                    yield return PutDownEffect(Convocation, failures);
                    var convocation = _card;
                    if (convocation != null && !_placed) failures.Add($"{Convocation}: not placed");
                    var moment = $"{Convocation} put down";
                    yield return WaitUntil(() => Mathf.Approximately(StatOf(captain, "GetCurrentAttack"), 4f), SettleSeconds);
                    CheckFamilies(moment, captain, new[] { "Comics", "Japan" }, failures);
                    CheckStat(moment, captain, "attack", 4f, failures);

                    // Captain URSSAF attacks for 4: a direct attack on player two takes them from 30 to 26.
                    var target = PlayerCardOf(_game.PlayerTwo);
                    if (target == null)
                    {
                        failures.Add("Game: no Player card for player two");
                    }
                    else
                    {
                        yield return Attack(captain, target);
                        yield return WaitUntil(() => Mathf.Approximately(LifeOf(false), 26f), SettleSeconds);
                        CheckLife("after the attack", false, 26f, failures);
                    }

                    // The end of the turn of its owner: the card asks, a yes costs 0.5 life star and keeps the families.
                    yield return GoToTurn(false, "turn of player two", QuestionText, failures);
                    yield return WaitForQuestions(QuestionText);
                    moment = "end of turn 1 of player one";
                    if (_questions.Count == 0)
                    {
                        failures.Add($"{moment}: no question \"{QuestionText}\"");
                    }
                    else
                    {
                        yield return Answer(moment, QuestionText, "PositiveButton", failures);
                        yield return GoToTurn(false, "turn of player two", null, failures);
                        CheckLife(moment, true, 29.5f, failures);
                        CheckFamilies(moment, captain, new[] { "Comics", "Japan" }, failures);
                        CheckStat(moment, captain, "attack", 4f, failures);

                        // The end of the turn of the opponent: no question.
                        yield return GoToTurn(true, "next turn of player one", QuestionText, failures);
                        moment = "end of turn 1 of player two";
                        var asked = Questions(QuestionText).Count > 0;
                        if (asked)
                        {
                            failures.Add($"{moment}: question asked, expected none");
                        }
                        else if (_turnReached)
                        {
                            if (convocation != null && !ListOf(_game.PlayerOne, "EffectCards").Contains(convocation)) failures.Add($"{Convocation}: not in the effect cards of player one");

                            // The end of the next turn of its owner: the card asks again, a no gives the families back.
                            yield return GoToTurn(false, "next turn of player two", QuestionText, failures);
                            yield return WaitForQuestions(QuestionText);
                            moment = "end of turn 2 of player one";
                            if (_questions.Count == 0)
                            {
                                failures.Add($"{moment}: no question \"{QuestionText}\"");
                            }
                            else
                            {
                                yield return Answer(moment, QuestionText, "NegativeButton", failures);
                                yield return GoToTurn(false, "next turn of player two", null, failures);
                                yield return WaitUntil(() => Mathf.Approximately(StatOf(captain, "GetCurrentAttack"), 3f), SettleSeconds);
                                CheckFamilies(moment, captain, new[] { "Comics" }, failures);
                                CheckStat(moment, captain, "attack", 3f, failures);
                                if (convocation != null) CheckLeft(Convocation, convocation, true, failures);
                                CheckLife(moment, true, 29.5f, failures);
                            }
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        /// <summary>
        /// The answer comes frames after the end of the turn began: Tentacules, which Captain URSSAF lets stay as a Japan of
        /// Convocation au lycée only, waits for it, then leaves with the same turn.
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_ConvocationAuLycee_NotKept_TheCardThatNeededItsFamilyLeavesWithTheSameTurn()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeJapon, failures);
                yield return PutInvocation(CaptainUrssaf, true, failures);
                var captain = _card;
                yield return PutDownEffect(Convocation, failures);
                var tentacules = NewCard("Invocation", "Tentacules", true, failures, toHand: false);
                if (captain != null && tentacules != null)
                {
                    var board = ListOf(_game.PlayerOne, "InvocationCards");
                    board.Add(tentacules);

                    yield return GoToTurn(false, "turn of player two", QuestionText, failures);
                    yield return WaitForQuestions(QuestionText);
                    if (_questions.Count == 0) failures.Add($"no question \"{QuestionText}\"");
                    if (!board.Contains(tentacules)) failures.Add("Tentacules left before the answer");

                    yield return Answer("end of turn 1", QuestionText, "NegativeButton", failures);
                    yield return GoToTurn(false, "turn of player two", null, failures);
                    if (board.Contains(tentacules)) failures.Add("Tentacules is still on the board in the turn of player two");
                    if (!ListOf(_game.PlayerOne, "YellowCards").Contains(tentacules)) failures.Add("Tentacules is not in the yellow bin");
                    if (!board.Contains(captain)) failures.Add($"{CaptainUrssaf} left too");
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_AttaqueDeLaTourEiffel_TheTwoChosenInTheWindowAttackAsOne_UntilTheTurnEnds()
        {
            const string eiffel = "Attaque de la tour Eiffel";
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var first = _card;
                yield return PutInvocation(CaptainUrssaf, true, failures);
                var second = _card;
                foreach (var card in new[] { first, second }) ShowInPool(card);

                yield return PutDownEffect(eiffel, failures);
                var effect = _card;
                yield return WaitForWindow(eiffel, failures);
                if (_window != null)
                {
                    CheckWindowTitle(eiffel, "Choisis les 2 invocations à combiner", failures);
                    yield return ChooseFirst(eiffel, 2, failures);
                    foreach (var card in new[] { first, second })
                    {
                        CheckStat($"{eiffel} put down", card, "attack", 6f, failures);
                        CheckStat($"{eiffel} put down", card, "defence", 4f, failures);
                    }

                    yield return Attack(first, PlayerCardOf(_game.PlayerTwo));
                    yield return WaitUntil(() => Mathf.Approximately(LifeOf(false), 24f), SettleSeconds);
                    CheckLife("after the attack of one", false, 24f, failures);
                    if ((bool)second.GetType().GetMethod("CanAttack").Invoke(second, null)) failures.Add($"{TitleOf(second)} can still attack");

                    yield return GoToTurn(false, "turn of player two", null, failures);
                    foreach (var card in new[] { first, second })
                    {
                        CheckStat("turn of player two", card, "attack", 3f, failures);
                        CheckStat("turn of player two", card, "defence", 2f, failures);
                    }
                    CheckLeft(eiffel, effect, true, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Entering the game
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>Enters Game as a player does and binds the services; _game stays null when that fails.</summary>
        private IEnumerator EnterGame(List<string> failures)
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                _game = null;
                yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);  // goes to the menu by itself
                yield return WaitForScene("MainScreen");
                var entered = SceneManager.GetActiveScene().name == "MainScreen";
                foreach (var label in new[] { "Jouer", "Deux joueurs" })
                {
                    if (!entered) break;
                    yield return Click(label);
                    entered = _clicked;
                }

                if (entered)
                {
                    UnityEngine.Random.InitState(20261216);  // the same random decks at each run
                    yield return Click("Aléatoire");
                    entered = _clicked;
                }

                if (entered)
                {
                    yield return WaitForScene("Game");
                    entered = SceneManager.GetActiveScene().name == "Game";
                }

                if (!entered)
                {
                    failures.Add("Game: scene did not load");
                    yield break;
                }

                yield return new WaitForSeconds(3f);  // the cards are dealt

                var presses = 0;
                while (RoundText() != PosePhase && presses < MaxNextRoundPresses && PressNextRound())
                {
                    presses++;
                    yield return new WaitForSeconds(1f);
                }

                if (RoundText() != PosePhase)
                {
                    failures.Add($"Game: not in \"{PosePhase}\" after {MaxNextRoundPresses} presses");
                    yield break;
                }

                var game = new Game();
                if (Bind(game, failures)) _game = game;
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private static bool Bind(Game game, List<string> failures)
        {
            var scopeType = FindType("GameSceneScope");
            var scope = scopeType == null ? null : Object.FindFirstObjectByType(scopeType);
            game.Container = scope == null ? null : scopeType.GetProperty("Container")?.GetValue(scope);
            if (game.Container == null)
            {
                failures.Add("Game: no GameSceneScope");
                return false;
            }

            try
            {
                game.FactoryType = FindType("ICardFactory");
                game.PlacementType = FindType("ICardPlacementService");
                game.PoolType = FindType("ICardPoolService");
                game.BusType = FindType("JDG.Application.IEventBus");
                game.DrawType = FindType("ICardDrawService");
                game.CombatType = FindType("JDG.Application.Services.ICombatService");
                game.Factory = Resolve(game.Container, game.FactoryType);
                game.Placement = Resolve(game.Container, game.PlacementType);
                game.Pool = Resolve(game.Container, game.PoolType);
                game.Bus = Resolve(game.Container, game.BusType);
                game.Draw = Resolve(game.Container, game.DrawType);
                game.Combat = Resolve(game.Container, game.CombatType);
                game.State = Resolve(game.Container, FindType("GameStateService"));
                var ownerType = FindType("JDG.Domain.CardOwner");
                game.OwnerOne = Enum.Parse(ownerType, "Player1");
                game.OwnerTwo = Enum.Parse(ownerType, "Player2");
            }
            catch (Exception error) when (error is ArgumentException || error is NullReferenceException
                || error is InvalidOperationException || error is TargetInvocationException)
            {
                failures.Add($"Game: no GameSceneScope ({(error.InnerException ?? error).Message})");
                return false;
            }

            var playerType = FindType("PlayerCards");
            var players = playerType == null ? new Object[0] : Object.FindObjectsByType(playerType, FindObjectsSortMode.None);
            game.PlayerOne = players.FirstOrDefault(each => (bool)playerType.GetProperty("IsPlayerOne").GetValue(each));
            game.PlayerTwo = players.FirstOrDefault(each => !(bool)playerType.GetProperty("IsPlayerOne").GetValue(each));
            var statusType = FindType("PlayerStatus");
            var statuses = statusType == null ? new Object[0] : Object.FindObjectsByType(statusType, FindObjectsSortMode.None);
            game.StatusOne = statuses.FirstOrDefault(each => (bool)statusType.GetField("isP1", AnyInstance).GetValue(each));
            game.StatusTwo = statuses.FirstOrDefault(each => !(bool)statusType.GetField("isP1", AnyInstance).GetValue(each));
            var menuType = FindType("InGameMenuScript");
            game.Menu = menuType == null ? null : Object.FindFirstObjectByType(menuType);
            if (game.PlayerOne == null || game.PlayerTwo == null || game.StatusOne == null || game.StatusTwo == null || game.Menu == null)
            {
                failures.Add("Game: no GameSceneScope (the players or the menu of the scene were not found)");
                return false;
            }

            game.Assets = Resources.LoadAll<ScriptableObject>("Cards");
            game.Canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.isRootCanvas && each.renderMode == RenderMode.ScreenSpaceOverlay)?.transform;
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Board setup and gestures
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>A new card of an asset for a side, in its hand unless told otherwise; null (and a failure) when it cannot be made.</summary>
        private object NewCard(string kind, string assetName, bool playerOne, List<string> failures, bool toHand = true)
        {
            var asset = _game.Assets.FirstOrDefault(each => Named(each, assetName));
            if (asset == null)
            {
                failures.Add($"Cards: {assetName} not found by Resources.LoadAll(\"Cards\")");
                return null;
            }

            var card = Call(_game.FactoryType, _game.Factory, $"Create{kind}Card", asset, playerOne ? _game.OwnerOne : _game.OwnerTwo);
            if (card == null)
            {
                failures.Add($"{assetName}: not placed");
                return null;
            }

            if (toHand) ListOf(SideOf(playerOne), "HandCards").Add(card);
            return card;
        }

        /// <summary>
        /// An effect card of the asset for player one. A twin of the same title in the deck is taken out of the deck and
        /// used instead (the card pool is made of the deck cards).
        /// </summary>
        private object ObtainEffect(string assetName, List<string> failures)
        {
            var asset = _game.Assets.FirstOrDefault(each => Named(each, assetName));
            if (asset == null)
            {
                failures.Add($"Cards: {assetName} not found by Resources.LoadAll(\"Cards\")");
                return null;
            }

            var created = Call(_game.FactoryType, _game.Factory, "CreateEffectCard", asset, _game.OwnerOne);
            if (created == null) return null;

            var deck = ListOf(_game.PlayerOne, "Deck");
            var title = TitleOf(created);
            var twin = deck.Cast<object>().FirstOrDefault(each => each != null && each.GetType() == created.GetType() && TitleOf(each) == title);
            if (twin == null) return created;

            deck.Remove(twin);
            return twin;
        }

        /// <summary>Makes the pooled object of a card show this very card, so that a window lists it.</summary>
        private void ShowInPool(object card)
        {
            var pooled = Call(_game.PoolType, _game.Pool, "GetPooledObject", card) as GameObject;
            if (pooled == null)
            {
                Call(_game.PoolType, _game.Pool, "AddCardToPool", card);
                pooled = Call(_game.PoolType, _game.Pool, "GetPooledObject", card) as GameObject;
            }

            var displayType = FindType("CardDisplay");
            var display = pooled == null || displayType == null ? null : pooled.GetComponent(displayType);
            var property = display == null ? null : displayType.GetProperty("InGameCard");
            if (property != null && !ReferenceEquals(property.GetValue(display), card)) property.SetValue(display, card);
        }

        /// <summary>An invocation put down by the current player, as the game puts it; _card is it, null when it was not placed.</summary>
        private IEnumerator PutInvocation(string name, bool playerOne, List<string> failures)
        {
            _card = null;
            var card = NewCard("Invocation", name, playerOne, failures);
            if (card == null) yield break;

            var placed = Call(_game.PlacementType, _game.Placement, "PlaceInvocationCard", card, _game.Canvas) is true;
            yield return Frames(2);
            if (!placed)
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            _card = card;
        }

        /// <summary>A field card put down by player one; _card is it, null when it was not placed.</summary>
        private IEnumerator PutField(string name, List<string> failures)
        {
            _card = null;
            var card = NewCard("Field", name, true, failures);
            if (card == null) yield break;

            var placed = Call(_game.PlacementType, _game.Placement, "PlaceFieldCard", card) is true;
            yield return Frames(2);
            if (!placed)
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            _card = card;
        }

        /// <summary>Moves cards between the hand and the deck of a side until the hand holds n cards.</summary>
        private static void SetHand(object side, int count)
        {
            var hand = ListOf(side, "HandCards");
            var deck = ListOf(side, "Deck");
            while (hand.Count > count)
            {
                var card = hand[hand.Count - 1];
                hand.RemoveAt(hand.Count - 1);
                deck.Add(card);
            }

            while (hand.Count < count && deck.Count > 0)
            {
                var card = deck[deck.Count - 1];
                deck.RemoveAt(deck.Count - 1);
                hand.Add(card);
            }
        }

        /// <summary>A new effect card in the hand of player one, looked at as a tap on it does; _card is it, null when it could not be made.</summary>
        private IEnumerator LookAtNewEffectCard(string name, List<string> failures)
        {
            _card = null;
            var card = ObtainEffect(name, failures);
            if (card == null)
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            ListOf(_game.PlayerOne, "HandCards").Add(card);
            _card = card;
            yield return Look(card);
        }

        private IEnumerator Look(object card)
        {
            var eventType = FindType("JDG.Domain.Events.InGameCardClickedEvent");
            var clicked = Activator.CreateInstance(eventType);  // a struct: the box is filled, then published
            eventType.GetField("Card").SetValue(clicked, card);
            var publish = _game.BusType.GetMethods().First(method => method.Name == "Publish" && method.IsGenericMethodDefinition);
            publish.MakeGenericMethod(eventType).Invoke(_game.Bus, new[] { clicked });
            yield return Frames(2);
        }

        /// <summary>The button "Poser la carte" of the card looked at.</summary>
        private IEnumerator ClickPutCard()
        {
            try
            {
                _game.Menu.GetType().GetMethod("ClickPutCard").Invoke(_game.Menu, null);
            }
            catch (TargetInvocationException raised)
            {
                Debug.LogWarning($"ClickPutCard raised: {(raised.InnerException ?? raised).Message}");
            }

            yield return Frames(2);
        }

        /// <summary>
        /// A new effect card is looked at, then put down as the button does. _card is the card (null when it could not be
        /// made), _placed tells whether it is among the effect cards of player one.
        /// </summary>
        private IEnumerator PutDownEffect(string name, List<string> failures)
        {
            _placed = false;
            yield return LookAtNewEffectCard(name, failures);
            if (_card == null) yield break;

            yield return ClickPutCard();
            _placed = ListOf(_game.PlayerOne, "EffectCards").Contains(_card);
        }

        /// <summary>One attack, the way the combat service handles it.</summary>
        private IEnumerator Attack(object attacker, object target)
        {
            try
            {
                _game.CombatType.GetProperty("Attacker").SetValue(_game.Combat, attacker);
                _game.CombatType.GetProperty("Opponent").SetValue(_game.Combat, target);
                _game.CombatType.GetMethod("HandleAttack").Invoke(_game.Combat, null);
            }
            catch (TargetInvocationException raised)
            {
                Debug.LogWarning($"HandleAttack raised: {(raised.InnerException ?? raised).Message}");
            }

            yield return Frames(2);
        }

        /// <summary>The Player card of a side: the card a direct attack aims at.</summary>
        private static object PlayerCardOf(object side) => side.GetType().GetField("Player")?.GetValue(side);

        /// <summary>
        /// Presses "Suivant" until it is the pose phase of the player; _turnReached tells whether it is. When a question
        /// is given, the pressing stops as soon as that question is open (the caller looks at it and answers it).
        /// </summary>
        private IEnumerator GoToTurn(bool playerOne, string label, string question, List<string> failures)
        {
            _turnReached = false;
            var presses = 0;
            var attempts = 0;
            while (presses < MaxTurnPresses && attempts < 3 * MaxTurnPresses)
            {
                if (question != null && Questions(question).Count > 0) yield break;
                if (IsTurnOf(playerOne) && RoundText() == PosePhase) break;

                attempts++;
                if (PressNextRound())
                {
                    presses++;
                    yield return new WaitForSeconds(1f);
                }
                else
                {
                    yield return new WaitForSeconds(0.5f);
                }
            }

            if (question != null && Questions(question).Count > 0) yield break;
            if (!IsTurnOf(playerOne))
            {
                failures.Add($"{label}: not reached after {MaxTurnPresses} presses");
                yield break;
            }

            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (RoundText() != PosePhase && Time.realtimeSinceStartup < until) yield return null;
            yield return Frames(2);
            _turnReached = RoundText() == PosePhase;
            if (!_turnReached) failures.Add($"{label}: not reached after {MaxTurnPresses} presses");
        }

        private bool IsTurnOf(bool playerOne)
        {
            var playerIdType = FindType("JDG.Domain.ValueObjects.PlayerId");
            var current = _game.State.GetType().GetProperty("CurrentPlayer").GetValue(_game.State);
            return current.Equals(playerIdType.GetProperty(playerOne ? "Player1" : "Player2").GetValue(null));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Questions (message boxes)
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>The active "DescriptionText" objects of the message boxes whose text is this one.</summary>
        private static List<Component> Questions(string text)
        {
            var textType = FindType("TMPro.TMP_Text");
            if (textType == null) return new List<Component>();

            var expected = Flat(text).Trim();
            return Object.FindObjectsByType(textType, FindObjectsInactive.Exclude, FindObjectsSortMode.None).OfType<Component>()
                .Where(each => each.name == "DescriptionText" && each.gameObject.activeInHierarchy
                    && Flat(textType.GetProperty("text").GetValue(each) as string ?? "").Trim() == expected)
                .ToList();
        }

        /// <summary>Waits for a question to open (at once when it is open), then lists the ones open in _questions.</summary>
        private IEnumerator WaitForQuestions(string text)
        {
            _questions = Questions(text);
            var until = Time.realtimeSinceStartup + QuestionTimeoutSeconds;
            while (_questions.Count == 0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
                _questions = Questions(text);
            }

            if (_questions.Count > 0)
            {
                yield return Frames(2);
                _questions = Questions(text);
            }
        }

        /// <summary>Answers a question: the click of the button of this name under the same message box, then the box closes.</summary>
        private IEnumerator Answer(string moment, string question, string buttonName, List<string> failures)
        {
            var description = Questions(question).FirstOrDefault();
            Button button = null;
            var parent = description == null ? null : description.transform.parent;
            for (var level = 0; level < 4 && parent != null && button == null; level++, parent = parent.parent)
            {
                button = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(each => each.name == buttonName);
            }

            if (button == null)
            {
                failures.Add($"{moment}: no button \"{buttonName}\" under \"{question}\"");
                yield break;
            }

            button.onClick.Invoke();
            yield return Frames(2);
            yield return WaitUntil(() => Questions(question).Count == 0, QuestionTimeoutSeconds);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Choice window
        // ------------------------------------------------------------------------------------------------------------

        private IEnumerator WaitForWindow(string card, List<string> failures)
        {
            _window = null;
            var until = Time.realtimeSinceStartup + WindowTimeoutSeconds;
            while (_window == null && Time.realtimeSinceStartup < until)
            {
                _window = FindWindow();
                if (_window == null) yield return null;
            }

            if (_window == null)
            {
                failures.Add($"{card}: no choice window opened");
                yield break;
            }

            yield return Frames(2);  // the cards of the window start (OnHover sets its state in Start)
        }

        /// <summary>The title of the window is the text of its DescriptionText.</summary>
        private void CheckWindowTitle(string card, string expected, List<string> failures)
        {
            var found = WindowTitleOf(_window);
            if (found != Flat(expected).Trim()) failures.Add($"{card}: window title \"{found}\", expected \"{expected}\"");
        }

        /// <summary>The window lists these cards, in this order.</summary>
        private void CheckWindowOrder(string card, List<object> expected, List<string> failures)
        {
            var found = Slots(_window).Select(slot => slot.Card).ToList();
            var same = found.Count == expected.Count && found.Zip(expected, (one, two) => ReferenceEquals(one, two)).All(each => each);
            if (!same)
            {
                failures.Add($"{card}: window lists [{string.Join(", ", found.Select(TitleOf))}], expected [{string.Join(", ", expected.Select(TitleOf))}]");
            }
        }

        /// <summary>Taps the first slots of the window, one after the other, then presses OkButton.</summary>
        private IEnumerator ChooseFirst(string card, int count, List<string> failures)
        {
            var window = _window;
            var slots = Slots(window);
            if (slots.Count < count) yield break;  // CheckWindowOrder told it

            for (var index = 0; index < count; index++)
            {
                ExecuteEvents.Execute<IPointerClickHandler>(slots[index].Slot, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                yield return Frames(2);
            }

            var ok = OkButtonOf(window);
            if (ok != null) ok.onClick.Invoke();
            yield return Frames(2);
            if (FindWindow() != null) failures.Add($"{card}: {count} cards could not be chosen (window still open after OK)");
        }

        /// <summary>The cards-window opened by CardSelector: a DisplayCards with an OkButton in its window.</summary>
        private static Component FindWindow()
        {
            var type = FindType("DisplayCards");
            if (type == null) return null;
            return Object.FindObjectsByType(type, FindObjectsSortMode.None).OfType<Component>()
                .FirstOrDefault(each => each.gameObject.activeInHierarchy && OkButtonOf(each) != null);
        }

        /// <summary>OkButton of the window around a DisplayCards (Container, then two levels up), null when there is none.</summary>
        private static Button OkButtonOf(Component displayCards)
        {
            var parent = displayCards == null ? null : displayCards.transform.parent;
            for (var level = 0; level < 3 && parent != null; level++, parent = parent.parent)
            {
                var ok = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(button => button.name == "OkButton");
                if (ok != null) return ok;
            }

            return null;
        }

        /// <summary>The text of the DescriptionText of the window around a DisplayCards; empty when there is none.</summary>
        private static string WindowTitleOf(Component displayCards)
        {
            var textType = FindType("TMPro.TMP_Text");
            var parent = displayCards == null || textType == null ? null : displayCards.transform.parent;
            for (var level = 0; level < 3 && parent != null; level++, parent = parent.parent)
            {
                var text = parent.GetComponentsInChildren(textType, true).FirstOrDefault(each => each.name == "DescriptionText");
                if (text != null) return Flat(textType.GetProperty("text").GetValue(text) as string ?? "").Trim();
            }

            return "";
        }

        private static List<(GameObject Slot, object Card)> Slots(Component displayCards)
        {
            var slots = new List<(GameObject, object)>();
            var displayType = FindType("CardDisplay");
            foreach (Transform child in displayCards.transform)
            {
                if (!child.gameObject.activeSelf) continue;
                var display = child.GetComponent(displayType);
                if (display == null) continue;
                slots.Add((child.gameObject, displayType.GetProperty("InGameCard").GetValue(display)));
            }

            return slots;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Checks
        // ------------------------------------------------------------------------------------------------------------

        private void CheckCount(string moment, bool playerOne, string label, string list, int expected, List<string> failures)
        {
            var found = ListOf(SideOf(playerOne), list).Count;
            if (found != expected) failures.Add($"{moment}: {label} of {Side(playerOne)} {found}, expected {expected}");
        }

        private static void CheckStat(string moment, object invocation, string stat, float expected, List<string> failures)
        {
            var found = StatOf(invocation, stat == "attack" ? "GetCurrentAttack" : "GetCurrentDefense");
            if (!Mathf.Approximately(found, expected))
                failures.Add($"{moment}: {TitleOf(invocation)}: {stat} {Format(found)}, expected {Format(expected)}");
        }

        private static void CheckFamilies(string moment, object invocation, string[] expected, List<string> failures)
        {
            var value = invocation.GetType().GetProperty("Families")?.GetValue(invocation) as IEnumerable;
            var found = value == null ? new string[0] : value.Cast<object>().Select(each => each?.ToString() ?? "(null)").ToArray();
            if (!found.SequenceEqual(expected))
                failures.Add($"{moment}: {TitleOf(invocation)}: families [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
        }

        private void CheckLife(string moment, bool playerOne, float expected, List<string> failures)
        {
            var found = LifeOf(playerOne);
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: life of {Side(playerOne)} {Format(found)}, expected {Format(expected)}");
        }

        /// <summary>The effect card is in the yellow bin of its owner and no longer among the effect cards.</summary>
        private void CheckLeft(string name, object card, bool playerOne, List<string> failures)
        {
            var side = SideOf(playerOne);
            if (!ListOf(side, "YellowCards").Contains(card)) failures.Add($"{name}: not in the yellow bin of {Side(playerOne)}");
            if (ListOf(side, "EffectCards").Contains(card)) failures.Add($"{name}: still in the effect cards of {Side(playerOne)}");
        }

        private static void FailIfAny(List<string> failures)
        {
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------------------------------------------------

        private static IEnumerator Frames(int count)
        {
            for (var frame = 0; frame < count; frame++) yield return null;
        }

        /// <summary>Waits until the condition holds or the time is up, then two more frames.</summary>
        private static IEnumerator WaitUntil(Func<bool> condition, float seconds)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < until) yield return null;
            yield return Frames(2);
        }

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            for (var frame = 0; frame < 30; frame++) yield return null;
        }

        /// <summary>Clicks the button that shows this label, as a tap does; _clicked tells whether there was one.</summary>
        private IEnumerator Click(string label)
        {
            var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                    .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() == label));
            _clicked = button != null;
            if (button == null) yield break;
            button.onClick.Invoke();
            yield return new WaitForSeconds(1f);
        }

        /// <summary>Presses the button of the scene that calls NextRound; false when there is none.</summary>
        private static bool PressNextRound()
        {
            var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.interactable && Enumerable
                    .Range(0, each.onClick.GetPersistentEventCount())
                    .Any(index => each.onClick.GetPersistentMethodName(index) == "NextRound"));
            if (button == null) return false;
            button.onClick.Invoke();
            return true;
        }

        /// <summary>The text of the private roundText of RoundDisplayManager; empty when there is none.</summary>
        private static string RoundText()
        {
            var managerType = FindType("RoundDisplayManager");
            var manager = managerType == null ? null : Object.FindFirstObjectByType(managerType);
            var label = manager == null ? null : managerType.GetField("roundText", AnyInstance)?.GetValue(manager);
            return (label?.GetType().GetProperty("text")?.GetValue(label) as string)?.Trim() ?? "";
        }

        private static object Resolve(object container, Type type)
        {
            // Resolve(Type) of the container, with the optional key of the latest VContainer left out.
            var resolve = container.GetType().GetInterfaces().Concat(new[] { container.GetType() })
                .SelectMany(each => each.GetMethods(AnyInstance))
                .FirstOrDefault(method => method.Name.EndsWith("Resolve", StringComparison.Ordinal)
                    && method.GetParameters().Length > 0 && method.GetParameters()[0].ParameterType == typeof(Type)
                    && method.GetParameters().Skip(1).All(parameter => parameter.IsOptional));
            if (resolve != null)
            {
                var arguments = resolve.GetParameters().Select(parameter => parameter.IsOptional ? Type.Missing : type).ToArray();
                return resolve.Invoke(container, arguments);
            }

            // Otherwise the extension Resolve<T>(this IObjectResolver).
            var extension = FindType("VContainer.ObjectResolverExtensions").GetMethods()
                .First(method => method.Name == "Resolve" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1);
            return extension.MakeGenericMethod(type).Invoke(null, new[] { container });
        }

        /// <summary>Calls a method of an interface on an object of the game; null when the call fails.</summary>
        private static object Call(Type interfaceType, object target, string method, params object[] arguments)
        {
            try
            {
                return interfaceType.GetMethod(method).Invoke(target, arguments);
            }
            catch (TargetInvocationException)
            {
                return null;
            }
        }

        /// <summary>A public collection field of PlayerCards (HandCards, Deck, InvocationCards, EffectCards, YellowCards).</summary>
        private static IList ListOf(object side, string field) => (IList)side.GetType().GetField(field).GetValue(side);

        private object SideOf(bool playerOne) => playerOne ? _game.PlayerOne : _game.PlayerTwo;

        private float LifeOf(bool playerOne)
        {
            var status = playerOne ? _game.StatusOne : _game.StatusTwo;
            return (float)status.GetType().GetMethod("GetCurrentHealth").Invoke(status, null);
        }

        private static float StatOf(object invocation, string getter) => (float)invocation.GetType().GetMethod(getter).Invoke(invocation, null);

        private static string TitleOf(object card) => card == null ? "" : card.GetType().GetProperty("Title")?.GetValue(card) as string ?? "";

        private static string Side(bool playerOne) => playerOne ? "player one" : "player two";

        private static string Format(float value) => value.ToString(CultureInfo.InvariantCulture);

        private static bool Named(Object card, string name) => Flat(card.name) == Flat(name);

        /// <summary>Composed form, every kind of space (non-breaking ones too) read as a plain one.</summary>
        private static string Flat(string text) =>
            new string(text.Normalize(System.Text.NormalizationForm.FormC).Select(letter => char.IsWhiteSpace(letter) ? ' ' : letter).ToArray());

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
