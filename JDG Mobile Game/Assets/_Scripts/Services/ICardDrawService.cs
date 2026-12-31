/// <summary>
/// Service for card drawing operations.
/// Replaces CardManager's card drawing responsibilities.
/// Part of Phase 4 - CardManager decomposition.
///
/// Note: This interface is in the default assembly because its
/// implementations depend on legacy types. It will be moved to JDG.Application once
/// these dependencies are refactored.
/// </summary>
public interface ICardDrawService
{
    /// <summary>
    /// Draws a card for the current player: none when the pile is empty, the duel then ends with the turn (ITurnService).
    /// </summary>
    void DrawCard();
}
