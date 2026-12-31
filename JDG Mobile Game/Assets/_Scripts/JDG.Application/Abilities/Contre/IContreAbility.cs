using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Result of executing a Contre (counter) ability.
    /// Mirrors <see cref="AbilityResult"/> for the invocation ability system.
    /// </summary>
    public sealed class ContreAbilityResult
    {
        public bool IsSuccess { get; }
        public string Message { get; }

        private ContreAbilityResult(bool isSuccess, string message)
        {
            IsSuccess = isSuccess;
            Message = message ?? string.Empty;
        }

        public static ContreAbilityResult Success(string message = "") => new ContreAbilityResult(true, message);
        public static ContreAbilityResult Failure(string message) => new ContreAbilityResult(false, message);
    }

    /// <summary>
    /// All game state a Contre ability needs to resolve its effect.
    /// Uses only pure abstractions so abilities stay Unity-independent and unit-testable.
    /// </summary>
    public sealed class ContreAbilityContext
    {
        /// <summary>The player who played the Contre card.</summary>
        public CardOwner Owner { get; }

        /// <summary>The opposing player.</summary>
        public CardOwner Opponent { get; }

        /// <summary>Mutable card collection of the Contre card's owner.</summary>
        public IPlayerCardCollectionMutable OwnerCards { get; }

        /// <summary>Mutable card collection of the opponent.</summary>
        public IPlayerCardCollectionMutable OpponentCards { get; }

        /// <summary>Service used to change life points / shields.</summary>
        public IPlayerService PlayerService { get; }

        /// <summary>Snapshot of what happened during the current turn (damage, plays, summons).</summary>
        public IContreReactionSnapshot Reaction { get; }

        /// <summary>The Contre card being played.</summary>
        public IInGameCard ContreCard { get; }

        /// <summary>Why the card is being played (attacker/target...). Kind == None when unknown.</summary>
        public ContreTriggerInfo Trigger { get; }

        /// <summary>Seam to cancel / redirect the interrupted attack. May be null (legacy / unit tests).</summary>
        public IContrePendingAction Pending { get; }

        /// <summary>The moves on the two boards. Never null.</summary>
        public IContreBoard Board { get; }

        /// <summary>The cards the player chose for the effect (see <see cref="IContreChoiceAbility"/>). Never null.</summary>
        public IReadOnlyList<object> ChosenCards { get; }

        /// <summary>Kenavo !: the invocation that the other player chose to take the attack, or null.</summary>
        public IInGameInvocationCard Protector { get; }

        public ContreAbilityContext(
            CardOwner owner,
            CardOwner opponent,
            IPlayerCardCollectionMutable ownerCards,
            IPlayerCardCollectionMutable opponentCards,
            IPlayerService playerService,
            IContreReactionSnapshot reaction,
            IInGameCard contreCard,
            ContreTriggerInfo trigger = default,
            IContrePendingAction pending = null,
            IContreBoard board = null,
            IReadOnlyList<object> chosenCards = null,
            IInGameInvocationCard protector = null)
        {
            Protector = protector;
            ChosenCards = chosenCards ?? System.Array.Empty<object>();
            Board = board ?? new PlainContreBoard(ownerCards, opponentCards, playerService);
            Pending = pending;
            Trigger = trigger;
            Owner = owner;
            Opponent = opponent;
            OwnerCards = ownerCards;
            OpponentCards = opponentCards;
            PlayerService = playerService;
            Reaction = reaction;
            ContreCard = contreCard;
        }
    }

    /// <summary>
    /// A counter effect carried by a Contre card.
    /// Pure logic: mutates game state only through the abstractions in <see cref="ContreAbilityContext"/>.
    /// </summary>
    public interface IContreAbility
    {
        /// <summary>Stable identifier of this counter effect.</summary>
        ContreAbilityName Name { get; }

        /// <summary>Human-readable description of what the effect does.</summary>
        string Description { get; }

        /// <summary>
        /// Returns true if the effect has a valid target / precondition given current state.
        /// When false, the Contre card is still discarded but no state change occurs (fizzle).
        /// </summary>
        bool CanActivate(ContreAbilityContext context);

        /// <summary>Applies the counter effect to game state.</summary>
        ContreAbilityResult Execute(ContreAbilityContext context);
    }

    /// <summary>
    /// A counter effect that acts on one or more cards its player chooses among several. When no valid choice came with
    /// the play, Execute chooses by itself.
    /// </summary>
    public interface IContreChoiceAbility : IContreAbility
    {
        /// <summary>The cards the player may choose among now.</summary>
        IReadOnlyList<IInGameCard> Choices(ContreAbilityContext context);

        /// <summary>How many of them the player chooses. No question is asked when there are no more than that.</summary>
        int ChoiceCount(ContreAbilityContext context) => 1;

        /// <summary>The cards to choose one of next, once the first choice is in the chosen cards of the context. None for most.</summary>
        IReadOnlyList<IInGameCard> NextChoices(ContreAbilityContext context) => System.Array.Empty<IInGameCard>();
    }
}
