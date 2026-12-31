using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Domain;

namespace JDG.Application.Abilities.Contre
{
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

        /// <summary>A card on a board goes back to the hand of its owner; so does the equipment of an invocation (Assist' !).</summary>
        void ReturnToHand(IInGameCard card);

        /// <summary>
        /// Special summon on the board of the player: neither its conditions nor its bonus effect. The other player may
        /// answer it (Le cancer).
        /// </summary>
        void SpecialSummon(CardOwner player, IInGameInvocationCard invocation);

        /// <summary>The player loses life by the card: announced as the damage of an attack is, the shields do not stop it.</summary>
        void LoseLife(CardOwner player, float amount);

        /// <summary>
        /// What the invocation could aim at in an attack of its own turn, the player included, whatever the attacks it has
        /// made. Empty when a card forbids it to attack.
        /// </summary>
        IReadOnlyList<IInGameCard> AttackTargets(IInGameInvocationCard striker);

        /// <summary>The invocations that may take the attack aimed at this one (Patate, Granolax), or none.</summary>
        IReadOnlyList<IInGameInvocationCard> Protectors(IInGameInvocationCard target);

        /// <summary>
        /// One attack on one of the <see cref="AttackTargets"/>, or on the one that protects it, by the normal rules, the life
        /// lost included.
        /// </summary>
        void Strike(IInGameInvocationCard striker, IInGameInvocationCard target);

        /// <summary>
        /// The invocation attacks every other invocation of its board at the same time, with the attack it has now: each
        /// fight is resolved even if it dies in one of them. The player of the board loses the life of each fight.
        /// </summary>
        void StrikeAllies(IInGameInvocationCard striker);

        /// <summary>
        /// The invocation changes side until the end of the next turn of its new holder, who can attack with it then.
        /// The new holder must have a free slot.
        /// </summary>
        void TakeControl(IInGameInvocationCard invocation, CardOwner newHolder);

        /// <summary>The invocation never attacks again in this duel.</summary>
        void LockAttackForDuel(IInGameInvocationCard invocation);

        /// <summary>The card, in the hand of its owner, cannot be played before the next turn.</summary>
        void ForbidPlayThisTurn(IInGameCard card);

        /// <summary>Whether <see cref="ForbidPlayThisTurn"/> holds the card back now.</summary>
        bool IsPlayForbidden(IInGameCard card);

        /// <summary>
        /// Whether no Contre card can be used now, by either player: Blague interdite was put down this turn, or is the card
        /// being played.
        /// </summary>
        bool AreContreCardsForbidden(IInGameCard cardBeingPlayed);

        /// <summary>The invocations in the deck of a player, by title: the order of the deck stays secret.</summary>
        IReadOnlyList<IInGameInvocationCard> DeckInvocations(CardOwner owner);

        void ShuffleDeck(CardOwner owner);
    }
}
