using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Domain;

namespace Services
{
    /// <summary>
    /// Default-assembly implementation of <see cref="IContreCardZones"/>.
    /// Bridges the pure Contre resolution logic to the scene-bound ICardCollectionService,
    /// which returns the concrete PlayerCards (a MonoBehaviour that implements
    /// IPlayerCardCollectionMutable). Mirrors how CardPlacementService reaches player state.
    /// </summary>
    public sealed class ContreCardZonesAdapter : IContreCardZones
    {
        private readonly ICardCollectionService _cardCollectionService;

        public ContreCardZonesAdapter(ICardCollectionService cardCollectionService)
        {
            _cardCollectionService = cardCollectionService;
        }

        public IPlayerCardCollectionMutable GetCards(CardOwner player)
        {
            if (_cardCollectionService == null)
                return null;

            var current = _cardCollectionService.GetCurrentPlayerCards();
            if (current is IPlayerCardCollection currentCollection && currentCollection.Owner == player)
                return current as IPlayerCardCollectionMutable;

            var opponent = _cardCollectionService.GetOpponentPlayerCards();
            if (opponent is IPlayerCardCollection opponentCollection && opponentCollection.Owner == player)
                return opponent as IPlayerCardCollectionMutable;

            return null;
        }
    }
}
