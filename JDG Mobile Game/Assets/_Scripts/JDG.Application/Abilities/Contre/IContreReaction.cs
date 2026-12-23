using System;
using System.Collections.Generic;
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

        public PlayedCardInfo(string title, CardType cardType)
        {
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
        /// <summary>Number of invocation cards <paramref name="player"/> summoned this turn.</summary>
        int InvocationsSummonedThisTurn(CardOwner player);

        /// <summary>Total life-point damage <paramref name="player"/> has taken this turn.</summary>
        float DamageTakenThisTurn(CardOwner player);

        /// <summary>Cards <paramref name="player"/> played this turn, in play order.</summary>
        IReadOnlyList<PlayedCardInfo> CardsPlayedThisTurn(CardOwner player);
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

        private readonly IDisposable _cardPlayedSub;
        private readonly IDisposable _playerDamagedSub;
        private readonly IDisposable _turnStartSub;
        private bool _disposed;

        public ContreReactionTracker(IEventBus eventBus)
        {
            if (eventBus == null) throw new ArgumentNullException(nameof(eventBus));

            _cardPlayedSub = eventBus.Subscribe<CardPlayedEvent>(OnCardPlayed);
            _playerDamagedSub = eventBus.Subscribe<PlayerDamagedEvent>(OnPlayerDamaged);
            _turnStartSub = eventBus.Subscribe<TurnStartEvent>(_ => ResetTurn());
        }

        private void OnCardPlayed(CardPlayedEvent evt)
        {
            if (!_playedThisTurn.TryGetValue(evt.Owner, out var list))
            {
                list = new List<PlayedCardInfo>();
                _playedThisTurn[evt.Owner] = list;
            }
            list.Add(new PlayedCardInfo(evt.CardTitle, evt.CardType));

            if (evt.CardType == CardType.Invocation)
            {
                _summonedThisTurn.TryGetValue(evt.Owner, out var count);
                _summonedThisTurn[evt.Owner] = count + 1;
            }
        }

        private void OnPlayerDamaged(PlayerDamagedEvent evt)
        {
            _damageThisTurn.TryGetValue(evt.PlayerId, out var total);
            _damageThisTurn[evt.PlayerId] = total + evt.Damage;
        }

        /// <summary>Clears all per-turn tallies. Public so it can be exercised in tests.</summary>
        public void ResetTurn()
        {
            _summonedThisTurn.Clear();
            _damageThisTurn.Clear();
            _playedThisTurn.Clear();
        }

        public int InvocationsSummonedThisTurn(CardOwner player)
            => _summonedThisTurn.TryGetValue(player, out var count) ? count : 0;

        public float DamageTakenThisTurn(CardOwner player)
            => _damageThisTurn.TryGetValue(player, out var total) ? total : 0f;

        public IReadOnlyList<PlayedCardInfo> CardsPlayedThisTurn(CardOwner player)
            => _playedThisTurn.TryGetValue(player, out var list)
                ? (IReadOnlyList<PlayedCardInfo>)list
                : System.Array.Empty<PlayedCardInfo>();

        public void Dispose()
        {
            if (_disposed) return;
            _cardPlayedSub?.Dispose();
            _playerDamagedSub?.Dispose();
            _turnStartSub?.Dispose();
            _disposed = true;
        }
    }
}
