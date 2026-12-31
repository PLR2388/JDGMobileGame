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

        public void SpecialSummon(CardOwner player, IInGameInvocationCard invocation)
        {
            _sides.First(side => side.Owner == player).AddToField(invocation);
            invocation.UnblockAttack();
        }

        public void LoseLife(CardOwner player, float amount) => _playerService.ChangeHealth(player, -amount);

        public IReadOnlyList<IInGameInvocationCard> Protectors(IInGameInvocationCard target) => Array.Empty<IInGameInvocationCard>();

        public IReadOnlyList<IInGameCard> AttackTargets(IInGameInvocationCard striker) =>
            _sides.First(side => !side.InvocationCards.Contains(striker)).InvocationCards;

        public void Strike(IInGameInvocationCard striker, IInGameInvocationCard target)
        {
            var difference = striker.Attack - target.Defense;
            var strikerSide = SideOf(striker);
            var targetSide = SideOf(target);
            if (difference <= 0f) SendToYellowBin(striker);
            if (difference >= 0f) SendToYellowBin(target);
            if (difference != 0f)
                _playerService.ChangeHealth((difference < 0f ? strikerSide : targetSide).Owner, -Math.Abs(difference));
        }

        public void StrikeAllies(IInGameInvocationCard striker)
        {
            var side = SideOf(striker);
            var fights = side.InvocationCards.Where(ally => !ReferenceEquals(ally, striker))
                .Select(ally => (Ally: ally, Difference: striker.Attack - ally.Defense)).ToList();
            foreach (var (ally, difference) in fights)
            {
                if (difference >= 0f) SendToYellowBin(ally);
                if (difference != 0f) _playerService.ChangeHealth(side.Owner, -Math.Abs(difference));
            }
            if (fights.Any(fight => fight.Difference <= 0f)) SendToYellowBin(striker);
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

        public void ForbidPlayThisTurn(IInGameCard card) { }

        public bool IsPlayForbidden(IInGameCard card) => false;

        public bool AreContreCardsForbidden(IInGameCard cardBeingPlayed) => false;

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
