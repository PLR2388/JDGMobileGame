using System;
using System.Collections;
using System.Collections.Generic;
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
    /// In the real Game scene: the end of a game names the winner before the menu comes back, and a hand opens
    /// at its first card. The game types are reached by reflection.
    /// </summary>
    [TestFixture]
    public class GameEndAndHandAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private object _container;
        private SceneLoaderSpy _loader;

        /// <summary>Stands for the scene loader of the game loop: counts instead of leaving the board.</summary>
        public class SceneLoaderSpy : DispatchProxy
        {
            public int MainScreenLoads;

            protected override object Invoke(MethodInfo targetMethod, object[] args)
            {
                if (targetMethod.Name == "LoadMainScreen") MainScreenLoads++;
                return null;
            }
        }

        [SetUp]
        public void SetUp() => LogAssert.ignoreFailingMessages = true;  // the scenes log errors of their own at start

        [TearDown]
        public void TearDown() => LogAssert.ignoreFailingMessages = false;

        [UnityTest, Timeout(180000)]
        public IEnumerator test_PlayerAtZeroLife_NamesTheOtherPlayer_AndLeavesOnlyOnOk()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();

            yield return Die("Player1");

            yield return AssertGameOverBox("Joueur 2 a gagné !");
            // Back, and a second death notice, change nothing
            Invoke(Find("GameLoop"), "OnBackPressed", Activator.CreateInstance(FindType("JDG.Domain.Events.BackButtonPressedEvent")));
            Invoke(Find("GameLoop"), "HandlePlayerDeath");
            yield return null;
            Assert.AreEqual(1, OpenWindowCount(), "a second window opened over the end of the game");

            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_EmptyPile_NamesTheOtherPlayer()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            var cards = Resolve("ICardCollectionService");
            var opponent = Invoke(cards, "GetOpponentPlayerCards");
            ((IList)opponent.GetType().GetField("Deck").GetValue(opponent)).Clear();

            yield return PressNextPhaseUntil(() => PhaseAndPlayer().Item2 == "Player2");

            yield return AssertGameOverBox("Joueur 1 a gagné !");
            Assert.AreEqual("GameOver", PhaseAndPlayer().Item1, "the turn went on behind the end of the game");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_BothPlayersAtZeroLife_IsADraw()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();

            SetHealthToZero("Player1");
            yield return Die("Player2");

            yield return AssertGameOverBox("Égalité !");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_EffectCardThatTakesTheLastLifePoints_EndsTheDuel()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            var two = Status("Player2");
            Invoke(two, "ChangePv", -29f);  // Torture Ninja takes one life point for each card of the opponent's hand
            var opponent = Invoke(Resolve("ICardCollectionService"), "GetOpponentPlayerCards");
            Assert.Greater(((IList)opponent.GetType().GetField("HandCards").GetValue(opponent)).Count, 0, "setup: player two holds no card");

            PlayEffectCard("Torture Ninja", "Player1");
            yield return null;
            Assert.LessOrEqual((float)Invoke(two, "GetCurrentHealth"), 0f, "setup: Torture Ninja did not take the last life point");

            yield return AssertGameOverBox("Joueur 1 a gagné !");
            Assert.AreEqual("GameOver", PhaseAndPlayer().Item1, "the turn went on behind the end of the game");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_LastLifePointsPaidInAWindow_EndTheDuelAtTheNextPress()
        {
            yield return EnterTwoPlayerGame();
            SpyOnTheSceneLoader();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            SetHealthToZero("Player1");  // as a window does: no card is played, no attack is carried out

            NextPhaseButton().onClick.Invoke();

            yield return AssertGameOverBox("Joueur 2 a gagné !");
            Assert.AreEqual(("GameOver", "Player1"), PhaseAndPlayer(), "the phase passed behind the end of the game");
            yield return PressOk();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_Hand_OpensAtItsFirstCard_AfterTheOtherPlayerScrolledTheirs()
        {
            yield return EnterTwoPlayerGame();
            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player1"));
            GiveCards("Player1");

            HandButton().onClick.Invoke();
            yield return new WaitForSeconds(1f);
            var hand = (GameObject)Get(Find("InGameMenuScript"), "InGameMenuScript", "handScreen");
            var list = hand.GetComponent<ScrollRect>();
            list.horizontalNormalizedPosition = 1f;
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(FirstCardIsInView(list), "setup: the hand of player one is not scrolled away from its start");
            HandButton().onClick.Invoke();
            yield return null;

            yield return PressNextPhaseUntil(() => PhaseAndPlayer() == ("Choose", "Player2"));
            GiveCards("Player2");
            HandButton().onClick.Invoke();
            yield return new WaitForSeconds(1f);

            Assert.IsTrue(FirstCardIsInView(list), "the hand of player two opened already scrolled");
        }

        private void GiveCards(string owner)
        {
            var cards = Invoke(Resolve("ICardCollectionService"), "GetCurrentPlayerCards");
            var hand = (IList)cards.GetType().GetField("HandCards").GetValue(cards);
            while (hand.Count < 8)
            {
                hand.Add(Invoke(Resolve("JDG.Application.Services.ICardFactory"), "CreateEffectCard",
                    Asset("Musique de Mega Drive"), Owner(owner)));
            }
        }

        /// <summary>The middle of the card: how large a card is drawn depends on the screen of the run.</summary>
        private static bool FirstCardIsInView(ScrollRect list)
        {
            var card = (RectTransform)list.content.GetChild(0);
            var viewport = list.viewport != null ? list.viewport : (RectTransform)list.transform;
            var middle = viewport.InverseTransformPoint(card.TransformPoint(card.rect.center)).x;
            return middle >= viewport.rect.xMin && middle <= viewport.rect.xMax;
        }

        private void SpyOnTheSceneLoader()
        {
            var loader = typeof(DispatchProxy).GetMethod("Create")
                .MakeGenericMethod(FindType("JDG.Application.Services.ISceneLoaderService"), typeof(SceneLoaderSpy))
                .Invoke(null, null);
            _loader = (SceneLoaderSpy)loader;
            FindType("GameLoop").GetField("_sceneLoaderService", AnyInstance).SetValue(Find("GameLoop"), loader);
        }

        private static Object Status(string owner) =>
            Object.FindObjectsByType(FindType("PlayerStatus"), FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(each => (bool)Get(each, "PlayerStatus", "isP1") == (owner == "Player1"));

        private static void SetHealthToZero(string owner) => Invoke(Status(owner), "ChangePv", -30f);

        /// <summary>Publishes what the hand publishes when an effect card is put down.</summary>
        private void PlayEffectCard(string name, string owner)
        {
            var eventType = FindType("JDG.Domain.Events.EffectCardPlayRequestedEvent");
            var request = Activator.CreateInstance(eventType);
            eventType.GetField("EffectCard").SetValue(request, Invoke(Resolve("JDG.Application.Services.ICardFactory"),
                "CreateEffectCard", Asset(name), Owner(owner)));
            eventType.GetField("Owner").SetValue(request, Owner(owner));
            FindType("JDG.Application.IEventBus").GetMethods().First(method => method.Name == "Publish")
                .MakeGenericMethod(eventType).Invoke(Resolve("JDG.Application.IEventBus"), new[] { request });
        }

        private IEnumerator Die(string owner)
        {
            SetHealthToZero(owner);
            Invoke(Find("GameLoop"), "HandlePlayerDeath");
            yield return null;
        }

        private IEnumerator AssertGameOverBox(string message)
        {
            yield return new WaitForSeconds(2f);  // the board used to leave after about a second
            Assert.AreEqual(0, _loader.MainScreenLoads, "the main screen was asked before anybody read the result");
            Assert.AreEqual(1, OpenWindowCount(), "no window names the winner");
            var texts = ((Component)OpenWindows().Single()).GetComponentsInChildren<Graphic>()
                .Select(graphic => graphic.GetType().GetProperty("text")?.GetValue(graphic) as string).ToList();
            CollectionAssert.Contains(texts, "Fin de la partie");
            CollectionAssert.Contains(texts, message);
        }

        private IEnumerator PressOk()
        {
            ((Component)OpenWindows().Single()).GetComponentsInChildren<Button>().Single().onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, _loader.MainScreenLoads, "Ok did not ask for the main screen exactly once");
        }

        private static Object[] OpenWindows() =>
            Object.FindObjectsByType(FindType("OpenDialogWindow"), FindObjectsSortMode.None);

        private static int OpenWindowCount() => OpenWindows().Length;

        private IEnumerator EnterTwoPlayerGame()
        {
            yield return EnterMainScreen();
            foreach (var label in new[] { "Jouer", "Deux joueurs" }) yield return Click(label);
            UnityEngine.Random.InitState(20261216);
            yield return Click("Aléatoire");
            yield return WaitForGame("Game");
        }

        private IEnumerator PressNextPhaseUntil(Func<bool> reached)
        {
            for (var press = 0; press < 8 && !reached(); press++)
            {
                NextPhaseButton().onClick.Invoke();
                yield return new WaitForSeconds(1f);
            }
            Assert.IsTrue(reached(), $"setup: stopped at {PhaseAndPlayer()}");
        }

        private static IEnumerator EnterMainScreen()
        {
            yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);  // goes to the menu by itself
            yield return WaitForScene("MainScreen");
        }

        private IEnumerator WaitForGame(string scene)
        {
            yield return WaitForScene(scene);
            yield return new WaitForSeconds(3f);  // the cards are dealt
            _container = FindType("GameSceneScope").GetProperty("Container").GetValue(Find("GameSceneScope"));
        }

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(name, SceneManager.GetActiveScene().name, "setup: scene did not load");
            for (var frame = 0; frame < 30; frame++) yield return null;
        }

        private static IEnumerator Click(string label)
        {
            var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(each =>
                each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                    .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() == label));
            Assert.IsNotNull(button, $"setup: no button '{label}'");
            button.onClick.Invoke();
            yield return new WaitForSeconds(1f);
        }

        private static Button HandButton() => ButtonNamed("InHandButton");

        private static Button NextPhaseButton() => ButtonNamed("NextActionButton");

        private static Button ButtonNamed(string name) =>
            Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(button => button.name == name);

        private (string, string) PhaseAndPlayer()
        {
            var type = FindType("JDG.Infrastructure.Services.GameStateService");
            var state = Resolve(type.FullName);
            return (type.GetProperty("CurrentPhase").GetValue(state).ToString(),
                type.GetProperty("CurrentPlayer").GetValue(state).ToString());
        }

        private static object Owner(string name) => Enum.Parse(FindType("JDG.Domain.CardOwner"), name);

        private static Object Asset(string name) => Resources.LoadAll<ScriptableObject>("Cards").First(card =>
            card.name.Normalize(System.Text.NormalizationForm.FormC) == name.Normalize(System.Text.NormalizationForm.FormC));

        private static Object Find(string typeName)
        {
            var found = Object.FindFirstObjectByType(FindType(typeName), FindObjectsInactive.Include);
            Assert.IsNotNull(found, $"setup: no {typeName} in the scene");
            return found;
        }

        private object Resolve(string typeName)
        {
            var type = FindType(typeName);
            var resolve = _container.GetType().GetInterfaces().Concat(new[] { _container.GetType() })
                .SelectMany(each => each.GetMethods(AnyInstance))
                .FirstOrDefault(method => method.Name.EndsWith("Resolve", StringComparison.Ordinal)
                    && method.GetParameters().Length > 0 && method.GetParameters()[0].ParameterType == typeof(Type)
                    && method.GetParameters().Skip(1).All(parameter => parameter.IsOptional));
            if (resolve != null)
            {
                return resolve.Invoke(_container, resolve.GetParameters()
                    .Select(parameter => parameter.IsOptional ? Type.Missing : type).ToArray());
            }

            var extension = FindType("VContainer.ObjectResolverExtensions").GetMethods()
                .First(method => method.Name == "Resolve" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1);
            return extension.MakeGenericMethod(type).Invoke(null, new[] { _container });
        }

        private static object Get(object target, string declaringType, string field) =>
            FindType(declaringType).GetField(field, AnyInstance).GetValue(target);

        /// <summary>Calls the method as the object's own type declares or inherits it, private ones included.</summary>
        private static object Invoke(object target, string name, params object[] arguments)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var method = type.GetMethods(AnyInstance | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(each => each.Name == name && each.GetParameters().Length == arguments.Length);
                if (method != null) return method.Invoke(target, arguments);
            }

            throw new MissingMethodException(target.GetType().Name, name);
        }

        private static Type FindType(string name)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(assembly =>
                {
                    try { return assembly.GetTypes(); }
                    catch (ReflectionTypeLoadException error) { return error.Types.Where(each => each != null).ToArray(); }
                })
                .FirstOrDefault(each => each.FullName == name || each.Name == name);
            Assert.IsNotNull(type, $"setup: no type {name}");
            return type;
        }
    }
}
