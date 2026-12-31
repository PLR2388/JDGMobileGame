using System;
using System.Collections.Generic;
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
    /// The other player may answer a Contre card with another one, and so on: each card waits for its answer, then they
    /// resolve from the last one played back to the first.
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
        /// <summary>
        /// The Contre cards played that wait for the answer to them, the last one on top, each with the cards of the hand
        /// that its player chose for it. All of them have left the hand.
        /// </summary>
        private readonly Stack<(ContreCardPlayRequestedEvent Play, List<IInGameCard> Promised)> _held =
            new Stack<(ContreCardPlayRequestedEvent, List<IInGameCard>)>();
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
            _chainPassedSub = _eventBus.Subscribe<ContreChainPassedEvent>(evt =>
            {
                if (_held.Count == 0) return;
                var play = TakeHeld();
                play.Protector = evt.ChosenCard;
                ResolveChain(play);
            });
            _windowClosedSub = _eventBus.Subscribe<ContreReactionWindowClosedEvent>(_ => GiveHeldCardsBack());
        }

        /// <summary>A turn or phase change closed the window without an answer: the held cards stay in their owner's hand.</summary>
        private void GiveHeldCardsBack()
        {
            while (_held.Count > 0)
            {
                var held = TakeHeld();
                _zones.GetCards(held.Owner)?.AddToHand((IInGameCard)held.ContreCard);
            }
        }

        /// <summary>The last card held, whatever becomes of it: the cards promised to it are back in the hand.</summary>
        private ContreCardPlayRequestedEvent TakeHeld()
        {
            var (play, promised) = _held.Pop();
            foreach (var card in promised) _zones.GetCards(play.Owner).AddToHand(card);
            return play;
        }

        private void OnContrePlayRequested(ContreCardPlayRequestedEvent evt)
        {
            var isAsked = _window != null && _window.IsOpen && _window.WaitingPlayer == evt.Owner;
            if (_held.Count > 0 && !isAsked) return;

            if (isAsked && evt.ContreCard is IInGameCard played)
            {
                // Out of the hand while it waits: it can be neither discarded nor played a second time
                var ownerCards = _zones.GetCards(evt.Owner);
                ownerCards?.RemoveFromHand(played);
                if (_window.OfferChain(new ContreTriggerInfo
                    {
                        Kind = ContreTrigger.ContrePlayed,
                        Actor = evt.Owner,
                        PlayedCard = played,
                        CardBeingPlayed = _window.CurrentTrigger.CardOnItsWay
                    }))
                {
                    var promised = evt.ChosenCards?.OfType<IInGameCard>().Where(card => ownerCards.RemoveFromHand(card)).ToList();
                    _held.Push((evt, promised ?? new List<IInGameCard>()));
                    return;
                }
            }

            ResolveChain(evt);
        }

        /// <summary>
        /// Resolves a card, then the ones that wait under it: an answer that acted has cancelled the card just under, which
        /// does nothing, so the one that this card answered acts in turn.
        /// </summary>
        private void ResolveChain(ContreCardPlayRequestedEvent evt)
        {
            if (AskWhoProtects(evt)) return;

            // Counted before: the last card resolved closes the window, and the next one may already hold a card
            var isLast = _held.Count == 0;
            var executed = Resolve(evt);
            if (isLast) return;

            var answered = TakeHeld();
            if (executed)
            {
                var card = (IInGameCard)answered.ContreCard;
                isLast = _held.Count == 0;
                Publish(card, answered.Owner, _resolver.Resolve(card.Title), false, "Cancelled by a counter Contre card.", cancelled: true);
                if (isLast) return;
                answered = TakeHeld();
            }
            ResolveChain(answered);
        }

        /// <summary>
        /// Kenavo ! on an invocation that several others may protect (Patate): her player chooses, as in any attack, once
        /// the card is sure to act. It is held until then.
        /// </summary>
        private bool AskWhoProtects(ContreCardPlayRequestedEvent evt)
        {
            if (evt.Protector != null || _window == null || !_window.IsOpen || !(evt.ContreCard is IInGameCard card)
                || !_registry.TryGetAbility(_resolver.Resolve(card.Title), out var ability) || !(ability is KenavoAbility kenavo))
                return false;

            var context = ContextFor(evt, card);
            if (!kenavo.CanActivate(context)) return false;

            var target = kenavo.Target(context);
            var protectors = context.Board.Protectors(target);
            if (protectors.Count < 2) return false;

            _held.Push((evt, new List<IInGameCard>()));
            _window.AskToChoose(new ContreTriggerInfo
            {
                Kind = ContreTrigger.ProtectorChoice,
                Actor = evt.Owner,
                Target = target,
                PlayedCard = card
            }, protectors);
            return true;
        }

        private ContreAbilityContext ContextFor(ContreCardPlayRequestedEvent evt, IInGameCard card) =>
            new ContreAbilityContext(evt.Owner, evt.Owner.Opponent(), _zones.GetCards(evt.Owner), _zones.GetCards(evt.Owner.Opponent()),
                _playerService, _reaction, card, _window != null ? _window.CurrentTrigger : default, _pending, _board, evt.ChosenCards,
                evt.Protector as IInGameInvocationCard);

        /// <summary>Whether the effect of the card was carried out.</summary>
        private bool Resolve(ContreCardPlayRequestedEvent evt)
        {
            var card = evt.ContreCard as IInGameCard;
            if (card == null)
            {
                Publish(null, evt.Owner, ContreAbilityName.None, false, "Contre card payload was not an IInGameCard.");
                return false;
            }

            var owner = evt.Owner;
            var ownerCards = _zones.GetCards(owner);

            if (ownerCards == null)
            {
                Publish(card, owner, ContreAbilityName.None, false, "Owner card collection unavailable.");
                return false;
            }

            var abilityName = _resolver.Resolve(card.Title);
            var executed = false;
            var fizzled = false;
            var message = "No counter effect mapped for this card.";

            if (abilityName != ContreAbilityName.None && _registry.TryGetAbility(abilityName, out var ability))
            {
                var context = ContextFor(evt, card);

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
            return executed;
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
