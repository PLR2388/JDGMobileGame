using System;
using System.Linq;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Subscribes to <see cref="ContreCardPlayRequestedEvent"/> (published by ContreCardHandler)
    /// and finally resolves Contre cards - the feature that previously had no subscriber.
    ///
    /// For each played Contre card it:
    ///   1. maps the card's title to a <see cref="ContreAbilityName"/> (ContreAbilityResolver),
    ///   2. looks the effect up in the <see cref="ContreAbilityRegistry"/>,
    ///   3. executes it against live game state when its precondition holds,
    ///   4. discards the Contre card to its owner's graveyard (single-use),
    ///   5. publishes <see cref="ContreCardResolvedEvent"/> for UI / logging / tests.
    ///
    /// Pure logic (Unity-independent): all game state is reached through abstractions, so the
    /// whole flow is unit-testable with NSubstitute.
    /// </summary>
    public sealed class ContreCardResolutionService : IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly IContreCardZones _zones;
        private readonly IPlayerService _playerService;
        private readonly ContreAbilityRegistry _registry;
        private readonly ContreAbilityResolver _resolver;
        private readonly IContreReactionSnapshot _reaction;
        private readonly IContrePendingAction _pending;
        private readonly IContreReactionWindowService _window;
        private readonly IContreBoard _board;

        private readonly IDisposable _subscription;
        private readonly IDisposable _chainPassedSub;
        private readonly IDisposable _windowClosedSub;
        private ContreCardPlayRequestedEvent? _deferred;
        private bool _disposed;

        public ContreCardResolutionService(
            IEventBus eventBus,
            IContreCardZones zones,
            IPlayerService playerService,
            ContreAbilityRegistry registry,
            ContreAbilityResolver resolver,
            IContreReactionSnapshot reaction,
            IContrePendingAction pending = null,
            IContreReactionWindowService window = null,
            IContreBoard board = null)
        {
            _board = board;
            _pending = pending;
            _window = window;
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _zones = zones ?? throw new ArgumentNullException(nameof(zones));
            _playerService = playerService ?? throw new ArgumentNullException(nameof(playerService));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            _reaction = reaction ?? throw new ArgumentNullException(nameof(reaction));

            _subscription = _eventBus.Subscribe<ContreCardPlayRequestedEvent>(OnContrePlayRequested);
            _chainPassedSub = _eventBus.Subscribe<ContreChainPassedEvent>(_ =>
            {
                if (!_deferred.HasValue) return;
                var held = _deferred.Value;
                _deferred = null;
                Resolve(held);
            });
            // A turn or phase change closes the window without an answer: the held card stays in its owner's hand.
            _windowClosedSub = _eventBus.Subscribe<ContreReactionWindowClosedEvent>(_ => _deferred = null);
        }

        private void OnContrePlayRequested(ContreCardPlayRequestedEvent evt)
        {
            if (_deferred.HasValue)
            {
                if (evt.Owner != _deferred.Value.Owner) ResolveCounter(evt);
                return;
            }

            // Chain: let the other player answer with Claquement de doigts / Steelbook vide.
            if (_window != null && _window.IsOpen && _window.WaitingPlayer == evt.Owner
                && evt.ContreCard is IInGameCard played
                && _window.OfferChain(new ContreTriggerInfo
                {
                    Kind = ContreTrigger.ContrePlayed,
                    Actor = evt.Owner,
                    PlayedCard = played
                }))
            {
                _deferred = evt;
                return;
            }

            Resolve(evt);
        }

        /// <summary>The counter player's Claquement / Steelbook cancels the held Contre card.</summary>
        private void ResolveCounter(ContreCardPlayRequestedEvent evt)
        {
            var held = _deferred.Value;
            _deferred = null;
            var counter = evt.ContreCard as IInGameCard;
            var heldCard = held.ContreCard as IInGameCard;
            var counterCards = _zones.GetCards(evt.Owner);
            var heldCards = _zones.GetCards(held.Owner);
            var name = counter != null ? _resolver.Resolve(counter.Title) : ContreAbilityName.None;

            if (counter == null || heldCard == null || counterCards == null || heldCards == null
                || (name != ContreAbilityName.ClaquementDeDoigts && name != ContreAbilityName.SteelbookVide))
            {
                // Not a valid answer: the held card resolves as if unanswered.
                Publish(counter, evt.Owner, name, false, "Not a valid answer to a Contre card.");
                Resolve(held);
                return;
            }

            heldCards.RemoveFromHand(heldCard);
            if (name == ContreAbilityName.SteelbookVide)
            {
                heldCards.AddToDeck(heldCard);
                _board?.ShuffleDeck(held.Owner);
            }
            else
            {
                heldCards.AddToGraveyard(heldCard);
            }
            DiscardContreCard(counterCards, counter);

            Publish(counter, evt.Owner, name, true, $"Cancelled {heldCard.Title}.");
            Publish(heldCard, held.Owner, _resolver.Resolve(heldCard.Title), false, "Cancelled by a counter Contre card.", cancelled: true);
        }

        private void Resolve(ContreCardPlayRequestedEvent evt)
        {
            var card = evt.ContreCard as IInGameCard;
            if (card == null)
            {
                Publish(null, evt.Owner, ContreAbilityName.None, false, "Contre card payload was not an IInGameCard.");
                return;
            }

            var owner = evt.Owner;
            var opponent = owner.Opponent();
            var ownerCards = _zones.GetCards(owner);
            var opponentCards = _zones.GetCards(opponent);

            if (ownerCards == null)
            {
                Publish(card, owner, ContreAbilityName.None, false, "Owner card collection unavailable.");
                return;
            }

            var abilityName = _resolver.Resolve(card.Title);
            var executed = false;
            var fizzled = false;
            var message = "No counter effect mapped for this card.";

            if (abilityName != ContreAbilityName.None && _registry.TryGetAbility(abilityName, out var ability))
            {
                var context = new ContreAbilityContext(
                    owner, opponent, ownerCards, opponentCards, _playerService, _reaction, card,
                    _window != null ? _window.CurrentTrigger : default, _pending, _board, evt.ChosenCards);

                try
                {
                    if (ability.CanActivate(context))
                    {
                        ownerCards.RemoveFromHand(card); // played: what counts the hand (Cassette VHS) does not count it
                        var result = ability.Execute(context);
                        executed = result.IsSuccess;
                        message = result.Message;
                    }
                    else
                    {
                        fizzled = true;
                        message = "Counter effect had no valid target (fizzled).";
                    }
                }
                catch (Exception ex)
                {
                    executed = false;
                    message = $"Counter effect threw: {ex.Message}";
                }
            }

            if (fizzled)
            {
                // No valid target: the card was not spent, keep it in the owner's hand.
                if (!ownerCards.HandCards.Contains(card)) ownerCards.AddToHand(card);
            }
            else
            {
                // Contre cards are single-use: discard to the owner's graveyard once played.
                DiscardContreCard(ownerCards, card);
            }

            Publish(card, owner, abilityName, executed, message);
        }

        private static void DiscardContreCard(IPlayerCardCollectionMutable ownerCards, IInGameCard card)
        {
            ownerCards.RemoveFromHand(card); // no-op if already gone
            ownerCards.AddToGraveyard(card);
        }

        private void Publish(IInGameCard card, CardOwner owner, ContreAbilityName ability, bool executed, string message, bool cancelled = false)
        {
            _eventBus.Publish(new ContreCardResolvedEvent
            {
                ContreCard = card,
                Owner = owner,
                Ability = ability,
                Executed = executed,
                Cancelled = cancelled,
                Message = message
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _subscription?.Dispose();
            _chainPassedSub?.Dispose();
            _windowClosedSub?.Dispose();
            _disposed = true;
        }
    }
}
