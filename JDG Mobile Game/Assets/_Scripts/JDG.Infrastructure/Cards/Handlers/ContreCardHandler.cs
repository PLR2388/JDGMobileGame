using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Services;
using JDG.Core;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Services;

namespace JDG.Infrastructure.Cards.Handlers
{
    /// <summary>
    /// Handler responsible for contre card-specific behaviors in the game.
    /// Phase 166: Moved to JDG.Infrastructure. Uses ICardMenuView and ICardCollectionProvider.
    /// </summary>
    public class ContreCardHandler : CardHandler
    {
        private readonly IContreReactionWindowService _reactionWindowService;
        private readonly IDialogService _dialogService;
        private readonly ICanvasProvider _canvasProvider;

        /// <summary>
        /// Initializes a new instance of the <see cref="ContreCardHandler"/> class.
        /// Phase 166: Simplified constructor to match base class changes.
        /// Reactive window support: injects IContreReactionWindowService so a Contre card played
        /// during the opponent's turn is correctly attributed to the WAITING player, not whoever
        /// GameStateService currently considers the active player.
        /// </summary>
        /// <param name="menuView">The card menu view for UI interactions.</param>
        /// <param name="cardCollectionProvider">The provider for accessing player card collections.</param>
        /// <param name="localizationService">The service for localized text values.</param>
        /// <param name="eventBus">The event bus for publishing card events.</param>
        /// <param name="reactionWindowService">Tracks whether a reactive Contre window is open.</param>
        /// <param name="dialogService">Used to explain to the player why a Contre card can't be played right now.</param>
        /// <param name="canvasProvider">Provides the canvas to anchor the explanation dialog on.</param>
        public ContreCardHandler(
            ICardMenuView menuView,
            ICardCollectionProvider cardCollectionProvider,
            ILocalizationService localizationService,
            IEventBus eventBus,
            IContreReactionWindowService reactionWindowService = null,
            IDialogService dialogService = null,
            ICanvasProvider canvasProvider = null)
            : base(menuView, cardCollectionProvider, localizationService, eventBus)
        {
            _reactionWindowService = reactionWindowService;
            _dialogService = dialogService;
            _canvasProvider = canvasProvider;
        }

        /// <summary>
        /// Handles the card's behavior and updates the UI elements associated with a contre card.
        /// Phase 135: Added game state validation.
        /// Phase 166: Uses ICardMenuView abstraction.
        /// </summary>
        /// <param name="card">The in-game card to be handled.</param>
        public override void HandleCard(InGameCard card)
        {
            // Phase 135: Validate game state before enabling button.
            // Reactive window: CanInteractWithCards(CardType.Contre) also allows interaction
            // while a reactive Contre window is open for the waiting (non-active) player.
            if (!menuView.CanInteractWithCards(CardType.Contre))
            {
                menuView.SetPutCardButtonInteractable(false);
                return;
            }

            menuView.SetPutCardButtonText(localizationService.GetLocalizedValue(LocalizationKeys.BUTTON_CONTRE));
            menuView.SetPutCardButtonInteractable(true);
        }

        /// <summary>
        /// Handles the card placement behavior for contre cards.
        /// Contre cards have immediate effect and are discarded after use.
        /// Phase 135: Added game state validation.
        /// Phase 166: Uses ICardMenuView and ICardCollectionProvider.
        /// </summary>
        /// <param name="card">The in-game card that is being placed.</param>
        public override void HandleCardPut(InGameCard card)
        {
            if (card == null) return;

            // Phase 135: Validate game state before placing card.
            // Reactive window: CanPlaceCards(CardType.Contre) also allows placement while a
            // reactive Contre window is open, bypassing the Choose-phase gate so a reactive
            // Contre can be played during the opponent's Attack phase.
            //
            // Contre cards are reactive-only by the real game's rules: they can never be played
            // on your own turn as a normal card. When that's why placement is blocked, explain it
            // to the player instead of silently discarding the card (it previously fell through
            // to a fizzle: "no effect" + straight to the graveyard, with no explanation why).
            if (!menuView.CanPlaceCards(CardType.Contre))
            {
                var isBlockedByOwnTurn = _reactionWindowService == null || !_reactionWindowService.IsOpen;
                if (isBlockedByOwnTurn)
                {
                    ShowOwnTurnWarning();
                }
#if UNITY_EDITOR
                UnityEngine.Debug.Log("ContreCardHandler: Cannot place contre card - wrong phase, game over, or not a reactive window");
#endif
                return;
            }

            // Get the owner of the card.
            // Reactive window fix: GetCurrentPlayerCardCollection() always resolves to the
            // ACTIVE player, which is wrong while a reactive window is open - the card actually
            // belongs to the WAITING (non-active) player. Prefer the reaction window's
            // WaitingPlayer when a window is open.
            var playerCards = cardCollectionProvider.GetCurrentPlayerCardCollection();
            var currentPlayerOwner = playerCards.IsPlayerOne ? CardOwner.Player1 : CardOwner.Player2;
            var owner = _reactionWindowService?.WaitingPlayer ?? currentPlayerOwner;

            // Publish the contre card play request event
            eventBus.Publish(new ContreCardPlayRequestedEvent
            {
                ContreCard = card,
                Owner = owner
            });

            // Note: The actual contre effect execution and discarding
            // should be handled by a subscriber to ContreCardPlayRequestedEvent
            // (e.g., a ContreCardService or the game loop)
        }

        /// <summary>
        /// Explains to the player that a Contre card can only be played reactively, during the
        /// opponent's turn - not as a normal card on your own turn.
        /// </summary>
        private void ShowOwnTurnWarning()
        {
            if (_dialogService == null) return;
            var canvas = _canvasProvider?.GetGameCanvas();
            _dialogService.ShowMessageBox(canvas, new MessageBoxOptions
            {
                Title = localizationService.GetLocalizedValue(LocalizationKeys.WARNING_TITLE),
                Message = localizationService.GetLocalizedValue(LocalizationKeys.WARNING_CONTRE_OWN_TURN_MESSAGE),
                ShowOkButton = true
            });
        }
    }
}
