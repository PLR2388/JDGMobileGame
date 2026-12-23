using System;
using System.Linq;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Coordinates the reactive "interrupt window" that lets the non-active (waiting) player
    /// play a Contre card in response to something that just happened on their opponent's turn.
    ///
    /// This is a POST-HOC reaction window, not a true mid-resolution interrupt: the triggering
    /// action (damage, summon, attack, death) fully resolves first, and only then does a window
    /// open for the waiting player to optionally respond with a single Contre card. This matches
    /// how the 22 <see cref="IContreAbility"/> implementations in ContreAbilities.cs already work
    /// (reversal/undo semantics, not prevention).
    ///
    /// Tracks the active player purely from EventBus turn events (TurnStartEvent /
    /// PlayerTurnChangedEvent) rather than depending on GameStateService directly, so this class
    /// stays in the Application layer with no Infrastructure dependency - mirrors the style of
    /// ContreReactionTracker.
    ///
    /// Simplifications (intentional, not bugs):
    ///  - Only one window can be open at a time; further triggers are ignored while a window is open.
    ///  - A window never survives a turn/phase boundary (defensive auto-close).
    /// </summary>
    public sealed class ContreReactionWindowService : IContreReactionWindowService, IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly IContreCardZones _zones;
        private readonly bool _enabled;

        private readonly IContreEligibility _eligibility;
        private readonly IDisposable _contreResolvedSub;
        private readonly IDisposable _phaseChangedSub;
        private readonly IDisposable _turnStartSub;
        private readonly System.Collections.Generic.List<IInGameCard> _eligible = new System.Collections.Generic.List<IInGameCard>();
        private readonly System.Collections.Generic.Stack<SavedState> _chain = new System.Collections.Generic.Stack<SavedState>();
        private bool _disposed;

        private struct SavedState
        {
            public CardOwner? Waiting;
            public ContreTriggerInfo Trigger;
            public System.Collections.Generic.List<IInGameCard> Eligible;
        }

        public bool IsOpen { get; private set; }
        public CardOwner? WaitingPlayer { get; private set; }
        public ContreTriggerInfo CurrentTrigger { get; private set; }
        public System.Collections.Generic.IReadOnlyList<IInGameCard> EligibleCards => _eligible;

        /// <param name="enabled">
        /// When false, this service tracks state but never opens a window. Used to make reactive
        /// windows a no-op in the tutorial scene, where the "opponent" is scripted rather than a
        /// second human able to act on a Pass button.
        /// </param>
        public ContreReactionWindowService(
            IEventBus eventBus,
            IContreCardZones zones,
            bool enabled = true,
            IContreEligibility eligibility = null)
        {
            _eligibility = eligibility;
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _zones = zones ?? throw new ArgumentNullException(nameof(zones));
            _enabled = enabled;

            _turnStartSub = _eventBus.Subscribe<TurnStartEvent>(_ => CloseIfOpen());

            _contreResolvedSub = _eventBus.Subscribe<ContreCardResolvedEvent>(OnContreCardResolved);
            _phaseChangedSub = _eventBus.Subscribe<PhaseChangedEvent>(_ => CloseIfOpen());
        }

        public bool Offer(ContreTriggerInfo trigger)
        {
            if (_disposed || !_enabled || IsOpen) return false;
            if (trigger.Kind == ContreTrigger.None) return false;

            // The reacting player is always the opponent of whoever caused the trigger.
            var waiting = trigger.Actor.Opponent();
            var waitingCards = _zones.GetCards(waiting);
            if (waitingCards == null) return false;

            _eligible.Clear();
            CollectEligible(waitingCards, waiting, trigger, _eligible);
            if (_eligible.Count == 0) return false;

            IsOpen = true;
            WaitingPlayer = waiting;
            CurrentTrigger = trigger;

            _eventBus.Publish(new ContreReactionWindowOpenedEvent
            {
                WaitingPlayer = waiting,
                Reason = trigger.Kind.ToString()
            });
            return true;
        }

        private void CollectEligible(IPlayerCardCollectionMutable cards, CardOwner waiting, ContreTriggerInfo trigger,
            System.Collections.Generic.List<IInGameCard> into)
        {
            foreach (var card in cards.HandCards)
            {
                if (card == null || card.Type != CardType.Contre) continue;
                if (_eligibility == null || _eligibility.IsEligible(card, waiting, trigger))
                    into.Add(card);
            }
        }

        public bool OfferChain(ContreTriggerInfo trigger)
        {
            if (_disposed || !_enabled || !IsOpen) return false;
            if (trigger.Kind == ContreTrigger.None) return false;

            var waiting = trigger.Actor.Opponent();
            var waitingCards = _zones.GetCards(waiting);
            if (waitingCards == null) return false;

            var found = new System.Collections.Generic.List<IInGameCard>();
            CollectEligible(waitingCards, waiting, trigger, found);
            if (found.Count == 0) return false;

            _chain.Push(new SavedState
            {
                Waiting = WaitingPlayer,
                Trigger = CurrentTrigger,
                Eligible = new System.Collections.Generic.List<IInGameCard>(_eligible)
            });
            _eligible.Clear();
            _eligible.AddRange(found);
            WaitingPlayer = waiting;
            CurrentTrigger = trigger;

            _eventBus.Publish(new ContreReactionWindowOpenedEvent
            {
                WaitingPlayer = waiting,
                Reason = trigger.Kind.ToString()
            });
            return true;
        }

        private void PopChain()
        {
            var saved = _chain.Pop();
            _eligible.Clear();
            _eligible.AddRange(saved.Eligible);
            WaitingPlayer = saved.Waiting;
            CurrentTrigger = saved.Trigger;
        }

        private void OnContreCardResolved(ContreCardResolvedEvent evt)
        {
            if (IsOpen && WaitingPlayer.HasValue && evt.Owner == WaitingPlayer.Value)
            {
                if (_chain.Count > 0) PopChain();
                else Close();
            }
        }

        private void CloseIfOpen()
        {
            if (!IsOpen) return;
            _chain.Clear();
            Close();
        }

        public void Close()
        {
            if (!IsOpen) return;

            if (_chain.Count > 0)
            {
                // Counter player passed: back to the original window, held Contre resolves.
                var passed = WaitingPlayer;
                PopChain();
                if (passed.HasValue)
                    _eventBus.Publish(new ContreChainPassedEvent { WaitingPlayer = passed.Value });
                return;
            }

            var waiting = WaitingPlayer;
            IsOpen = false;
            WaitingPlayer = null;
            CurrentTrigger = default;
            _eligible.Clear();

            if (waiting.HasValue)
            {
                _eventBus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = waiting.Value });
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _contreResolvedSub?.Dispose();
            _phaseChangedSub?.Dispose();
            _turnStartSub?.Dispose();
        }
    }
}
