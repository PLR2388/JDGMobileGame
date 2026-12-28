using System;
using JDG.Application;
using JDG.Application.Services;
using JDG.Core;
using JDG.Domain;
using JDG.Domain.Events;
using JDG.Domain.ValueObjects;
using JDG.Presentation.Views;

namespace JDG.Presentation.Presenters
{
    /// <summary>
    /// Presenter for round/turn display logic.
    /// Part of Phase 28 - MonoBehaviour Wave 1 migration to MVP pattern.
    /// Phase 42: Moved to JDG.Presentation assembly.
    /// Phase 144: Implements IDisposable for proper subscription cleanup.
    /// Handles business logic for what to display based on game state.
    /// </summary>
    public class RoundDisplayPresenter : IDisposable
    {
        private readonly IRoundDisplayView _view;
        private readonly IEventBus _eventBus;
        private readonly ILocalizationService _localizationService;
        private PlayerId _currentPlayer;
        private Phase _currentPhase;

        // Phase 144: Store subscriptions for proper disposal
        private readonly IDisposable _phaseChangedSubscription;
        private readonly IDisposable _playerTurnChangedSubscription;
        private bool _disposed;

        /// <summary>
        /// Constructor for RoundDisplayPresenter.
        /// Phase 144: Removed misleading [Inject] attribute - this class is manually
        /// constructed with `new RoundDisplayPresenter(...)` in RoundDisplayManager.
        /// </summary>
        public RoundDisplayPresenter(
            IRoundDisplayView view,
            IEventBus eventBus,
            ILocalizationService localizationService)
        {
            _view = view;
            _eventBus = eventBus;
            _localizationService = localizationService;

            // Subscribe to game events
            // Phase 144: Store subscriptions for disposal
            _phaseChangedSubscription = _eventBus.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
            _playerTurnChangedSubscription = _eventBus.Subscribe<PlayerTurnChangedEvent>(OnPlayerTurnChanged);
        }

        /// <summary>
        /// True (the default, in every scene): the label names the player whose turn it starts. False: the label of the
        /// release 2.1.1, which names the other player.
        /// </summary>
        public bool NamesPlayerWhoPlays { get; set; } = true;

        /// <summary>
        /// Initializes the presenter with current game state.
        /// Call this after construction to set initial display.
        /// </summary>
        public void Initialize(PlayerId currentPlayer, Phase currentPhase)
        {
            _currentPlayer = currentPlayer;
            _currentPhase = currentPhase;
            UpdateDisplay();
        }

        /// <summary>
        /// Updates the UI for the next round based on current phase.
        /// </summary>
        /// <param name="shouldRotateCamera">Whether to rotate camera during transition</param>
        public void AdaptUIToNextRound(bool shouldRotateCamera)
        {
            switch (_currentPhase)
            {
                case Phase.End:
                    _view.SetInHandButtonVisible(true);
                    _view.SetRoundText(_localizationService.GetLocalizedValue(LocalizationKeys.PHASE_DRAW.ToString()));

                    if (shouldRotateCamera)
                    {
                        _view.RotateCamera();
                    }

                    // The turn is ending: the label names the player who plays next.
                    UpdatePlayerTurnText(_currentPlayer == PlayerId.Player1 ? PlayerId.Player2 : PlayerId.Player1);
                    break;

                case Phase.Attack:
                    _view.SetInHandButtonVisible(false);
                    _view.SetRoundText(_localizationService.GetLocalizedValue(LocalizationKeys.PHASE_ATTACK.ToString()));
                    break;

                // Add more phase handling as needed
            }
        }

        private void OnPhaseChanged(PhaseChangedEvent evt)
        {
            _currentPhase = evt.NewPhase;
            UpdateDisplay();
        }

        private void OnPlayerTurnChanged(PlayerTurnChangedEvent evt)
        {
            // Convert CardOwner to PlayerId
            _currentPlayer = evt.NewPlayer == JDG.Domain.CardOwner.Player1
                ? PlayerId.Player1
                : PlayerId.Player2;
            var other = _currentPlayer == PlayerId.Player1 ? PlayerId.Player2 : PlayerId.Player1;
            UpdatePlayerTurnText(NamesPlayerWhoPlays ? _currentPlayer : other);
        }

        private void UpdateDisplay()
        {
            // The questions of the end of a turn are asked in this phase: the name of the one that ends stays until the next turn,
            // and behind the end of the game that of the phase it ended in
            if (_currentPhase is Phase.End or Phase.GameOver) return;

            // Update phase text based on current phase
            // Note: LocalizationKeys is an enum, need to convert to string
            string phaseText = _currentPhase switch
            {
                Phase.Draw => _localizationService.GetLocalizedValue(LocalizationKeys.PHASE_DRAW.ToString()),
                Phase.Choose => _localizationService.GetLocalizedValue(LocalizationKeys.PHASE_CHOOSE.ToString()),
                Phase.Attack => _localizationService.GetLocalizedValue(LocalizationKeys.PHASE_ATTACK.ToString()),
                _ => ""
            };

            _view.SetRoundText(phaseText);
        }

        private void UpdatePlayerTurnText(PlayerId playerToName)
        {
            string playerName = playerToName == PlayerId.Player1
                ? _localizationService.GetLocalizedValue(LocalizationKeys.PLAYER_ONE.ToString())
                : _localizationService.GetLocalizedValue(LocalizationKeys.PLAYER_TWO.ToString());

            _view.SetPlayerTurnText(playerName);
        }

        /// <summary>
        /// Phase 144: Disposes all EventBus subscriptions to prevent memory leaks.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _phaseChangedSubscription?.Dispose();
            _playerTurnChangedSubscription?.Dispose();

            _disposed = true;
        }
    }
}
