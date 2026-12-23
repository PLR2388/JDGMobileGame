using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>Decides whether a Contre card in hand may be played for a given trigger.</summary>
    public interface IContreEligibility
    {
        bool IsEligible(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger);
    }
}
