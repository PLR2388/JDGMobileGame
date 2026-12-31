using System.Linq;
using Cards;
using JDG.Application.Cards;
using JDG.Domain.Enums;

/// <summary>
/// Represents a condition that checks for the presence of an invocation card
/// belonging to a specific card family on the field.
/// Phase 165: Migrated from PlayerCards to IPlayerCardCollection.
/// </summary>
public class SpecificFamilyInvocationCardOnFieldCondition : Condition
{
    /// <summary>
    /// The specific card family that an invocation card should belong to, in order to meet the condition.
    /// </summary>
    private readonly CardFamily family;

    private readonly bool onEitherBoard;

    /// <summary>
    /// Initializes a new instance of the <see cref="SpecificFamilyInvocationCardOnFieldCondition"/> class.
    /// </summary>
    /// <param name="name">The name of the condition.</param>
    /// <param name="description">The description of the condition.</param>
    /// <param name="family">The specific card family to check for.</param>
    /// <param name="onEitherBoard">The text says « le terrain »: the board of the other player counts too.</param>
    public SpecificFamilyInvocationCardOnFieldCondition(ConditionName name, string description, CardFamily family, bool onEitherBoard = false)
    {
        this.onEitherBoard = onEitherBoard;
        Name = name;
        Description = description;
        this.family = family;
    }

    /// <summary>
    /// Determines whether an invocation card belonging to the specified card family is present on the field.
    /// </summary>
    /// <param name="playerCards">The player cards to evaluate the condition against.</param>
    /// <returns><c>true</c> if an invocation card of the specified family is on the field; otherwise, <c>false</c>.</returns>
    public override bool CanBeSummoned(IPlayerCardCollection playerCards, IPlayerCardCollection opponentCards)
    {
        return playerCards.InvocationCards.Any(card => card.Families.Contains(family))
            || (onEitherBoard && opponentCards.InvocationCards.Any(card => card.Families.Contains(family)));
    }
}