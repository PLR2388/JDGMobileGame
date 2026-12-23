using System;
using System.Collections.Generic;
using JDG.Application.Repositories;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Cards;
using JDG.Infrastructure.Repositories;
using UnityEngine;

// Type aliases to avoid ambiguity with the legacy Cards.Card
using DomainCard = JDG.Domain.Entities.Card;
using DomainPlayer = JDG.Domain.Entities.Player;

namespace JDG.Bridge
{
    /// <summary>
    /// The IPlayerMirror of a game scene: reads a player from the two PlayerCards (cards) and from IPlayerService
    /// (life points), and writes a player back to them. With it attached to the PlayerRepository, the abilities and
    /// the screen see the same cards and the same life points at every moment.
    /// F57: life points and the moves into the hand, the pile and the yellow bin are written. Moves into the
    /// invocations, the effect cards and the field card need the board and are not shown yet (F60).
    /// </summary>
    public class ScreenPlayerMirror : IPlayerMirror, IDisposable
    {
        private enum Zone
        {
            Pile,
            Hand,
            YellowBin,
            Invocations,
            EffectCards,
            FieldCard
        }

        private static readonly string[] ZoneNames = { "pile", "hand", "yellow bin", "invocations", "effect cards", "field card" };

        private sealed class Side
        {
            public PlayerCards Cards;
            public CardOwner Owner;
        }

        private readonly Side _one;
        private readonly Side _two;
        private readonly IPlayerService _playerService;
        private readonly PlayerRepository _repository;

        // One domain card for each screen card, for the life of the scene.
        private readonly Dictionary<InGameCard, DomainCard> _cards = new Dictionary<InGameCard, DomainCard>();
        private readonly Dictionary<CardId, InGameCard> _screenCards = new Dictionary<CardId, InGameCard>();

        // A Write called while another Write runs waits here: the running one ends first.
        private readonly Queue<DomainPlayer> _pending = new Queue<DomainPlayer>();
        private bool _writing;

        public ScreenPlayerMirror(PlayerCards playerOne, PlayerCards playerTwo, IPlayerService playerService, PlayerRepository repository)
        {
            if (playerOne == null) throw new ArgumentNullException(nameof(playerOne));
            if (playerTwo == null) throw new ArgumentNullException(nameof(playerTwo));

            // Which side a PlayerCards belongs to is what IsPlayerOne says, never the order it was given in.
            var first = playerOne.IsPlayerOne ? playerOne : playerTwo;
            var second = ReferenceEquals(first, playerOne) ? playerTwo : playerOne;
            _one = new Side { Cards = first, Owner = CardOwner.Player1 };
            _two = new Side { Cards = second, Owner = CardOwner.Player2 };
            _playerService = playerService ?? throw new ArgumentNullException(nameof(playerService));
            _repository = repository;
        }

        public DomainPlayer Read(PlayerId playerId)
        {
            var side = SideOf(playerId);
            if (side == null || side.Cards == null)
                return null;

            var zones = Place(side.Cards);
            var fieldCard = zones[(int)Zone.FieldCard];

            return new DomainPlayer(
                playerId,
                Link(zones[(int)Zone.Pile], side.Owner),
                Link(zones[(int)Zone.Hand], side.Owner),
                Link(zones[(int)Zone.Invocations], side.Owner),
                Link(zones[(int)Zone.YellowBin], side.Owner),
                Link(zones[(int)Zone.EffectCards], side.Owner),
                fieldCard.Count > 0 ? Link(fieldCard[0], side.Owner) : null,
                _playerService.GetPlayerState(side.Owner).CurrentHealth,
                PlayerStatus.MaxHealth);
        }

        public void Write(DomainPlayer player)
        {
            if (player == null)
                return;

            _pending.Enqueue(player);
            if (_writing)
                return;

            _writing = true;
            try
            {
                while (_pending.Count > 0)
                {
                    try
                    {
                        Apply(_pending.Dequeue());
                    }
                    catch (Exception error)
                    {
                        // A Write runs inside combat and turn changes: it must not break them.
                        Debug.LogException(error);
                    }
                }
            }
            finally
            {
                _writing = false;
            }
        }

        public void Dispose()
        {
            _repository?.Detach(this);
            _cards.Clear();
            _screenCards.Clear();
            _pending.Clear();
        }

