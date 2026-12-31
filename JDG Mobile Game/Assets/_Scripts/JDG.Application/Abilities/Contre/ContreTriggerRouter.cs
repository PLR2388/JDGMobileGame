using System;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Translates game events into <see cref="ContreTriggerInfo"/> offers on the reaction window.
    /// AttackDeclared, CardPlayed and EndOfTurn are offered synchronously by the gate (they must pause the flow).
    /// The player who is not playing can react, only in the Choose and Attack phases: the sweeps of the start and the end
    /// of a turn, and what a player does to their own side, open no window. What a Contre card does to the other player is
    /// offered to them whoever's turn it is.
    /// </summary>
    public sealed class ContreTriggerRouter : IDisposable
    {
        private readonly IContreReactionWindowService _window;
        private readonly IDisposable _damaged, _executed, _died, _summoned, _turnStarted, _turnChanged, _phaseChanged;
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

            _damaged = bus.Subscribe<PlayerDamagedEvent>(e =>
                Offer(new ContreTriggerInfo
                {
                    Kind = ContreTrigger.PlayerDamaged,
                    Actor = e.PlayerId.Opponent(),
                    Damage = e.HealthDamage, // what the shields took is not lost
                    IsLethal = e.IsDefeated
                }));
            _executed = bus.Subscribe<AttackExecutedEvent>(e =>
            {
                if (!e.DefenderDestroyed) return;
                Offer(new ContreTriggerInfo
                {
                    Kind = ContreTrigger.AttackResolved,
                    Actor = e.AttackerOwner,
                    Attacker = e.Attacker,
                    Target = e.Defender,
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
            _summoned = bus.Subscribe<InvocationSpecialSummonedEvent>(e =>
                Offer(new ContreTriggerInfo { Kind = ContreTrigger.SpecialSummon, Actor = e.Owner, Target = e.Invocation }));
        }

        private void Offer(ContreTriggerInfo info)
        {
            if (_disposed) return;
            // The player asked acts in the turn of either; the window knows if it is through a Contre card
            if (info.Actor != _window.WaitingPlayer)
            {
                if (_currentPlayer.HasValue && info.Actor != _currentPlayer.Value) return;
                if (_phase.HasValue && _phase != Phase.Choose && _phase != Phase.Attack) return;
            }
            _window.Offer(info);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _damaged?.Dispose(); _executed?.Dispose(); _died?.Dispose(); _summoned?.Dispose();
            _turnStarted?.Dispose(); _turnChanged?.Dispose(); _phaseChanged?.Dispose();
        }
    }
}
