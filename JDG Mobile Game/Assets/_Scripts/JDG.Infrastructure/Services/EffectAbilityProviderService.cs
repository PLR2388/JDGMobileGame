using JDG.Application;
using JDG.Application.Services;
using System.Collections.Generic;
using JDG.Application.Abilities;
using JDG.Application.Abilities.Implementations;
using JDG.Application.Repositories;
using DomainEffectAbilityName = JDG.Domain.Enums.EffectAbilityName;

namespace JDG.Infrastructure.Services
{
    /// <summary>
    /// Provides effect abilities for effect card effects during gameplay.
    /// Phase 48: Originally wrapped legacy singleton for DI-compatible access.
    /// Phase 84: Owned the legacy ability dictionary directly.
    /// Phase 102: Added modern IAbility support via GetModernAbility.
    /// Phase 115: Removed legacy ability dictionary - now uses only modern IAbility.
    ///
    /// IMPORTANT: Scope Registration Behavior
    /// - SharedServicesScope: Created with null IPlayerRepository (abilities empty)
    /// - GameSceneScope: Created with IPlayerRepository (abilities available)
    ///
    /// This design is intentional:
    /// - During deck building (MainScreen), abilities are not needed
    /// - During gameplay (Game scene), abilities are fully functional
    /// - GetModernAbility() returns DefaultAbility for missing abilities for consistent behavior
    /// </summary>
    public class EffectAbilityProviderService : IEffectAbilityProvider
    {
        private Dictionary<DomainEffectAbilityName, IAbility> _modernAbilityDictionary;
        private readonly EffectAbilityFactory _factory;

        /// <summary>
        /// Initializes the effect ability provider with modern abilities only.
        /// Phase 115: Removed legacy ability initialization.
        /// Phase 153: Added warning log when playerRepository is null.
        /// </summary>
        public EffectAbilityProviderService(IPlayerRepository playerRepository = null, IEventBus eventBus = null)
        {
            // Initialize modern factory if repository provided
            if (playerRepository != null)
            {
                _factory = new EffectAbilityFactory(playerRepository, eventBus);
                InitializeModernAbilities();
            }
            else
            {
                // Phase 153: Log warning to help debug ability issues
                UnityEngine.Debug.LogWarning("[EffectAbilityProviderService] Created with null playerRepository - abilities will be empty. " +
                    "This is expected during deck building but may cause issues during gameplay.");
                _modernAbilityDictionary = new Dictionary<DomainEffectAbilityName, IAbility>();
            }
        }

        /// <summary>
        /// Gets a modern IAbility implementation by effect ability name.
        /// Phase 102: Primary method for ability lookup.
        /// Phase 115: Now the only lookup method (legacy GetAbility removed).
        /// Phase 156: Returns DefaultAbility instead of null for consistency with AbilityProviderService.
        /// </summary>
        /// <param name="abilityName">The domain ability name to look up.</param>
        /// <returns>The modern ability, or DefaultAbility if not found.</returns>
        public IAbility GetModernAbility(DomainEffectAbilityName abilityName)
        {
            if (_modernAbilityDictionary.TryGetValue(abilityName, out var ability))
            {
                return ability;
            }

            // Phase 156: Return DefaultAbility instead of null for consistent behavior
            // Phase 158: Changed from .None to .Default
            if (abilityName != DomainEffectAbilityName.Default)
            {
                UnityEngine.Debug.LogWarning($"[EffectAbilityProviderService] Ability '{abilityName}' not found in registry. " +
                    "Returning DefaultAbility. This may indicate a missing ability registration.");
            }
            return new DefaultAbility();
        }

        /// <summary>
        /// Checks if an ability exists for the given name.
        /// </summary>
        /// <param name="abilityName">The ability name to check.</param>
        /// <returns>True if the ability exists.</returns>
        public bool HasAbility(DomainEffectAbilityName abilityName)
        {
            return _modernAbilityDictionary.ContainsKey(abilityName);
        }