        private Side SideOf(PlayerId playerId)
        {
            if (playerId == PlayerId.Player1) return _one;
            if (playerId == PlayerId.Player2) return _two;
            return null;
        }

        #region Read

        /// <summary>
        /// The cards of each zone, in the screen's order. A card that sits in two zones in the middle of a move
        /// (a draw adds to the hand before it removes from the pile; a put-down adds to the field before it removes
        /// from the hand) is placed in one zone only: field card / effect cards / invocations, then yellow bin,
        /// then hand, then pile.
        /// </summary>
        private static List<InGameCard>[] Place(PlayerCards cards)
        {
            var zones = new List<InGameCard>[ZoneNames.Length];
            var seen = new HashSet<InGameCard>();

            void Fill(Zone zone, IEnumerable<InGameCard> source)
            {
                var list = new List<InGameCard>();
                if (source != null)
                {
                    foreach (var card in source)
                    {
                        if (card != null && seen.Add(card))
                            list.Add(card);
                    }
                }

                zones[(int)zone] = list;
            }

            Fill(Zone.FieldCard, cards.FieldCard == null ? null : new InGameCard[] { cards.FieldCard });
            Fill(Zone.EffectCards, cards.EffectCards);
            Fill(Zone.Invocations, cards.InvocationCards);
            Fill(Zone.YellowBin, cards.YellowCards);
            Fill(Zone.Hand, cards.HandCards);
            Fill(Zone.Pile, cards.Deck);
            return zones;
        }

        private List<DomainCard> Link(List<InGameCard> screenCards, CardOwner owner)
        {
            var linked = new List<DomainCard>(screenCards.Count);
            foreach (var screen in screenCards)
                linked.Add(Link(screen, owner));
            return linked;
        }

        /// <summary>
        /// The domain card of a screen card, created once. Its owner and, for an invocation, its current state
        /// are refreshed at every read, so that CardSyncService.SyncAllFieldCards writes back the same values.
        /// </summary>
        private DomainCard Link(InGameCard screen, CardOwner owner)
        {
            if (!_cards.TryGetValue(screen, out var card))
            {
                card = Build(screen);
                _cards[screen] = card;
                _screenCards[card.Id] = screen;
            }

            card.SetOwner(owner);
            if (screen is InGameInvocationCard invocation)
                Refresh(card, invocation);

            return card;
        }

        /// <summary>
        /// Type, abilities and families come from the base card, as CardConverter reads them;
        /// the title is the one the screen shows.
        /// </summary>
        private static DomainCard Build(InGameCard screen)
        {
            var title = screen.Title;
            var description = screen.GetDescription() ?? "";
            var detailedDescription = screen.GetDetailedDescription() ?? "";
            var collector = screen.Collector;
            var source = CardConverter.ConvertToDomain(screen.BaseCard);

            if (source == null)
                return DomainCard.CreateEffect(CardId.New(), title, description, detailedDescription, null, collector);

            switch (source.Type)
            {
                case CardType.Invocation:
                    var stats = source.Stats.GetValueOrDefault();
                    return DomainCard.CreateInvocation(CardId.New(), title, description, detailedDescription,
                        stats.Attack, stats.Defense, source.Families, source.AffectedByEffect,
                        source.Conditions, source.Abilities, collector);
                case CardType.Equipment:
                    return DomainCard.CreateEquipment(CardId.New(), title, description, detailedDescription,
                        source.EquipmentAbilities, collector);
                case CardType.Field:
                    return DomainCard.CreateField(CardId.New(), title, description, detailedDescription,
                        source.FieldFamily ?? CardFamily.Any, source.FieldAbilities, collector);
                case CardType.Effect:
                    return DomainCard.CreateEffect(CardId.New(), title, description, detailedDescription,
                        source.EffectAbilities, collector);
                default:
                    return DomainCard.CreateContre(CardId.New(), title, description, detailedDescription, collector);
            }
        }

        private static void Refresh(DomainCard card, InGameInvocationCard screen)
        {
            card.SetStats(screen.Attack, screen.Defense);
            card.SetCancelEffect(screen.CancelEffect);

            if (screen.CanDirectAttack) card.EnableDirectAttack();
            else card.DisableDirectAttack();

            card.SetCantBeAttacked(screen.CantBeAttack);

            if (screen.IsAttackBlocked) card.BlockAttack();
            else card.UnblockAttack();

            card.SetFamilies(screen.Families ?? Array.Empty<CardFamily>());

            card.ResetTimesRevived();
            for (var i = 0; i < screen.TimesRevived; i++)
                card.IncrementTimesRevived();

            card.SetBonusAttacks(screen.BonusAttacks);
        }

