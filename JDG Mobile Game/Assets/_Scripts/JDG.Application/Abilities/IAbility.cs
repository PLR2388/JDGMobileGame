using JDG.Domain;
using JDG.Domain.Entities;
using JDG.Domain.Enums;
using JDG.Domain.ValueObjects;

namespace JDG.Application.Abilities
{
    /// <summary>
    /// Context passed to abilities containing all necessary game state information.
    /// </summary>
    public class AbilityContext
    {
        public PlayerId CurrentPlayerId { get; }
        public PlayerId OpponentPlayerId { get; }
        public Card SourceCard { get; }
        public AbilityName AbilityName { get; }

        // Optional target information
        public Card TargetCard { get; set; }
        public PlayerId TargetPlayerId { get; set; }

        // Optional equipment card for equipment abilities
        public Card EquipmentCard { get; set; }

        public AbilityContext(
            PlayerId currentPlayerId,
            PlayerId opponentPlayerId,
            Card sourceCard,
            AbilityName abilityName)
        {
            CurrentPlayerId = currentPlayerId;
            OpponentPlayerId = opponentPlayerId;
            SourceCard = sourceCard;
            AbilityName = abilityName;
        }
    }

    /// <summary>
    /// Result returned by ability execution.
    /// </summary>
    public class AbilityResult
    {
        public bool IsSuccess { get; internal set; }
        public string Message { get; internal set; }
        public bool RequiresUserInput { get; internal set; }

        /// <summary>
        /// Phase 7.1: Flag indicating this ability needs legacy execution path.
        /// Used during migration from old Ability system to new IAbility system.
        /// </summary>
        public bool RequiresLegacyExecution { get; internal set; }

        internal AbilityResult() { }

        private AbilityResult(bool isSuccess, string message, bool requiresUserInput = false, bool requiresLegacy = false)
        {
            IsSuccess = isSuccess;
            Message = message;
            RequiresUserInput = requiresUserInput;
            RequiresLegacyExecution = requiresLegacy;
        }

        public static AbilityResult Success(string message = "")
            => new AbilityResult(true, message);

        public static AbilityResult Failure(string message)
            => new AbilityResult(false, message);

        public static AbilityResult NeedsUserInput(string message)
            => new AbilityResult(true, message, requiresUserInput: true);

        /// <summary>
        /// Creates a result indicating this ability requires legacy execution path.
        /// Used during migration when modern context is insufficient.
        /// </summary>
        public static AbilityResult NeedsLegacyExecution(string message)
            => new AbilityResult(false, message, requiresLegacy: true);
    }

    /// <summary>
    /// Base interface for all card abilities.
    /// Abilities are pure logic - they execute game actions through use cases.
    /// </summary>
    public interface IAbility
    {
        /// <summary>
        /// The unique name of this ability.
        /// </summary>
        AbilityName Name { get; }

        /// <summary>
        /// User-friendly description of what the ability does.
        /// </summary>
        string Description { get; }

        /// <summary>
        /// Checks if the ability can be activated given the current context.
        /// </summary>
        bool CanActivate(AbilityContext context);

        /// <summary>
        /// Executes the ability's effect.
        /// Pure logic - no Unity dependencies. Uses use cases for all game actions.
        /// </summary>
        AbilityResult Execute(AbilityContext context);
    }

    /// <summary>
    /// Base interface for passive abilities that trigger automatically.
    /// </summary>
    public interface IPassiveAbility : IAbility
    {
        /// <summary>
        /// Determines when this passive ability triggers.
        /// </summary>
        AbilityTrigger Trigger { get; }
    }

    /// <summary>
    /// An ability whose effect on one card can be taken back, so that a bonus lasts only
    /// while the card that gives it is on the board.
    /// </summary>
    public interface IRevertibleAbility : IAbility
    {
        /// <summary>
        /// Takes back what Execute gave to context.TargetCard.
        /// </summary>
        AbilityResult Revert(AbilityContext context);
    }

    /// <summary>
    /// Defines when a passive ability triggers.
    /// </summary>
    public enum AbilityTrigger
    {
        OnSummon,           // When card is summoned
        OnDeath,            // When card dies
        OnAttack,           // When card attacks
        OnDefend,           // When card is attacked
        OnTurnStart,        // At start of turn
        OnTurnEnd,          // At end of turn
        OnCardDrawn,        // When a card is drawn
        OnCardPlayed,       // When a card is played
        Continuous,         // Always active while card is on field
        // Phase 117: Equipment-specific triggers
        OnEquip,            // When equipment is attached to a card
        OnUnequip,          // When equipment is detached from a card
        OnHandChange        // When hand card count changes
    }

    /// <summary>
    /// Interface for equipment-specific abilities.
    /// Phase 117: Added to support equipment lifecycle methods.
    /// </summary>
    public interface IEquipmentAbility : IAbility
    {
        /// <summary>
        /// Whether this equipment can always be placed, even on cards that already have equipment.
        /// </summary>
        bool CanAlwaysBePlaced { get; }

        /// <summary>
        /// Called before the equipped invocation is destroyed.
        /// Return false to prevent destruction (equipment is destroyed instead).
        /// </summary>
        /// <param name="context">The ability context.</param>
        /// <returns>True to allow destruction, false to prevent it.</returns>
        bool OnPreDestroy(AbilityContext context);
    }
}
