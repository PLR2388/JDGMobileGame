using System;
using System.Linq;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Coordinates the reactive "interrupt window" that lets a player play a Contre card in response to something the
    /// other one has just done: in their turn, or with a Contre card in the turn of either.
    ///
    /// A declared attack, a card about to be played and the end of a turn wait for the answer: AttackReactionGate
    /// offers them before they happen. Damage, a fight that was won and a death are offered once they happened.
    ///
    /// Tracks the active player purely from EventBus turn events (TurnStartEvent /
    /// PlayerTurnChangedEvent) rather than depending on GameStateService directly, so this class
    /// stays in the Application layer with no Infrastructure dependency - mirrors the style of
    /// ContreReactionTracker.
    ///
    /// Simplifications (intentional, not bugs):
    ///  - Only one window can be open at a time. What happens under an open window (death, life lost, fight won) is
    ///    offered when it closes, in order; what the gate offers then goes on without an answer. The loss of the last
    ///    life points does not wait: it is answered before the death that came with it.
    ///  - What a Contre card does to the other player is offered the same way, once its window closes. What it does to its
    ///    own player (its costs, the loss of its own fight) is an act of nobody else: never offered.
    ///  - A window never survives a turn/phase boundary (defensive auto-close).
    /// </summary>
    public sealed class ContreReactionWindowService : IContreReactionWindowService, IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly IContreCardZones _zones;
        private readonly Func<ContreTriggerInfo, bool> _accepts;

        private readonly IContreEligibility _eligibility;
        private readonly IDisposable _contreResolvedSub;
        private readonly IDisposable _phaseChangedSub;
        private readonly IDisposable _turnStartSub;
        private readonly System.Collections.Generic.List<IInGameCard> _eligible = new System.Collections.Generic.List<IInGameCard>();
        private readonly System.Collections.Generic.Stack<SavedState> _chain = new System.Collections.Generic.Stack<SavedState>();
        private readonly System.Collections.Generic.List<ContreTriggerInfo> _kept = new System.Collections.Generic.List<ContreTriggerInfo>();
        private readonly IDisposable _contreRequestedSub;
        private bool _isContreActing;
        private bool _isLastChance;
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
        public bool IsLastChance => _isLastChance || (_kept.Count > 0 && _kept[0].IsLethal);
        /// <summary>Without the cards that left the hand since the window opened. A protector is on the board, not in a hand.</summary>
        public System.Collections.Generic.IReadOnlyList<IInGameCard> EligibleCards =>
            CurrentTrigger.Kind == ContreTrigger.ProtectorChoice || !WaitingPlayer.HasValue
                ? _eligible
                : _eligible.Where(_zones.GetCards(WaitingPlayer.Value).HandCards.Contains).ToList();

        /// <param name="accepts">
        /// The triggers that may open a window, every one when null. The tutorial only takes the one of its script:
        /// its opponent is no second human able to act on another window.
        /// </param>
        public ContreReactionWindowService(
            IEventBus eventBus,
            IContreCardZones zones,
            Func<ContreTriggerInfo, bool> accepts = null,
            IContreEligibility eligibility = null)
        {
            _eligibility = eligibility;
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _zones = zones ?? throw new ArgumentNullException(nameof(zones));
            _accepts = accepts ?? (_ => true);

            _turnStartSub = _eventBus.Subscribe<TurnStartEvent>(_ => CloseIfOpen());

            _contreRequestedSub = _eventBus.Subscribe<ContreCardPlayRequestedEvent>(_ => _isContreActing = IsOpen);
            _contreResolvedSub = _eventBus.Subscribe<ContreCardResolvedEvent>(OnContreCardResolved);
            _phaseChangedSub = _eventBus.Subscribe<PhaseChangedEvent>(_ => CloseIfOpen());
        }

        public bool Offer(ContreTriggerInfo trigger)
        {
            if (_disposed || trigger.Kind == ContreTrigger.None || !_accepts(trigger)) return false;
            // The player asked acts through a Contre card, and only through it; what it costs them is not done by the other one
            if (IsOpen && (trigger.Actor == WaitingPlayer) != _isContreActing) return false;

            var found = FindEligible(trigger);
            // The last life points lost in a fight: the duel would end before the open window (a death in that fight) is answered
            if (IsOpen && (_isContreActing || !trigger.IsLethal))
            {
                Keep(trigger, found.Count > 0);
                return false;
            }

            if (found.Count == 0) return false;

            if (IsOpen) _kept.Insert(0, CurrentTrigger);
            _isLastChance = trigger.IsLethal;
            IsOpen = true;
            Ask(trigger, found);
            return true;
        }

        private void Keep(ContreTriggerInfo trigger, bool hasAnAnswer)
        {
            // The gate does not wait for what it offers under an open window: only what already happened is kept
            if (!(trigger.Kind is ContreTrigger.CardDied or ContreTrigger.PlayerDamaged
                    or ContreTrigger.AttackResolved or ContreTrigger.SpecialSummon)) return;

            trigger.CardBeingPlayed = CurrentTrigger.CardOnItsWay;
            if (!trigger.IsLethal) _kept.Add(trigger);
            else if (hasAnAnswer) _kept.Insert(0, trigger); // else the duel ends at once
        }

        /// <summary>The window goes to the player who did not cause the trigger.</summary>
        private void Ask(ContreTriggerInfo trigger, System.Collections.Generic.IReadOnlyList<IInGameCard> cards)
        {
            _eligible.Clear();
            _eligible.AddRange(cards);
            WaitingPlayer = trigger.Actor.Opponent();
            CurrentTrigger = trigger;

            _eventBus.Publish(new ContreReactionWindowOpenedEvent
            {
                WaitingPlayer = trigger.Actor.Opponent(),
                Reason = trigger.Kind.ToString()
            });
        }

        /// <summary>The Contre cards that the player who did not cause the trigger may answer with.</summary>
        private System.Collections.Generic.List<IInGameCard> FindEligible(ContreTriggerInfo trigger)
        {
            var waiting = trigger.Actor.Opponent();
            var hand = _zones.GetCards(waiting)?.HandCards ?? Array.Empty<IInGameCard>();
            return hand.Where(card => card != null && card.Type == CardType.Contre
                && (_eligibility == null || _eligibility.IsEligible(card, waiting, trigger))).ToList();
        }

        public bool OfferChain(ContreTriggerInfo trigger)
        {
            if (_disposed || !IsOpen) return false;
            if (trigger.Kind == ContreTrigger.None || !_accepts(trigger)) return false;

            var found = FindEligible(trigger);
            if (found.Count == 0) return false;

            PushChain();
            Ask(trigger, found);
            return true;
        }

        public void AskToChoose(ContreTriggerInfo trigger, System.Collections.Generic.IReadOnlyList<IInGameCard> cards)
        {
            if (_disposed || !IsOpen) return;
            PushChain();
            Ask(trigger, cards);
        }

        public void Choose(IInGameCard card)
        {
            if (CurrentTrigger.Kind == ContreTrigger.ProtectorChoice && _eligible.Contains(card)) LeaveChain(card);
        }

        private void PushChain() => _chain.Push(new SavedState
        {
            Waiting = WaitingPlayer,
            Trigger = CurrentTrigger,
            Eligible = new System.Collections.Generic.List<IInGameCard>(_eligible)
        });

        /// <summary>Back to the window under this one: the Contre card held there resolves.</summary>
        private void LeaveChain(IInGameCard chosen)
        {
            var passed = WaitingPlayer;
            PopChain();
            if (passed.HasValue)
                _eventBus.Publish(new ContreChainPassedEvent { WaitingPlayer = passed.Value, ChosenCard = chosen });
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
            _kept.Clear();
            if (!IsOpen) return;
            _chain.Clear();
            Close();
        }

        public void Close()
        {
            if (!IsOpen) return;

            if (_chain.Count > 0)
            {
                LeaveChain(null); // the counter player passed
                return;
            }

            var waiting = WaitingPlayer;
            IsOpen = false;
            _isLastChance = false;
            WaitingPlayer = null;
            CurrentTrigger = default;
            _eligible.Clear();
            _isContreActing = false; // before the event: the attack that goes on may offer reactions

            while (_kept.Count > 0 && FindEligible(_kept[0]).Count == 0) _kept.RemoveAt(0);
            var isAnotherNext = _kept.Count > 0;

            if (waiting.HasValue)
            {
                _eventBus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = waiting.Value, IsAnotherNext = isAnotherNext });
            }

            // After the event: the return screen it shows must not cover the next window
            var isOpened = false;
            while (!IsOpen && _kept.Count > 0)
            {
                var next = _kept[0];
                _kept.RemoveAt(0);
                isOpened |= Offer(next);
            }

            // The duel ended on this close: there is no next window, and what waits for it must not wait for ever
            if (isAnotherNext && !isOpened && waiting.HasValue)
                _eventBus.Publish(new ContreReactionWindowClosedEvent { WaitingPlayer = waiting.Value });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _kept.Clear();
            _contreRequestedSub?.Dispose();
            _contreResolvedSub?.Dispose();
            _phaseChangedSub?.Dispose();
            _turnStartSub?.Dispose();
        }
    }
}