        #endregion

        #region Write

        private void Apply(DomainPlayer player)
        {
            var side = SideOf(player.Id);
            if (side == null || side.Cards == null)
                return;

            // Every move is worked out before the first one is applied.
            var moves = PlanMoves(side, player);

            var current = _playerService.GetPlayerState(side.Owner).CurrentHealth;
            if (Math.Abs(player.Health - current) > 0.0001f)
                _playerService.SetHealth(side.Owner, player.Health);

            var other = ReferenceEquals(side, _one) ? _two : _one;
            foreach (var move in moves)
                Move(side.Cards, other.Cards, move.Card, move.From, move.To);
        }

        /// <summary>
        /// The cards of the player whose zone is not the one the screen puts them in.
        /// Domain cards with no screen card (or on the other side) are ignored.
        /// </summary>
        private List<(InGameCard Card, Zone From, Zone To)> PlanMoves(Side side, DomainPlayer player)
        {
            var zones = Place(side.Cards);
            var current = new Dictionary<InGameCard, Zone>();
            for (var zone = 0; zone < zones.Length; zone++)
            {
                foreach (var card in zones[zone])
                    current[card] = (Zone)zone;
            }

            var moves = new List<(InGameCard Card, Zone From, Zone To)>();
            var planned = new HashSet<InGameCard>();

            void Plan(Zone to, IEnumerable<DomainCard> wanted)
            {
                foreach (var domain in wanted)
                {
                    if (domain == null || !_screenCards.TryGetValue(domain.Id, out var screen))
                        continue;
                    if (!current.TryGetValue(screen, out var origin) || origin == to || !planned.Add(screen))
                        continue;

                    moves.Add((screen, origin, to));
                }
            }

            Plan(Zone.Pile, player.Deck);
            Plan(Zone.Hand, player.Hand);
            Plan(Zone.Invocations, player.Field);
            Plan(Zone.YellowBin, player.Graveyard);
            Plan(Zone.EffectCards, player.EffectCards);
            if (player.FieldCard != null)
                Plan(Zone.FieldCard, new[] { player.FieldCard });

            return moves;
        }

        /// <summary>
        /// Moves a card on the screen with the collections of PlayerCards, as PlayerCardManager.DrawFromDeck does:
        /// add to the destination, then remove from the source. The top of the pile is the last element.
        /// An invocation that leaves the board for the yellow bin lets go of its equipment first.
        /// </summary>
        private static void Move(PlayerCards cards, PlayerCards other, InGameCard card, Zone origin, Zone to)
        {
            switch (to)
            {
                case Zone.Hand:
                    if (!cards.HandCards.Contains(card)) cards.HandCards.Add(card);
                    break;
                case Zone.Pile:
                    if (!cards.Deck.Contains(card)) cards.Deck.Add(card);
                    break;
                case Zone.YellowBin:
                    if (origin == Zone.Invocations && card is InGameInvocationCard leaving)
                        Services.InvocationCardScreen.TakeEquipmentOff(leaving, cards, other);
                    // The bin of the player the card belongs to: the side may hold it for a turn only
                    var home = Services.InvocationCardScreen.HomeOf(card, cards, other);
                    if (!home.YellowCards.Contains(card)) home.YellowCards.Add(card);
                    break;
                default:
                    Debug.LogWarning($"[ScreenPlayerMirror] {card.Title}: {ZoneNames[(int)origin]} → {ZoneNames[(int)to]} is not shown yet");
                    return;
            }

            switch (origin)
            {
                case Zone.Pile:
                    cards.Deck.Remove(card);
                    break;
                case Zone.Hand:
                    cards.HandCards.Remove(card);
                    break;
                case Zone.YellowBin:
                    cards.YellowCards.Remove(card);
                    break;
                case Zone.Invocations:
                    if (card is InGameInvocationCard invocation) cards.InvocationCards.Remove(invocation);
                    break;
                case Zone.EffectCards:
                    if (card is InGameEffectCard effect) cards.EffectCards.Remove(effect);
                    break;
                case Zone.FieldCard:
                    if (ReferenceEquals(cards.FieldCard, card)) cards.FieldCard = null;
                    break;
            }
        }

        #endregion
    }
}
