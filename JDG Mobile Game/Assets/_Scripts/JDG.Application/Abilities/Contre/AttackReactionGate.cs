using System;
using JDG.Domain;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>What the Contre reaction decided for a declared attack.</summary>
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

        /// <summary>Offers end-of-turn Contre cards (Le triple dwa) before the turn passes.</summary>
        void DeclareEndOfTurn(CardOwner actor, Action proceed);
    }

    public sealed class AttackReactionGate : IAttackReactionGate
    {
        private readonly IEventBus _eventBus;
        private readonly IContreReactionWindowService _window;
        private readonly IContrePendingAction _pending;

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

            // Subscribe before Offer so a synchronous close is not missed.
            IDisposable sub = null;
            var fired = false;
            sub = _eventBus.Subscribe<ContreReactionWindowClosedEvent>(_ =>
            {
                if (fired) return;
                fired = true;
                sub?.Dispose();
                proceed(Snapshot());
            });

            if (!_window.Offer(info))
            {
                if (fired) return;
                fired = true;
                sub.Dispose();
                proceed(default);
            }
        }

        public void DeclareEndOfTurn(CardOwner actor, Action proceed)
        {
            if (proceed == null) throw new ArgumentNullException(nameof(proceed));
            _pending.Reset();

            IDisposable sub = null;
            var fired = false;
            sub = _eventBus.Subscribe<ContreReactionWindowClosedEvent>(_ =>
            {
                if (fired) return;
                fired = true;
                sub?.Dispose();
                proceed();
            });

            if (!_window.Offer(new ContreTriggerInfo { Kind = ContreTrigger.EndOfTurn, Actor = actor }))
            {
                if (fired) return;
                fired = true;
                sub.Dispose();
                proceed();
            }
        }

        private AttackOutcome Snapshot() => new AttackOutcome(_pending.Cancelled, _pending.RedirectTarget, _pending.EndAttackPhase);
    }
}
