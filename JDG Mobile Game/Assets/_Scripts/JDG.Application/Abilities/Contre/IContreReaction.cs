using System;
using System.Collections.Generic;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// A single card play recorded during the current turn.
    /// </summary>
    public readonly struct PlayedCardInfo
    {
        public string Title { get; }
        public CardType CardType { get; }

        /// <summary>The card itself, or null when the play was announced without it.</summary>
        public IInGameCard Card { get; }

        public PlayedCardInfo(string title, CardType cardType, IInGameCard card = null)
        {
            Card = card;
            Title = title;
            CardType = cardType;
        }
    }

    /// <summary>
    /// Read-only view of what happened during the current turn.
    /// Several Contre cards are reactions ("if your opponent inflicts damage...",
    /// "if your opponent summons an invocation...") and need this context to resolve
    /// with real values instead of guesses.
    /// </summary>
    public interface IContreReactionSnapshot
    {
        /// <summary>
        /// Number of invocations put on the board of <paramref name="player"/> this turn, played from the hand or special
        /// summoned by another card (official FAQ of 2018: Cliché Raciste and its Tentacules are two).
        /// </summary>
        int InvocationsSummonedThisTurn(CardOwner player);

        /// <summary>Total life-point damage <paramref name="player"/> has taken this turn.</summary>
        float DamageTakenThisTurn(CardOwner player);

        /// <summary>
        /// Cards <paramref name="player"/> played this turn, in play order, with the invocations that another card put on their
        /// board (settled by the owner on 2026-12-31).
        /// </summary>
        IReadOnlyList<PlayedCardInfo> CardsPlayedThisTurn(CardOwner player);

        /// <summary>Invocations sent to the yellow bin of <paramref name="player"/> this turn, in order. They may have left it since.</summary>
        IReadOnlyList<IInGameInvocationCard> InvocationsDiedThisTurn(CardOwner player);
    }

    /// <summary>
    /// Live reaction snapshot: records the facts Contre cards react to.
    /// It only observes events the game already publishes; it does not change any state,
    /// so it is not a redesign of combat or the turn system.
    /// Resets its per-turn tallies on <see cref="TurnStartEvent"/>.
    /// </summary>
    public sealed class ContreReactionTracker : IContreReactionSnapshot, IDisposable
    {
        private readonly Dictionary<CardOwner, int> _summonedThisTurn = new Dictionary<CardOwner, int>();
        private readonly Dictionary<CardOwner, float> _damageThisTurn = new Dictionary<CardOwner, float>();
        private readonly Dictionary<CardOwner, List<PlayedCardInfo>> _playedThisTurn = new Dictionary<CardOwner, List<PlayedCardInfo>>();

        private readonly Dictionary<CardOwner, List<IInGameInvocationCard>> _diedThisTurn = new Dictionary<CardOwner, List<IInGameInvocationCard>>();

        private readonly IDisposable _cardPlayedSub;
        private readonly IDisposable _specialSummonSub;
        private readonly IDisposable _playerDamagedSub;
        private readonly IDisposable _cardDiedSub;
        private readonly IDisposable _turnStartSub;
        private bool _disposed;

        public ContreReactionTracker(IEventBus eventBus)
        {
            if (eventBus == null) throw new ArgumentNullException(nameof(eventBus));

            _cardPlayedSub = eventBus.Subscribe<CardPlayedEvent>(OnCardPlayed);
            _specialSummonSub = eventBus.Subscribe<InvocationSpecialSummonedEvent>(evt =>
                Record(evt.Owner, new PlayedCardInfo((evt.Invocation as IInGameCard)?.Title, CardType.Invocation, evt.Invocation as IInGameCard)));
            _playerDamagedSub = eventBus.Subscribe<PlayerDamagedEvent>(OnPlayerDamaged);
            _cardDiedSub = eventBus.Subscribe<CardDiedEvent>(OnCardDied);
            _turnStartSub = eventBus.Subscribe<TurnStartEvent>(_ => ResetTurn());
        }

        private void OnCardPlayed(CardPlayedEvent evt) =>
            Record(evt.Owner, new PlayedCardInfo(evt.CardTitle, evt.CardType, evt.Card as IInGameCard));

        private void Record(CardOwner owner, PlayedCardInfo played)
        {
            if (!_playedThisTurn.TryGetValue(owner, out var list))
            {
                list = new List<PlayedCardInfo>();
                _playedThisTurn[owner] = list;
            }
            list.Add(played);

            if (played.CardType != CardType.Invocation) return;
            _summonedThisTurn.TryGetValue(owner, out var count);
            _summonedThisTurn[owner] = count + 1;
        }

        private void OnPlayerDamaged(PlayerDamagedEvent evt)
        {
            _damageThisTurn.TryGetValue(evt.PlayerId, out var total);
            _damageThisTurn[evt.PlayerId] = total + evt.Damage;
        }

        private void OnCardDied(CardDiedEvent evt)
        {
            if (!(evt.DeadCard is IInGameInvocationCard dead)) return;
            if (!_diedThisTurn.TryGetValue(evt.Owner, out var list))
            {
                list = new List<IInGameInvocationCard>();
                _diedThisTurn[evt.Owner] = list;
            }
            list.Add(dead);
        }

        /// <summary>Clears all per-turn tallies. Public so it can be exercised in tests.</summary>
        public void ResetTurn()
        {
            _summonedThisTurn.Clear();
            _damageThisTurn.Clear();
            _playedThisTurn.Clear();
            _diedThisTurn.Clear();
        }

        public int InvocationsSummonedThisTurn(CardOwner player)
            => _summonedThisTurn.TryGetValue(player, out var count) ? count : 0;

        public float DamageTakenThisTurn(CardOwner player)
            => _damageThisTurn.TryGetValue(player, out var total) ? total : 0f;

        public IReadOnlyList<PlayedCardInfo> CardsPlayedThisTurn(CardOwner player)
            => _playedThisTurn.TryGetValue(player, out var list)
                ? (IReadOnlyList<PlayedCardInfo>)list
                : System.Array.Empty<PlayedCardInfo>();

        public IReadOnlyList<IInGameInvocationCard> InvocationsDiedThisTurn(CardOwner player)
            => _diedThisTurn.TryGetValue(player, out var list)
                ? (IReadOnlyList<IInGameInvocationCard>)list
                : System.Array.Empty<IInGameInvocationCard>();

        public void Dispose()
        {
            if (_disposed) return;
            _cardPlayedSub?.Dispose();
            _specialSummonSub?.Dispose();
            _playerDamagedSub?.Dispose();
            _cardDiedSub?.Dispose();
            _turnStartSub?.Dispose();
            _disposed = true;
        }
    }
}
