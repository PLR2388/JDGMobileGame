using System;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Translates game events into <see cref="ContreTriggerInfo"/> offers on the reaction window.
    /// AttackDeclared and EndOfTurn are offered synchronously by their gates (they must pause the flow).
    /// </summary>
    public sealed class ContreTriggerRouter : IDisposable
    {
        private readonly IContreReactionWindowService _window;
        private readonly IDisposable _played, _damaged, _executed, _died;
        private bool _disposed;

        public ContreTriggerRouter(IEventBus bus, IContreReactionWindowService window)
        {
            if (bus == null) throw new ArgumentNullException(nameof(bus));
            _window = window ?? throw new ArgumentNullException(nameof(window));

            _played = bus.Subscribe<CardPlayedEvent>(e =>
            {
                if (e.CardType == CardType.Contre) return; // chain handled by ContreCardResolutionService
                Offer(new ContreTriggerInfo { Kind = ContreTrigger.CardPlayed, Actor = e.Owner });
            });
            _damaged = bus.Subscribe<PlayerDamagedEvent>(e =>
                Offer(new ContreTriggerInfo
                {
                    Kind = ContreTrigger.PlayerDamaged,
                    Actor = e.PlayerId.Opponent(),
                    Damage = e.Damage
                }));
            _executed = bus.Subscribe<AttackExecutedEvent>(e =>
            {
                if (!e.DefenderDestroyed) return;
                Offer(new ContreTriggerInfo
                {
                    Kind = ContreTrigger.AttackResolved,
                    Actor = e.AttackerOwner,
                    TargetDestroyed = true
                });
            });
            _died = bus.Subscribe<CardDiedEvent>(e =>
                Offer(new ContreTriggerInfo
                {
                    Kind = ContreTrigger.CardDied,
                    Actor = e.Owner.Opponent(),
                    Target = e.DeadCard,
                    TargetDestroyed = true
                }));
        }

        private void Offer(ContreTriggerInfo info)
        {
            if (!_disposed) _window.Offer(info);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _played?.Dispose(); _damaged?.Dispose(); _executed?.Dispose(); _died?.Dispose();
        }
    }
}
