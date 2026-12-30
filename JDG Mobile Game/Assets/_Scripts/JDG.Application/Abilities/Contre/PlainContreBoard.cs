using System;
using System.Collections.Generic;
using System.Linq;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// The board of a context built without one: cards only change collection, a card goes to the bin or the hand of
    /// the side it was on, and nothing is known of the deck.
    /// </summary>
    internal sealed class PlainContreBoard : IContreBoard
    {
        private readonly IPlayerCardCollectionMutable[] _sides;
        private readonly IPlayerService _playerService;

        public PlainContreBoard(IPlayerCardCollectionMutable a, IPlayerCardCollectionMutable b, IPlayerService playerService)
        {
            _sides = new[] { a, b };
            _playerService = playerService;
        }

        public void SendToYellowBin(IInGameCard card) => TakeAway(card)?.AddToGraveyard(card);

        public void ReturnToHand(IInGameCard card) => TakeAway(card)?.AddToHand(card);

        public ContreStrike Strike(IInGameInvocationCard striker, IInGameInvocationCard defender)
        {
            var difference = striker.Attack - defender.Defense;
            var strikerSide = SideOf(striker);
            var defenderSide = SideOf(defender);
            if (difference <= 0f) SendToYellowBin(striker);
            if (difference >= 0f) SendToYellowBin(defender);
            if (difference != 0f && !ReferenceEquals(strikerSide, defenderSide))
                _playerService.ChangeHealth((difference < 0f ? strikerSide : defenderSide).Owner, -Math.Abs(difference));
            return new ContreStrike(difference <= 0f, difference >= 0f, difference);
        }

        public void TakeControl(IInGameInvocationCard invocation, CardOwner newHolder)
        {
            TakeAway(invocation);
            invocation.ControlCard();
            _sides.First(side => side.Owner == newHolder).AddToField(invocation);
            invocation.UnblockAttack();
            invocation.ResetNewTurn();
        }

        public void LockAttackForDuel(IInGameInvocationCard invocation) => invocation.BlockAttack();

        public bool IsAttackLockedForDuel(IInGameInvocationCard invocation) => false;

        public void ForbidPlayThisTurn(IInGameCard card) { }

        public bool IsPlayForbidden(IInGameCard card) => false;

        public IReadOnlyList<IInGameInvocationCard> DeckInvocations(CardOwner owner) => Array.Empty<IInGameInvocationCard>();

        public void ShuffleDeck(CardOwner owner) { }

        private IPlayerCardCollectionMutable SideOf(IInGameInvocationCard card) =>
            _sides.First(side => side.InvocationCards.Contains(card));

        /// <summary>Takes the card out of the zone it is in and returns the side it was on, or null.</summary>
        private IPlayerCardCollectionMutable TakeAway(IInGameCard card) =>
            _sides.FirstOrDefault(side => side.RemoveFromHand(card)
                || (card is IInGameInvocationCard invocation && side.RemoveFromField(invocation))
                || (card is IInGameEffectCard effect && side.RemoveEffectFromField(effect)));
    }
}
