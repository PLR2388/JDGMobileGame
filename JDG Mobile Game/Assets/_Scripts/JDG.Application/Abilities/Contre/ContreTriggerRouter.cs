using System;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Translates game events into <see cref="ContreTriggerInfo"/> offers on the reaction window.
    /// AttackDeclared and EndOfTurn are offered synchronously by their gates (they must pause the flow).
    /// Only the player who is not playing can react, and only in the Choose and Attack phases: the sweeps of the
    /// start and the end of a turn, and what a player does to their own side, open no window.
    /// </summary>
    public sealed class ContreTriggerRouter : IDisposable
    {
        private readonly IContreReactionWindowService _window;
        private readonly IDisposable _played, _damaged, _executed, _died, _turnStarted, _turnChanged, _phaseChanged;
        private CardOwner? _currentPlayer; // null until the first turn event
        private Phase? _phase;
        private bool _disposed;

        public ContreTriggerRouter(IEventBus bus, IContreReactionWindowService window)
        {
            if (bus == null) throw new ArgumentNullException(nameof(bus));
            _window = window ?? throw new ArgumentNullException(nameof(window));

            _turnStarted = bus.Subscribe<TurnStartEvent>(e => _currentPlayer = e.CurrentPlayer);
            _turnChanged = bus.Subscribe<PlayerTurnChangedEvent>(e => _currentPlayer = e.NewPlayer);
            _phaseChanged = bus.Subscribe<PhaseChangedEvent>(e => _phase = e.NewPhase);

            _played = bus.Subscribe<CardPlayedEvent>(e =>
            {
                if (e.CardType == CardType.Contre) return; // chain handled by ContreCardResolutionService
                Offer(new ContreTriggerInfo { Kind = ContreTrigger.CardPlayed, Actor = e.Owner });
            });
            _damaged = bus.Subscribe<PlayerDamagedEvent>(e =>
            {
                if (e.IsDefeated) return; // the game ends
                Offer(new ContreTriggerInfo
                {
                    Kind = ContreTrigger.PlayerDamaged,
                    Actor = e.PlayerId.Opponent(),
                    Damage = e.Damage
                });
            });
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
            if (_disposed) return;
            if (_currentPlayer.HasValue && info.Actor != _currentPlayer.Value) return;
            if (_phase.HasValue && _phase != Phase.Choose && _phase != Phase.Attack) return;
            _window.Offer(info);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _played?.Dispose(); _damaged?.Dispose(); _executed?.Dispose(); _died?.Dispose();
            _turnStarted?.Dispose(); _turnChanged?.Dispose(); _phaseChanged?.Dispose();
        }
    }
}
