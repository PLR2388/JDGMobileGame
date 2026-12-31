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
    /// F57: a game that starts has its two players in IPlayerRepository, and the repository and the screen
    /// (PlayerCards, PlayerStatus, HealthUI) hold the same cards and life points at every moment.
    /// The game is entered through its menu. Its types are reached by reflection and by type name, so that this
    /// file compiles before the code of F57 exists. Every comparison asks the repository again for its player.
    /// </summary>
    [TestFixture]
    public class PlayerRepositoryAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const int MaxNextRoundPresses = 4;
        private const float FullLife = 30f;
        private const string PosePhase = "Phase de pose";
        private const string Invocation = "Fantôme De Japonaise";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        // { zone in the messages, member of PlayerCards, member of Player }
        private static readonly string[][] Zones =
        {
            new[] { "pile", "Deck", "Deck" },
            new[] { "hand", "HandCards", "Hand" },
            new[] { "yellow bin", "YellowCards", "Graveyard" },
            new[] { "invocations", "InvocationCards", "Field" },
            new[] { "effect cards", "EffectCards", "EffectCards" },
            new[] { "field card", "FieldCard", "FieldCard" },
        };

        private static readonly Dictionary<string, Type> KnownTypes = new Dictionary<string, Type>();

        private bool _clicked;
        private Game _game;

        private sealed class Side
        {
            public string Name;
            public object Cards;       // PlayerCards
            public object Status;      // PlayerStatus
            public object Id;          // JDG.Domain.ValueObjects.PlayerId
            public object Owner;       // JDG.Domain.CardOwner
            public string TextField;   // field of HealthUI that holds the life text of this side
        }

        private sealed class Game
        {
            public object Container;
            public object Repository;
            public Side One;
            public Side Two;

            public IEnumerable<Side> Sides => new[] { One, Two };
        }

        [SetUp]
        public void SetUp()
        {
            // No criterion of F57 is about the console: a stray error of an unrelated system must not decide a test.
            LogAssert.ignoreFailingMessages = true;
            _game = null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_LifeText_HasTheCommaOfTheGame_OnAnEnglishPhone()
        {
            var failures = new List<string>();

            yield return EnterGame(failures);
            if (_game != null)
            {
                var service = Service(_game, "JDG.Application.Services.IPlayerService", failures);
                var serviceType = FindType("JDG.Application.Services.IPlayerService");
                if (Member(Object.FindFirstObjectByType(FindType("HealthUI")), "_localizationService") == null)
                    failures.Add("HealthUI did not receive its localization service");

                var culture = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                    Call(failures, serviceType, service, "SetHealth", _game.Two.Owner, 27.5f);
                    var text = HealthText(_game.Two);
                    if (text != "27,5 / 30") failures.Add($"life text of player two: \"{text}\", expected \"27,5 / 30\"");
                }
                finally
                {
                    CultureInfo.CurrentCulture = culture;
                    Call(failures, serviceType, service, "SetHealth", _game.Two.Owner, FullLife);
                }
            }

            Finish(failures);
        }

        // F57.1: R1, R2, R3 and the start of R5.
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f57_1_GameStart_RepositoryHoldsBothPlayersAsTheScreenShows()
        {
            var failures = new List<string>();

            yield return EnterGame(failures);
            if (_game != null)
            {
                foreach (var side in _game.Sides) CompareSide(_game, side, "game start", failures, cards: true, expectFullLife: true);
            }

            Finish(failures);
        }

        // F57.1: R4.
        [UnityTest, Timeout(240000)]
        public IEnumerator test_f57_1_SecondGame_StartsBothPlayersAt30()
        {
            var failures = new List<string>();

            yield return EnterGame(failures);
            if (_game != null)
            {
                var service = Service(_game, "JDG.Application.Services.IPlayerService", failures);
                if (service != null)
                {
                    Call(failures, FindType("JDG.Application.Services.IPlayerService"), service, "SetHealth", _game.Two.Owner, 12f);
                }

                yield return EnterGame(failures);
            }

            if (_game != null)
            {
                foreach (var side in _game.Sides)
                {
                    CompareSide(_game, side, "second game start", failures, cards: false, expectFullLife: true);
                    var text = HealthText(side);
                    var expected = LifeText(FullLife);
                    if (text != expected) failures.Add($"second game start: {side.Name}: life text \"{text}\", expected \"{expected}\"");
                }

                // Clean-up after the checks: before F57 nothing resets the service, and the 12 would reach the next tests.
                var again = Service(_game, "JDG.Application.Services.IPlayerService", new List<string>());
                if (again != null) Call(new List<string>(), FindType("JDG.Application.Services.IPlayerService"), again, "SetHealth", _game.Two.Owner, FullLife);
            }

            Finish(failures);
        }

        // F57.2: R5 (game start), R6 (draw), R7 (put down), R8 (attack that destroys an invocation).
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f57_2_DrawPutDownAndAttack_RepositoryFollowsTheScreen()
        {
            var failures = new List<string>();

            yield return EnterGame(failures);
            if (_game == null) Finish(failures);
            var game = _game;

            var fantome = Resources.LoadAll<ScriptableObject>("Cards").FirstOrDefault(card => Named(card, Invocation));
            if (fantome == null)
            {
                failures.Add($"Cards: {Invocation} not found by Resources.LoadAll(\"Cards\")");
                Finish(failures);
            }

            var drawType = FindType("ICardDrawService");
            var factoryType = FindType("ICardFactory");
            var placementType = FindType("ICardPlacementService");
            var combatType = FindType("JDG.Application.Services.ICombatService");
            var draw = Service(game, "ICardDrawService", failures);
            var factory = Service(game, "ICardFactory", failures);
            var placement = Service(game, "ICardPlacementService", failures);
            var combat = Service(game, "JDG.Application.Services.ICombatService", failures);
            var stateType = FindType("JDG.Infrastructure.Services.GameStateService");
            var state = Service(game, "JDG.Infrastructure.Services.GameStateService", failures);
            if (draw == null || factory == null || placement == null || combat == null || state == null) Finish(failures);

            var canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.isRootCanvas && each.renderMode == RenderMode.ScreenSpaceOverlay);

            // R5: the game has started.
            CompareBoth(game, "game start", failures);

            // The state of the game (phase, turn, current player) is a root singleton that nothing resets between two
            // games of one session: Draw() of a later game moves the phase on from the one the earlier game left (Choose
            // becomes Attack) while the round text says "Phase de pose". Put it back to the choose phase of player one,
            // as a game in a fresh session has it, so that the draw and the put-down below act on player one.
            Call(failures, stateType, state, "ResetGame");
            Call(failures, stateType, state, "SetPhase", Enum.Parse(FindType("JDG.Domain.Phase"), "Choose"));

            // R6: a draw.
            var handBefore = Items(Member(game.One.Cards, "HandCards")).Count;
            Call(failures, drawType, draw, "DrawCard", new UnityAction(() => { }));
            yield return null;
            yield return null;
            var handAfter = Items(Member(game.One.Cards, "HandCards")).Count;
            if (handAfter <= handBefore) failures.Add("after a draw: the hand of player one did not grow");
            CompareBoth(game, "after a draw", failures);

            // R7: a card of the hand is put down. Cards go on the board in the choose phase, set above.
            var mine = Call(failures, factoryType, factory, "CreateInvocationCard", fantome, game.One.Owner);
            var placed = false;
            if (mine != null)
            {
                AddTo(failures, game.One.Cards, "HandCards", mine);
                placed = Call(failures, placementType, placement, "PlaceInvocationCard", mine, canvas == null ? null : canvas.transform) is true;
            }

            yield return null;
            yield return null;
            if (!placed) failures.Add($"after a card of the hand is put down: {Invocation} not placed on the field");
            CompareBoth(game, "after a card of the hand is put down", failures);

            // R8: an attack that destroys an invocation of player two.
            var theirs = Call(failures, factoryType, factory, "CreateInvocationCard", fantome, game.Two.Owner);
            if (placed && theirs != null)
            {
                AddTo(failures, game.Two.Cards, "InvocationCards", theirs);
                SetMember(mine, "Attack", 20f);
                SetMember(theirs, "Defense", 1f);
                SetMember(combat, combatType, "Attacker", mine, failures);
                SetMember(combat, combatType, "Opponent", theirs, failures);
                Call(failures, combatType, combat, "HandleAttack");
                yield return null;
                yield return null;

                var yellow = Items(Member(game.Two.Cards, "YellowCards"));
                if (!yellow.Any(card => ReferenceEquals(card, theirs)))
                {
                    failures.Add($"after an attack that destroys an invocation: {Invocation} of player two not in the yellow bin");
                }
            }

            CompareBoth(game, "after an attack that destroys an invocation", failures);

            Finish(failures);
        }

        // F57.3: R9, R10, R11.
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f57_3_DamageAbility_LowersTheLifeTheScreenShows()
        {
            var failures = new List<string>();

            yield return EnterGame(failures);
            if (_game != null)
            {
                var game = _game;
                var eventBus = Service(game, "JDG.Application.IEventBus", failures);
                var before = ScreenLife(game.Two);
                var expected = before - 3f;

                // No frame passes between the ability and what is read: "at once".
                Execute(failures, "JDG.Application.Abilities.DamagePlayerAbility",
                    new[] { DefaultAbilityName(), 3, true, game.Repository, eventBus }, Context(game, game.One, game.Two));
                var life = ScreenLife(game.Two);
                var text = HealthText(game.Two);
                var player = GetPlayer(game, game.Two, failures);

                if (!Same(life, expected)) failures.Add($"life of player two on screen: {Num(life)}, expected {Num(expected)}");
                var expectedText = LifeText(expected);
                if (text != expectedText) failures.Add($"life text of player two: \"{text}\", expected \"{expectedText}\"");
                var repositoryLife = player != null && Member(player, "Health") is float health ? health : float.NaN;
                if (!Same(repositoryLife, expected))
                {
                    var found = player == null ? "none" : Num(repositoryLife);
                    failures.Add($"life of player two in the repository: {found}, expected {Num(expected)}");
                }
            }

            Finish(failures);
        }

        // F57.3: R11, R12.
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f57_3_SearchDeckAbility_PutsTheCardInTheHandTheScreenShows()
        {
            var failures = new List<string>();

            yield return EnterGame(failures);
            if (_game != null)
            {
                var game = _game;
                var eventBus = Service(game, "JDG.Application.IEventBus", failures);

                // The type of the top card of the pile, and the first card of that type, as the repository sees them.
                // With no player in the repository the ability still runs, so that its own message is on record.
                var player = GetPlayer(game, game.One, new List<string>());
                var pile = player == null ? new List<object>() : Items(Member(player, "Deck"));
                var type = pile.Count > 0 ? Member(pile[pile.Count - 1], "Type") : null;
                type = type ?? Enum.Parse(FindType("JDG.Domain.Enums.CardType"), "Invocation");
                var expectedTitle = pile.Where(card => Equals(Member(card, "Type"), type)).Select(card => Member(card, "Title") as string).FirstOrDefault();
                var deckBefore = Items(Member(game.One.Cards, "Deck"));

                // No frame passes between the ability and what is read: "at once".
                Execute(failures, "JDG.Application.Abilities.SearchDeckAbility",
                    new[] { DefaultAbilityName(), type, null, game.Repository, eventBus }, Context(game, game.One, game.Two));
                var deckAfter = Items(Member(game.One.Cards, "Deck"));
                var hand = Items(Member(game.One.Cards, "HandCards"));

                var expectedCount = deckBefore.Count - 1;
                if (deckAfter.Count != expectedCount) failures.Add($"pile of player one on screen: {deckAfter.Count} cards, expected {expectedCount}");
                if (expectedTitle != null)
                {
                    var left = deckBefore.Where(card => !deckAfter.Any(other => ReferenceEquals(other, card)));
                    var inHand = left.Any(card => (Member(card, "Title") as string) == expectedTitle && hand.Any(other => ReferenceEquals(other, card)));
                    if (!inHand) failures.Add($"{expectedTitle}: not in the hand the screen shows");
                }
            }

            Finish(failures);
        }

        // ---- Entering the game -------------------------------------------------------------------------------

        /// <summary>Enters Game from _preload through its menu, waits 3 s, and sets _game (null when it failed).</summary>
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
                _game = Capture(failures);
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private static Game Capture(List<string> failures)
        {
            var scopeType = FindType("GameSceneScope");
            var scope = scopeType == null ? null : Object.FindFirstObjectByType(scopeType);
            var container = scope == null ? null : scopeType.GetProperty("Container")?.GetValue(scope);
            if (container == null)
            {
                failures.Add("Game: no GameSceneScope");
                return null;
            }

            var game = new Game { Container = container };
            game.Repository = Service(game, "JDG.Application.Repositories.IPlayerRepository", failures);
            var playerIdType = FindType("JDG.Domain.ValueObjects.PlayerId");
            var ownerType = FindType("JDG.Domain.CardOwner");
            var cards = Object.FindObjectsByType(FindType("PlayerCards"), FindObjectsSortMode.None);
            var statuses = Object.FindObjectsByType(FindType("PlayerStatus"), FindObjectsSortMode.None);

            Side Build(bool one)
            {
                var number = one ? "1" : "2";
                return new Side
                {
                    Name = one ? "player one" : "player two",
                    Cards = cards.FirstOrDefault(each => (bool)Member(each, "IsPlayerOne") == one),
                    Status = statuses.FirstOrDefault(each => (bool)Member(each, "isP1") == one),
                    Id = playerIdType.GetProperty("Player" + number).GetValue(null),
                    Owner = Enum.Parse(ownerType, "Player" + number),
                    TextField = "healthP" + number + "Text",
                };
            }

            game.One = Build(true);
            game.Two = Build(false);
            if (game.Repository == null) return null;
            foreach (var side in game.Sides)
            {
                if (side.Cards != null && side.Status != null) continue;
                failures.Add($"Game: no PlayerCards or PlayerStatus for {side.Name}");
                return null;
            }

            return game;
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
            var wanted = label.Normalize(System.Text.NormalizationForm.FormC);
            var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                    .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim()
                        .Normalize(System.Text.NormalizationForm.FormC) == wanted));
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
            var label = Member(manager, "roundText");
            return (label?.GetType().GetProperty("text")?.GetValue(label) as string)?.Trim() ?? "";
        }

        // ---- What the screen shows ---------------------------------------------------------------------------

        private static float ScreenLife(Side side) =>
            (float)FindType("PlayerStatus").GetMethod("GetCurrentHealth").Invoke(side.Status, null);

        /// <summary>The text of HealthUI for this side; a note in its place when there is none.</summary>
        private static string HealthText(Side side)
        {
            var healthType = FindType("HealthUI");
            var health = healthType == null ? null : Object.FindFirstObjectByType(healthType);
            var label = Member(health, side.TextField);
            return label == null ? "(no HealthUI text)" : label.GetType().GetProperty("text")?.GetValue(label) as string;
        }

        /// <summary>The life text the game writes for a number of life points, in French: "27,5 / 30".</summary>
        private static string LifeText(float life) => string.Format(CultureInfo.GetCultureInfo("fr-FR"), "{0} / {1}", life, FullLife);

        // ---- Comparing the repository with the screen --------------------------------------------------------

        private static void CompareBoth(Game game, string moment, List<string> failures)
        {
            foreach (var side in game.Sides) CompareSide(game, side, moment, failures, cards: true, expectFullLife: false);
        }

        private static void CompareSide(Game game, Side side, string moment, List<string> failures, bool cards, bool expectFullLife)
        {
            var player = GetPlayer(game, side, failures);
            if (player == null)
            {
                failures.Add($"{moment}: {side.Name}: GetPlayer gave no player");
                return;
            }

            var repositoryLife = Member(player, "Health") is float health ? health : float.NaN;
            var screenLife = ScreenLife(side);
            if (expectFullLife && !Same(repositoryLife, FullLife)) failures.Add($"{moment}: {side.Name}: life {Num(repositoryLife)}, expected 30");
            if (!Same(repositoryLife, screenLife)) failures.Add($"{moment}: {side.Name}: life {Num(repositoryLife)}, screen {Num(screenLife)}");
            if (!cards) return;

            foreach (var zone in Zones)
            {
                var label = zone[0];
                var withStats = label == "invocations";
                if (!HasMember(player, zone[2]))
                {
                    failures.Add($"{moment}: {side.Name}: {label}: repository has no {zone[2]}");
                    continue;
                }

                var repository = Describe(Member(player, zone[2]), withStats);
                var screen = Describe(Member(side.Cards, zone[1]), withStats);
                if (!repository.SequenceEqual(screen))
                {
                    failures.Add($"{moment}: {side.Name}: {label}: repository [{string.Join(", ", repository)}], screen [{string.Join(", ", screen)}]");
                }
            }
        }

        /// <summary>Asks the repository for the player of this side; null when it gives none.</summary>
        private static object GetPlayer(Game game, Side side, List<string> failures) =>
            Call(failures, FindType("JDG.Application.Repositories.IPlayerRepository"), game.Repository, "GetPlayer", side.Id);

        /// <summary>A zone as an ordered list of titles, each invocation as "title attack/defence".</summary>
        private static List<string> Describe(object zone, bool withStats)
        {
            if (zone == null) return new List<string>();
            var cards = zone is IEnumerable list && !(zone is string) ? list.Cast<object>() : new[] { zone };
            return cards.Where(card => card != null).Select(card =>
            {
                var title = Member(card, "Title") as string ?? "?";
                if (!withStats) return title;
                var attack = Member(card, "Attack");
                var defence = Member(card, "Defense");
                if (attack == null)
                {
                    var stats = Member(card, "Stats");  // the domain card keeps them in Stats
                    attack = Member(stats, "Attack");
                    defence = Member(stats, "Defense");
                }

                return $"{title} {Num(attack)}/{Num(defence)}";
            }).ToList();
        }

        // ---- Abilities ---------------------------------------------------------------------------------------

        private static object DefaultAbilityName() => Enum.Parse(FindType("JDG.Domain.AbilityName"), "Default");

        private static object Context(Game game, Side current, Side opponent)
        {
            var type = FindType("JDG.Application.Abilities.AbilityContext");
            var constructor = type?.GetConstructors().FirstOrDefault(each => each.GetParameters().Length == 4);
            return constructor?.Invoke(new[] { current.Id, opponent.Id, null, DefaultAbilityName() });
        }

        /// <summary>Builds the ability, runs it, and records "&lt;ability&gt;: &lt;message&gt;" when it does not succeed.</summary>
        private static void Execute(List<string> failures, string typeName, object[] constructorArguments, object context)
        {
            var type = FindType(typeName);
            var constructor = type?.GetConstructors().FirstOrDefault(each => each.GetParameters().Length == constructorArguments.Length);
            if (constructor == null || context == null)
            {
                failures.Add($"{typeName}: cannot be built");
                return;
            }

            try
            {
                var ability = constructor.Invoke(constructorArguments);
                var result = type.GetMethod("Execute").Invoke(ability, new[] { context });
                if (!(Member(result, "IsSuccess") is true)) failures.Add($"{type.Name}: {Member(result, "Message")}");
            }
            catch (TargetInvocationException error)
            {
                failures.Add($"{type.Name}: {(error.InnerException ?? error).GetType().Name}: {(error.InnerException ?? error).Message}");
            }
        }

        // ---- Reflection helpers ------------------------------------------------------------------------------

        private static bool HasMember(object target, string name)
        {
            var type = target.GetType();
            return type.GetField(name, AnyInstance) != null
                || type.GetProperties(AnyInstance).Any(each => each.Name == name && each.GetIndexParameters().Length == 0);
        }

        /// <summary>A field or a property of an object; null when there is none. PlayerCards has both kinds.</summary>
        private static object Member(object target, string name)
        {
            if (target == null) return null;
            var type = target.GetType();
            var field = type.GetField(name, AnyInstance);
            if (field != null) return field.GetValue(target);
            var property = type.GetProperties(AnyInstance).FirstOrDefault(each => each.Name == name && each.GetIndexParameters().Length == 0);
            return property?.GetValue(target);
        }

        private static void SetMember(object target, string name, object value)
        {
            var property = target.GetType().GetProperties(AnyInstance).First(each => each.Name == name);
            property.SetValue(target, value);
        }

        private static void SetMember(object target, Type owner, string name, object value, List<string> failures)
        {
            try
            {
                owner.GetProperty(name).SetValue(target, value);
            }
            catch (TargetInvocationException error)
            {
                failures.Add($"{owner.Name}.{name}: {(error.InnerException ?? error).GetType().Name}: {(error.InnerException ?? error).Message}");
            }
        }

        /// <summary>Calls a method of an interface on an object of the game; null when the call fails (and then it is on record).</summary>
        private static object Call(List<string> failures, Type owner, object target, string method, params object[] arguments)
        {
            var info = owner?.GetMethod(method);
            if (info == null)
            {
                failures.Add($"{owner?.Name}.{method}: not found");
                return null;
            }

            try
            {
                return info.Invoke(target, arguments);
            }
            catch (TargetInvocationException error)
            {
                failures.Add($"{owner.Name}.{method}: {(error.InnerException ?? error).GetType().Name}: {(error.InnerException ?? error).Message}");
                return null;
            }
        }

        /// <summary>Adds a card to a collection of PlayerCards, as the game does.</summary>
        private static void AddTo(List<string> failures, object playerCards, string collection, object card)
        {
            var target = Member(playerCards, collection);
            try
            {
                target.GetType().GetMethod("Add").Invoke(target, new[] { card });
            }
            catch (TargetInvocationException error)
            {
                failures.Add($"{collection}.Add: {(error.InnerException ?? error).GetType().Name}: {(error.InnerException ?? error).Message}");
            }
        }

        private static List<object> Items(object collection) =>
            collection is IEnumerable list ? list.Cast<object>().ToList() : new List<object>();

        /// <summary>A service of the scene, from Container.Resolve(Type); null when the scope has none (and then it is on record).</summary>
        private static object Service(Game game, string typeName, List<string> failures)
        {
            try
            {
                var type = FindType(typeName);
                var service = type == null ? null : Resolve(game.Container, type);
                if (service != null) return service;
                failures.Add($"Game: no {typeName} in the GameSceneScope");
            }
            catch (Exception error)
            {
                failures.Add($"Game: no {typeName} in the GameSceneScope ({(error.InnerException ?? error).Message})");
            }

            return null;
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

        private static Type FindType(string name)
        {
            if (KnownTypes.TryGetValue(name, out var known)) return known;
            Type found = null;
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

                found = types.FirstOrDefault(type => type.FullName == name || type.Name == name);
                if (found != null) break;
            }

            KnownTypes[name] = found;
            return found;
        }

        private static bool Named(Object card, string name) =>
            card.name.Normalize(System.Text.NormalizationForm.FormC) == name.Normalize(System.Text.NormalizationForm.FormC);

        private static bool Same(float left, float right) => Mathf.Abs(left - right) < 0.001f;

        private static string Num(object value) => value is float number ? number.ToString(CultureInfo.InvariantCulture) : "?";

        private static void Finish(List<string> failures)
        {
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }
    }
}
