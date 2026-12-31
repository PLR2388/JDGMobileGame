using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// F59: the equipment cards and the field cards do what their text says. The game is entered through its menu (two
    /// players, random decks); the cards are made by the card factory of the scene and put on the board by its card
    /// placement service, the way the game puts them; a field card or an invocation leaves the board the way the game
    /// moves it (out of its zone, into the yellow bin); a draw and a turn start are the services the game loop calls.
    /// Game types are reached by reflection, by type name, so that this file compiles before the feature exists.
    /// </summary>
    [TestFixture]
    public class EquipmentAndFieldCardsAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const int MaxNextRoundPresses = 4;
        private const int MaxTurnPresses = 6;
        private const string PosePhase = "Phase de pose";
        private const string Fantome = "Fantôme De Japonaise";
        private const string ParachuteDore = "Parachute doré";
        private const string PetiteCulotte = "Petite culotte";
        private const string LeSalami = "Le salami";
        private const string CicatriceMaudite = "Cicatrice maudite";
        private const string LeJapon = "Le Japon";
        private const string ZozanKebab = "Zozan Kebab";
        private const string AmiralOmega = "Amiral Oméga 3";
        private const string LeGrenier = "Le grenier";
        private const string Lycee = "Lycée magique Georges Pompidou";
        private const string CassetteVhs = "Cassette VHS";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>One field card of a family with an invocation of that family and the stat that changes.</summary>
        private static readonly (string Field, string Invocation, string Stat, float Expected)[] FamilyFieldCards =
        {
            ("Canardcity", "Captain URSSAF", "attack", 5f),
            ("Forêt des elfes sylvains", "Le Pyro-Barbare", "attack", 3.5f),
            ("Le Hard Corner", "Petite caille", "attack", 4.5f),
            (LeJapon, Fantome, "attack", 4f),
            ("Magasin de jeux vidéo du coin", "Jacques Chirac en 3D", "attack", 2f),
            ("Studio de développement", "Rémi", "attack", 2.5f),
            (ZozanKebab, AmiralOmega, "defence", 3f),
        };

        /// <summary>One equipment card and what it changes on Fantôme De Japonaise (3/2); null: not looked at.</summary>
        private static readonly (string Name, float? Attack, float? Defense, bool? CanAttack, string Flag)[] Equipments =
        {
            ("Armure trop lourde", null, 4f, false, null),
            ("Canarang", 4f, null, null, null),
            (CassetteVhs, null, null, null, null),  // attack 3 + 0.25 x the hand: worked out in the test
            ("Cosplay pourri", 2f, null, null, null),
            ("Deltaplane", 1f, 2f, null, null),
            ("Hypno-boobs", null, null, null, "CantBeAttack"),
            ("La drooogue !", 9f, null, null, null),
            (LeSalami, 5f, null, null, null),
            ("Main bionique", 6f, null, null, null),
            ("Merde magique en plastique rose", 4f, null, null, null),
            ("Merde tournoyante en plastique bleu", 6f, null, null, null),
            ("Tatouage goldé", 1f, null, null, null),
            ("Turbo Cradozaure", null, null, null, "CanDirectAttack"),
        };

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PlacementType, DrawType, TurnType, PlayersType;
            public object Factory, Placement, Draw, Turn, Players, State;
            public object PlayerOne, PlayerTwo, StatusOne, StatusTwo, OwnerOne, OwnerTwo;
            public Transform Canvas;
            public Object[] Assets;
        }

        private Game _game;
        private bool _clicked;
        private bool _turnReached;
        private bool _placed;
        private object _card;

        [SetUp]
        public void SetUp()
        {
            // Only the state of the game is judged: the noise the legacy code logs is not what these tests are about.
            LogAssert.ignoreFailingMessages = true;
            _game = null;
            _card = null;
            _placed = false;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // F59.1: the equipment cards
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f59_1_ParachuteDore_GivesAQuarterDefenseStarPerCardInTheHand()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var invocation = _card;
                if (invocation != null)
                {
                    SetHand(_game.PlayerOne, 4);
                    var parachute = NewCard("Equipment", ParachuteDore, true, failures);  // the hand holds 5 cards
                    if (parachute != null)
                    {
                        yield return PutEquipment(parachute, invocation, ParachuteDore, failures);
                        if (_placed)
                        {
                            // Parachute doré left the hand: 4 cards, 4 x 0.25 = 1 more defense star.
                            CheckStat($"{ParachuteDore} on {Fantome}", invocation, "defence", 3f, failures);

                            Call(_game.DrawType, _game.Draw, "DrawCard", new UnityAction(() => { }));
                            yield return Frames(2);
                            var hand = ListOf(_game.PlayerOne, "HandCards").Count;
                            if (hand != 5) failures.Add($"after a draw: hand of {hand} cards, expected 5");
                            CheckStat("after a draw", invocation, "defence", 3.25f, failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator test_f59_1_EquipmentCards_ChangeTheInvocationTheyAreOn()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                foreach (var spec in Equipments)
                {
                    yield return PutInvocation(Fantome, true, failures);
                    var invocation = _card;
                    if (invocation == null) continue;

                    var equipment = NewCard("Equipment", spec.Name, true, failures);
                    if (equipment != null)
                    {
                        yield return PutEquipment(equipment, invocation, spec.Name, failures);
                        if (_placed)
                        {
                            var moment = $"{spec.Name} on {Fantome}";
                            var hand = ListOf(_game.PlayerOne, "HandCards").Count;  // after the placement
                            var attack = spec.Name == CassetteVhs ? 3f + 0.25f * hand : spec.Attack;
                            if (attack.HasValue) CheckStat(moment, invocation, "attack", attack.Value, failures);
                            if (spec.Defense.HasValue) CheckStat(moment, invocation, "defence", spec.Defense.Value, failures);
                            if (spec.CanAttack.HasValue) CheckCanAttack(moment, invocation, spec.CanAttack.Value, failures);
                            if (spec.Flag != null) CheckFlag(spec.Name, invocation, spec.Flag, true, failures);
                        }
                    }

                    yield return InvocationLeaves(invocation, true);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F59.2: Petite culotte
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f59_2_PetiteCulotte_SendsTheEquipmentInPlaceToTheYellowBin()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var invocation = _card;
                var salami = invocation == null ? null : NewCard("Equipment", LeSalami, true, failures);
                if (salami != null)
                {
                    yield return PutEquipment(salami, invocation, LeSalami, failures);
                    if (_placed) CheckStat($"{LeSalami} on {Fantome}", invocation, "attack", 5f, failures);
                }

                var culotte = salami == null || !_placed ? null : NewCard("Equipment", PetiteCulotte, true, failures);
                if (culotte != null)
                {
                    var targets = Call(_game.PlacementType, _game.Placement, "GetEquipmentTargets", culotte) as IEnumerable;
                    if (targets == null || !targets.Cast<object>().Contains(invocation))
                        failures.Add($"{PetiteCulotte}: {Fantome} not offered as a target");

                    yield return PutEquipment(culotte, invocation, PetiteCulotte, failures);
                    if (_placed)
                    {
                        var equipped = TitleOf(Read(invocation, "EquipmentCard"));
                        if (equipped != PetiteCulotte)
                            failures.Add($"{PetiteCulotte}: equipment of {Fantome} is {(equipped == "" ? "none" : equipped)}, expected {PetiteCulotte}");
                        if (!ListOf(_game.PlayerOne, "YellowCards").Contains(salami))
                            failures.Add($"{PetiteCulotte}: {LeSalami} not in the yellow bin of player one");
                        if (ListOf(_game.PlayerOne, "HandCards").Contains(salami))
                            failures.Add($"{PetiteCulotte}: {LeSalami} still in the hand of player one");
                        CheckStat($"{PetiteCulotte} on {Fantome}", invocation, "attack", 3f, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F59.3: Cicatrice maudite (the card already does it: a guard)
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f59_3_CicatriceMaudite_KeepsANewOpponentInvocationFromAttackingThatTurn()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var own = _card;
                var cicatrice = own == null ? null : NewCard("Equipment", CicatriceMaudite, true, failures);
                if (cicatrice != null) yield return PutEquipment(cicatrice, own, CicatriceMaudite, failures);

                if (_placed)
                {
                    yield return GoToTurn(false, "turn of player two", failures);
                    if (_turnReached)
                    {
                        yield return PutInvocation(Fantome, false, failures);
                        var theirs = _card;
                        if (theirs != null)
                        {
                            CheckCanAttack("put down in the turn of player two", theirs, false, failures);

                            yield return GoToTurn(true, "turn of player one", failures);
                            if (_turnReached) yield return GoToTurn(false, "next turn of player two", failures);
                            if (_turnReached) CheckCanAttack("next turn of player two", theirs, true, failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F59.4: the field cards
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f59_4_LeJapon_GivesItsBonusWhileOnTheBoard()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var first = _card;
                if (first != null)
                {
                    CheckStat($"before {LeJapon}", first, "attack", 3f, failures);

                    yield return PutField(LeJapon, failures);
                    if (_card != null)
                    {
                        CheckStat($"{Fantome}, then {LeJapon}", first, "attack", 4f, failures);

                        yield return PutInvocation(Fantome, true, failures);
                        var second = _card;
                        if (second != null)
                        {
                            CheckStat($"{LeJapon}, then {Fantome}", second, "attack", 4f, failures);
                            CheckStat("a second invocation of the family Japon arrived", first, "attack", 4f, failures);
                        }

                        // An invocation of player two, put on its board as it is: the field card is not theirs.
                        var theirs = NewCard("Invocation", Fantome, false, failures, toHand: false);
                        if (theirs != null)
                        {
                            ListOf(_game.PlayerTwo, "InvocationCards").Add(theirs);
                            yield return Frames(2);
                            CheckStat("invocation of player two", theirs, "attack", 3f, failures);
                        }

                        yield return FieldLeaves(true);
                        CheckStat($"after {LeJapon} left", first, "attack", 3f, failures);
                        if (second != null) CheckStat($"after {LeJapon} left", second, "attack", 3f, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f59_4_ZozanKebab_GivesOneDefenseStarToSpatial()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(AmiralOmega, true, failures);
                var invocation = _card;
                if (invocation != null)
                {
                    yield return PutField(ZozanKebab, failures);
                    if (_card != null)
                    {
                        CheckStat($"{AmiralOmega}, then {ZozanKebab}", invocation, "defence", 3f, failures);
                        yield return FieldLeaves(true);
                        CheckStat($"after {ZozanKebab} left", invocation, "defence", 2f, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator test_f59_4_FamilyFieldCards_GiveTheBonusOfTheirText()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                foreach (var pair in FamilyFieldCards)
                {
                    yield return PutInvocation(pair.Invocation, true, failures);
                    var invocation = _card;
                    if (invocation != null)
                    {
                        yield return PutField(pair.Field, failures);
                        if (_card != null) CheckStat($"{pair.Invocation}, then {pair.Field}", invocation, pair.Stat, pair.Expected, failures);
                    }

                    yield return FieldLeaves(true);
                    if (invocation != null) yield return InvocationLeaves(invocation, true);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F59.5: Le grenier
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f59_5_LeGrenier_LetsItsOwnerDrawTwoCards()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeGrenier, failures);
                if (_card != null)
                {
                    var hand = ListOf(_game.PlayerOne, "HandCards").Count;
                    var pile = ListOf(_game.PlayerOne, "Deck").Count;
                    Call(_game.DrawType, _game.Draw, "DrawCard", new UnityAction(() => { }));
                    yield return Frames(2);

                    var grew = ListOf(_game.PlayerOne, "HandCards").Count - hand;
                    var shrank = pile - ListOf(_game.PlayerOne, "Deck").Count;
                    if (grew != 2) failures.Add($"{LeGrenier}: hand grew by {grew}, expected 2");
                    if (shrank != 2) failures.Add($"{LeGrenier}: pile shrank by {shrank}, expected 2");
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F59.6: Lycée magique Georges Pompidou
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f59_6_LyceeMagique_GivesHalfALifeStarPerSorcierAtTurnStart()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation("Prof de SVT", true, failures);
                var first = _card;
                yield return PutInvocation("Professeur Rogue-Like", true, failures);
                if (first != null && _card != null)
                {
                    Call(_game.PlayersType, _game.Players, "SetHealth", _game.OwnerOne, 27f);
                    yield return Frames(2);

                    yield return PutField(Lycee, failures);
                    if (_card != null)
                    {
                        CheckLife($"{Lycee} put down", 27f, failures);

                        Call(_game.TurnType, _game.Turn, "OnTurnStart");
                        yield return Frames(2);
                        CheckLife($"{Lycee} at turn start", 28f, failures);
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
                var factoryType = FindType("ICardFactory");
                game.FactoryType = factoryType;
                game.PlacementType = FindType("ICardPlacementService");
                game.DrawType = FindType("ICardDrawService");
                game.TurnType = FindType("JDG.Application.Services.ITurnService");
                game.PlayersType = FindType("JDG.Application.Services.IPlayerService");
                game.Factory = Resolve(game.Container, factoryType);
                game.Placement = Resolve(game.Container, game.PlacementType);
                game.Draw = Resolve(game.Container, game.DrawType);
                game.Turn = Resolve(game.Container, game.TurnType);
                game.Players = Resolve(game.Container, game.PlayersType);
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

        /// <summary>An equipment card put on an invocation by the current player; _placed tells whether it was.</summary>
        private IEnumerator PutEquipment(object equipment, object target, string name, List<string> failures)
        {
            _placed = Call(_game.PlacementType, _game.Placement, "PlaceEquipmentCard", equipment, target, _game.Canvas) is true;
            yield return Frames(2);
            if (!_placed) failures.Add($"{name}: not placed");
        }

        /// <summary>The field card of a side leaves: its slot is emptied, then it is in the yellow bin.</summary>
        private IEnumerator FieldLeaves(bool playerOne)
        {
            var side = SideOf(playerOne);
            var property = side.GetType().GetProperty("FieldCard");
            var field = property.GetValue(side);
            if (field != null)
            {
                property.SetValue(side, null);
                ListOf(side, "YellowCards").Add(field);
            }

            yield return Frames(2);
        }

        /// <summary>An invocation leaves the board: out of the invocations of its side, into the yellow bin.</summary>
        private IEnumerator InvocationLeaves(object invocation, bool playerOne)
        {
            var side = SideOf(playerOne);
            ListOf(side, "InvocationCards").Remove(invocation);
            ListOf(side, "YellowCards").Add(invocation);
            yield return Frames(2);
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
        // Checks
        // ------------------------------------------------------------------------------------------------------------

        private static void CheckStat(string moment, object invocation, string stat, float expected, List<string> failures)
        {
            var getter = stat == "attack" ? "GetCurrentAttack" : "GetCurrentDefense";
            var found = (float)invocation.GetType().GetMethod(getter).Invoke(invocation, null);
            if (!Mathf.Approximately(found, expected))
                failures.Add($"{moment}: {TitleOf(invocation)}: {stat} {Format(found)}, expected {Format(expected)}");
        }

        private static void CheckCanAttack(string moment, object invocation, bool expected, List<string> failures)
        {
            var found = (bool)invocation.GetType().GetMethod("CanAttack").Invoke(invocation, null);
            if (found && !expected) failures.Add($"{moment}: {TitleOf(invocation)}: can attack, expected not");
            if (!found && expected) failures.Add($"{moment}: {TitleOf(invocation)}: cannot attack, expected it can");
        }

        private static void CheckFlag(string equipment, object invocation, string flag, bool expected, List<string> failures)
        {
            var found = Read(invocation, flag) is true;
            if (found != expected) failures.Add($"{equipment}: {flag} {Flag(found)}, expected {Flag(expected)}");
        }

        private void CheckLife(string moment, float expected, List<string> failures)
        {
            var found = (float)_game.StatusOne.GetType().GetMethod("GetCurrentHealth").Invoke(_game.StatusOne, null);
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: life {Format(found)}, expected {Format(expected)}");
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

        /// <summary>Calls a method of an interface on an object of the game; null when the call fails (the reason is logged).</summary>
        private static object Call(Type interfaceType, object target, string method, params object[] arguments)
        {
            try
            {
                return interfaceType.GetMethod(method).Invoke(target, arguments);
            }
            catch (TargetInvocationException error)
            {
                Debug.Log($"[F59 test] {interfaceType.Name}.{method} threw {(error.InnerException ?? error).GetType().Name}: {(error.InnerException ?? error).Message}");
                return null;
            }
        }

        /// <summary>A public property or field of a card; null when there is none.</summary>
        private static object Read(object target, string member) =>
            target?.GetType().GetProperty(member)?.GetValue(target) ?? target?.GetType().GetField(member)?.GetValue(target);

        /// <summary>A public collection field of PlayerCards (HandCards, Deck, InvocationCards, YellowCards).</summary>
        private static IList ListOf(object side, string field) => (IList)side.GetType().GetField(field).GetValue(side);

        private object SideOf(bool playerOne) => playerOne ? _game.PlayerOne : _game.PlayerTwo;

        private static string TitleOf(object card) => card == null ? "" : card.GetType().GetProperty("Title")?.GetValue(card) as string ?? "";

        private static string Flag(bool value) => value ? "true" : "false";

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
