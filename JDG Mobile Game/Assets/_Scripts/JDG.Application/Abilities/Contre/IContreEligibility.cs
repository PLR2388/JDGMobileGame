using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>Decides whether a Contre card in hand may be played for a given trigger.</summary>
    public interface IContreEligibility
    {
        bool IsEligible(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger);

        /// <summary>The cards the player may choose among for this Contre card. Empty when its effect leaves no choice.</summary>
        IReadOnlyList<IInGameCard> ChoicesFor(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger);

        /// <summary>How many of these cards the player chooses, at least 1.</summary>
        int ChoiceCountFor(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger);

        /// <summary>The cards to choose one of once the first ones are chosen (the target of Kenavo !). Empty for the other cards.</summary>
        IReadOnlyList<IInGameCard> NextChoicesFor(IInGameCard contreCard, CardOwner owner, ContreTriggerInfo trigger,
            IReadOnlyList<IInGameCard> chosen);
    }
}
