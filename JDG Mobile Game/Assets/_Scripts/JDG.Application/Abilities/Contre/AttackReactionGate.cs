using System;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>What the Contre reaction decided for a declared attack or a declared card. A card is only cancelled or not.</summary>
    public readonly struct AttackOutcome
    {
        public bool Cancelled { get; }
        public object RedirectTarget { get; }
        public bool EndAttackPhase { get; }

        public AttackOutcome(bool cancelled, object redirectTarget, bool endAttackPhase)
        {
            Cancelled = cancelled;
            RedirectTarget = redirectTarget;
            EndAttackPhase = endAttackPhase;
        }
    }

    public interface IAttackReactionGate
    {
        /// <summary>
        /// Announces an attack before damage. Calls <paramref name="proceed"/> once: immediately when no
        /// reaction is possible, else after the reaction window closes.
        /// </summary>
        void Declare(ContreTriggerInfo info, Action<AttackOutcome> proceed);

        /// <summary>
        /// Announces a card about to be played (<see cref="ContreTriggerInfo.PlayedCard"/>), still in the hand and before
        /// it acts. Calls <paramref name="proceed"/> once, as <see cref="Declare"/>. Cancelled: the Contre card has
        /// already moved the card where it goes.
        /// </summary>
        void DeclareCardPlayed(ContreTriggerInfo info, Action<AttackOutcome> proceed);

        /// <summary>
        /// Offers end-of-turn Contre cards (Le triple dwa) before the turn passes, to the player who is not
        /// <paramref name="actor"/>: GameLoop calls it once for each player.
        /// </summary>
        void DeclareEndOfTurn(CardOwner actor, Action proceed);
    }

    public sealed class AttackReactionGate : IAttackReactionGate, IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly IContreReactionWindowService _window;
        private readonly IContrePendingAction _pending;
        private IDisposable _waiting; // the event bus outlives the game scene

        public AttackReactionGate(IEventBus eventBus, IContreReactionWindowService window, IContrePendingAction pending)
        {
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _window = window ?? throw new ArgumentNullException(nameof(window));
            _pending = pending ?? throw new ArgumentNullException(nameof(pending));
        }

        public void Declare(ContreTriggerInfo info, Action<AttackOutcome> proceed)
        {
            if (proceed == null) throw new ArgumentNullException(nameof(proceed));
            _pending.Reset();
            info.Kind = ContreTrigger.AttackDeclared;

            _eventBus.Publish(new AttackDeclaredEvent
            {
                Owner = info.Actor,
                Attacker = info.Attacker,
                Target = info.Target,
                IsDirect = info.IsDirect
            });

            OfferThen(info, () => proceed(Snapshot()));
        }

        public void DeclareCardPlayed(ContreTriggerInfo info, Action<AttackOutcome> proceed)
        {
            if (proceed == null) throw new ArgumentNullException(nameof(proceed));
            _pending.Reset();
            info.Kind = ContreTrigger.CardPlayed;
            OfferThen(info, () => proceed(Snapshot()));
        }

        public void DeclareEndOfTurn(CardOwner actor, Action proceed)
        {
            if (proceed == null) throw new ArgumentNullException(nameof(proceed));
            _pending.Reset();
            OfferThen(new ContreTriggerInfo { Kind = ContreTrigger.EndOfTurn, Actor = actor }, proceed);
        }

        /// <summary>Calls <paramref name="proceed"/> once: when the last window closes, or now when none opens.</summary>
        private void OfferThen(ContreTriggerInfo info, Action proceed)
        {
            // Subscribe before Offer so a synchronous close is not missed.
            IDisposable sub = null;
            var fired = false;
            void Fire()
            {
                if (fired) return;
                fired = true;
                sub?.Dispose();
                proceed();
            }

            _waiting = sub = _eventBus.Subscribe<ContreReactionWindowClosedEvent>(evt =>
            {
                if (!evt.IsAnotherNext) Fire();
            });
            if (!_window.Offer(info)) Fire();
        }

        /// <summary>The game was left while a window was open: the next game must not carry on with its attack or card.</summary>
        public void Dispose() => _waiting?.Dispose();

        private AttackOutcome Snapshot() => new AttackOutcome(_pending.Cancelled, _pending.RedirectTarget, _pending.EndAttackPhase);
    }
}
