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
    /// F67: a field card that leaves takes the invocations it names with it, and a field card can be laid on either
    /// side. The game is entered through its menu (two players, random decks); cards are made by the card factory of the
    /// scene, an effect card or a field card is looked at (a tap on it) and put down by the button of the menu, a window
    /// is answered by taps and OkButton, a question by the click of its buttons. Game types are reached by reflection,
    /// by type name, so that this file compiles before the feature exists.
    /// </summary>
    [TestFixture]
    public class FieldCardSidesAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const float WindowTimeoutSeconds = 10f;
        private const float QuestionTimeoutSeconds = 5f;
        private const float SettleSeconds = 3f;
        private const int MaxNextRoundPresses = 4;
        private const string PosePhase = "Phase de pose";
        private const string Fantome = "Fantôme De Japonaise";
        private const string CaptainUrssaf = "Captain URSSAF";
        private const string LeJapon = "Le Japon";
        private const string LeGrenier = "Le grenier";
        private const string ZozanKebab = "Zozan Kebab";
        private const string Canardcity = "Canardcity";
        private const string Incendie = "Incendie";
        private const string Feuille = "Feuille";
        private const string FauxRaccord = "Faux raccord";
        private const string FiltreFmv = "Filtre dégueulasse FMV";
        private const string Convocation = "Convocation au lycée";
        private const string QuestionSide = "Sur quel terrain poser cette carte ?";
        private const string QuestionConfirm = "Ton terrain est déjà occupé. Poser cette carte sur le terrain de ton adversaire ?";
        private const string MyField = "Mon terrain";
        private const string OpponentField = "Terrain adverse";
        private const string Positive = "PositiveButton";
        private const string Negative = "NegativeButton";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PlacementType, PoolType, BusType;
            public object Factory, Placement, Pool, Bus, Menu;
            public object PlayerOne, PlayerTwo, OwnerOne, OwnerTwo;
            public Transform Canvas;
            public Object[] Assets;
        }

        private Game _game;
        private bool _clicked;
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
        // A field card that leaves takes the invocations it names (R1 to R6)
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_1_Incendie_TakesTheJaponInvocationsOfItsSide()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, failures);
                var ghostA = _card;
                yield return PutInvocation(CaptainUrssaf, failures);
                var captain = _card;
                yield return PutField(LeJapon, failures, true);
                var japon = _card;
                yield return PutInvocationOfPlayerTwo(Fantome, failures);
                var ghostB = _card;
                if (ghostA != null && captain != null && japon != null && ghostB != null)
                {
                    yield return DestroyField(Incendie, japon, failures);
                    yield return WaitUntil(() => !ListOf(_game.PlayerOne, "InvocationCards").Contains(ghostA), SettleSeconds);

                    CheckIn("YellowCards", ghostA, Fantome, true, failures);
                    CheckNotIn("InvocationCards", ghostA, Fantome, true, failures);
                    CheckIn("YellowCards", japon, LeJapon, true, failures);
                    CheckIn("InvocationCards", captain, CaptainUrssaf, true, failures);
                    CheckIn("InvocationCards", ghostB, Fantome, false, failures);
                    CheckField(true, null, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_2_FauxRaccord_TakesTheJaponInvocationsWithLeJapon()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, failures);
                var ghost = _card;
                yield return PutField(LeJapon, failures, false);
                var japon = _card;
                var zozan = NewPileCard("Field", ZozanKebab, failures);
                if (ghost != null && japon != null && zozan != null)
                {
                    ShowInPool(zozan);
                    yield return PutDownEffect(FauxRaccord, failures);
                    if (_placed)
                    {
                        yield return WaitForWindow(FauxRaccord, failures);
                        if (_window != null) yield return ChooseWhere(FauxRaccord, ZozanKebab, each => ReferenceEquals(each, zozan), false, failures);

                        const string moment = "Faux raccord put down";
                        yield return Ask(moment, QuestionSide, MyField, OpponentField, failures);
                        if (_questions.Count > 0) yield return Press(moment, QuestionSide, Positive, failures);
                        yield return WaitUntil(() => !ListOf(_game.PlayerOne, "InvocationCards").Contains(ghost), SettleSeconds);

                        CheckField(true, zozan, failures);
                        CheckIn("YellowCards", japon, LeJapon, true, failures);
                        CheckIn("YellowCards", ghost, Fantome, true, failures);
                        CheckNotIn("InvocationCards", ghost, Fantome, true, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_3_Incendie_TakesEveryInvocationOfItsSideWithLeGrenier()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(CaptainUrssaf, failures);
                var captain = _card;
                yield return PutInvocation(Fantome, failures);
                var ghost = _card;
                yield return PutField(LeGrenier, failures, true);
                var grenier = _card;
                if (captain != null && ghost != null && grenier != null)
                {
                    yield return DestroyField(Incendie, grenier, failures);
                    yield return WaitUntil(() => !ListOf(_game.PlayerOne, "InvocationCards").Contains(captain)
                        && !ListOf(_game.PlayerOne, "InvocationCards").Contains(ghost), SettleSeconds);

                    CheckIn("YellowCards", captain, CaptainUrssaf, true, failures);
                    CheckNotIn("InvocationCards", captain, CaptainUrssaf, true, failures);
                    CheckIn("YellowCards", ghost, Fantome, true, failures);
                    CheckNotIn("InvocationCards", ghost, Fantome, true, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_4_Incendie_TakesTheInvocationGivenTheFieldFamilyByConvocation()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeJapon, failures, true);
                var japon = _card;
                yield return PutInvocation(CaptainUrssaf, failures);
                var captain = _card;
                if (japon != null && captain != null)
                {
                    yield return PutDownEffect(Convocation, failures);
                    if (_placed)
                    {
                        yield return WaitUntil(() => Mathf.Approximately(StatOf(captain, "GetCurrentAttack"), 4f), SettleSeconds);
                        yield return DestroyField(Incendie, japon, failures);
                        yield return WaitUntil(() => !ListOf(_game.PlayerOne, "InvocationCards").Contains(captain), SettleSeconds);

                        CheckIn("YellowCards", captain, CaptainUrssaf, true, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // A field card is laid on either side (R7 to R20)
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_5_BothSidesFree_TerrainAdverse_ActsOnTheOpponentInvocations()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, failures);
                var ghostA = _card;
                yield return PutInvocationOfPlayerTwo(Fantome, failures);
                var ghostB = _card;
                yield return LookAtNewField(LeJapon, failures, false);
                var japon = _card;
                if (ghostA != null && ghostB != null && japon != null)
                {
                    CheckOffered("Le Japon, both sides free", true, failures);
                    yield return ClickPutCard();

                    const string moment = "Le Japon put down";
                    yield return Ask(moment, QuestionSide, MyField, OpponentField, failures);
                    CheckField(true, null, failures);
                    CheckField(false, null, failures);
                    if (_questions.Count > 0) yield return Press(moment, QuestionSide, Negative, failures);
                    yield return WaitUntil(() => Mathf.Approximately(StatOf(ghostB, "GetCurrentAttack"), 4f), SettleSeconds);

                    CheckField(false, japon, failures);
                    CheckField(true, null, failures);
                    CheckNotIn("HandCards", japon, LeJapon, true, failures);
                    CheckStat("Le Japon on the side of player two", ghostB, "attack", 4f, failures);
                    CheckStat("Le Japon on the side of player two", ghostA, "attack", 3f, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_6_BothSidesFree_MonTerrain_LaysItOnItsOwnSide()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fantome, failures);
                var ghost = _card;
                yield return LookAtNewField(LeJapon, failures, false);
                var japon = _card;
                if (ghost != null && japon != null)
                {
                    yield return ClickPutCard();

                    const string moment = "Le Japon put down";
                    yield return Ask(moment, QuestionSide, MyField, OpponentField, failures);
                    if (_questions.Count > 0) yield return Press(moment, QuestionSide, Positive, failures);
                    yield return WaitUntil(() => Mathf.Approximately(StatOf(ghost, "GetCurrentAttack"), 4f), SettleSeconds);

                    CheckField(true, japon, failures);
                    CheckField(false, null, failures);
                    CheckStat("Le Japon on the side of player one", ghost, "attack", 4f, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_7_OnlyTheOpponentSideFree_AsksForConfirmation()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(ZozanKebab, failures, false);
                var zozan = _card;
                yield return LookAtNewField(LeJapon, failures, false);
                var japon = _card;
                if (zozan != null && japon != null)
                {
                    CheckOffered("Le Japon, own side taken", true, failures);
                    yield return ClickPutCard();

                    var moment = "Le Japon put down";
                    yield return Ask(moment, QuestionConfirm, "Oui", "Non", failures);
                    if (_questions.Count > 0) yield return Press(moment, QuestionConfirm, Negative, failures);

                    moment = "Non pressed";
                    CheckNotIn("HandCards", japon, LeJapon, true, failures, true);
                    CheckField(false, null, failures);
                    if (Questions(QuestionConfirm).Count > 0) failures.Add($"{moment}: question \"{QuestionConfirm}\" still open");

                    // Put it down again: the same card is looked at, then put down.
                    yield return Look(japon);
                    yield return ClickPutCard();
                    moment = "Le Japon put down again";
                    yield return Ask(moment, QuestionConfirm, "Oui", "Non", failures);
                    if (_questions.Count > 0) yield return Press(moment, QuestionConfirm, Positive, failures);
                    yield return WaitUntil(() => ReferenceEquals(FieldOf(false), japon), SettleSeconds);

                    CheckField(false, japon, failures);
                    CheckNotIn("HandCards", japon, LeJapon, true, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_8_OnlyItsOwnSideFree_IsLaidWithoutAQuestion()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return SetFieldOfPlayerTwo(ZozanKebab, failures, false);
                var zozan = _card;
                yield return LookAtNewField(LeJapon, failures, false);
                var japon = _card;
                if (zozan != null && japon != null)
                {
                    CheckOffered("Le Japon, opponent side taken", true, failures);
                    yield return ClickPutCard();
                    yield return new WaitForSeconds(0.5f);

                    const string moment = "Le Japon put down";
                    foreach (var text in new[] { QuestionSide, QuestionConfirm })
                    {
                        if (Questions(text).Count > 0) failures.Add($"{moment}: question \"{text}\" asked, expected none");
                    }

                    CheckField(true, japon, failures);
                    CheckNotIn("HandCards", japon, LeJapon, true, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_9_NoFreeSide_IsGreyed()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(ZozanKebab, failures, false);
                var zozan = _card;
                yield return SetFieldOfPlayerTwo(Canardcity, failures, false);
                var canardcity = _card;
                if (zozan != null && canardcity != null)
                {
                    yield return LookAtNewField(LeJapon, failures, false);
                    if (_card != null) CheckOffered("Le Japon, both sides taken", false, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_10_FieldCardOnTheOpponentSide_GoesToTheYellowBinOfItsLayer()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return LookAtNewField(LeJapon, failures, true);
                var japon = _card;
                if (japon != null)
                {
                    yield return ClickPutCard();

                    const string moment = "Le Japon put down";
                    yield return Ask(moment, QuestionSide, MyField, OpponentField, failures);
                    if (_questions.Count > 0) yield return Press(moment, QuestionSide, Negative, failures);
                    ShowInPool(japon);

                    yield return DestroyField(Incendie, japon, failures);
                    yield return WaitUntil(() => ListOf(_game.PlayerOne, "YellowCards").Contains(japon)
                        || ListOf(_game.PlayerTwo, "YellowCards").Contains(japon), SettleSeconds);

                    CheckIn("YellowCards", japon, LeJapon, true, failures);
                    CheckNotIn("YellowCards", japon, LeJapon, false, failures);
                    CheckField(false, null, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_11_FauxRaccord_ReplacesTheFieldCardOfTheOpponentSide()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return SetFieldOfPlayerTwo(LeJapon, failures, false);
                var japon = _card;
                yield return PutInvocationOfPlayerTwo(Fantome, failures);
                var ghostB = _card;
                var zozan = NewPileCard("Field", ZozanKebab, failures);
                if (japon != null && ghostB != null && zozan != null)
                {
                    ShowInPool(zozan);
                    yield return PutDownEffect(FauxRaccord, failures);
                    if (_placed)
                    {
                        yield return WaitForWindow(FauxRaccord, failures);
                        if (_window != null) yield return ChooseWhere(FauxRaccord, ZozanKebab, each => ReferenceEquals(each, zozan), false, failures);

                        const string moment = "Faux raccord put down";
                        yield return Ask(moment, QuestionSide, MyField, OpponentField, failures);
                        if (_questions.Count > 0) yield return Press(moment, QuestionSide, Negative, failures);
                        yield return WaitUntil(() => !ListOf(_game.PlayerTwo, "InvocationCards").Contains(ghostB), SettleSeconds);

                        CheckField(false, zozan, failures);
                        CheckField(true, null, failures);
                        CheckIn("YellowCards", japon, LeJapon, false, failures);
                        CheckIn("YellowCards", ghostB, Fantome, false, failures);
                        CheckNotIn("InvocationCards", ghostB, Fantome, false, failures);
                    }
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Filtre dégueulasse FMV needs a field card (R21, R22)
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_12_FiltreDegueulasseFmv_NeedsAFieldCardOnABoard()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return LookAtNewEffect(FiltreFmv, failures);
                if (_card != null) CheckOffered("Filtre dégueulasse FMV, no field card", false, failures);

                yield return PutField(LeJapon, failures, false);
                if (_card != null)
                {
                    yield return LookAtNewEffect(FiltreFmv, failures);
                    if (_card != null) CheckOffered("Filtre dégueulasse FMV, Le Japon on the board", true, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // The families of Convocation au lycée leave with it (R23, R24)
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f67_13_ConvocationDestroyedByFeuille_TakesItsFamiliesAway()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutField(LeJapon, failures, true);
                var japon = _card;
                yield return PutInvocation(CaptainUrssaf, failures);
                var captain = _card;
                if (japon != null && captain != null)
                {
                    yield return PutDownEffect(Convocation, failures);
                    var convocation = _card;
                    if (_placed)
                    {
                        ShowInPool(convocation);
                        yield return WaitUntil(() => Mathf.Approximately(StatOf(captain, "GetCurrentAttack"), 4f), SettleSeconds);
                        CheckStat("Convocation au lycée put down", captain, "attack", 4f, failures);

                        // Feuille: its first window lists the hand (the first card is discarded), its second the board.
                        foreach (var inHand in ListOf(_game.PlayerOne, "HandCards").Cast<object>().ToList()) ShowInPool(inHand);
                        yield return PutDownEffect(Feuille, failures);
                        if (_placed)
                        {
                            yield return WaitForWindow(Feuille, failures);
                            if (_window != null) yield return ChooseWhere(Feuille, "the first card", each => true, true, failures);

                            yield return WaitForWindow(Feuille, failures);
                            if (_window != null) yield return ChooseWhere(Feuille, Convocation, each => ReferenceEquals(each, convocation), false, failures);

                            yield return WaitUntil(() => ListOf(_game.PlayerOne, "YellowCards").Contains(convocation)
                                && Mathf.Approximately(StatOf(captain, "GetCurrentAttack"), 3f), SettleSeconds);

                            CheckIn("YellowCards", convocation, Convocation, true, failures);
                            CheckNotIn("EffectCards", convocation, Convocation, true, failures);
                            CheckFamilies("Feuille put down", captain, new[] { "Comics" }, failures);
                            CheckStat("Feuille put down", captain, "attack", 3f, failures);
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
                    UnityEngine.Random.InitState(20261221);  // the same random decks at each run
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

            var menuType = FindType("InGameMenuScript");
            game.Menu = menuType == null ? null : Object.FindFirstObjectByType(menuType);
            if (game.Menu == null)
            {
                failures.Add("Game: no GameSceneScope (the menu of the scene was not found)");
                return false;
            }

            var playerType = FindType("PlayerCards");
            var players = playerType == null ? new Object[0] : Object.FindObjectsByType(playerType, FindObjectsSortMode.None);
            game.PlayerOne = players.FirstOrDefault(each => (bool)playerType.GetProperty("IsPlayerOne").GetValue(each));
            game.PlayerTwo = players.FirstOrDefault(each => !(bool)playerType.GetProperty("IsPlayerOne").GetValue(each));
            if (game.PlayerOne == null || game.PlayerTwo == null)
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

        private object FieldOf(bool playerOne) => SideOf(playerOne).GetType().GetProperty("FieldCard").GetValue(SideOf(playerOne));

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

        /// <summary>A new card on top of the pile of player one, the cards of that title the pile held taken out first.</summary>
        private object NewPileCard(string kind, string name, List<string> failures)
        {
            var deck = ListOf(_game.PlayerOne, "Deck");
            for (var index = deck.Count - 1; index >= 0; index--)
            {
                if (TitleOf(deck[index]) == name) deck.RemoveAt(index);
            }

            var card = NewCard(kind, name, true, failures, false);
            if (card != null) deck.Add(card);
            return card;
        }

        /// <summary>An invocation put down by player one, as the game puts it; _card is it, null when it was not placed.</summary>
        private IEnumerator PutInvocation(string name, List<string> failures)
        {
            _card = null;
            var card = NewCard("Invocation", name, true, failures, true, true);
            if (card == null) yield break;

            var result = Call(_game.PlacementType, _game.Placement, "PlaceInvocationCard", card, _game.Canvas);
            yield return Frames(2);
            if (!(result is true) && !ListOf(_game.PlayerOne, "InvocationCards").Contains(card))
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            ShowInPool(card);
            _card = card;
        }

        /// <summary>An invocation put on the side of player two without being played; _card is it.</summary>
        private IEnumerator PutInvocationOfPlayerTwo(string name, List<string> failures)
        {
            _card = null;
            var card = NewCard("Invocation", name, false, failures, false);
            if (card == null) yield break;

            ListOf(_game.PlayerTwo, "InvocationCards").Add(card);
            yield return Frames(2);
            _card = card;
        }

        /// <summary>A field card put down by player one with the placement service; _card is it, null when it was not placed.</summary>
        private IEnumerator PutField(string name, List<string> failures, bool forWindow)
        {
            _card = null;
            var card = NewCard("Field", name, true, failures, true, forWindow);
            if (card == null) yield break;

            var placed = Call(_game.PlacementType, _game.Placement, "PlaceFieldCard", card) is true;
            yield return Frames(2);
            if (!placed)
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            if (forWindow) ShowInPool(card);
            _card = card;
        }

        /// <summary>A field card of player two, set through the setter of the side; _card is it.</summary>
        private IEnumerator SetFieldOfPlayerTwo(string name, List<string> failures, bool forWindow)
        {
            _card = null;
            var card = NewCard("Field", name, false, failures, false, forWindow);
            if (card == null) yield break;

            _game.PlayerTwo.GetType().GetProperty("FieldCard").SetValue(_game.PlayerTwo, card);
            yield return Frames(2);
            _card = card;
        }

        /// <summary>A new field card in the hand of player one, looked at as a tap on it does; _card is it, null when it could not be made.</summary>
        private IEnumerator LookAtNewField(string name, List<string> failures, bool forWindow)
        {
            _card = null;
            var card = NewCard("Field", name, true, failures, true, forWindow);
            if (card == null) yield break;

            _card = card;
            yield return Look(card);
        }

        /// <summary>A new effect card in the hand of player one, looked at as a tap on it does; _card is it, null when it could not be made.</summary>
        private IEnumerator LookAtNewEffect(string name, List<string> failures)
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
            yield return LookAtNewEffect(name, failures);
            if (_card == null) yield break;

            yield return ClickPutCard();
            _placed = ListOf(_game.PlayerOne, "EffectCards").Contains(_card);
            if (!_placed) failures.Add($"{name}: not placed");
        }

        /// <summary>An effect card that destroys a field card is put down and the field card is chosen in its window.</summary>
        private IEnumerator DestroyField(string effect, object field, List<string> failures)
        {
            yield return PutDownEffect(effect, failures);
            if (!_placed) yield break;

            yield return WaitForWindow(effect, failures);
            if (_window == null) yield break;

            CheckWindowTitles(effect, new List<string> { TitleOf(field) }, failures);
            yield return ChooseWhere(effect, TitleOf(field), each => ReferenceEquals(each, field), false, failures);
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

        /// <summary>
        /// Waits for the question, counts the ones open and reads the buttons of the first: the labels of PositiveButton
        /// and NegativeButton, and OkButton hidden. _questions holds the questions open.
        /// </summary>
        private IEnumerator Ask(string moment, string text, string positive, string negative, List<string> failures)
        {
            yield return WaitForQuestions(text);
            if (_questions.Count == 0)
            {
                failures.Add($"{moment}: no question \"{text}\"");
                yield break;
            }

            if (_questions.Count > 1) failures.Add($"{moment}: {_questions.Count} questions \"{text}\", expected 1");

            var description = _questions[0];
            foreach (var (name, expected) in new[] { (Positive, positive), (Negative, negative) })
            {
                var button = ButtonOf(description, name);
                var found = button == null || !button.gameObject.activeInHierarchy ? "(hidden)" : LabelOf(button);
                if (found != Flat(expected).Trim()) failures.Add($"{moment}: button {name} reads \"{found}\", expected \"{expected}\"");
            }

            var ok = ButtonOf(description, "OkButton");
            if (ok != null && ok.gameObject.activeInHierarchy) failures.Add($"{moment}: OkButton shown, expected hidden");
        }

        /// <summary>Presses a button of the message box of the question: its click, then the box closes.</summary>
        private IEnumerator Press(string moment, string question, string buttonName, List<string> failures)
        {
            var description = Questions(question).FirstOrDefault();
            var button = description == null ? null : ButtonOf(description, buttonName);
            if (button == null)
            {
                failures.Add($"{moment}: no button \"{buttonName}\" under \"{question}\"");
                yield break;
            }

            button.onClick.Invoke();
            yield return Frames(2);
            yield return WaitUntil(() => Questions(question).Count == 0, QuestionTimeoutSeconds);
        }

        /// <summary>The button of this name of the message box that holds the DescriptionText (a child of the same object).</summary>
        private static Button ButtonOf(Component description, string name)
        {
            var box = description.transform.parent;
            if (box == null) return null;

            var direct = box.Find(name);
            if (direct != null) return direct.GetComponent<Button>();
            return box.GetComponentsInChildren<Button>(true).FirstOrDefault(each => each.name == name);
        }

        private static string LabelOf(Button button)
        {
            var textType = FindType("TMPro.TMP_Text");
            var label = textType == null ? null : button.GetComponentInChildren(textType, true);
            return label == null ? "" : Flat(textType.GetProperty("text").GetValue(label) as string ?? "").Trim();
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

        private void CheckWindowTitles(string card, List<string> expected, List<string> failures)
        {
            var found = Slots(_window).Select(slot => TitleOf(slot.Card)).ToList();
            var sameCards = found.OrderBy(title => title, StringComparer.Ordinal).SequenceEqual(expected.OrderBy(title => title, StringComparer.Ordinal));
            if (!sameCards) failures.Add($"{card}: window lists [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
        }

        /// <summary>
        /// Taps the first slot whose card is wanted and presses OkButton of the window. When another window opens next
        /// (another is true), the window of the first one must have closed or must list other cards.
        /// </summary>
        private IEnumerator ChooseWhere(string card, string label, Func<object, bool> wanted, bool another, List<string> failures)
        {
            var window = _window;
            var slots = Slots(window);
            var chosen = slots.FirstOrDefault(each => wanted(each.Card));
            if (chosen.Slot == null)
            {
                failures.Add($"{card}: window lists [{string.Join(", ", slots.Select(each => TitleOf(each.Card)))}], expected [{label}]");
                yield break;
            }

            var before = slots.Select(each => each.Card).ToList();
            var title = TitleOf(chosen.Card);
            ExecuteEvents.Execute<IPointerClickHandler>(chosen.Slot, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            yield return Frames(2);
            var ok = OkButtonOf(window);
            if (ok != null) ok.onClick.Invoke();
            yield return Frames(2);

            if (another)
            {
                yield return WaitUntil(() =>
                {
                    var open = FindWindow();
                    return open == null || !SameCards(Slots(open).Select(each => each.Card).ToList(), before);
                }, WindowTimeoutSeconds);
            }

            var still = FindWindow();
            if (still != null && (!another || SameCards(Slots(still).Select(each => each.Card).ToList(), before)))
                failures.Add($"{card}: {title} could not be chosen (window still open after OK)");
        }

        private static bool SameCards(List<object> one, List<object> two) =>
            one.Count == two.Count && one.Zip(two, (first, second) => ReferenceEquals(first, second)).All(same => same);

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

        private static readonly Dictionary<string, string> Places = new Dictionary<string, string>
        {
            { "YellowCards", "yellow bin" },
            { "InvocationCards", "invocations" },
            { "HandCards", "hand" },
            { "EffectCards", "effect cards" }
        };

        /// <summary>The card is in this list of the side.</summary>
        private void CheckIn(string list, object card, string name, bool playerOne, List<string> failures)
        {
            if (!ListOf(SideOf(playerOne), list).Contains(card)) failures.Add($"{name}: not in the {Places[list]} of {Side(playerOne)}");
        }

        /// <summary>The card is not in this list of the side. With back, it is the other way: it is expected in it.</summary>
        private void CheckNotIn(string list, object card, string name, bool playerOne, List<string> failures, bool back = false)
        {
            var held = ListOf(SideOf(playerOne), list).Contains(card);
            if (back && !held) failures.Add($"{name}: not in the {Places[list]} of {Side(playerOne)}");
            if (!back && held) failures.Add($"{name}: still in the {Places[list]} of {Side(playerOne)}");
        }

        private void CheckField(bool playerOne, object expected, List<string> failures)
        {
            var found = FieldOf(playerOne);
            if (ReferenceEquals(found, expected)) return;

            failures.Add($"field card of {Side(playerOne)}: {(found == null ? "none" : TitleOf(found))}, expected {(expected == null ? "none" : TitleOf(expected))}");
        }

        private void CheckOffered(string label, bool expectedOffered, List<string> failures)
        {
            var button = _game.Menu.GetType().GetField("putCardButton")?.GetValue(_game.Menu) as Button;
            var offered = button != null && button.interactable;
            if (offered && !expectedOffered) failures.Add($"{label}: \"Poser la carte\" offered, expected greyed");
            if (!offered && expectedOffered) failures.Add($"{label}: \"Poser la carte\" greyed, expected offered");
        }

        private static float StatOf(object invocation, string getter) => (float)invocation.GetType().GetMethod(getter).Invoke(invocation, null);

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
                Debug.Log($"[F67 test] {interfaceType.Name}.{method} threw {(error.InnerException ?? error).GetType().Name}: {(error.InnerException ?? error).Message}");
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
