using System;
using System.Collections.Generic;
using System.Linq;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;

namespace Services
{
    /// <summary>
    /// Default-assembly implementation of <see cref="IContreBoard"/>: the Contre cards move the cards of the two
    /// PlayerCards with the rules of the effect cards, of the invocation cards and of the combat.
    /// </summary>
    public sealed class ContreBoardAdapter : IContreBoard, IDisposable
    {
        private readonly ICardCollectionService _cards;
        private readonly EffectCardScreen _effects;
        private readonly CombatService _combat;
        private readonly IEventBus _eventBus;
        private readonly IDisposable _turnEnded, _turnStarted, _cardPlayed;

        /// <summary>The invocations taken from the other player, to give back at the end of a turn of their holder.</summary>
        private readonly List<(InGameInvocationCard Card, CardOwner Holder)> _taken = new List<(InGameInvocationCard Card, CardOwner Holder)>();

        /// <summary>The cards that cannot be played before the next turn (Slime).</summary>
        private readonly HashSet<IInGameCard> _forbidden = new HashSet<IInGameCard>();

        /// <summary>Blague interdite was put down this turn: its text holds until the turn ends, even once it left the board.</summary>
        private bool _noContreThisTurn;

        public ContreBoardAdapter(ICardCollectionService cards, EffectCardScreen effects, CombatService combat, IEventBus eventBus)
        {
            _cards = cards ?? throw new ArgumentNullException(nameof(cards));
            _effects = effects ?? throw new ArgumentNullException(nameof(effects));
            _combat = combat ?? throw new ArgumentNullException(nameof(combat));
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _turnEnded = _eventBus.Subscribe<TurnEndEvent>(OnTurnEnded);
            _turnStarted = _eventBus.Subscribe<TurnStartEvent>(_ =>
            {
                _forbidden.Clear();
                _noContreThisTurn = false;
            });
            _cardPlayed = _eventBus.Subscribe<CardPlayedEvent>(evt => _noContreThisTurn |= ForbidsContreCards(evt.Card));
        }

        public void SendToYellowBin(IInGameCard card)
        {
            if (!(card is InGameCard c)) return;

            var invocations = (c as InGameInvocationCard)?.AsOneCard ?? Array.Empty<InGameInvocationCard>();
            foreach (var each in invocations) each.AsksAtTurnEnd = true; // the player whose card it is does not hold the phone now
            var (a, b) = Sides();
            var hand = a.HandCards.Contains(c) ? a : b.HandCards.Contains(c) ? b : null;
            if (hand != null) EffectCardScreen.Discard(hand, c);
            else if (EffectCardScreen.BoardCards(a, b).Contains(c)) _effects.DestroyByEffect(a, b, c, byEffectCard: false);

            // Saved by its equipment: its next death is another one
            foreach (var each in invocations)
                if (a.InvocationCards.Contains(each) || b.InvocationCards.Contains(each)) each.AsksAtTurnEnd = false;
        }

        public void ReturnToHand(IInGameCard card)
        {
            var (a, b) = Sides();
            if (!(card is InGameCard c) || !EffectCardScreen.BoardCards(a, b).Contains(c)) return;

            if (c is InGameInvocationCard invocation)
            {
                var side = a.InvocationCards.Contains(invocation) ? a : b;
                InvocationCardScreen.ReturnToHand(invocation, side, ReferenceEquals(side, a) ? b : a, equipmentToHand: true);
                return;
            }

            // The other cards leave the board as when they are destroyed, what they did undone, then go to the hand
            _effects.SendToYellowBin(a, b, c, byEffectCard: false);
            var home = InvocationCardScreen.HomeOf(c, a, b);
            home.YellowCards.Remove(c);
            home.HandCards.Add(c);
        }