        /// <summary>
        /// Initializes the modern ability dictionary with all effect abilities.
        /// Maps DomainEffectAbilityName to IAbility implementations.
        /// </summary>
        private void InitializeModernAbilities()
        {
            _modernAbilityDictionary = new Dictionary<DomainEffectAbilityName, IAbility>
            {
                // F64: the screen does these four cards (IEffectCardScreen): the domain ability does not run a second time
                // Hand manipulation
                [DomainEffectAbilityName.LimitHandCardTo5] = new DefaultAbility(),

                // Damage abilities
                [DomainEffectAbilityName.Lose2Point5StarsByInvocations] = _factory.CreateDamageOpponent(
                    DamageCalculationType.ByPlayerInvocationCount, 2.5f),
                [DomainEffectAbilityName.LoseHPBasedOnNumberInvocation] = _factory.CreateDamageOpponent(
                    DamageCalculationType.ByOpponentInvocationCount, 2.5f),
                [DomainEffectAbilityName.Lose1HPPerOpponentHandCards] = _factory.CreateDamageOpponent(
                    DamageCalculationType.ByOpponentHandCount, 1f),

                // F58: the other effects are carried out on the screen by IEffectCardScreen
                // (the card rules, the choice windows, how long they last): the domain ability does nothing for them.

                // Healing abilities
                [DomainEffectAbilityName.GetHPFor1Sacrifice3ATKDEFCondition] = new DefaultAbility(),
                [DomainEffectAbilityName.Get7HalfHPFor1Sacrifice] = new DefaultAbility(),
                [DomainEffectAbilityName.GetBackAllHPBySacrifice5AtkDef] = new DefaultAbility(),

                // Attack modification abilities
                // Fatalite keeps its ability: CombatService looks for it among the abilities of the effect cards
                // to let the player be attacked directly.
                [DomainEffectAbilityName.DirectAttackIfUnder5HP] = _factory.CreateEnableDirectAttack(5f),
                [DomainEffectAbilityName.DoubleAttackPerTurn] = new DefaultAbility(),
                [DomainEffectAbilityName.ManiabilitePourrieSkipAttackForOpponent] = new DefaultAbility(),

                // Card destruction abilities
                [DomainEffectAbilityName.DestroyAllCardsUnderManyConditions] = new DefaultAbility(),
                [DomainEffectAbilityName.DestroyOneCardByRemovingOneHandCard] = new DefaultAbility(),
                [DomainEffectAbilityName.DestroyEquipmentCard] = new DefaultAbility(),
                [DomainEffectAbilityName.DestroyOpponentInvocationCard] = new DefaultAbility(),
                [DomainEffectAbilityName.DestroyFieldFor7HalfCost] = new DefaultAbility(),

                // Card manipulation abilities
                [DomainEffectAbilityName.ChangeFieldCardFromDeck] = new DefaultAbility(),
                [DomainEffectAbilityName.GetCardFromYellowDeck] = new DefaultAbility(),
                [DomainEffectAbilityName.InvokeCardFromYellowTrash] = new DefaultAbility(),

                // View abilities
                [DomainEffectAbilityName.LookAndOrderDeckCards] = new DefaultAbility(),
                [DomainEffectAbilityName.LookOpponentHandCardsAndChangeIt] = new DefaultAbility(),

                // Stat modification abilities
                [DomainEffectAbilityName.SwitchAtkDef] = new DefaultAbility(),
                [DomainEffectAbilityName.DivideDEFOpponentBy2] = new DefaultAbility(),

                // Shield abilities
                [DomainEffectAbilityName.Add3ShieldsForUser] = new DefaultAbility(),

                // Control abilities
                [DomainEffectAbilityName.Control1OpponentInvocationCard] = new DefaultAbility(),

                // Field effect abilities
                [DomainEffectAbilityName.ApplyFamilyFieldToInvocations] = new DefaultAbility(),
                [DomainEffectAbilityName.CancelFieldCardEffects] = new DefaultAbility(),

                // Carried out by the board of the Contre cards (ContreBoardAdapter)
                [DomainEffectAbilityName.ForbidContreThisTurn] = new DefaultAbility(),

                [DomainEffectAbilityName.CombineTwoInvocations] = new DefaultAbility()
            };
        }
    }
}
