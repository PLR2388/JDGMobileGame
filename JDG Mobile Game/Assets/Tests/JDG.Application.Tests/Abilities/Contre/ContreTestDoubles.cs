using System;
using System.Collections.Generic;
using System.Linq;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;

namespace JDG.Application.Tests.Abilities.Contre
{
    /// <summary>
    /// Minimal real-dispatch event bus for tests. Unlike the production EventBus it has no
    /// UnityEngine dependency, so these tests run in both the Unity Editor and standalone.
    /// </summary>
    public sealed class FakeEventBus : IEventBus
    {
        private readonly Dictionary<Type, List<Delegate>> _handlers = new Dictionary<Type, List<Delegate>>();

        public void Publish<T>(T eventData) where T : struct
        {
            if (!_handlers.TryGetValue(typeof(T), out var list)) return;
            foreach (var handler in list.Cast<Action<T>>().ToList())
                handler(eventData);
        }

        public IDisposable Subscribe<T>(Action<T> handler) where T : struct
        {
            if (!_handlers.TryGetValue(typeof(T), out var list))
            {
                list = new List<Delegate>();
                _handlers[typeof(T)] = list;
            }
            list.Add(handler);
            return new Subscription(() => list.Remove(handler));
        }

        public void ClearSubscriptions<T>() where T : struct => _handlers.Remove(typeof(T));
        public void ClearAllSubscriptions() => _handlers.Clear();

        private sealed class Subscription : IDisposable
        {
            // Fully-qualified because the global namespace (see OnePlayer/Scenario.cs)
            // also declares an `Action` enum, which would otherwise shadow System.Action.
            private readonly System.Action _dispose;
            public Subscription(System.Action dispose) => _dispose = dispose;
            public void Dispose() => _dispose();
        }
    }

    /// <summary>
    /// Lightweight stateful in-memory implementation of IPlayerCardCollectionMutable
    /// for Contre ability tests. Mutations are reflected in the read-only views so tests
    /// can assert on card movement between zones. Follows the codebase convention of
    /// hand-written test doubles.
    /// </summary>
    public sealed class FakePlayerCards : IPlayerCardCollectionMutable
    {
        public readonly List<IInGameInvocationCard> Field = new List<IInGameInvocationCard>();
        public readonly List<IInGameEffectCard> Effects = new List<IInGameEffectCard>();
        public readonly List<IInGameCard> Hand = new List<IInGameCard>();
        public readonly List<IInGameCard> Graveyard = new List<IInGameCard>();
        public readonly List<IInGameCard> Deck = new List<IInGameCard>();
        private IInGameFieldCard _fieldCard;

        public FakePlayerCards(CardOwner owner)
        {
            Owner = owner;
            IsPlayerOne = owner == CardOwner.Player1;
        }

        // ----- IPlayerCardCollection -----
        public bool IsPlayerOne { get; }
        public CardOwner Owner { get; }
        public IReadOnlyList<IInGameInvocationCard> InvocationCards => Field;
        public IReadOnlyList<IInGameEffectCard> EffectCards => Effects;
        public IInGameFieldCard FieldCard => _fieldCard;
        public IReadOnlyList<IInGameCard> GraveyardCards => Graveyard;
        public IReadOnlyList<IInGameCard> HandCards => Hand;
        public int HandCardCount => Hand.Count;

        // ----- IPlayerCardCollectionMutable -----
        public void AddToHand(IInGameCard card) => Hand.Add(card);
        public bool RemoveFromHand(IInGameCard card) => Hand.Remove(card);
        public void AddToField(IInGameInvocationCard card) => Field.Add(card);
        public bool RemoveFromField(IInGameInvocationCard card) => Field.Remove(card);
        public void AddEffectToField(IInGameEffectCard card) => Effects.Add(card);
        public bool RemoveEffectFromField(IInGameEffectCard card) => Effects.Remove(card);
        public void SetFieldCard(IInGameFieldCard card) => _fieldCard = card;
        public void AddToGraveyard(IInGameCard card) => Graveyard.Add(card);
        public bool RemoveFromGraveyard(IInGameCard card) => Graveyard.Remove(card);

        public IInGameCard DrawFromDeck()
        {
            if (Deck.Count == 0) return null;
            var card = Deck[Deck.Count - 1];
            Deck.RemoveAt(Deck.Count - 1);
            return card;
        }

        public void AddToDeck(IInGameCard card) => Deck.Add(card);
        public bool RemoveFromDeck(IInGameCard card) => Deck.Remove(card);
        public int DeckCount => Deck.Count;
    }

    /// <summary>Configurable snapshot of "what happened this turn" for reaction-based Contre tests.</summary>
    public sealed class FakeReactionSnapshot : IContreReactionSnapshot
    {
        public readonly Dictionary<CardOwner, int> Summoned = new Dictionary<CardOwner, int>();
        public readonly Dictionary<CardOwner, float> Damage = new Dictionary<CardOwner, float>();
        public readonly Dictionary<CardOwner, List<PlayedCardInfo>> Played = new Dictionary<CardOwner, List<PlayedCardInfo>>();

        public int InvocationsSummonedThisTurn(CardOwner player)
            => Summoned.TryGetValue(player, out var n) ? n : 0;

        public float DamageTakenThisTurn(CardOwner player)
            => Damage.TryGetValue(player, out var d) ? d : 0f;

        public IReadOnlyList<PlayedCardInfo> CardsPlayedThisTurn(CardOwner player)
            => Played.TryGetValue(player, out var list) ? list : new List<PlayedCardInfo>();

        public readonly Dictionary<CardOwner, List<IInGameInvocationCard>> Died = new Dictionary<CardOwner, List<IInGameInvocationCard>>();

        public IReadOnlyList<IInGameInvocationCard> InvocationsDiedThisTurn(CardOwner player)
            => Died.TryGetValue(player, out var list) ? list : new List<IInGameInvocationCard>();

        public void SetPlayed(CardOwner player, params PlayedCardInfo[] cards)
            => Played[player] = cards.ToList();
    }

    /// <summary>Zones fake returning pre-built collections by owner.</summary>
    public sealed class FakeContreCardZones : IContreCardZones
    {
        private readonly Dictionary<CardOwner, IPlayerCardCollectionMutable> _byOwner
            = new Dictionary<CardOwner, IPlayerCardCollectionMutable>();

        public void Set(CardOwner owner, IPlayerCardCollectionMutable cards) => _byOwner[owner] = cards;

        public IPlayerCardCollectionMutable GetCards(CardOwner player)
            => _byOwner.TryGetValue(player, out var cards) ? cards : null;
    }
}
