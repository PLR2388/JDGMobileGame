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
    /// F66: who an invocation may attack. The game is entered through its menu (two players, random decks), the cards are
    /// put on the board the way the game puts them (the card factory and the card placement service of the scene), the
    /// targets are the ones the combat service of the scene builds, an attack is the one it handles, and "Attack" is pressed
    /// through the game loop. Game types are reached by reflection, by type name, so that this file compiles before the
    /// feature exists. The test names hold the token of the criterion they prove (f66_4: the fourth criterion).
    /// </summary>
    [TestFixture]
    public class AttackTargetsAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const float WindowTimeoutSeconds = 10f;
        private const float MessageTimeoutSeconds = 5f;
        private const float SettleSeconds = 3f;
        private const int MaxNextRoundPresses = 4;
        private const int MaxTurnPresses = 6;
        private const string PosePhase = "Phase de pose";
        private const string Fantome = "Fantôme De Japonaise";
        private const string ClicheRaciste = "Cliché Raciste";
        private const string Tentacules = "Tentacules";
        private const string LaPetiteFille = "La Petite Fille";
        private const string JeuPourri = "Jeu pourri";
        private const string BonFlic = "Bon flic";
        private const string Patate = "Patate";
        private const string JeanLouis = "Jean-Louis La Chaussette";
        private const string HypnoBoobs = "Hypno-boobs";
        private const string TurboCradozaure = "Turbo Cradozaure";
        private const string PlayerName = "Player";
        private const string CannotAttackMessage =
            "Cette carte ne peut pas attaquer : aucune invocation de ton adversaire ne peut être attaquée, et ton adversaire ne peut pas être attaqué tant qu'il a une invocation sur le terrain.";
        private const string ProtectorTitle = "Joueur 2 : Choisis l'invocation qui protège Patate";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PlacementType, CombatType, PoolType;
            public object Factory, Placement, Combat, Pool, State, Loop;
            public object PlayerOne, PlayerTwo, StatusOne, StatusTwo, OwnerOne, OwnerTwo;
            public Transform Canvas;
            public Object[] Assets;
        }

        private Game _game;
        private bool _clicked;
        private bool _turnReached;
        private object _card;
        private object _equipment;
        private Component _window;

        [SetUp]
        public void SetUp()
        {
            // Only the state of the game is judged: the noise the legacy code logs is not what these tests are about.
            LogAssert.ignoreFailingMessages = true;
            _game = null;
            _card = null;
            _equipment = null;
            _window = null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // F66.1: a card that must be attacked first is the only target
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_1_ClicheRacisteAndTentacules_OnlyTentaculesIsATarget()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                PutOnSide(NewCard("Invocation", ClicheRaciste, false, failures, false), false);
                PutOnSide(NewCard("Invocation", Tentacules, false, failures, false), false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, true, failures);
                if (_card != null) CheckTargets("Cliché Raciste and Tentacules", _card, new List<string> { Tentacules }, failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F66.2: two cards that must be attacked first: the attacker chooses between them
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_2_TwoCardsThatMustBeAttackedFirst_AreTheOnlyTargets()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                PutOnSide(NewCard("Invocation", ClicheRaciste, false, failures, false), false);
                PutOnSide(NewCard("Invocation", Tentacules, false, failures, false), false);
                PutOnSide(NewCard("Invocation", LaPetiteFille, false, failures, false), false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, true, failures);
                if (_card != null) CheckTargets("two cards attacked first", _card, new List<string> { Tentacules, LaPetiteFille }, failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F66.3: an invocation that may attack directly is offered the card attacked first and the player
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_3_DirectAttacker_IsOfferedTentaculesAndThePlayer()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                PutOnSide(NewCard("Invocation", ClicheRaciste, false, failures, false), false);
                PutOnSide(NewCard("Invocation", Tentacules, false, failures, false), false);
                yield return Frames(2);

                yield return PutEquipped(JeuPourri, TurboCradozaure, true, failures);
                if (_card != null) CheckTargets("Turbo Cradozaure on Jeu pourri", _card, new List<string> { Tentacules, PlayerName }, failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F66.4: a card that cannot be attacked protects its player
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f66_4_HypnoBoobs_ProtectsItsPlayer_WithAMessage()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return GoToTurn(false, "turn of player two", failures);
                var ready = _turnReached;
                if (ready)
                {
                    yield return PutEquipped(Fantome, HypnoBoobs, false, failures);
                    ready = _card != null;
                }

                if (ready)
                {
                    yield return GoToTurn(true, "turn of player one", failures);
                    ready = _turnReached;
                }

                if (ready)
                {
                    yield return PutInvocation(Fantome, true, failures);
                    var attacker = _card;
                    if (attacker != null)
                    {
                        CheckTargets("Hypno-boobs alone", attacker, new List<string>(), failures);

                        PressAttack(attacker, failures);
                        yield return Frames(2);
                        if (FindWindow() != null) failures.Add($"{Fantome}: a choice window opened, expected none");

                        yield return WaitForMessages(CannotAttackMessage);
                        var open = Messages(CannotAttackMessage).Count;
                        if (open == 0) failures.Add($"Attack pressed: no message \"{CannotAttackMessage}\"");
                        else if (open > 1) failures.Add($"Attack pressed: {open} messages \"{CannotAttackMessage}\", expected 1");

                        if (open > 0)
                        {
                            yield return PressOk("Attack pressed", CannotAttackMessage, failures);
                            if (Messages(CannotAttackMessage).Count > 0) failures.Add($"Attack pressed: message \"{CannotAttackMessage}\" still open after OK");
                            CheckNextRoundShown(failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_4_JeanLouisAlone_ProtectsItsPlayer()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                PutOnSide(NewCard("Invocation", JeanLouis, false, failures, false), false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, true, failures);
                if (_card != null) CheckTargets("Jean-Louis La Chaussette alone", _card, new List<string>(), failures);
            }

            FailIfAny(failures);
        }

        /// <summary>Guard: this holds before the feature, and must keep holding.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_4_DirectAttacker_StillAttacksThePlayerBehindJeanLouis()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                PutOnSide(NewCard("Invocation", JeanLouis, false, failures, false), false);
                yield return Frames(2);

                yield return PutEquipped(JeuPourri, TurboCradozaure, true, failures);
                if (_card != null) CheckTargets("Turbo Cradozaure behind Jean-Louis La Chaussette", _card, new List<string> { PlayerName }, failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F66.5: Hypno-boobs stays on the board as the attacker and costs life; Turbo Cradozaure leaves alone
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_5_HypnoBoobs_AttackerStays_AndItsPlayerLosesTheDifference()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var jeuPourri = NewCard("Invocation", JeuPourri, false, failures, false);
                PutOnSide(jeuPourri, false);
                yield return Frames(2);

                yield return PutEquipped(Fantome, HypnoBoobs, true, failures);
                var fantome = _card;
                var hypno = _equipment;
                if (fantome != null)
                {
                    yield return Attack(fantome, jeuPourri);
                    yield return Frames(5);

                    CheckHolds("InvocationCards", "invocations", true, fantome, true, failures);
                    CheckEquipment(fantome, hypno, failures);
                    if (jeuPourri != null) CheckHolds("InvocationCards", "invocations", false, jeuPourri, true, failures);
                    CheckLife("after the attack", true, 29.5f, failures);
                    CheckLife("after the attack", false, 30f, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_5_TurboCradozaure_LeavesAlone_AndNoLifeIsLost()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var jeuPourri = NewCard("Invocation", JeuPourri, false, failures, false);
                PutOnSide(jeuPourri, false);
                yield return Frames(2);

                yield return PutEquipped(Fantome, TurboCradozaure, true, failures);
                var fantome = _card;
                var turbo = _equipment;
                if (fantome != null)
                {
                    yield return Attack(fantome, jeuPourri);
                    yield return Frames(5);

                    CheckHolds("InvocationCards", "invocations", true, fantome, true, failures);
                    CheckEquipment(fantome, null, failures);
                    if (turbo != null) CheckHolds("YellowCards", "yellow bin", true, turbo, true, failures);
                    CheckLife("after the attack", true, 30f, failures);
                    CheckLife("after the attack", false, 30f, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F66.6: Jean-Louis La Chaussette
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_6_JeanLouisAttacker_Stays_AndItsPlayerLosesTheDifference()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var jeuPourri = NewCard("Invocation", JeuPourri, false, failures, false);
                PutOnSide(jeuPourri, false);
                yield return Frames(2);

                yield return PutInvocation(JeanLouis, true, failures);
                var jeanLouis = _card;
                if (jeanLouis != null)
                {
                    yield return Attack(jeanLouis, jeuPourri);
                    yield return Frames(5);

                    CheckHolds("InvocationCards", "invocations", true, jeanLouis, true, failures);
                    CheckLife("after the attack", true, 27.5f, failures);
                    CheckLife("after the attack", false, 30f, failures);
                }
            }

            FailIfAny(failures);
        }

        /// <summary>Guard: this holds before the feature, and must keep holding.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_6_JeanLouisAttacked_CostsNothing()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var jeanLouis = NewCard("Invocation", JeanLouis, false, failures, false);
                PutOnSide(jeanLouis, false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, true, failures);
                var fantome = _card;
                if (fantome != null && jeanLouis != null)
                {
                    yield return Attack(fantome, jeanLouis);
                    yield return Frames(5);

                    CheckHolds("InvocationCards", "invocations", false, jeanLouis, true, failures);
                    CheckLife("after the attack", true, 30f, failures);
                    CheckLife("after the attack", false, 30f, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F66.7: the player of Patate chooses which invocation protects it
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f66_7_Patate_ItsPlayerChoosesItsProtector()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var patate = NewCard("Invocation", Patate, false, failures, false);
                var jeuPourri = NewCard("Invocation", JeuPourri, false, failures, false, true);
                var bonFlic = NewCard("Invocation", BonFlic, false, failures, false, true);
                PutOnSide(patate, false);
                PutOnSide(jeuPourri, false);
                PutOnSide(bonFlic, false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, true, failures);
                var fantome = _card;
                if (fantome != null && patate != null)
                {
                    yield return Attack(fantome, patate);
                    yield return WaitForWindow(Patate, failures);
                    if (_window != null)
                    {
                        CheckWindowTitle(Patate, ProtectorTitle, failures);
                        CheckWindow(Patate, new List<string> { JeuPourri, BonFlic }, failures);
                        yield return Choose(Patate, BonFlic, failures);
                        if (bonFlic != null) yield return WaitUntil(() => !ListOf(_game.PlayerTwo, "InvocationCards").Contains(bonFlic), SettleSeconds);
                        yield return Frames(3);

                        if (bonFlic != null) CheckHolds("YellowCards", "yellow bin", false, bonFlic, true, failures);
                        CheckHolds("YellowCards", "yellow bin", true, fantome, true, failures);
                        CheckHolds("InvocationCards", "invocations", false, patate, true, failures);
                        if (jeuPourri != null) CheckHolds("InvocationCards", "invocations", false, jeuPourri, true, failures);
                        CheckLife("after the attack", true, 30f, failures);
                        CheckLife("after the attack", false, 30f, failures);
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
                if (!Bind(game, failures)) yield break;

                _game = game;
                if (!IsTurnOf(true))
                {
                    yield return GoToTurn(true, "turn of player one", failures);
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
                game.PlacementType = FindType("ICardPlacementService");
                game.CombatType = FindType("JDG.Application.Services.ICombatService");
                game.PoolType = FindType("ICardPoolService");
                game.Factory = Resolve(game.Container, game.FactoryType);
                game.Placement = Resolve(game.Container, game.PlacementType);
                game.Combat = Resolve(game.Container, game.CombatType);
                game.Pool = Resolve(game.Container, game.PoolType);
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

            var loopType = FindType("GameLoop");
            game.Loop = loopType == null ? null : Object.FindFirstObjectByType(loopType);
            if (game.Loop == null)
            {
                failures.Add("Game: no GameLoop");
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
            if (game.PlayerOne == null || game.PlayerTwo == null || game.StatusOne == null || game.StatusTwo == null)
            {
                failures.Add("Game: no GameSceneScope (the players of the scene were not found)");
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

        private object SideOf(bool playerOne) => playerOne ? _game.PlayerOne : _game.PlayerTwo;

        /// <summary>
        /// A new card of an asset for a side, in its hand when told so; null (and a failure) when it cannot be made.
        /// A card a choice window lists is taken from the deck when a twin of the same title is there (the card pool is
        /// made of the deck cards) and is then seen by the card pool the way a card of the game is.
        /// </summary>
        private object NewCard(string kind, string assetName, bool playerOne, List<string> failures, bool toHand, bool forWindow = false)
        {
            var asset = _game.Assets.FirstOrDefault(each => Named(each, assetName));
            if (asset == null)
            {
                failures.Add($"Cards: {assetName} not found by Resources.LoadAll(\"Cards\")");
                return null;
            }

            var created = Call(_game.FactoryType, _game.Factory, $"Create{kind}Card", asset, playerOne ? _game.OwnerOne : _game.OwnerTwo);
            if (created == null)
            {
                failures.Add($"{assetName}: not placed");
                return null;
            }

            var card = created;
            if (forWindow)
            {
                var deck = ListOf(SideOf(playerOne), "Deck");
                var title = TitleOf(created);
                var twin = deck.Cast<object>().FirstOrDefault(each => each != null && each.GetType() == created.GetType() && TitleOf(each) == title);
                if (twin != null)
                {
                    deck.Remove(twin);
                    card = twin;
                }

                ShowInPool(card);
            }

            if (toHand) ListOf(SideOf(playerOne), "HandCards").Add(card);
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

        /// <summary>A card put on a side without being played: added to its invocations.</summary>
        private void PutOnSide(object card, bool playerOne)
        {
            if (card != null) ListOf(SideOf(playerOne), "InvocationCards").Add(card);
        }

        /// <summary>An invocation put down by the current player, as the game puts it; _card is it, null when it was not placed.</summary>
        private IEnumerator PutInvocation(string name, bool playerOne, List<string> failures)
        {
            _card = null;
            var card = NewCard("Invocation", name, playerOne, failures, true);
            if (card == null) yield break;

            var result = Call(_game.PlacementType, _game.Placement, "PlaceInvocationCard", card, _game.Canvas);
            yield return Frames(2);
            if (!(result is true) && !ListOf(SideOf(playerOne), "InvocationCards").Contains(card))
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            _card = card;
        }

        /// <summary>
        /// An invocation put down by the current player and equipped with a new equipment card, as the game does;
        /// _card is the invocation and _equipment the equipment, _card is null when one of them was not placed.
        /// </summary>
        private IEnumerator PutEquipped(string invocation, string equipment, bool playerOne, List<string> failures)
        {
            _equipment = null;
            yield return PutInvocation(invocation, playerOne, failures);
            var card = _card;
            if (card == null) yield break;

            var piece = NewCard("Equipment", equipment, playerOne, failures, true);
            if (piece == null)
            {
                _card = null;
                yield break;
            }

            var placed = Call(_game.PlacementType, _game.Placement, "PlaceEquipmentCard", piece, card, _game.Canvas) is true;
            yield return Frames(2);
            if (!placed)
            {
                failures.Add($"{equipment}: not placed");
                _card = null;
                yield break;
            }

            _equipment = piece;
        }

        /// <summary>One attack, the way the combat service handles it.</summary>
        private IEnumerator Attack(object attacker, object target)
        {
            try
            {
                SetCombat("Attacker", attacker);
                SetCombat("Opponent", target);
                _game.CombatType.GetMethod("HandleAttack").Invoke(_game.Combat, null);
            }
            catch (TargetInvocationException raised)
            {
                Debug.LogWarning($"HandleAttack raised: {(raised.InnerException ?? raised).Message}");
            }

            yield return Frames(2);
        }

        private void SetCombat(string property, object card) =>
            _game.CombatType.GetProperty(property).SetValue(_game.Combat, card);

        /// <summary>The targets the combat service builds for an attacker, as titles (Player for the player entity).</summary>
        private List<string> BuildTargets(string moment, object attacker, List<string> failures)
        {
            try
            {
                SetCombat("Attacker", attacker);
                var found = _game.CombatType.GetMethod("BuildValidTargets").Invoke(_game.Combat, null) as IEnumerable;
                return found == null ? new List<string>() : found.Cast<object>().Select(TargetName).ToList();
            }
            catch (TargetInvocationException raised)
            {
                failures.Add($"{moment}: targets not built ({(raised.InnerException ?? raised).Message})");
                return null;
            }
        }

        private string TargetName(object target)
        {
            foreach (var playerOne in new[] { true, false })
            {
                var side = SideOf(playerOne);
                if (ReferenceEquals(side.GetType().GetField("Player")?.GetValue(side), target)) return PlayerName;
            }

            return TitleOf(target);
        }

        /// <summary>The targets of the attacker are exactly these, in this order.</summary>
        private void CheckTargets(string moment, object attacker, List<string> expected, List<string> failures)
        {
            var found = BuildTargets(moment, attacker, failures);
            if (found != null && !found.SequenceEqual(expected))
            {
                failures.Add($"{moment}: targets [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
            }
        }

        /// <summary>Presses Attack: the game loop shows the targets of the attacker (the method of its button).</summary>
        private void PressAttack(object attacker, List<string> failures)
        {
            SetCombat("Attacker", attacker);
            MethodInfo method = null;
            for (var type = _game.Loop.GetType(); type != null && method == null; type = type.BaseType)
            {
                method = type.GetMethod("DisplayAvailableOpponent", AnyInstance | BindingFlags.DeclaredOnly);
            }

            if (method == null)
            {
                failures.Add("Game: no DisplayAvailableOpponent in GameLoop");
                return;
            }

            try
            {
                method.Invoke(_game.Loop, null);
            }
            catch (TargetInvocationException raised)
            {
                failures.Add($"Attack pressed: not pressed ({(raised.InnerException ?? raised).Message})");
            }
        }

        /// <summary>Presses "Suivant" until it is the pose phase of the player; _turnReached tells whether it is.</summary>
        private IEnumerator GoToTurn(bool playerOne, string label, List<string> failures)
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
        // Messages (message boxes)
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>The active "DescriptionText" objects of the message boxes whose text is this one.</summary>
        private static List<Component> Messages(string text)
        {
            var textType = FindType("TMPro.TMP_Text");
            if (textType == null) return new List<Component>();

            var expected = Flat(text).Trim();
            return Object.FindObjectsByType(textType, FindObjectsInactive.Exclude, FindObjectsSortMode.None).OfType<Component>()
                .Where(each => each.name == "DescriptionText" && each.gameObject.activeInHierarchy
                    && Flat(textType.GetProperty("text").GetValue(each) as string ?? "").Trim() == expected)
                .ToList();
        }

        /// <summary>Waits for a message to open (at most a few seconds), then lets its box settle.</summary>
        private IEnumerator WaitForMessages(string text)
        {
            var until = Time.realtimeSinceStartup + MessageTimeoutSeconds;
            while (Messages(text).Count == 0 && Time.realtimeSinceStartup < until) yield return null;
            if (Messages(text).Count > 0) yield return Frames(2);
        }

        /// <summary>Presses OK: the click of OkButton under the same message box as the message, then waits for it to close.</summary>
        private IEnumerator PressOk(string moment, string text, List<string> failures)
        {
            var description = Messages(text).FirstOrDefault();
            Button ok = null;
            var parent = description == null ? null : description.transform.parent;
            for (var level = 0; level < 4 && parent != null && ok == null; level++, parent = parent.parent)
            {
                ok = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(button => button.name == "OkButton");
            }

            if (ok == null)
            {
                failures.Add($"{moment}: no button OK under the message \"{text}\"");
                yield break;
            }

            ok.onClick.Invoke();
            yield return Frames(2);
            yield return WaitUntil(() => Messages(text).Count == 0, MessageTimeoutSeconds);
            yield return Frames(2);
        }

        /// <summary>The button of the scene that calls NextRound is shown (active in the hierarchy).</summary>
        private static void CheckNextRoundShown(List<string> failures)
        {
            var buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(each => each.onClick.GetPersistentEventCount() > 0 && each.onClick.GetPersistentMethodName(0) == "NextRound")
                .ToList();
            if (buttons.Count == 0) failures.Add("Game: no button calls NextRound");
            else if (!buttons.Any(each => each.gameObject.activeInHierarchy)) failures.Add("next-phase button: hidden after OK, expected shown");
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

        /// <summary>The window lists these cards, in this order.</summary>
        private void CheckWindow(string card, List<string> expected, List<string> failures)
        {
            var found = Slots(_window).Select(slot => slot.Title).ToList();
            if (!found.SequenceEqual(expected)) failures.Add($"{card}: window lists [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
        }

        /// <summary>The title of the window is the text of its DescriptionText.</summary>
        private void CheckWindowTitle(string card, string expected, List<string> failures)
        {
            var found = WindowTitleOf(_window);
            if (found != Flat(expected).Trim()) failures.Add($"{card}: window title \"{found}\", expected \"{expected}\"");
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

        private void CheckLife(string moment, bool playerOne, float expected, List<string> failures)
        {
            var status = playerOne ? _game.StatusOne : _game.StatusTwo;
            var found = (float)status.GetType().GetMethod("GetCurrentHealth").Invoke(status, null);
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: life of {Side(playerOne)} {Format(found)}, expected {Format(expected)}");
        }

        /// <summary>The card is (or is not) in a list of a side: HandCards, InvocationCards or YellowCards.</summary>
        private void CheckHolds(string list, string area, bool playerOne, object card, bool expectedIn, List<string> failures)
        {
            var isIn = ListOf(SideOf(playerOne), list).Contains(card);
            var title = TitleOf(card);
            if (expectedIn && !isIn) failures.Add($"{title}: not in the {area} of {Side(playerOne)}");
            if (!expectedIn && isIn) failures.Add($"{title}: still in the {area} of {Side(playerOne)}");
        }

        /// <summary>The equipment of the invocation is this one (null: none).</summary>
        private static void CheckEquipment(object invocation, object expected, List<string> failures)
        {
            var found = invocation.GetType().GetProperty("EquipmentCard")?.GetValue(invocation);
            if (!ReferenceEquals(found, expected))
            {
                failures.Add($"{TitleOf(invocation)}: equipment {(found == null ? "none" : TitleOf(found))}, expected {(expected == null ? "none" : TitleOf(expected))}");
            }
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

        /// <summary>Waits until the condition holds, at most this long; the checks that follow tell what did not happen.</summary>
        private static IEnumerator WaitUntil(Func<bool> condition, float seconds)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < until) yield return null;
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

        /// <summary>A public collection field of PlayerCards (HandCards, Deck, InvocationCards, YellowCards).</summary>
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
