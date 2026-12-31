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
    /// F68: a card that cannot stay on the board without another card (Alpha Man, Tentacules, L'homme-banane,
    /// Starlight Unicorn, La Petite Fille, Moïse, La Mort) stays until the turn in progress ends when what it needs is
    /// gone, and goes to the yellow bin when that turn ends. The game is entered through its menu (two players, random
    /// decks); a card is put on the board by adding it to the invocations of a side, and it leaves the way F60 makes
    /// it leave. Player two puts Squalala ! down as the menu does (the click on the card, then "ClickPutCard"), the
    /// turns pass with the button that calls NextRound. Game types are reached by reflection, by type name, so that this
    /// file compiles before the feature exists.
    /// Each test holds the "stays" checks of its criterion (what already holds on the branch) and the "leaves" checks
    /// (what does not hold yet): the first fail as soon as the card goes before the end of the turn, the second as long
    /// as it is still on the board when the next turn starts.
    /// </summary>
    [TestFixture]
    public class CardsThatCannotStayAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const float WindowTimeoutSeconds = 10f;
        private const int MaxNextRoundPresses = 4;
        private const int MaxTurnPresses = 6;
        private const int YellowBinForLaMort = 10;
        private const string PosePhase = "Phase de pose";
        private const string Squalala = "Squalala !";
        private const string AlphaMan = "Alpha Man";
        private const string BenzaieJeune = "Benzaie jeune";
        private const string Benzaie = "Benzaie";
        private const string Fantome = "Fantôme De Japonaise";
        private const string ClicheRaciste = "Cliché Raciste";
        private const string Tentacules = "Tentacules";
        private const string LaMort = "La Mort";
        private const string HommeBanane = "L'homme-banane";
        private const string CaptainUrssaf = "Captain URSSAF";
        private const string StarlightUnicorn = "Starlight Unicorn";
        private const string Granolax = "Granolax";
        private const string MechaGranolax = "Mecha-Granolax";
        private const string LaPetiteFille = "La Petite Fille";
        private const string Moise = "Moïse, le plus grand de tous les hébreux";
        private const string JoueurDuGrenier = "Joueur Du Grenier";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PoolType, BusType;
            public object Factory, Pool, Bus, State, Menu;
            public object PlayerOne, PlayerTwo, OwnerOne, OwnerTwo;
            public Object[] Assets;
        }

        private Game _game;
        private bool _clicked;
        private bool _turnReached;
        private object _card;
        private Component _window;

        [SetUp]
        public void SetUp()
        {
            // Only the state of the game is judged: the noise the legacy code logs is not what these tests are about.
            LogAssert.ignoreFailingMessages = true;
            _game = null;
            _card = null;
            _window = null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // F68.1
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// R1, R4 (guard, holds before the fix): Alpha Man stays on the board until the turn ends, whether Benzaie jeune
        /// is sacrificed in the turn of its own player (A) or destroyed by Squalala ! of player two (B). Only the "stays"
        /// checks are made here: where Alpha Man goes when the turn ends is the business of the other tests.
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator test_f68_1_AlphaMan_StaysUntilTheTurnEnds_WhenBenzaieJeuneLeaves()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                // A: turn 1 of player one, Benzaie jeune is sacrificed.
                yield return PutOnSide(BenzaieJeune, failures);
                var benzaieA = _card;
                yield return PutOnSide(AlphaMan, failures);
                var alphaA = _card;
                if (benzaieA != null)
                {
                    yield return Leave(benzaieA);
                    CheckStays($"{BenzaieJeune} left", alphaA, failures);
                    yield return RestOfTurn(true, "turn 1 of player one", moment => CheckStays(moment, alphaA, failures), failures);
                }

                // B: turn 1 of player two, Squalala ! destroys Benzaie jeune.
                yield return GoToTurn(false, failures);
                if (_turnReached)
                {
                    yield return PutOnSide(BenzaieJeune, failures);
                    var benzaieB = _card;
                    yield return PutOnSide(AlphaMan, failures);
                    var alphaB = _card;
                    if (benzaieB != null)
                    {
                        yield return PlayerTwoPutsDownSqualala(benzaieB, failures);
                        CheckHolds("Squalala ! put down", "YellowCards", "yellow bin", benzaieB, true, failures);
                        CheckStays("Squalala ! put down", alphaB, failures);
                        yield return RestOfTurn(false, "turn 1 of player two", moment => CheckStays(moment, alphaB, failures), failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        /// <summary>
        /// R2, R3: Squalala ! of player two destroys Benzaie jeune. When that turn ends, Alpha Man is in the yellow bin
        /// of player one and no longer on its board: it is gone when the turn of player one starts.
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator test_f68_1_AlphaMan_LeavesWhenTheTurnOfSqualalaEnds()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutOnSide(BenzaieJeune, failures);
                var benzaie = _card;
                yield return PutOnSide(AlphaMan, failures);
                var alpha = _card;

                yield return GoToTurn(false, failures);
                if (_turnReached && benzaie != null)
                {
                    yield return PlayerTwoPutsDownSqualala(benzaie, failures);
                    CheckHolds("Squalala ! put down", "YellowCards", "yellow bin", benzaie, true, failures);

                    yield return RestOfTurn(false, "turn 1 of player two", moment => { }, failures);
                    if (_turnReached) CheckLeft("start of turn 2 of player one", alpha, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F68.2
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// R4, R5: Benzaie jeune is sacrificed during the turn of player one. Alpha Man stays on the board until that
        /// turn ends, then is in the yellow bin.
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f68_2_AlphaMan_LeavesWhenTheTurnOfItsPlayerEnds_AfterBenzaieJeuneIsSacrificed()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutOnSide(BenzaieJeune, failures);
                var benzaie = _card;
                yield return PutOnSide(AlphaMan, failures);
                var alpha = _card;

                if (benzaie != null)
                {
                    yield return Leave(benzaie);
                    CheckStays($"{BenzaieJeune} left", alpha, failures);

                    yield return RestOfTurn(true, "turn 1 of player one", moment => CheckStays(moment, alpha, failures), failures);
                    if (_turnReached) CheckLeft("start of turn 1 of player two", alpha, failures);
                }
            }

            FailIfAny(failures);
        }

        /// <summary>
        /// R4, R6: Benzaie jeune goes back to the hand during the turn of player one. Alpha Man stays on the board until
        /// that turn ends, then is in the yellow bin.
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f68_2_AlphaMan_LeavesWhenTheTurnOfItsPlayerEnds_AfterBenzaieJeuneGoesBackToTheHand()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutOnSide(BenzaieJeune, failures);
                var benzaie = _card;
                yield return PutOnSide(AlphaMan, failures);
                var alpha = _card;

                if (benzaie != null)
                {
                    yield return BackToTheHand(benzaie);
                    var moment = $"{BenzaieJeune} went back to the hand";
                    CheckHolds(moment, "HandCards", "hand", benzaie, true, failures);
                    CheckStays(moment, alpha, failures);

                    yield return RestOfTurn(true, "turn 1 of player one", each => CheckStays(each, alpha, failures), failures);
                    if (_turnReached) CheckLeft("start of turn 1 of player two", alpha, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F68.3
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// R7 to R12: each of the six other cards goes to the yellow bin when the turn ends in which what it needs left.
        /// Round A: Tentacules and La Mort. Round B: L'homme-banane and Starlight Unicorn. Round C: La Petite Fille and Moïse.
        /// </summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator test_f68_3_EachOtherCardThatCannotStay_LeavesWhenTheTurnEnds()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                // Round A, turn 1 of player one: the only other Japan card leaves, the yellow bin holds 1 invocation.
                yield return Round(new[] { Tentacules, Fantome, LaMort }, new[] { Fantome }, new[] { Tentacules, LaMort },
                    false, "start of turn 1 of player two", failures);

                // Round B, turn 1 of player two: the last other Comics leaves, Granolax leaves.
                if (_turnReached)
                {
                    yield return Round(new[] { HommeBanane, CaptainUrssaf, StarlightUnicorn, Granolax }, new[] { CaptainUrssaf, Granolax },
                        new[] { HommeBanane, StarlightUnicorn }, true, "start of turn 2 of player one", failures);
                }

                // Round C, turn 2 of player one: Joueur Du Grenier, the only other Human, leaves.
                if (_turnReached)
                {
                    yield return Round(new[] { LaPetiteFille, Moise, JoueurDuGrenier }, new[] { JoueurDuGrenier },
                        new[] { LaPetiteFille, Moise }, false, "start of turn 2 of player two", failures);
                }
            }

            FailIfAny(failures);
        }

        /// <summary>
        /// R13 (guard, holds before the fix): the cards whose need is met stay when a turn ends: Alpha Man with Benzaie,
        /// Tentacules with Cliché Raciste, La Mort with 10 invocations in the yellow bin, and (R14) Starlight Unicorn with
        /// Mecha-Granolax.
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator test_f68_3_CardsWhoseNeedIsMet_StayWhenTheTurnEnds()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var needMet = new List<object>();
                foreach (var name in new[] { Benzaie, AlphaMan, ClicheRaciste, Tentacules })
                {
                    yield return PutOnSide(name, failures);
                    needMet.Add(_card);
                }

                yield return GoToTurn(false, failures);
                if (_turnReached)
                {
                    foreach (var card in needMet) CheckStays("start of turn 1 of player two", card, failures);

                    foreach (var card in needMet.Where(each => each != null).ToList()) yield return Leave(card);
                    yield return FillYellowBin(YellowBinForLaMort, failures);
                    yield return PutOnSide(LaMort, failures);
                    var laMort = _card;
                    yield return PutOnSide(StarlightUnicorn, failures);
                    var unicorn = _card;
                    yield return PutOnSide(MechaGranolax, failures);
                    var mecha = _card;

                    yield return GoToTurn(true, failures);
                    if (_turnReached)
                    {
                        CheckStays("start of turn 2 of player one", laMort, failures);
                        CheckStays("start of turn 2 of player one", unicorn, failures);
                        CheckStays("start of turn 2 of player one", mecha, failures);
                    }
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
                yield return WaitForStableScene("MainScreen");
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
                if (!Bind(game, failures)) yield break;

                _game = game;
                if (!IsTurnOf(true))
                {
                    yield return GoToTurn(true, failures);  // every test starts in turn 1 of player one
                    if (!_turnReached) _game = null;
                }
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
                game.PoolType = FindType("ICardPoolService");
                game.BusType = FindType("JDG.Application.IEventBus");
                game.Factory = Resolve(game.Container, game.FactoryType);
                game.Pool = Resolve(game.Container, game.PoolType);
                game.Bus = Resolve(game.Container, game.BusType);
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
            var menuType = FindType("InGameMenuScript");
            game.Menu = menuType == null ? null : Object.FindFirstObjectByType(menuType);
            if (game.PlayerOne == null || game.PlayerTwo == null || game.Menu == null)
            {
                failures.Add("Game: no GameSceneScope (the players or the menu of the scene were not found)");
                return false;
            }

            game.Assets = Resources.LoadAll<ScriptableObject>("Cards");
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Board setup and gestures
        // ------------------------------------------------------------------------------------------------------------

        private object SideOf(bool playerOne) => playerOne ? _game.PlayerOne : _game.PlayerTwo;

        /// <summary>A new card of an asset for a side; null (and a failure) when it cannot be made.</summary>
        private object NewCard(string kind, string assetName, bool playerOne, List<string> failures)
        {
            var asset = _game.Assets.FirstOrDefault(each => Named(each, assetName));
            if (asset == null)
            {
                var missing = $"Cards: {assetName} not found by Resources.LoadAll(\"Cards\")";
                if (!failures.Contains(missing)) failures.Add(missing);
                return null;
            }

            var created = Call(_game.FactoryType, _game.Factory, $"Create{kind}Card", asset, playerOne ? _game.OwnerOne : _game.OwnerTwo);
            if (created == null) failures.Add($"{assetName}: not placed");
            return created;
        }

        /// <summary>Makes the pooled object of a card show this very card, so that a choice window lists it.</summary>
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

        /// <summary>
        /// A new invocation put on the side of player one: created for player one and added to its invocations. No put-down
        /// rule runs, so no question is asked. _card is it, null when it was not made. A twin of the same title in the pile
        /// is used instead when there is one (the card pool is made of the cards of the piles), so that a window can list it.
        /// </summary>
        private IEnumerator PutOnSide(string name, List<string> failures)
        {
            _card = null;
            var card = NewCard("Invocation", name, true, failures);
            if (card == null) yield break;

            var deck = ListOf(_game.PlayerOne, "Deck");
            var title = TitleOf(card);
            var twin = deck.Cast<object>().FirstOrDefault(each => each != null && each.GetType() == card.GetType() && TitleOf(each) == title);
            if (twin != null)
            {
                deck.Remove(twin);
                card = twin;
            }

            ListOf(_game.PlayerOne, "InvocationCards").Add(card);
            yield return Frames(2);
            _card = card;
        }

        /// <summary>An invocation of player one leaves the board (sacrificed): out of its invocations, into its yellow bin.</summary>
        private IEnumerator Leave(object invocation)
        {
            ListOf(_game.PlayerOne, "InvocationCards").Remove(invocation);
            ListOf(_game.PlayerOne, "YellowCards").Add(invocation);
            yield return Frames(2);
        }

        /// <summary>An invocation of player one goes back to the hand: out of its invocations, into its hand.</summary>
        private IEnumerator BackToTheHand(object invocation)
        {
            ListOf(_game.PlayerOne, "InvocationCards").Remove(invocation);
            ListOf(_game.PlayerOne, "HandCards").Add(invocation);
            yield return Frames(2);
        }

        /// <summary>Invocations (Fantôme De Japonaise) are added to the yellow bin of player one until it holds that many.</summary>
        private IEnumerator FillYellowBin(int count, List<string> failures)
        {
            var invocationType = FindType("InGameInvocationCard");
            var bin = ListOf(_game.PlayerOne, "YellowCards");
            while (invocationType != null && bin.Cast<object>().Count(each => invocationType.IsInstanceOfType(each)) < count)
            {
                var card = NewCard("Invocation", Fantome, true, failures);
                if (card == null) break;
                bin.Add(card);
            }

            yield return Frames(2);
        }

        /// <summary>
        /// Player two, in its turn, puts Squalala ! down as the menu does and chooses the target in the window:
        /// the card is created for player two and added to its hand, clicked on (the event of the game), put down with
        /// ClickPutCard, then the slot of the target is tapped and OkButton pressed.
        /// </summary>
        private IEnumerator PlayerTwoPutsDownSqualala(object target, List<string> failures)
        {
            // The pooled objects the window lists show the cards of player one.
            foreach (var each in ListOf(_game.PlayerOne, "InvocationCards").Cast<object>().ToList()) ShowInPool(each);

            var squalala = NewCard("Effect", Squalala, false, failures);
            if (squalala == null) yield break;

            // A Contre card in the random hand of player one would first ask for an answer to Squalala !
            var hand = ListOf(_game.PlayerOne, "HandCards");
            foreach (var contre in hand.Cast<object>().Where(each => each.GetType().GetProperty("Type").GetValue(each).ToString() == "Contre").ToList())
                hand.Remove(contre);

            ListOf(_game.PlayerTwo, "HandCards").Add(squalala);
            var eventType = FindType("JDG.Domain.Events.InGameCardClickedEvent");
            var clicked = Activator.CreateInstance(eventType);  // a struct: the box is filled, then published
            eventType.GetField("Card").SetValue(clicked, squalala);
            var publish = _game.BusType.GetMethods().First(method => method.Name == "Publish" && method.IsGenericMethodDefinition);
            publish.MakeGenericMethod(eventType).Invoke(_game.Bus, new[] { clicked });
            yield return Frames(2);

            string error = null;
            try
            {
                _game.Menu.GetType().GetMethod("ClickPutCard").Invoke(_game.Menu, null);
            }
            catch (TargetInvocationException raised)
            {
                error = (raised.InnerException ?? raised).Message;
            }

            yield return Frames(2);
            if (error != null) failures.Add($"{Squalala}: not placed ({error})");

            _window = null;
            var until = Time.realtimeSinceStartup + WindowTimeoutSeconds;
            while (_window == null && Time.realtimeSinceStartup < until)
            {
                _window = FindWindow();
                if (_window == null) yield return null;
            }

            if (_window == null)
            {
                failures.Add($"{Squalala}: no choice window opened");
                yield break;
            }

            yield return Frames(2);  // the cards of the window start (OnHover sets its state in Start)

            var window = _window;
            var slot = Slots(window).Where(each => ReferenceEquals(each.Card, target)).Select(each => each.Slot).FirstOrDefault();
            if (slot == null)
            {
                failures.Add($"{Squalala}: {TitleOf(target)} could not be chosen (not listed in the window)");
                yield break;
            }

            ExecuteEvents.Execute<IPointerClickHandler>(slot, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            yield return Frames(2);
            var ok = OkButtonOf(window);
            if (ok != null) ok.onClick.Invoke();
            yield return Frames(2);
            if (FindWindow() != null) failures.Add($"{Squalala}: {TitleOf(target)} could not be chosen (window still open after OK)");
        }

        /// <summary>
        /// One round: the cards are put on the side of player one, some of them leave, the turn passes to the next turn
        /// (of player one when nextIsPlayerOne), and the cards that went are looked for in the yellow bin. Every card of
        /// the round still in the invocations then leaves, so that the next round starts with a board without it.
        /// _turnReached tells whether the next turn was reached.
        /// </summary>
        private IEnumerator Round(string[] put, string[] leave, string[] gone, bool nextIsPlayerOne, string moment, List<string> failures)
        {
            _turnReached = false;
            if (IsTurnOf(nextIsPlayerOne))
            {
                // The round must start in the turn before the one it looks at, or no turn would end in it.
                failures.Add($"Game: round of \"{moment}\" does not start in the turn of {Side(!nextIsPlayerOne)}");
                yield break;
            }

            var cards = new Dictionary<string, object>();
            foreach (var name in put)
            {
                yield return PutOnSide(name, failures);
                cards[name] = _card;
            }

            foreach (var name in leave)
            {
                if (cards[name] != null) yield return Leave(cards[name]);
            }

            yield return GoToTurn(nextIsPlayerOne, failures);
            if (_turnReached)
            {
                foreach (var name in gone) CheckLeft(moment, cards[name], failures);
            }

            var reached = _turnReached;
            foreach (var card in cards.Values.Where(each => each != null).ToList())
            {
                if (ListOf(_game.PlayerOne, "InvocationCards").Contains(card)) yield return Leave(card);
            }

            _turnReached = reached;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Turns
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>Presses "Suivant" until it is the pose phase of the player asked; _turnReached tells whether it is.</summary>
        private IEnumerator GoToTurn(bool playerOne, List<string> failures)
        {
            _turnReached = false;
            var presses = 0;
            var attempts = 0;
            while (!(IsTurnOf(playerOne) && RoundText() == PosePhase) && presses < MaxTurnPresses && attempts < 3 * MaxTurnPresses)
            {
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

            if (!IsTurnOf(playerOne))
            {
                failures.Add($"turn of {Side(playerOne)}: not reached after {MaxTurnPresses} presses");
                yield break;
            }

            yield return SettleInPosePhase(playerOne, failures);
        }

        /// <summary>
        /// The rest of the turn of a player: "Suivant" is pressed once at a time. After each press that does not end the
        /// turn, the check runs (its moment is "turn 1 of player two, press 2" for example). It stops at the press that
        /// changes the current player. _turnReached tells whether the next turn is reached, in its pose phase.
        /// </summary>
        private IEnumerator RestOfTurn(bool playerOne, string turn, Action<string> check, List<string> failures)
        {
            _turnReached = false;
            var presses = 0;
            var attempts = 0;
            while (IsTurnOf(playerOne) && presses < MaxTurnPresses && attempts < 3 * MaxTurnPresses)
            {
                attempts++;
                if (!PressNextRound())
                {
                    yield return new WaitForSeconds(0.5f);
                    continue;
                }

                presses++;
                yield return new WaitForSeconds(1f);
                if (IsTurnOf(playerOne)) check($"{turn}, press {presses}");
            }

            if (IsTurnOf(playerOne))
            {
                failures.Add($"turn of {Side(!playerOne)}: not reached after {MaxTurnPresses} presses");
                yield break;
            }

            yield return SettleInPosePhase(!playerOne, failures);
        }

        private IEnumerator SettleInPosePhase(bool playerOne, List<string> failures)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (RoundText() != PosePhase && Time.realtimeSinceStartup < until) yield return null;
            yield return Frames(2);
            _turnReached = RoundText() == PosePhase;
            if (!_turnReached) failures.Add($"turn of {Side(playerOne)}: not reached after {MaxTurnPresses} presses");
        }

        private bool IsTurnOf(bool playerOne)
        {
            var playerIdType = FindType("JDG.Domain.ValueObjects.PlayerId");
            var current = _game.State.GetType().GetProperty("CurrentPlayer").GetValue(_game.State);
            return current.Equals(playerIdType.GetProperty(playerOne ? "Player1" : "Player2").GetValue(null));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Choice window
        // ------------------------------------------------------------------------------------------------------------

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

        /// <summary>The card is (or is not) in a list of player one: HandCards, InvocationCards or YellowCards.</summary>
        private void CheckHolds(string moment, string list, string area, object card, bool expectedIn, List<string> failures)
        {
            if (card == null) return;  // the failure of its making is already told

            var isIn = ListOf(_game.PlayerOne, list).Contains(card);
            var title = TitleOf(card);
            if (expectedIn && !isIn) failures.Add($"{moment}: {title}: not in the {area} of player one");
            if (!expectedIn && isIn) failures.Add($"{moment}: {title}: still in the {area} of player one");
        }

        /// <summary>The card is still on the board of player one.</summary>
        private void CheckStays(string moment, object card, List<string> failures) =>
            CheckHolds(moment, "InvocationCards", "invocations", card, true, failures);

        /// <summary>The card is in the yellow bin of player one and no longer on its board.</summary>
        private void CheckLeft(string moment, object card, List<string> failures)
        {
            CheckHolds(moment, "YellowCards", "yellow bin", card, true, failures);
            CheckHolds(moment, "InvocationCards", "invocations", card, false, failures);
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

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            for (var frame = 0; frame < 30; frame++) yield return null;
        }

        /// <summary>
        /// The persistent scene may send the menu to be loaded more than once (each of its initializers does): the menu is
        /// taken as loaded when the same scene has stayed active for two seconds.
        /// </summary>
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

        /// <summary>Clicks the button that shows this label, as a tap does; _clicked tells whether there was one (waited for 5 s).</summary>
        private IEnumerator Click(string label)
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

        /// <summary>A public collection field of PlayerCards (HandCards, Deck, InvocationCards, YellowCards).</summary>
        private static IList ListOf(object side, string field) => (IList)side.GetType().GetField(field).GetValue(side);

        private static string TitleOf(object card) => card == null ? "" : card.GetType().GetProperty("Title")?.GetValue(card) as string ?? "";

        private static string Side(bool playerOne) => playerOne ? "player one" : "player two";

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
