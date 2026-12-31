using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// F63: Le Hobbit, Théodule, David Gnouf and Dresseur de Bidulmon do what their text says. The game is entered through
    /// its menu (two players, random decks), the cards are put on the board the way the game puts them (the card factory
    /// and the card placement service of the scene), a question is answered with the "Oui" button of its message box.
    /// Game types are reached by reflection, by type name, so that this file compiles before the feature exists.
    ///
    /// Dresseur de Bidulmon: on the baseline the put-down of the card alone gives it 1 star (its own family and stats pass
    /// its old condition), so "Patate, then Dresseur de Bidulmon" reads 3 by chance. What the text says is a bonus for
    /// each OTHER Japon of 2 / 2 on the board, so the test also looks at the card when that Patate has left: 2.
    /// </summary>
    [TestFixture]
    public class FourInvocationsAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const float QuestionTimeoutSeconds = 5f;
        private const float SettleSeconds = 3f;
        private const int MaxNextRoundPresses = 4;
        private const int MaxTurnPresses = 6;
        private const string PosePhase = "Phase de pose";
        private const string LeHobbit = "Le Hobbit";
        private const string Theodule = "Théodule";
        private const string DavidGnouf = "David Gnouf";
        private const string Remi = "Rémi";
        private const string Dresseur = "Dresseur de Bidulmon";
        private const string Patate = "Patate";
        private const string Fantome = "Fantôme De Japonaise";
        private const string Foret = "Forêt des elfes sylvains";
        private const string QuestionForet = "Veux-tu chercher directement Forêt des elfes sylvains dans ta pioche ?";
        private const string QuestionDraw = "Veux-tu piocher 2 cartes ?";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PlacementType;
            public object Factory, Placement, State;
            public object PlayerOne, PlayerTwo, OwnerOne, OwnerTwo;
            public Transform Canvas;
            public Object[] Assets;
        }

        private Game _game;
        private bool _clicked;
        private bool _turnReached;
        private object _card;
        private List<Component> _questions = new List<Component>();

        [SetUp]
        public void SetUp()
        {
            // Only the state of the game is judged: the noise the legacy code logs is not what these tests are about.
            LogAssert.ignoreFailingMessages = true;
            _game = null;
            _card = null;
            _questions = new List<Component>();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // F63.1
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f63_1_LeHobbit_BringsForetDesElfesSylvainsFromThePileToTheHand()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var foret = NewPileCard("Field", Foret, failures);
                yield return Frames(2);

                yield return PutDownAndAsk(LeHobbit, QuestionForet, failures);
                if (_questions.Count > 0)
                {
                    yield return AnswerYes(LeHobbit, QuestionForet, failures);
                    if (foret != null) yield return WaitUntil(() => ListOf(_game.PlayerOne, "HandCards").Contains(foret), SettleSeconds);
                }

                if (foret != null)
                {
                    CheckHolds("HandCards", "hand", true, foret, true, failures);
                    CheckPile(Foret, true, false, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F63.2
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f63_2_Theodule_LetsItsOwnerDrawTwoCards()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutDownAndAsk(Theodule, QuestionDraw, failures);
                if (_card != null)
                {
                    // Théodule has left the hand: these are the numbers before the answer.
                    var hand = ListOf(_game.PlayerOne, "HandCards");
                    var pile = ListOf(_game.PlayerOne, "Deck");
                    var handBefore = hand.Count;
                    var pileBefore = pile.Count;

                    if (_questions.Count > 0)
                    {
                        yield return AnswerYes(Theodule, QuestionDraw, failures);
                        yield return WaitUntil(() => hand.Count == handBefore + 2 && pile.Count == pileBefore - 2, SettleSeconds);
                    }

                    CheckCount("Théodule put down", "hand", true, hand.Count, handBefore + 2, failures);
                    CheckCount("Théodule put down", "pile", true, pile.Count, pileBefore - 2, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F63.3
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f63_3_DavidGnouf_GainsAStarPerOtherDeveloper()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Remi, failures);
                var remi = _card;
                yield return PutInvocation(DavidGnouf, failures);
                var david = _card;
                if (david != null)
                {
                    CheckStat("Rémi, then David Gnouf", david, "attack", 3f, failures);
                    CheckStat("Rémi, then David Gnouf", david, "defence", 3f, failures);
                }

                if (remi != null && david != null)
                {
                    yield return InvocationLeaves(remi, true);
                    CheckStat("Rémi left", david, "attack", 2f, failures);
                    CheckStat("Rémi left", david, "defence", 2f, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F63.4
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f63_4_DresseurDeBidulmon_GainsAStarPerOtherJapon2_2OfItsBoard()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                // A Patate on the board of the opponent: it must give nothing.
                var opponentPatate = NewCard("Invocation", Patate, false, failures, false);
                PutOnSide(opponentPatate, false);
                yield return Frames(2);

                yield return PutInvocation(Patate, failures);
                var patate = _card;
                yield return PutInvocation(Dresseur, failures);
                var dresseur = _card;
                if (dresseur != null)
                {
                    CheckStat("Patate, then Dresseur de Bidulmon", dresseur, "attack", 3f, failures);
                    CheckStat("Patate, then Dresseur de Bidulmon", dresseur, "defence", 3f, failures);
                }

                // Fantôme De Japonaise is a Japon of 3 / 2: it gives nothing.
                yield return PutInvocation(Fantome, failures);
                var fantome = _card;
                if (dresseur != null && fantome != null)
                {
                    CheckStat("then Fantôme De Japonaise", dresseur, "attack", 3f, failures);
                    CheckStat("then Fantôme De Japonaise", dresseur, "defence", 3f, failures);
                }

                // The only card that counted leaves: neither the Patate of the opponent nor Fantôme De Japonaise gives a star.
                if (dresseur != null && patate != null)
                {
                    yield return InvocationLeaves(patate, true);
                    CheckStat("Patate left", dresseur, "attack", 2f, failures);
                    CheckStat("Patate left", dresseur, "defence", 2f, failures);
                }
            }

            FailIfAny(failures);
        }

        /// <summary>
        /// Alone on its board (only a Patate of the opponent around) it has no other Japon of 2 / 2: no star. On the baseline
        /// the put-down alone gives it one, which is what the text of the card does not say.
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator test_f63_4_DresseurDeBidulmon_AloneOnItsBoard_GainsNothing()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var opponentPatate = NewCard("Invocation", Patate, false, failures, false);
                PutOnSide(opponentPatate, false);
                yield return Frames(2);

                yield return PutInvocation(Dresseur, failures);
                var dresseur = _card;
                if (dresseur != null)
                {
                    CheckStat("Dresseur de Bidulmon alone", dresseur, "attack", 2f, failures);
                    CheckStat("Dresseur de Bidulmon alone", dresseur, "defence", 2f, failures);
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
                    yield return GoToTurn(true, failures);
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
                game.Factory = Resolve(game.Container, game.FactoryType);
                game.Placement = Resolve(game.Container, game.PlacementType);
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

        /// <summary>A new card of an asset for a side, in its hand when told so; null (and a failure) when it cannot be made.</summary>
        private object NewCard(string kind, string assetName, bool playerOne, List<string> failures, bool toHand)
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

        /// <summary>A new card on top of the pile of player one, the cards of that title the pile held taken out first.</summary>
        private object NewPileCard(string kind, string name, List<string> failures)
        {
            var deck = ListOf(_game.PlayerOne, "Deck");
            for (var index = deck.Count - 1; index >= 0; index--)
            {
                if (Flat(TitleOf(deck[index])) == Flat(name)) deck.RemoveAt(index);
            }

            var card = NewCard(kind, name, true, failures, false);
            if (card != null) deck.Add(card);
            return card;
        }

        /// <summary>A card put on a side without being played: added to its invocations.</summary>
        private void PutOnSide(object card, bool playerOne)
        {
            if (card != null) ListOf(SideOf(playerOne), "InvocationCards").Add(card);
        }

        /// <summary>An invocation put down by player one, as the game puts it; _card is it, null when it was not placed.</summary>
        private IEnumerator PutInvocation(string name, List<string> failures)
        {
            _card = null;
            var card = NewCard("Invocation", name, true, failures, true);
            if (card == null) yield break;

            var result = Call(_game.PlacementType, _game.Placement, "PlaceInvocationCard", card, _game.Canvas);
            yield return Frames(2);
            if (!(result is true) && !ListOf(_game.PlayerOne, "InvocationCards").Contains(card))
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            _card = card;
        }

        /// <summary>An invocation leaves the board: out of the invocations of its side, into the yellow bin.</summary>
        private IEnumerator InvocationLeaves(object invocation, bool playerOne)
        {
            var side = SideOf(playerOne);
            ListOf(side, "InvocationCards").Remove(invocation);
            ListOf(side, "YellowCards").Add(invocation);
            yield return Frames(2);
        }

        /// <summary>The invocation is put down and its question is looked for; _card is the card, _questions the questions open.</summary>
        private IEnumerator PutDownAndAsk(string name, string question, List<string> failures)
        {
            _questions = new List<Component>();
            yield return PutInvocation(name, failures);
            if (_card == null) yield break;

            yield return WaitForQuestions(question);
            if (_questions.Count == 0) failures.Add($"{name} put down: no question \"{question}\"");
            else if (_questions.Count > 1) failures.Add($"{name} put down: {_questions.Count} questions \"{question}\", expected 1");
        }

        /// <summary>Presses "Suivant" until it is the pose phase of player one; _turnReached tells whether it is.</summary>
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
                failures.Add($"Game: turn of {Side(playerOne)} not reached after {MaxTurnPresses} presses");
                yield break;
            }

            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (RoundText() != PosePhase && Time.realtimeSinceStartup < until) yield return null;
            yield return Frames(2);
            _turnReached = RoundText() == PosePhase;
            if (!_turnReached) failures.Add($"Game: turn of {Side(playerOne)} not reached after {MaxTurnPresses} presses");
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
        // Checks
        // ------------------------------------------------------------------------------------------------------------

        private static float StatOf(object invocation, string getter) => (float)invocation.GetType().GetMethod(getter).Invoke(invocation, null);

        private static void CheckStat(string moment, object invocation, string stat, float expected, List<string> failures)
        {
            var found = StatOf(invocation, stat == "attack" ? "GetCurrentAttack" : "GetCurrentDefense");
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: {TitleOf(invocation)}: {stat} {Format(found)}, expected {Format(expected)}");
        }

        /// <summary>The number of cards of the hand or of the pile of player one.</summary>
        private static void CheckCount(string moment, string area, bool playerOne, int found, int expected, List<string> failures)
        {
            if (found != expected) failures.Add($"{moment}: {area} of {Side(playerOne)} {found.ToString(CultureInfo.InvariantCulture)}, expected {expected.ToString(CultureInfo.InvariantCulture)}");
        }

        /// <summary>The card is (or is not) in a list of a side: HandCards, InvocationCards or YellowCards.</summary>
        private void CheckHolds(string list, string area, bool playerOne, object card, bool expectedIn, List<string> failures)
        {
            var isIn = ListOf(SideOf(playerOne), list).Contains(card);
            var title = TitleOf(card);
            if (expectedIn && !isIn) failures.Add($"{title}: not in the {area} of {Side(playerOne)}");
            if (!expectedIn && isIn) failures.Add($"{title}: still in the {area} of {Side(playerOne)}");
        }

        /// <summary>A card of this title is (or is not) in the pile of a side.</summary>
        private void CheckPile(string title, bool playerOne, bool expectedIn, List<string> failures)
        {
            var isIn = ListOf(SideOf(playerOne), "Deck").Cast<object>().Any(each => Flat(TitleOf(each)) == Flat(title));
            if (expectedIn && !isIn) failures.Add($"{title}: not in the pile of {Side(playerOne)}");
            if (!expectedIn && isIn) failures.Add($"{title}: still in the pile of {Side(playerOne)}");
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
