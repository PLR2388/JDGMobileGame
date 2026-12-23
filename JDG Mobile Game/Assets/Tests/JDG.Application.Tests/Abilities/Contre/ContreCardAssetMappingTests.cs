using System.Linq;
using _Scripts.Scriptables;
using JDG.Application.Abilities.Contre;
using JDG.Domain;
using NUnit.Framework;
using UnityEngine;

namespace JDG.Application.Tests.Abilities.Contre
{
    /// <summary>
    /// Guards the title-keyed link between the ContreCard .asset files and the resolver:
    /// a renamed or added card title without a mapping would silently do nothing in game.
    /// </summary>
    [TestFixture]
    public class ContreCardAssetMappingTests
    {
        private ContreCard[] _cards;
        private ContreAbilityResolver _resolver;

        [SetUp]
        public void SetUp()
        {
            _cards = Resources.LoadAll<ContreCard>("Cards");
            _resolver = new ContreAbilityResolver();
        }

        [Test]
        public void AllContreAssets_AreLoaded()
        {
            Assert.AreEqual(_resolver.MappedCardCount, _cards.Length,
                "Number of ContreCard assets must equal number of resolver mappings");
        }

        [Test]
        public void EveryContreAssetTitle_ResolvesToAnAbility()
        {
            var unmapped = _cards.Where(c => !_resolver.TryResolve(c.Title, out _))
                                 .Select(c => c.Title).ToArray();
            Assert.IsEmpty(unmapped, "Unmapped Contre titles: " + string.Join(", ", unmapped));
        }

        [Test]
        public void ContreAssetTitles_MapToDistinctAbilities()
        {
            var names = _cards.Select(c => _resolver.Resolve(c.Title)).ToArray();
            Assert.AreEqual(names.Length, names.Distinct().Count());
            Assert.IsFalse(names.Contains(ContreAbilityName.None));
        }
    }
}
