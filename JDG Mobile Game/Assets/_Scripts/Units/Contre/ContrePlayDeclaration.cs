using JDG.Application.Abilities.Contre;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;

namespace Cards.ContreCards
{
    /// <summary>
    /// What the four components that put a card down share: the other player may answer with a Contre card before the
    /// card is put down and acts.
    /// </summary>
    public static class ContrePlayDeclaration
    {
        /// <summary>
        /// Calls <paramref name="play"/> unless a Contre card cancelled it, else <paramref name="cancelled"/>. Without
        /// a gate, or for a card that cannot be put down (play then tells why), nothing is declared.
        /// </summary>
        public static void DeclarePlay(this IAttackReactionGate gate, ICardPlacementService placement, InGameCard card,
            System.Action play, System.Action cancelled, bool onOpponentSide = false)
        {
            if (gate == null || !placement.CanPlace(card, onOpponentSide))
            {
                play();
                return;
            }

            gate.DeclareCardPlayed(new ContreTriggerInfo { Actor = card.CardOwner, PlayedCard = card }, outcome =>
            {
                // The window may also have been closed by the end of the phase, of the turn or of the game
                if (outcome.Cancelled || !placement.CanPlace(card, onOpponentSide)) cancelled();
                else play();
            });
        }
    }
}
