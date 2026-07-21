using System;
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

        private readonly IDisposable _subscription;
        private bool _disposed;

        public ContreCardResolutionService(
            IEventBus eventBus,
            IContreCardZones zones,
            IPlayerService playerService,
            ContreAbilityRegistry registry,
            ContreAbilityResolver resolver,
            IContreReactionSnapshot reaction)
        {
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _zones = zones ?? throw new ArgumentNullException(nameof(zones));
            _playerService = playerService ?? throw new ArgumentNullException(nameof(playerService));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            _reaction = reaction ?? throw new ArgumentNullException(nameof(reaction));

            _subscription = _eventBus.Subscribe<ContreCardPlayRequestedEvent>(OnContrePlayRequested);
        }

        private void OnContrePlayRequested(ContreCardPlayRequestedEvent evt)
        {
            var card = evt.ContreCard as IInGameCard;
            if (card == null)
            {
                Publish(null, evt.Owner, ContreAbilityName.None, false, "Contre card payload was not an IInGameCard.");
                return;
            }

            var owner = evt.Owner;
            var opponent = Opponent(owner);
            var ownerCards = _zones.GetCards(owner);
            var opponentCards = _zones.GetCards(opponent);

            if (ownerCards == null)
            {
                Publish(card, owner, ContreAbilityName.None, false, "Owner card collection unavailable.");
                return;
            }

            var abilityName = _resolver.Resolve(card.Title);
            var executed = false;
            var message = "No counter effect mapped for this card.";

            if (abilityName != ContreAbilityName.None && _registry.TryGetAbility(abilityName, out var ability))
            {
                var context = new ContreAbilityContext(
                    owner, opponent, ownerCards, opponentCards, _playerService, _reaction, card);

                try
                {
                    if (ability.CanActivate(context))
                    {
                        var result = ability.Execute(context);
                        executed = result.IsSuccess;
                        message = result.Message;
                    }
                    else
                    {
                        message = "Counter effect had no valid target (fizzled).";
                    }
                }
                catch (Exception ex)
                {
                    executed = false;
                    message = $"Counter effect threw: {ex.Message}";
                }
            }

            // Contre cards are single-use: discard to the owner's graveyard whether or not it resolved.
            DiscardContreCard(ownerCards, card);

            Publish(card, owner, abilityName, executed, message);
        }

        private static void DiscardContreCard(IPlayerCardCollectionMutable ownerCards, IInGameCard card)
        {
            ownerCards.RemoveFromHand(card); // no-op if already gone
            ownerCards.AddToGraveyard(card);
        }

        private void Publish(IInGameCard card, CardOwner owner, ContreAbilityName ability, bool executed, string message)
        {
            _eventBus.Publish(new ContreCardResolvedEvent
            {
                ContreCard = card,
                Owner = owner,
                Ability = ability,
                Executed = executed,
                Message = message
            });
        }

        private static CardOwner Opponent(CardOwner owner)
            => owner == CardOwner.Player1 ? CardOwner.Player2 : CardOwner.Player1;

        public void Dispose()
        {
            if (_disposed) return;
            _subscription?.Dispose();
            _disposed = true;
        }
    }
}
