using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Domain;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>What an attack made by a Contre card did.</summary>
    public readonly struct ContreStrike
    {
        public bool StrikerDied { get; }
        public bool DefenderDied { get; }

        /// <summary>Attack of the striker minus defence of the defender, when the attack was made.</summary>
        public float Difference { get; }

        public ContreStrike(bool strikerDied, bool defenderDied, float difference)
        {
            StrikerDied = strikerDied;
            DefenderDied = defenderDied;
            Difference = difference;
        }
    }

    /// <summary>
    /// The moves a Contre card makes on the two boards, with the rules every other card follows: the equipment comes
    /// off first, an effect that leaves is undone, a card goes back to the player it belongs to.
    /// Implemented in the default assembly by ContreBoardAdapter.
    /// </summary>
    public interface IContreBoard
    {
        /// <summary>
        /// A card on a board or in a hand goes to the yellow bin of its owner. On a board it is destroyed, so
        /// Turbo Cradozaure saves the invocation that wears it. Does nothing for a card that is on neither.
        /// </summary>
        void SendToYellowBin(IInGameCard card);

        /// <summary>A card on a board goes back to the hand of its owner.</summary>
        void ReturnToHand(IInGameCard card);

        /// <summary>
        /// One attack between two invocations by the normal rules, the life lost included. Between two invocations of the
        /// same board nobody loses life.
        /// </summary>
        ContreStrike Strike(IInGameInvocationCard striker, IInGameInvocationCard defender);

        /// <summary>
        /// The invocation changes side until the end of the next turn of its new holder, who can attack with it then.
        /// The new holder must have a free slot.
        /// </summary>
        void TakeControl(IInGameInvocationCard invocation, CardOwner newHolder);

        /// <summary>The invocation never attacks again in this duel.</summary>
        void LockAttackForDuel(IInGameInvocationCard invocation);

        /// <summary>Whether <see cref="LockAttackForDuel"/> holds the invocation.</summary>
        bool IsAttackLockedForDuel(IInGameInvocationCard invocation);

        /// <summary>The card, in the hand of its owner, cannot be played before the next turn.</summary>
        void ForbidPlayThisTurn(IInGameCard card);

        /// <summary>Whether <see cref="ForbidPlayThisTurn"/> holds the card back now.</summary>
        bool IsPlayForbidden(IInGameCard card);

        /// <summary>The invocations in the deck of a player, by title: the order of the deck stays secret.</summary>
        IReadOnlyList<IInGameInvocationCard> DeckInvocations(CardOwner owner);

        void ShuffleDeck(CardOwner owner);
    }
}