        public void SpecialSummon(CardOwner player, IInGameInvocationCard invocation)
        {
            var card = (InGameInvocationCard)invocation;
            var side = SideOf(player);
            InvocationCardScreen.SpecialSummon(side, card, _eventBus);
            // In the turn of the other player: its next turn is not its turn of invocation (Cicatrice maudite)
            if (!ReferenceEquals(side, _cards.GetCurrentPlayerCards())) card.UnblockAttack();
        }

        public void LoseLife(CardOwner player, float amount) => _combat.LoseLife(player, amount);

        public IReadOnlyList<IInGameInvocationCard> Protectors(IInGameInvocationCard target) =>
            _combat.Protectors((InGameInvocationCard)target);

        public IReadOnlyList<IInGameCard> AttackTargets(IInGameInvocationCard striker) =>
            _combat.AttackTargets((InGameInvocationCard)striker);

        public void Strike(IInGameInvocationCard striker, IInGameInvocationCard target) =>
            _combat.Strike((InGameInvocationCard)striker, (InGameInvocationCard)target);

        public void StrikeAllies(IInGameInvocationCard striker) => _combat.StrikeAllies((InGameInvocationCard)striker);

        public void TakeControl(IInGameInvocationCard invocation, CardOwner newHolder)
        {
            var card = (InGameInvocationCard)invocation;
            var to = SideOf(newHolder);
            var from = SideOf(newHolder.Opponent());

            // The other player held a card of this one: it only comes home
            if (card.CardOwner == newHolder)
            {
                EffectCardScreen.GiveBack(card, from, to);
                return;
            }

            EffectCardScreen.TakeControl(card, from, to);
            _taken.Add((card, newHolder));
        }

        public void LockAttackForDuel(IInGameInvocationCard invocation) =>
            ((InGameInvocationCard)invocation).AttackLockedForDuel = true;

        public void ForbidPlayThisTurn(IInGameCard card)
        {
            _forbidden.Add(card);
            if (card is InGameInvocationCard invocation) InvocationCardScreen.OnSentBackToHand(invocation); // Slime: it was being put down
        }

        public bool IsPlayForbidden(IInGameCard card) => _forbidden.Contains(card);

        public bool AreContreCardsForbidden(IInGameCard cardBeingPlayed) => _noContreThisTurn || ForbidsContreCards(cardBeingPlayed);

        private static bool ForbidsContreCards(object card) =>
            card is InGameEffectCard effect && effect.EffectAbilityNames.Contains(EffectAbilityName.ForbidContreThisTurn);

        public IReadOnlyList<IInGameInvocationCard> DeckInvocations(CardOwner owner) =>
            SideOf(owner).Deck.OfType<InGameInvocationCard>().OrderBy(card => card.Title, StringComparer.CurrentCulture).ToList();

        public void ShuffleDeck(CardOwner owner)
        {
            var deck = SideOf(owner).Deck;
            for (var i = deck.Count - 1; i > 0; i--)
            {
                var j = UnityEngine.Random.Range(0, i + 1);
                (deck[i], deck[j]) = (deck[j], deck[i]);
            }

            _eventBus.Publish(new CardLocationChangedEvent { Player = owner }); // the pile on the board follows
        }

        /// <summary>A Contre card is played in the turn of the other player: the next turn that ends for the holder is their own.</summary>
        private void OnTurnEnded(TurnEndEvent evt)
        {
            foreach (var (card, holder) in _taken.Where(each => each.Holder == evt.CurrentPlayer).ToList())
            {
                _taken.Remove((card, holder));
                EffectCardScreen.GiveBack(card, SideOf(holder), SideOf(holder.Opponent()));
            }
        }

        private (PlayerCards, PlayerCards) Sides() => (_cards.GetCurrentPlayerCards(), _cards.GetOpponentPlayerCards());

        private PlayerCards SideOf(CardOwner owner)
        {
            var (a, b) = Sides();
            return a.IsPlayerOne == (owner == CardOwner.Player1) ? a : b;
        }

        public void Dispose()
        {
            _turnEnded.Dispose();
            _turnStarted.Dispose();
            _cardPlayed.Dispose();
        }
    }
}
