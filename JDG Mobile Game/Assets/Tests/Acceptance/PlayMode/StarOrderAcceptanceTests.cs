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
    /// F65: the stars of an invocation are counted in one order, from the cards on the board (base stars, field card,
    /// other invocations, equipment, effect cards). The game is entered through its menu (two players, random decks);
    /// cards are made by the card factory of the scene and put on the board by its card placement service (an effect
    /// card is looked at, then put down by the button of the menu), "Action spéciale" is touched and pressed as a player
    /// does. Game types are reached by reflection, by type name, so that this file compiles before the feature exists.
    /// </summary>
    [TestFixture]
    public class StarOrderAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const float WindowTimeoutSeconds = 10f;
        private const float QuestionTimeoutSeconds = 5f;
        private const float SettleSeconds = 3f;
        private const int MaxNextRoundPresses = 4;
        private const int MaxTurnPresses = 6;
        private const string PosePhase = "Phase de pose";
        private const string Fantome = "Fantôme De Japonaise";
        private const string LaDrooogue = "La drooogue !";
        private const string MerdeTournoyante = "Merde tournoyante en plastique bleu";
        private const string LeJapon = "Le Japon";
        private const string ZozanKebab = "Zozan Kebab";
        private const string AmiralOmega = "Amiral Oméga 3";
        private const string FiltreFmv = "Filtre dégueulasse FMV";
        private const string LeSalami = "Le salami";
        private const string Bebe = "Bébé Terreur-Nocturne";
        private const string CaptainUrssaf = "Captain URSSAF";
        private const string Babs = "Babs";
        private const string Fisti = "Fisti";
        private const string Sangoku = "Sangoku";
        private const string MauvaisDoublage = "Mauvais doublage";
        private const string QuartDeSmiley = "Quart de smiley sur la main";
        private const string QuestionTransfer = "Veux-tu transférer tes points d'ATQ et de DEF à une carte de la même famille ?";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PlacementType, PoolType, BusType;
            public object Factory, Placement, Pool, Bus, State, Loop, Menu;
            public object PlayerOne, PlayerTwo, StatusOne, StatusTwo, OwnerOne, OwnerTwo;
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
            _placed = false;
            _window = null;
            _questions = new List<Component>();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // F65.1: La drooogue ! (attack times 3), with Le Japon (1 more attack star) before or after it
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f65_1_LaDrooogue_BeforeLeJapon_Gives12AttackStars()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var invocation = _card;
                if (invocation != null)
                {
                    yield return PutEquipment(LaDrooogue, invocation, failures);
                    if (_placed)
                    {
                        yield return PutField(LeJapon, failures);
                        if (_card != null)
                        {
                            yield return WaitUntil(() => Mathf.Approximately(StatOf(invocation, "GetCurrentAttack"), 12f), SettleSeconds);
                            CheckStat($"{LaDrooogue}, then {LeJapon}", invocation, "attack", 12f, failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f65_1_LaDrooogue_AfterLeJapon_Gives12AttackStars()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeJapon, failures);
                if (_card != null)
                {
                    yield return PutInvocation(Fantome, true, failures);
                    var invocation = _card;
                    if (invocation != null)
                    {
                        yield return PutEquipment(LaDrooogue, invocation, failures);
                        if (_placed)
                        {
                            yield return WaitUntil(() => Mathf.Approximately(StatOf(invocation, "GetCurrentAttack"), 12f), SettleSeconds);
                            CheckStat($"{LeJapon}, then {LaDrooogue}", invocation, "attack", 12f, failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f65_1_Babs_GivesItsHalfStar_BeforeLaDrooogueMultiplies()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(CaptainUrssaf, true, failures);
                var captain = _card;
                if (captain != null)
                {
                    yield return PutEquipment(LaDrooogue, captain, failures);
                    if (_placed)
                    {
                        yield return PutInvocation(Babs, true, failures);
                        if (_card != null)
                        {
                            yield return WaitUntil(() => Mathf.Approximately(StatOf(captain, "GetCurrentAttack"), 10.5f), SettleSeconds);
                            CheckStat($"{Babs} put down", captain, "attack", 10.5f, failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f65_1_Sangoku_GivesItsStars_BeforeLaDrooogueMultiplies()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fisti, true, failures, forWindow: true);
                var fisti = _card;
                if (fisti != null) yield return PutEquipment(LaDrooogue, fisti, failures);
                var equipped = fisti != null && _placed;
                if (equipped) yield return PutInvocation(Sangoku, true, failures, forWindow: true);
                var sangoku = equipped ? _card : null;
                if (sangoku != null)
                {
                    yield return Touch(sangoku, failures);
                    CheckSpecialButton(Sangoku, failures);
                    PressSpecialButton();
                    yield return Frames(2);

                    yield return WaitForQuestions(QuestionTransfer);
                    if (_questions.Count == 0)
                    {
                        failures.Add($"{Sangoku}: no question \"{QuestionTransfer}\"");
                    }
                    else
                    {
                        yield return AnswerYes(Sangoku, QuestionTransfer, failures);
                        yield return WaitForWindow(Sangoku, failures);
                        if (_window != null)
                        {
                            CheckWindow(Sangoku, new List<string> { Fisti }, failures);
                            yield return Choose(Sangoku, Fisti, failures);
                            yield return AnswerStars(Sangoku, "Combien d'étoiles d'ATQ donner à Fisti ? Il en reste 2.", "2", failures);
                            yield return AnswerStars(Sangoku, "Combien d'étoiles de DEF donner à Fisti ? Il en reste 2.", "2", failures);
                        }
                    }

                    yield return WaitUntil(() => Mathf.Approximately(StatOf(fisti, "GetCurrentAttack"), 13.5f), SettleSeconds);
                    CheckStat("Sangoku gave its stars", fisti, "attack", 13.5f, failures);
                    CheckStat("Sangoku gave its stars", sangoku, "attack", 0f, failures);
                    CheckStat("Sangoku gave its stars", sangoku, "defence", 0f, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F65.2: Merde tournoyante en plastique bleu (attack times 2), with Le Japon before or after it
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f65_2_MerdeTournoyante_BeforeLeJapon_Gives8AttackStars()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var invocation = _card;
                if (invocation != null)
                {
                    yield return PutEquipment(MerdeTournoyante, invocation, failures);
                    if (_placed)
                    {
                        yield return PutField(LeJapon, failures);
                        if (_card != null)
                        {
                            yield return WaitUntil(() => Mathf.Approximately(StatOf(invocation, "GetCurrentAttack"), 8f), SettleSeconds);
                            CheckStat($"{MerdeTournoyante}, then {LeJapon}", invocation, "attack", 8f, failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f65_2_MerdeTournoyante_AfterLeJapon_Gives8AttackStars()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeJapon, failures);
                if (_card != null)
                {
                    yield return PutInvocation(Fantome, true, failures);
                    var invocation = _card;
                    if (invocation != null)
                    {
                        yield return PutEquipment(MerdeTournoyante, invocation, failures);
                        if (_placed)
                        {
                            yield return WaitUntil(() => Mathf.Approximately(StatOf(invocation, "GetCurrentAttack"), 8f), SettleSeconds);
                            CheckStat($"{LeJapon}, then {MerdeTournoyante}", invocation, "attack", 8f, failures);
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f65_2_MauvaisDoublage_SwapsAfterLeSalami()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var invocation = _card;
                if (invocation != null)
                {
                    yield return PutDownEffect(MauvaisDoublage, failures);
                    if (_card != null && !_placed) failures.Add($"{MauvaisDoublage}: not placed");
                    if (_card != null && _placed)
                    {
                        var doublage = _card;
                        CheckStat($"{MauvaisDoublage} put down", invocation, "attack", 2f, failures);
                        CheckStat($"{MauvaisDoublage} put down", invocation, "defence", 3f, failures);

                        yield return PutEquipment(LeSalami, invocation, failures);
                        if (_placed)
                        {
                            // The base stars 3 / 2, plus the equipment (attack 5), then the swap of the effect card: 2 / 5.
                            var moment = $"{LeSalami} on {Fantome}";
                            yield return WaitUntil(() => Mathf.Approximately(StatOf(invocation, "GetCurrentAttack"), 2f), SettleSeconds);
                            CheckStat(moment, invocation, "attack", 2f, failures);
                            CheckStat(moment, invocation, "defence", 5f, failures);

                            // Mauvais doublage leaves at the start of the turn of player two: the stars are 5 / 2.
                            yield return GoToTurn(false, "turn of player two", failures);
                            if (_turnReached)
                            {
                                yield return WaitUntil(() => Mathf.Approximately(StatOf(invocation, "GetCurrentAttack"), 5f), SettleSeconds);
                                CheckStat("start of the turn of player two", invocation, "attack", 5f, failures);
                                CheckStat("start of the turn of player two", invocation, "defence", 2f, failures);
                            }
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F65.3: Filtre dégueulasse FMV takes the whole star of the field from an equipped invocation
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f65_3_FiltreDegueulasseFmv_TakesTheWholeStarOfLeJapon_FromAnEquippedInvocation()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeJapon, failures);
                if (_card != null)
                {
                    yield return PutInvocation(Fantome, true, failures);
                    var invocation = _card;
                    if (invocation != null)
                    {
                        yield return PutEquipment(LaDrooogue, invocation, failures);
                        if (_placed)
                        {
                            CheckStat($"{LeJapon}, then {LaDrooogue}", invocation, "attack", 12f, failures);

                            yield return PutDownEffect(FiltreFmv, failures);
                            if (_card != null && !_placed) failures.Add($"{FiltreFmv}: not placed");
                            if (_card != null)
                            {
                                yield return WaitUntil(() => Mathf.Approximately(StatOf(invocation, "GetCurrentAttack"), 9f), SettleSeconds);
                                CheckStat($"{FiltreFmv} put down", invocation, "attack", 9f, failures);
                            }
                        }
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f65_3_QuartDeSmiley_HalvesAfterZozanKebab()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var amiral = NewCard("Invocation", AmiralOmega, false, failures, false);
                if (amiral != null) ListOf(_game.PlayerTwo, "InvocationCards").Add(amiral);
                yield return Frames(2);

                yield return PutDownEffect(QuartDeSmiley, failures);
                if (_card != null && !_placed) failures.Add($"{QuartDeSmiley}: not placed");
                if (amiral != null && _card != null && _placed)
                {
                    yield return WaitUntil(() => Mathf.Approximately(StatOf(amiral, "GetCurrentDefense"), 1f), SettleSeconds);
                    CheckStat($"{QuartDeSmiley} put down", amiral, "defence", 1f, failures);

                    var zozan = NewCard("Field", ZozanKebab, false, failures, false);
                    if (zozan != null)
                    {
                        _game.PlayerTwo.GetType().GetProperty("FieldCard").SetValue(_game.PlayerTwo, zozan);
                        yield return Frames(2);
                        yield return WaitUntil(() => Mathf.Approximately(StatOf(amiral, "GetCurrentDefense"), 1.5f), SettleSeconds);
                        CheckStat($"{ZozanKebab} on the side of player two", amiral, "defence", 1.5f, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F65.4: an invocation sent back to the hand leaves no equipment on the board
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f65_4_BebeTerreurNocturne_SendsTheEquipmentToTheYellowBin()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, true, failures);
                var invocation = _card;
                var salami = invocation == null ? null : NewCard("Equipment", LeSalami, true, failures, true);
                if (salami != null)
                {
                    yield return PutEquipment(salami, invocation, LeSalami, failures);
                    if (_placed) CheckStat($"{LeSalami} on {Fantome}", invocation, "attack", 5f, failures);
                }

                if (salami != null && _placed)
                {
                    yield return PutInvocation(Bebe, true, failures);
                    if (_card != null)
                    {
                        yield return WaitUntil(() => ListOf(_game.PlayerOne, "HandCards").Contains(invocation)
                            && Read(invocation, "EquipmentCard") == null
                            && ListOf(_game.PlayerOne, "YellowCards").Contains(salami)
                            && Mathf.Approximately(StatOf(invocation, "GetCurrentAttack"), 3f), SettleSeconds);

                        if (!ListOf(_game.PlayerOne, "HandCards").Contains(invocation)) failures.Add($"{Fantome}: not in the hand of {Side(true)}");
                        var equipped = TitleOf(Read(invocation, "EquipmentCard"));
                        if (equipped != "") failures.Add($"{Fantome}: equipment {equipped}, expected none");
                        CheckStat($"{Bebe} put down", invocation, "attack", 3f, failures);

                        if (!ListOf(_game.PlayerOne, "YellowCards").Contains(salami)) failures.Add($"{LeSalami}: not in the yellow bin of {Side(true)}");
                        foreach (var playerOne in new[] { true, false })
                        {
                            foreach (var each in ListOf(SideOf(playerOne), "InvocationCards").Cast<object>().Where(candidate => ReferenceEquals(Read(candidate, "EquipmentCard"), salami)))
                                failures.Add($"{LeSalami}: still on {TitleOf(each)} of {Side(playerOne)}");
                        }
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

            var loopType = FindType("GameLoop");
            game.Loop = loopType == null ? null : Object.FindFirstObjectByType(loopType);
            var menuType = FindType("InGameMenuScript");
            game.Menu = menuType == null ? null : Object.FindFirstObjectByType(menuType);
            if (game.Loop == null || game.Menu == null)
            {
                failures.Add("Game: no GameSceneScope (the game loop or the menu of the scene was not found)");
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

        /// <summary>An invocation put down by a player, as the game puts it; _card is it, null when it was not placed.</summary>
        private IEnumerator PutInvocation(string name, bool playerOne, List<string> failures, bool forWindow = false)
        {
            _card = null;
            var card = NewCard("Invocation", name, playerOne, failures, true, forWindow);
            if (card == null) yield break;

            var result = Call(_game.PlacementType, _game.Placement, "PlaceInvocationCard", card, _game.Canvas);
            yield return Frames(2);
            if (!(result is true) && !ListOf(SideOf(playerOne), "InvocationCards").Contains(card))
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            if (forWindow) ShowInPool(card);
            _card = card;
        }

        /// <summary>A field card put down by player one; _card is it, null when it was not placed.</summary>
        private IEnumerator PutField(string name, List<string> failures)
        {
            _card = null;
            var card = NewCard("Field", name, true, failures, true);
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

        /// <summary>A new equipment card put on an invocation by the current player; _placed tells whether it was.</summary>
        private IEnumerator PutEquipment(string name, object target, List<string> failures)
        {
            _placed = false;
            var equipment = NewCard("Equipment", name, true, failures, true);
            if (equipment == null) yield break;

            yield return PutEquipment(equipment, target, name, failures);
        }

        private IEnumerator PutEquipment(object equipment, object target, string name, List<string> failures)
        {
            _placed = Call(_game.PlacementType, _game.Placement, "PlaceEquipmentCard", equipment, target, _game.Canvas) is true;
            yield return Frames(2);
            if (!_placed) failures.Add($"{name}: not placed");
        }

        /// <summary>
        /// A new effect card is looked at (a tap on it), then put down as the button does. _card is the card (null when it
        /// could not be made), _placed tells whether it is among the effect cards of player one.
        /// </summary>
        private IEnumerator PutDownEffect(string name, List<string> failures)
        {
            _placed = false;
            _card = null;
            var card = ObtainEffect(name, failures);
            if (card == null)
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            ListOf(_game.PlayerOne, "HandCards").Add(card);
            _card = card;

            var eventType = FindType("JDG.Domain.Events.InGameCardClickedEvent");
            var clicked = Activator.CreateInstance(eventType);  // a struct: the box is filled, then published
            eventType.GetField("Card").SetValue(clicked, card);
            var publish = _game.BusType.GetMethods().First(method => method.Name == "Publish" && method.IsGenericMethodDefinition);
            publish.MakeGenericMethod(eventType).Invoke(_game.Bus, new[] { clicked });
            yield return Frames(2);

            try
            {
                _game.Menu.GetType().GetMethod("ClickPutCard").Invoke(_game.Menu, null);
            }
            catch (TargetInvocationException raised)
            {
                Debug.LogWarning($"ClickPutCard raised: {(raised.InnerException ?? raised).Message}");
            }

            yield return Frames(2);
            _placed = ListOf(_game.PlayerOne, "EffectCards").Contains(card);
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

        /// <summary>Touches an invocation of player one in the laying phase, as the game loop does.</summary>
        private IEnumerator Touch(object card, List<string> failures)
        {
            var method = _game.Loop.GetType().GetMethod("HandleSingleTouch", AnyInstance);
            try
            {
                method.Invoke(_game.Loop, new object[] { card, _game.OwnerOne, false });
            }
            catch (TargetInvocationException raised)
            {
                failures.Add($"{TitleOf(card)}: not touched ({(raised.InnerException ?? raised).Message})");
            }

            yield return Frames(2);
        }

        /// <summary>Presses "Action spéciale": the click of the button of the scene.</summary>
        private static void PressSpecialButton()
        {
            var button = SpecialButton();
            if (button == null) return;

            try
            {
                button.onClick.Invoke();
            }
            catch (Exception error)
            {
                Debug.LogWarning($"SpecialButton raised: {error.Message}");
            }
        }

        private static Button SpecialButton() =>
            Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(each => each.name == "SpecialButton");

        /// <summary>The button is shown and offered after a touch.</summary>
        private static void CheckSpecialButton(string card, List<string> failures)
        {
            var button = SpecialButton();
            if (button == null)
            {
                if (!failures.Contains("Game: no SpecialButton")) failures.Add("Game: no SpecialButton");
                return;
            }

            if (!button.gameObject.activeInHierarchy) failures.Add($"{card}: \"Action spéciale\" hidden, expected shown");
            else if (!button.interactable) failures.Add($"{card}: \"Action spéciale\" greyed, expected offered");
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

        /// <summary>Waits for a question to open, then counts the ones open; _questions holds them.</summary>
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

        /// <summary>How many stars to give: the button is the number, "2", "1" or "0" (the box takes no tap just after it opens).</summary>
        private IEnumerator AnswerStars(string label, string question, string number, List<string> failures)
        {
            yield return WaitForQuestions(question);
            yield return new WaitForSecondsRealtime(0.5f);
            var box = Questions(question).FirstOrDefault();
            var buttons = box == null ? new List<Button>() : box.GetComponentInParent<Canvas>().GetComponentsInChildren<Button>()
                .Where(button => button.GetComponentsInChildren(FindType("TMPro.TMP_Text"))
                    .Any(text => (string)text.GetType().GetProperty("text").GetValue(text) == number)).ToList();
            if (buttons.Count != 1)
            {
                failures.Add($"{label}: {buttons.Count} buttons \"{number}\" under \"{question}\"");
                yield break;
            }

            buttons[0].onClick.Invoke();
            yield return Frames(2);
        }

        /// <summary>Answers "Oui": the click of PositiveButton under the same message box as the question.</summary>
        private IEnumerator AnswerYes(string label, string question, List<string> failures)
        {
            var description = Questions(question).FirstOrDefault();
            Button yes = null;
            var parent = description == null ? null : description.transform.parent;
            for (var level = 0; level < 4 && parent != null && yes == null; level++, parent = parent.parent)
            {
                yes = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(button => button.name == "PositiveButton");
            }

            if (yes == null)
            {
                failures.Add($"{label}: no button \"Oui\" under \"{question}\"");
                yield break;
            }

            yes.onClick.Invoke();
            yield return Frames(2);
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

        private static float StatOf(object invocation, string getter) => (float)invocation.GetType().GetMethod(getter).Invoke(invocation, null);

        private static void CheckStat(string moment, object invocation, string stat, float expected, List<string> failures)
        {
            var found = StatOf(invocation, stat == "attack" ? "GetCurrentAttack" : "GetCurrentDefense");
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: {TitleOf(invocation)}: {stat} {Format(found)}, expected {Format(expected)}");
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
            catch (TargetInvocationException error)
            {
                Debug.Log($"[F65 test] {interfaceType.Name}.{method} threw {(error.InnerException ?? error).GetType().Name}: {(error.InnerException ?? error).Message}");
                return null;
            }
        }

        /// <summary>A public property or field of a card; null when there is none.</summary>
        private static object Read(object target, string member) =>
            target?.GetType().GetProperty(member)?.GetValue(target) ?? target?.GetType().GetField(member)?.GetValue(target);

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
