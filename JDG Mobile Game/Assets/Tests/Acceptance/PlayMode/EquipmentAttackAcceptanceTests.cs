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
    /// F56.2: Le salami gives the invocation it equips 2 more attack stars: a Fantôme De Japonaise of 3 attack stars has 5
    /// with it. The number of Le salami read MultiplyAtkBy3 after the enums changed their order, which gave 9.
    /// The game is entered through its menu and the cards are put on the board the way the game puts them
    /// (the card factory and the card placement service of the scene), reached by reflection and by type name.
    /// </summary>
    [TestFixture]
    public class EquipmentAttackAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const int MaxNextRoundPresses = 4;
        private const string PosePhase = "Phase de pose";
        private const string Invocation = "Fantôme De Japonaise";
        private const string Equipment = "Le salami";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private bool _clicked;

        [TearDown]
        public void PutRealTimeBack() => Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f56_2_LeSalami_Gives2AttackStars_ToFantomeDeJaponaise()
        {
            // Arrange
            var failures = new List<string>();

            // Act
            yield return PlayUntilFailure(failures);

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        private IEnumerator PlayUntilFailure(List<string> failures)
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                // Enter the game as a player does: two players, random decks.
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

                // Go to the phase where cards are put on the board.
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
            }
            finally { Time.captureDeltaTime = previousDelta; }

            // The services of the scene and the two cards.
            var scopeType = FindType("GameSceneScope");
            var scope = scopeType == null ? null : Object.FindFirstObjectByType(scopeType);
            var container = scope == null ? null : scopeType.GetProperty("Container")?.GetValue(scope);
            if (container == null)
            {
                failures.Add("Game: no GameSceneScope");
                yield break;
            }

            var cards = Resources.LoadAll<ScriptableObject>("Cards");
            var invocationAsset = cards.FirstOrDefault(card => Named(card, Invocation));
            var equipmentAsset = cards.FirstOrDefault(card => Named(card, Equipment));
            if (invocationAsset == null) failures.Add($"Cards: {Invocation} not found by Resources.LoadAll(\"Cards\")");
            if (equipmentAsset == null) failures.Add($"Cards: {Equipment} not found by Resources.LoadAll(\"Cards\")");
            if (invocationAsset == null || equipmentAsset == null) yield break;

            var factoryType = FindType("ICardFactory");
            var placementType = FindType("ICardPlacementService");
            var ownerType = FindType("JDG.Domain.CardOwner");
            object factory, placement, player1;
            IList hand;
            try
            {
                factory = Resolve(container, factoryType);
                placement = Resolve(container, placementType);
                player1 = Enum.Parse(ownerType, "Player1");
                var collectionType = FindType("ICardCollectionService");
                var player = Call(collectionType, Resolve(container, collectionType), "GetCurrentPlayerCards");
                hand = (IList)player.GetType().GetField("HandCards").GetValue(player);
            }
            catch (Exception error) when (error is ArgumentException || error is NullReferenceException
                || error is InvalidOperationException || error is TargetInvocationException)
            {
                failures.Add($"Game: no GameSceneScope ({(error.InnerException ?? error).Message})");
                yield break;
            }

            var canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.isRootCanvas && each.renderMode == RenderMode.ScreenSpaceOverlay);

            // Act: the invocation on the field, then the equipment on it.
            var invocation = Call(factoryType, factory, "CreateInvocationCard", invocationAsset, player1);
            if (invocation != null) hand.Add(invocation);
            var placed = invocation != null && Call(placementType, placement, "PlaceInvocationCard", invocation, canvas?.transform) is true;
            if (!placed)
            {
                failures.Add($"{Invocation}: not placed on the field");
                yield break;
            }

            var before = AttackOf(invocation);
            if (!Mathf.Approximately(before, 3f))
            {
                failures.Add($"{Invocation}: attack {Format(before)} before {Equipment}, expected 3");
                yield break;
            }

            var equipment = Call(factoryType, factory, "CreateEquipmentCard", equipmentAsset, player1);
            if (equipment != null) hand.Add(equipment);
            var equipped = equipment != null && Call(placementType, placement, "PlaceEquipmentCard", equipment, invocation, canvas?.transform) is true;
            if (!equipped)
            {
                failures.Add($"{Equipment}: not placed on {Invocation}");
                yield break;
            }

            yield return null;
            yield return null;

            var after = AttackOf(invocation);
            if (!Mathf.Approximately(after, 5f))
            {
                failures.Add($"{Invocation} equipped with {Equipment}: attack {Format(after)}, expected 5");
            }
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

        private static float AttackOf(object card) => (float)card.GetType().GetMethod("GetCurrentAttack").Invoke(card, null);

        private static string Format(float value) => value.ToString(CultureInfo.InvariantCulture);

        private static bool Named(Object card, string name) =>
            card.name.Normalize(System.Text.NormalizationForm.FormC) == name.Normalize(System.Text.NormalizationForm.FormC);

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
