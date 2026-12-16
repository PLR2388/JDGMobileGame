using NSubstitute;
using NUnit.Framework;
using UnityEngine;
using JDG.Domain;
using JDG.Domain.Events;
using JDG.Infrastructure.Events;
using JDG.Infrastructure.Services;
using JDG.PlayMode.Tests.TestHelpers;

namespace JDG.PlayMode.Tests
{
    /// <summary>
    /// HandCardDisplay subscribes to the event bus as soon as it is injected, even while its panel is hidden.
    /// A panel that was never shown gets neither OnDisable nor OnDestroy when its scene is unloaded, so its
    /// subscription must not outlive it: opening the tutorial after a game logged a MissingReferenceException.
    /// </summary>
    [TestFixture]
    public class HandCardDisplaySubscriptionTests
    {
        [Test]
        public void HandCardsChange_AfterAHiddenDisplayWasDestroyed_LogsNoError()
        {
            var eventBus = new EventBus();
            var gameStateService = new GameStateService(new TestGameStateRepository(), eventBus);
            var resolver = Substitute.For<VContainer.IObjectResolver>();

            var panel = new GameObject("HandCardDisplayUnderTest");
            panel.SetActive(false);  // the hand panel is hidden until the player asks for it
            var display = panel.AddComponent<HandCardDisplay>();
            display.Construct(eventBus, gameStateService, resolver);
            Object.DestroyImmediate(panel);  // its scene is unloaded

            // The event bus logs the exception of a handler as an error, and an unexpected error fails the test.
            eventBus.Publish(new HandCardsDisplayChangedEvent { Player = CardOwner.Player1, HandCards = null });
        }
    }
}
