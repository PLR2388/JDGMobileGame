using JDG.Application.Cards;
using JDG.Domain;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Resolves a player's mutable card collection by owner.
    /// Abstracts the scene-bound ICardCollectionService (which returns the concrete,
    /// MonoBehaviour-bound PlayerCards) so the Contre resolution logic stays pure and
    /// unit-testable. Implemented in the default assembly by ContreCardZonesAdapter.
    /// </summary>
    public interface IContreCardZones
    {
        /// <summary>Returns the mutable card collection for the given player, or null if unavailable.</summary>
        IPlayerCardCollectionMutable GetCards(CardOwner player);
    }
}
