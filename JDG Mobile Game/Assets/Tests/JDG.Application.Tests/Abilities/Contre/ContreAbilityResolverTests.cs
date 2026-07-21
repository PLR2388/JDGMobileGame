using System.Linq;
using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Domain;

namespace JDG.Application.Tests.Abilities.Contre
{
    [TestFixture]
    public class ContreAbilityResolverTests
    {
        private ContreAbilityResolver _resolver;

        [SetUp]
        public void SetUp() => _resolver = new ContreAbilityResolver();

        [Test]
        public void Resolver_MapsAll22Cards()
        {
            Assert.AreEqual(22, _resolver.MappedCardCount);
        }

        [TestCase("Assist' !", ContreAbilityName.Assist)]
        [TestCase("Canard-signal", ContreAbilityName.CanardSignal)]
        [TestCase("Cependant !", ContreAbilityName.Cependant)]
        [TestCase("Le triple dwa", ContreAbilityName.LeTripleDwa)]
        [TestCase("Hitbox buguée", ContreAbilityName.HitboxBuguee)]
        [TestCase("Salut métalleux", ContreAbilityName.SalutMetalleux)]
        [TestCase("Écran de fin nul", ContreAbilityName.EcranDeFinNul)]
        [TestCase("Étouffé sous les jeux de merde", ContreAbilityName.EtouffeSousLesJeuxDeMerde)]
        public void Resolve_KnownTitles_ReturnsExpectedAbility(string title, ContreAbilityName expected)
        {
            Assert.AreEqual(expected, _resolver.Resolve(title));
        }

        [Test]
        public void Resolve_IsCaseAndWhitespaceInsensitive()
        {
            Assert.AreEqual(ContreAbilityName.Slime, _resolver.Resolve("  slime  "));
        }

        [Test]
        public void Resolve_UnknownTitle_ReturnsNone()
        {
            Assert.AreEqual(ContreAbilityName.None, _resolver.Resolve("Not A Real Card"));
        }

        [Test]
        public void Resolve_NullOrEmpty_ReturnsNone()
        {
            Assert.AreEqual(ContreAbilityName.None, _resolver.Resolve(null));
            Assert.AreEqual(ContreAbilityName.None, _resolver.Resolve(""));
        }

        [Test]
        public void TryResolve_KnownTitle_ReturnsTrue()
        {
            Assert.IsTrue(_resolver.TryResolve("Repop", out var name));
            Assert.AreEqual(ContreAbilityName.Repop, name);
        }

        [Test]
        public void Registry_HasEveryResolvableAbilityRegistered()
        {
            var registry = new ContreAbilityRegistry();
            ContreAbilityRegistrar.RegisterAll(registry);

            Assert.AreEqual(22, registry.Count);

            // Every non-None enum value the resolver can produce must be registered and executable.
            foreach (ContreAbilityName name in System.Enum.GetValues(typeof(ContreAbilityName)))
            {
                if (name == ContreAbilityName.None) continue;
                Assert.IsTrue(registry.IsRegistered(name), $"{name} is not registered");
                var ability = registry.GetAbility(name);
                Assert.AreEqual(name, ability.Name, $"{name} ability reports the wrong Name");
                Assert.IsFalse(string.IsNullOrEmpty(ability.Description), $"{name} has no description");
            }
        }

        [Test]
        public void Registry_GetAbility_CachesInstance()
        {
            var registry = new ContreAbilityRegistry();
            ContreAbilityRegistrar.RegisterAll(registry);
            Assert.AreSame(registry.GetAbility(ContreAbilityName.Slime), registry.GetAbility(ContreAbilityName.Slime));
        }
    }
}
