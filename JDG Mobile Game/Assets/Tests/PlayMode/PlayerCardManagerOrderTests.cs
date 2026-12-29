using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace JDG.PlayMode.Tests
{
    /// <summary>
    /// The services of a game are given "the manager of player one" and "the manager of player two". Which is which
    /// must come from the cards themselves (PlayerCards.IsPlayerOne), never from the order Unity returns objects in:
    /// with Unity 6000.7 that order changed, the cards of player two were given to player one, and the hand of the
    /// player whose turn it was showed empty.
    /// </summary>
    [TestFixture]
    public class PlayerCardManagerOrderTests
    {
        [Test]
        public void PlayerCardManagers_ComePlayerOneFirst_WhateverTheOrderTheyWereCreatedIn(
            [Values(true, false)] bool playerOneCreatedFirst)
        {
            var find = typeof(PlayerCardManager).GetMethod("FindInPlayerOrder", BindingFlags.Public | BindingFlags.Static);
            Assert.That(find, Is.Not.Null, "PlayerCardManager.FindInPlayerOrder() does not exist");

            var first = NewPlayer(playerOneCreatedFirst);
            var second = NewPlayer(!playerOneCreatedFirst);
            try
            {
                var found = (PlayerCardManager[])find.Invoke(null, null);
                Assert.That(found.Select(manager => manager.GetComponent<PlayerCards>().IsPlayerOne),
                    Is.EqualTo(new[] { true, false }));
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        private static GameObject NewPlayer(bool isPlayerOne)
        {
            var player = new GameObject(isPlayerOne ? "PlayerOneUnderTest" : "PlayerTwoUnderTest");
            var cards = player.AddComponent<PlayerCards>();
            typeof(PlayerCards).GetField("_isPlayerOne", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(cards, isPlayerOne);
            player.AddComponent<PlayerCardManager>();
            return player;
        }
    }
}
