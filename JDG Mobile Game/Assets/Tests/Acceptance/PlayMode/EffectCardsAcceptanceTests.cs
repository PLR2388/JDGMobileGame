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
    /// F58: the effect cards do what their text says. The game is entered through its menu (two players, random decks),
    /// the cards are put on the board the way the game puts them (the card factory and the card placement service of the
    /// scene), an effect card is looked at (the event a tap on a card publishes) and put down (the method the button
    /// "Poser la carte" calls). Game types are reached by reflection, by type name, so that this file compiles before
    /// the feature exists.
    /// </summary>
    [TestFixture]
    public class EffectCardsAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const float WindowTimeoutSeconds = 10f;
        private const int MaxNextRoundPresses = 4;
        private const int MaxTurnPresses = 6;
        private const string PosePhase = "Phase de pose";
        private const string TortureNinja = "Torture Ninja";
        private const string BolossageGratuit = "Bolossage gratuit";
        private const string Squalala = "Squalala !";
        private const string Incendie = "Incendie";
        private const string Feuille = "Feuille";
        private const string MauvaisDoublage = "Mauvais doublage";
        private const string Fantome = "Fantôme De Japonaise";
        private const string JeuPourri = "Jeu pourri";
        private const string LeJapon = "Le Japon";
        private const string ZozanKebab = "Zozan Kebab";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PlacementType, PoolType, BusType;
            public object Factory, Placement, Pool, Bus, State;
            public object PlayerOne, PlayerTwo, StatusOne, StatusTwo, Menu, OwnerOne, OwnerTwo;
            public Transform Canvas;
            public Object[] Assets;
        }

        private Game _game;
        private bool _clicked;
        private object _card;
        private Component _window;
        private bool _turnReached;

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
        // F58.1
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f58_1_PutCardButton_IsOfferedOnlyWhenTheEffectCanBePlayed()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                // Torture Ninja against an opponent who holds 3 cards: offered.
                SetHand(_game.PlayerTwo, 3);
                SetHand(_game.PlayerOne, 1);
                yield return LookAtNewEffectCard(TortureNinja, failures);
                CheckOffered("Torture Ninja, opponent hand 3", true, failures);

                // Torture Ninja against an opponent who holds nothing: greyed.
                SetHand(_game.PlayerTwo, 0);
                SetHand(_game.PlayerOne, 1);
                yield return LookAtNewEffectCard(TortureNinja, failures);
                CheckOffered("Torture Ninja, opponent hand 0", false, failures);

                // Feuille with another card in the hand and a Fantôme De Japonaise of player one on the boards: offered.
                var own = Obtain("Invocation", Fantome, true, failures);
                if (own == null || !PlaceInvocation(own)) failures.Add($"{Fantome}: not placed");
                SetHand(_game.PlayerOne, 1);
                yield return LookAtNewEffectCard(Feuille, failures);
                CheckOffered("Feuille, a card on the board of player one only", true, failures);

                // Feuille alone in the hand, a Fantôme De Japonaise of player two on its board: greyed.
                var other = Obtain("Invocation", Fantome, false, failures);
                if (other == null) failures.Add($"{Fantome}: not placed");
                else ListOf(_game.PlayerTwo, "InvocationCards").Add(other);
                SetHand(_game.PlayerOne, 0);
                yield return LookAtNewEffectCard(Feuille, failures);
                CheckOffered("Feuille, alone in the hand", false, failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F58.2
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f58_2_TortureNinja_Takes1StarPerCardOfTheOpponentHand_Once()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                SetHand(_game.PlayerTwo, 5);
                yield return PutDown(TortureNinja, failures);
                if (_card != null)
                {
                    CheckLife($"{TortureNinja} put down", false, 25f, failures);
                    var torture = _card;
                    yield return GoToPlayerTwoTurn(failures);
                    if (_turnReached)
                    {
                        CheckLife("start of the turn of player two", false, 25f, failures);
                        CheckLeft(TortureNinja, torture, true, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F58.3
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f58_3_BolossageGratuit_Takes2Point5StarsPerInvocationOfItsOwner()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                for (var index = 0; index < 2; index++)
                {
                    var invocation = Obtain("Invocation", Fantome, true, failures);
                    if (invocation == null || !PlaceInvocation(invocation)) failures.Add($"{Fantome}: not placed");
                }

                yield return PutDown(BolossageGratuit, failures);
                if (_card != null)
                {
                    CheckLife($"{BolossageGratuit} put down", false, 25f, failures);
                    var bolossage = _card;
                    yield return GoToPlayerTwoTurn(failures);
                    if (_turnReached)
                    {
                        CheckLife("start of the turn of player two", false, 25f, failures);
                        CheckLeft(BolossageGratuit, bolossage, true, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F58.4
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f58_4_Squalala_SendsTheChosenOpponentInvocationToTheYellowBin()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var own = Obtain("Invocation", JeuPourri, true, failures);
                if (own == null || !PlaceInvocation(own)) failures.Add($"{JeuPourri}: not placed");

                var target = Obtain("Invocation", Fantome, false, failures);
                if (target == null) failures.Add($"{Fantome}: not placed");
                else ListOf(_game.PlayerTwo, "InvocationCards").Add(target);
                yield return Frames(2);

                yield return PutDown(Squalala, failures);
                if (_card != null && target != null)
                {
                    yield return WaitForWindow(Squalala, failures);
                    if (_window != null)
                    {
                        var title = TitleOf(target);
                        CheckWindow(Squalala, new List<string> { title }, failures);
                        yield return Choose(Squalala, title, failures);
                        if (!ListOf(_game.PlayerTwo, "YellowCards").Contains(target)) failures.Add($"{title}: not in the yellow bin of player two");
                        if (ListOf(_game.PlayerTwo, "InvocationCards").Contains(target)) failures.Add($"{title}: still in the invocations of player two");
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f58_4_Incendie_CostsItsOwner7Point5StarsAndDestroysTheChosenFieldCard()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var own = Obtain("Field", LeJapon, true, failures);
                if (own != null) ListOf(_game.PlayerOne, "HandCards").Add(own);
                var placed = own != null && Call(_game.PlacementType, _game.Placement, "PlaceFieldCard", own) is true;
                if (!placed) failures.Add($"{LeJapon}: not placed");

                var theirs = Obtain("Field", ZozanKebab, false, failures);
                if (theirs == null) failures.Add($"{ZozanKebab}: not placed");
                else _game.PlayerTwo.GetType().GetProperty("FieldCard").SetValue(_game.PlayerTwo, theirs);
                yield return Frames(2);

                yield return PutDown(Incendie, failures);
                if (_card != null && own != null && theirs != null)
                {
                    yield return WaitForWindow(Incendie, failures);
                    if (_window != null)
                    {
                        CheckWindow(Incendie, new List<string> { TitleOf(own), TitleOf(theirs) }, failures);
                        yield return Choose(Incendie, TitleOf(theirs), failures);

                        var fieldTwo = _game.PlayerTwo.GetType().GetProperty("FieldCard").GetValue(_game.PlayerTwo);
                        if (fieldTwo != null) failures.Add($"field card of player two: {TitleOf(fieldTwo)}, expected none");
                        if (!ListOf(_game.PlayerTwo, "YellowCards").Contains(theirs)) failures.Add($"{TitleOf(theirs)}: not in the yellow bin of player two");

                        var fieldOne = _game.PlayerOne.GetType().GetProperty("FieldCard").GetValue(_game.PlayerOne);
                        if (!ReferenceEquals(fieldOne, own)) failures.Add($"field card of player one: {(fieldOne == null ? "none" : TitleOf(fieldOne))}, expected {TitleOf(own)}");

                        CheckLife($"{Incendie} put down", true, 22.5f, failures);
                        CheckLife($"{Incendie} put down", false, 30f, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F58.5
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f58_5_MauvaisDoublage_SwapsAttackAndDefenseForTheTurn()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var invocation = Obtain("Invocation", JeuPourri, true, failures);
                if (invocation == null || !PlaceInvocation(invocation)) failures.Add($"{JeuPourri}: not placed");
                yield return Frames(2);

                yield return PutDown(MauvaisDoublage, failures);
                if (_card != null && invocation != null)
                {
                    var doublage = _card;
                    var title = TitleOf(invocation);
                    CheckStat($"{MauvaisDoublage} put down", invocation, title, "attack", "GetCurrentAttack", 3.5f, failures);
                    CheckStat($"{MauvaisDoublage} put down", invocation, title, "defence", "GetCurrentDefense", 1.5f, failures);

                    yield return GoToPlayerTwoTurn(failures);
                    if (_turnReached)
                    {
                        CheckStat("start of the turn of player two", invocation, title, "attack", "GetCurrentAttack", 1.5f, failures);
                        CheckStat("start of the turn of player two", invocation, title, "defence", "GetCurrentDefense", 3.5f, failures);
                        CheckLeft(MauvaisDoublage, doublage, true, failures);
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
                game.Factory = Resolve(game.Container, game.FactoryType);
                game.Placement = Resolve(game.Container, game.PlacementType);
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
        // Board setup
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A card of the asset for a side. A twin of the same title in the deck of that side is taken out of the deck and
        /// used instead (the card pool is made of the deck cards); the card is then seen by the card pool the way a
        /// card of the game is, so that a choice window can show it.
        /// </summary>
        private object Obtain(string kind, string assetName, bool playerOne, List<string> failures)
        {
            var asset = _game.Assets.FirstOrDefault(each => Named(each, assetName));
            if (asset == null)
            {
                failures.Add($"Cards: {assetName} not found by Resources.LoadAll(\"Cards\")");
                return null;
            }

            var side = playerOne ? _game.PlayerOne : _game.PlayerTwo;
            var created = Call(_game.FactoryType, _game.Factory, $"Create{kind}Card", asset, playerOne ? _game.OwnerOne : _game.OwnerTwo);
            if (created == null) return null;

            var card = created;
            var deck = ListOf(side, "Deck");
            var title = TitleOf(created);
            var twin = deck.Cast<object>().FirstOrDefault(each => each != null && each.GetType() == created.GetType() && TitleOf(each) == title);
            if (twin != null)
            {
                deck.Remove(twin);
                card = twin;
            }

            if (kind != "Effect") ShowInPool(card);  // an effect card is never listed in a window of these tests
            return card;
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

        private bool PlaceInvocation(object card)
        {
            ListOf(_game.PlayerOne, "HandCards").Add(card);
            return Call(_game.PlacementType, _game.Placement, "PlaceInvocationCard", card, _game.Canvas) is true;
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

        // ------------------------------------------------------------------------------------------------------------
        // Gestures
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>A new effect card in the hand of player one, looked at as a tap on it does; _card is it, null when it could not be made.</summary>
        private IEnumerator LookAtNewEffectCard(string name, List<string> failures)
        {
            _card = null;
            var card = Obtain("Effect", name, true, failures);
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

        /// <summary>A new effect card is looked at, then put down as the button does; _card is it, null when it was not placed.</summary>
        private IEnumerator PutDown(string name, List<string> failures)
        {
            yield return LookAtNewEffectCard(name, failures);
            if (_card == null) yield break;

            var card = _card;
            _card = null;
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
            if (!ListOf(_game.PlayerOne, "EffectCards").Contains(card))
            {
                failures.Add(error == null ? $"{name}: not placed" : $"{name}: not placed ({error})");
                yield break;
            }

            _card = card;
        }

        /// <summary>Presses "Suivant" until it is the turn of player two; _turnReached tells whether it is.</summary>
        private IEnumerator GoToPlayerTwoTurn(List<string> failures)
        {
            _turnReached = false;
            var presses = 0;
            var attempts = 0;
            while (!IsPlayerTwoTurn() && presses < MaxTurnPresses && attempts < 3 * MaxTurnPresses)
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

            if (!IsPlayerTwoTurn())
            {
                failures.Add($"turn of player two: not reached after {MaxTurnPresses} presses");
                yield break;
            }

            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (RoundText() != PosePhase && Time.realtimeSinceStartup < until) yield return null;
            yield return Frames(2);
            _turnReached = true;
        }

        private bool IsPlayerTwoTurn()
        {
            var playerIdType = FindType("JDG.Domain.ValueObjects.PlayerId");
            var current = _game.State.GetType().GetProperty("CurrentPlayer").GetValue(_game.State);
            return current.Equals(playerIdType.GetProperty("Player2").GetValue(null));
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

        private void CheckWindow(string card, List<string> expected, List<string> failures)
        {
            var found = Slots(_window).Select(slot => slot.Title).ToList();
            var sameCards = found.OrderBy(title => title, StringComparer.Ordinal).SequenceEqual(expected.OrderBy(title => title, StringComparer.Ordinal));
            if (!sameCards) failures.Add($"{card}: window lists [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
        }

        /// <summary>Taps the slot of the card titled so and presses OkButton of the window.</summary>
        private IEnumerator Choose(string card, string title, List<string> failures)
        {
            var window = _window;
            var slot = Slots(window).Where(each => each.Title == title).Select(each => each.Slot).FirstOrDefault();
            if (slot == null) yield break;  // CheckWindow told it

            ExecuteEvents.Execute<IPointerClickHandler>(slot, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            yield return Frames(2);
            var ok = OkButtonOf(window);
            if (ok != null) ok.onClick.Invoke();
            yield return Frames(2);
            if (FindWindow() != null) failures.Add($"{card}: {title} could not be chosen (window still open after OK)");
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

        private static List<(GameObject Slot, string Title)> Slots(Component displayCards)
        {
            var slots = new List<(GameObject, string)>();
            var displayType = FindType("CardDisplay");
            foreach (Transform child in displayCards.transform)
            {
                if (!child.gameObject.activeSelf) continue;
                var display = child.GetComponent(displayType);
                if (display == null) continue;
                slots.Add((child.gameObject, TitleOf(displayType.GetProperty("InGameCard").GetValue(display))));
            }

            return slots;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Checks
        // ------------------------------------------------------------------------------------------------------------

        private void CheckOffered(string label, bool expectedOffered, List<string> failures)
        {
            var button = _game.Menu.GetType().GetField("putCardButton")?.GetValue(_game.Menu) as Button;
            var offered = button != null && button.interactable;
            if (offered && !expectedOffered) failures.Add($"{label}: \"Poser la carte\" offered, expected greyed");
            if (!offered && expectedOffered) failures.Add($"{label}: \"Poser la carte\" greyed, expected offered");
        }

        private void CheckLife(string moment, bool playerOne, float expected, List<string> failures)
        {
            var status = playerOne ? _game.StatusOne : _game.StatusTwo;
            var found = (float)status.GetType().GetMethod("GetCurrentHealth").Invoke(status, null);
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: life of {Side(playerOne)} {Format(found)}, expected {Format(expected)}");
        }

        private static void CheckStat(string moment, object invocation, string title, string stat, string getter, float expected, List<string> failures)
        {
            var found = (float)invocation.GetType().GetMethod(getter).Invoke(invocation, null);
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: {title}: {stat} {Format(found)}, expected {Format(expected)}");
        }

        /// <summary>The effect card is in the yellow bin of its owner and no longer among the effect cards.</summary>
        private void CheckLeft(string name, object card, bool playerOne, List<string> failures)
        {
            var side = playerOne ? _game.PlayerOne : _game.PlayerTwo;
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
