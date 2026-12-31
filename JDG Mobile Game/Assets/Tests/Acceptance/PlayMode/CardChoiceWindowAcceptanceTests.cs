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
    /// F61: a card shown in a choice window that is then closed can be shown and chosen again in the next window.
    /// The game is entered through its menu (two players, random decks); the window is opened the way the game opens it
    /// (CardSelector.CreateCardSelection) with Player of player two, the card an attack on an opponent without invocation
    /// lists. Taps and button presses go through ExecuteEvents and onClick.Invoke(). Game types are reached by reflection,
    /// by type name, so that this file compiles before the fix exists. The second half of the first criterion (the stars
    /// of a second direct attack) is checked by hand: the acceptance assembly has no game reference to script two turns.
    /// </summary>
    [TestFixture]
    public class CardChoiceWindowAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const string First = "first window";
        private const string Second = "second window";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private bool _clicked;
        private bool _ready;
        private Type _selectorType, _configType, _displayCardsType, _cardDisplayType, _listType;
        private Component _selector, _manager;
        private Transform _canvas;
        private object _card;
        private Component _window;
        private readonly HashSet<Component> _seen = new HashSet<Component>();
        private readonly Dictionary<GameObject, Component[]> _components = new Dictionary<GameObject, Component[]>();

        [SetUp]
        public void SetUp()
        {
            // Only the state of the game is judged: the noise the legacy code logs is not what these tests are about.
            LogAssert.ignoreFailingMessages = true;
            _ready = false;
            _window = null;
            _card = null;
            _seen.Clear();
            _components.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // F61.1
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f61_1_OpponentPlayer_CanBeChosenAgain_AfterAWindowClosedByOk()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_ready)
            {
                yield return OpenWindow(First, failures);
                yield return CheckThenChoose(First, failures);
                yield return OpenWindow(Second, failures);
                yield return CheckThenChoose(Second, failures);
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f61_1_OpponentPlayer_CanBeChosenAgain_AfterAWindowClosedByCancel()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_ready)
            {
                yield return OpenWindow(First, failures);
                CheckShown(First, failures);
                var first = _window;
                if (first != null)
                {
                    Press(first, "NegativeButton");
                    yield return Frames(2);
                    if (first != null) Add(failures, $"{First}: still open after the negative button");
                }

                yield return OpenWindow(Second, failures);
                yield return CheckThenChoose(Second, failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F61.2
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f61_2_CardPool_HoldsNoDestroyedObject_AfterAWindowIsClosed()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_ready)
            {
                // Game holds two CardPoolManager components; the pool the game hands cards out of is the one the
                // card pool service wraps, the only one that holds Player of player two (PlayerCards adds it through the service).
                var handOut = _manager.GetType().GetMethod("GetPooledObject");
                _manager = Everything(_manager.GetType()).FirstOrDefault(each => handOut.Invoke(each, new[] { _card }) != null) ?? _manager;

                // The pool as the game built it: every object and every component on it is alive.
                SnapshotPool();

                // A window closed by OK.
                yield return OpenWindow(First, failures);
                yield return Choose(First, failures);
                CheckPool(failures);

                // A window closed by its negative button.
                yield return OpenWindow(Second, failures);
                var second = _window;
                if (second != null)
                {
                    Press(second, "NegativeButton");
                    yield return Frames(2);
                }

                CheckPool(failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Entering the game
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>Enters Game as a player does and binds what the windows need; _ready stays false when that fails.</summary>
        private IEnumerator EnterGame(List<string> failures)
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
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
                    Add(failures, "Game: scene did not load");
                    yield break;
                }

                yield return new WaitForSeconds(3f);  // the cards are dealt
                _ready = Bind(failures);
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private bool Bind(List<string> failures)
        {
            _selectorType = FindType("CardSelector");
            _configType = FindType("CardSelectorConfig");
            _displayCardsType = FindType("DisplayCards");
            _cardDisplayType = FindType("CardDisplay");
            var playerCardsType = FindType("PlayerCards");
            var poolType = FindType("CardPoolManager");
            if (new[] { _selectorType, _configType, _displayCardsType, _cardDisplayType, playerCardsType, poolType }.Any(type => type == null))
            {
                Add(failures, "Game: a game type is missing (CardSelector, CardSelectorConfig, DisplayCards, CardDisplay, PlayerCards, CardPoolManager)");
                return false;
            }

            var selectors = Everything(_selectorType);
            _selector = selectors.FirstOrDefault(each => each.gameObject.activeInHierarchy
                                                         && _selectorType.GetField("_cardSelectionService", AnyInstance)?.GetValue(each) != null)
                        ?? selectors.FirstOrDefault();
            _manager = Everything(poolType).FirstOrDefault();
            _canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(canvas => canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay && canvas.isActiveAndEnabled)
                .OrderBy(canvas => canvas.name, StringComparer.Ordinal)
                .FirstOrDefault()?.transform;
            if (_selector == null) Add(failures, "Game: no CardSelector");
            if (_manager == null) Add(failures, "Game: no CardPoolManager");
            if (_canvas == null) Add(failures, "Game: no overlay canvas");

            // Player of player two: the card an attack on an opponent without invocation lists.
            var sideTwo = Everything(playerCardsType).FirstOrDefault(each => !(bool)playerCardsType.GetProperty("IsPlayerOne").GetValue(each));
            var field = playerCardsType.GetField("Player");
            _card = sideTwo == null || field == null ? null : field.GetValue(sideTwo);
            if (_card == null) Add(failures, "Game: no Player card for player two");
            else _listType = typeof(List<>).MakeGenericType(field.FieldType);

            foreach (var window in Everything(_displayCardsType)) _seen.Add(window);  // not ours
            return failures.Count == 0;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Windows
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>Opens a window that lists Player of player two, the way the game does; _window is the DisplayCards that appears.</summary>
        private IEnumerator OpenWindow(string label, List<string> failures)
        {
            _window = null;
            try
            {
                var cards = (IList)Activator.CreateInstance(_listType);
                cards.Add(_card);
                var constructor = _configType.GetConstructors().First(each => each.GetParameters().Length == 12);
                var config = constructor.Invoke(new object[] { "F61", cards, true, false, true, null, null, null, null, null, 1, false });
                _selectorType.GetMethod("CreateCardSelection").Invoke(_selector, new object[] { _canvas, config });
            }
            catch (Exception error)
            {
                Debug.Log($"[F61 test] CreateCardSelection threw {(error.InnerException ?? error).GetType().Name}: {(error.InnerException ?? error).Message}");
            }

            _window = Everything(_displayCardsType).FirstOrDefault(each => !_seen.Contains(each));
            if (_window == null) Add(failures, $"{label}: no choice window opened");
            else _seen.Add(_window);
            yield return Frames(2);
        }

        /// <summary>Checks Player of player two is shown with its picture, taps it, presses OK, checks the window closed.</summary>
        private IEnumerator CheckThenChoose(string label, List<string> failures)
        {
            CheckShown(label, failures);
            yield return Choose(label, failures);
        }

        /// <summary>Player is in the window as a slot, with its picture; nothing is checked when no window opened.</summary>
        private void CheckShown(string label, List<string> failures)
        {
            if (_window == null) return;
            var slot = SlotOf(_window);
            if (slot == null)
            {
                Add(failures, $"{label}: Player of player two not shown");
                return;
            }

            var image = slot.GetComponent<Image>();
            var picture = image != null && image.enabled && image.material != null && image.material.mainTexture != null;
            if (!picture) Add(failures, $"{label}: Player of player two shown without its picture");
        }

        /// <summary>Taps Player in the window, presses OK, and checks the window is gone.</summary>
        private IEnumerator Choose(string label, List<string> failures)
        {
            var window = _window;
            if (window == null) yield break;
            var slot = SlotOf(window);
            if (slot != null) ExecuteEvents.Execute(slot, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            yield return Frames(2);
            Press(window, "OkButton");
            yield return Frames(2);
            if (window != null) Add(failures, $"{label}: Player of player two could not be chosen (window still open after OK)");
        }

        /// <summary>The child of the Container whose CardDisplay.InGameCard is the card, null when there is none.</summary>
        private GameObject SlotOf(Component window)
        {
            var property = _cardDisplayType.GetProperty("InGameCard");
            foreach (Transform child in window.transform)
            {
                var display = child.GetComponent(_cardDisplayType);
                if (display == null) continue;
                if (ReferenceEquals(property.GetValue(display), _card) && child.gameObject.activeInHierarchy) return child.gameObject;
            }

            return null;
        }

        /// <summary>Presses OkButton or NegativeButton of the window around a DisplayCards (Container, then two levels up).</summary>
        private static void Press(Component window, string buttonName)
        {
            var parent = window.transform.parent;
            for (var level = 0; level < 3 && parent != null; level++, parent = parent.parent)
            {
                var button = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(each => each.name == buttonName);
                if (button == null) continue;
                button.onClick.Invoke();
                return;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // The card pool
        // ------------------------------------------------------------------------------------------------------------

        private IList Pooled() => _manager.GetType().GetField("pooledCards", AnyInstance).GetValue(_manager) as IList;

        private void SnapshotPool()
        {
            foreach (var each in Pooled())
            {
                var pooled = each as GameObject;
                if (pooled != null) _components[pooled] = pooled.GetComponents<Component>().Where(component => component != null).ToArray();
            }
        }

        /// <summary>Every object the pool holds, and every component on it, is alive, under CardPoolHolder and inactive; the pool hands out a live Player.</summary>
        private void CheckPool(List<string> failures)
        {
            var holder = _manager.GetType().GetProperty("cardPoolHolder").GetValue(_manager) as Transform;
            var pooled = Pooled();
            for (var index = 0; index < pooled.Count; index++)
            {
                var element = pooled[index] as GameObject;
                if (element == null)
                {
                    Add(failures, $"card pool: element {index}: destroyed object");
                    continue;
                }

                if (_components.TryGetValue(element, out var components))
                {
                    foreach (var component in components)
                        if (component == null) Add(failures, $"card pool: {element.name}: destroyed component {component.GetType().Name}");
                }

                if (element.transform.parent != holder) Add(failures, $"card pool: {element.name}: not under CardPoolHolder");
                if (element.activeSelf) Add(failures, $"card pool: {element.name}: still active");
            }

            var handedOut = _manager.GetType().GetMethod("GetPooledObject").Invoke(_manager, new object[] { _card }) as GameObject;
            if (handedOut == null) Add(failures, "card pool: GetPooledObject(Player) returned a destroyed object");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------------------------------------------------

        private static void Add(List<string> failures, string line)
        {
            if (!failures.Contains(line)) failures.Add(line);
        }

        private static void FailIfAny(List<string> failures)
        {
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        private static List<Component> Everything(Type type) =>
            Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None).OfType<Component>().ToList();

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

        /// <summary>A game type by full name (the one in the global namespace first: CardSelectorConfig exists twice), else by short name.</summary>
        private static Type FindType(string name)
        {
            Type byShortName = null;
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

                var exact = types.FirstOrDefault(type => type.FullName == name);
                if (exact != null) return exact;
                byShortName = byShortName ?? types.FirstOrDefault(type => type.Name == name);
            }

            return byShortName;
        }
    }
}
