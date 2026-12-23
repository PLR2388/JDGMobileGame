using System;
using System.Collections.Generic;
using JDG.Domain;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Maps <see cref="ContreAbilityName"/> to <see cref="IContreAbility"/> instances.
    /// Mirrors <see cref="AbilityRegistry"/> for the invocation ability system:
    /// factories are registered once, and instances are cached after first use.
    /// </summary>
    public sealed class ContreAbilityRegistry
    {
        private readonly Dictionary<ContreAbilityName, Func<IContreAbility>> _factories
            = new Dictionary<ContreAbilityName, Func<IContreAbility>>();
        private readonly Dictionary<ContreAbilityName, IContreAbility> _cache
            = new Dictionary<ContreAbilityName, IContreAbility>();

        public void Register(ContreAbilityName name, Func<IContreAbility> factory)
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            if (_factories.ContainsKey(name))
                throw new InvalidOperationException($"Contre ability '{name}' is already registered");
            _factories[name] = factory;
        }

        public bool IsRegistered(ContreAbilityName name) => _factories.ContainsKey(name);

        public IContreAbility GetAbility(ContreAbilityName name)
        {
            if (_cache.TryGetValue(name, out var cached))
                return cached;
            if (!_factories.TryGetValue(name, out var factory))
                throw new KeyNotFoundException($"Contre ability '{name}' is not registered");
            var ability = factory();
            _cache[name] = ability;
            return ability;
        }

        public bool TryGetAbility(ContreAbilityName name, out IContreAbility ability)
        {
            if (IsRegistered(name))
            {
                ability = GetAbility(name);
                return true;
            }
            ability = null;
            return false;
        }

        public IEnumerable<ContreAbilityName> GetRegisteredAbilities() => _factories.Keys;

        public int Count => _factories.Count;
    }
}
