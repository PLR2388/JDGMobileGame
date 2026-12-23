using _Scripts.Scriptables;
using JDG.Domain;

namespace JDG.Infrastructure.Cards
{
    /// <summary>
    /// Represents a Contre (counter) card instance in a game session.
    /// Contre cards have no ScriptableObject-level abilities: the counter effect is
    /// resolved by title-dispatch (see ContreAbilityResolver) when the card is played.
    /// </summary>
    public class InGameContreCard : InGameCard
    {
        private readonly ContreCard baseContreCard;

        public InGameContreCard(ContreCard contreCard, CardOwner cardOwner)
        {
            baseContreCard = contreCard;
            CardOwner = cardOwner;
            Reset();
        }

        private void Reset()
        {
            title = baseContreCard.Title;
            Description = baseContreCard.Description;
            BaseCard = baseContreCard;
            DetailedDescription = baseContreCard.DetailedDescription;
            type = baseContreCard.Type;
            materialCard = baseContreCard.MaterialCard;
            collector = baseContreCard.Collector;
        }
    }
}
