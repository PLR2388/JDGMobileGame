using System;
using Cards.ContreCards;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using Sound;
using UnityEngine;
using VContainer;

namespace Cards.FieldCards
{
    /// <summary>
    /// Provides functionalities related to field cards in the game, such as placing a card on the field.
    /// Phase 6: Refactored to delegate business logic to ICardPlacementService.
    /// Phase 24-25: Removed ServiceLocator, using VContainer DI.
    /// Phase 36: Subscribes to FieldCardPlayRequestedEvent via EventBus.
    /// </summary>
    public class FieldFunctions : MonoBehaviour
    {
        [SerializeField] private GameObject miniCardMenu; // The UI component representing a mini card menu.

        // Phase 24-25: Injected via VContainer
        private ICardPlacementService _cardPlacementService;

        // Phase 36: EventBus for static UnityEvent migration
        private IEventBus _eventBus;
        private IDisposable _fieldPlayRequestedSubscription;

        // F67: the side question
        private ICardCollectionService _cardCollectionService;
        private IDialogService _dialogService;
        private ICanvasProvider _canvasProvider;

        // Contre cards: null (no reaction, the card is played at once) until GameSceneScope sets it
        private IAttackReactionGate _reactionGate;

        /// <summary>Set by GameSceneScope, not injected: the field card component also works without the Contre cards.</summary>
        public void SetReactionGate(IAttackReactionGate reactionGate) => _reactionGate = reactionGate;

        /// <summary>
        /// Phase 156: Added null checks for injected dependencies.
        /// </summary>
        [Inject]
        public void Construct(ICardPlacementService cardPlacementService, IEventBus eventBus,
            ICardCollectionService cardCollectionService, IDialogService dialogService, ICanvasProvider canvasProvider)
        {
            _cardPlacementService = cardPlacementService ?? throw new System.ArgumentNullException(
                nameof(cardPlacementService), "FieldFunctions requires ICardPlacementService");
            _eventBus = eventBus ?? throw new System.ArgumentNullException(
                nameof(eventBus), "FieldFunctions requires IEventBus for event subscriptions");
            _cardCollectionService = cardCollectionService ?? throw new System.ArgumentNullException(
                nameof(cardCollectionService), "FieldFunctions requires ICardCollectionService");
            _dialogService = dialogService ?? throw new System.ArgumentNullException(
                nameof(dialogService), "FieldFunctions requires IDialogService");
            _canvasProvider = canvasProvider ?? throw new System.ArgumentNullException(
                nameof(canvasProvider), "FieldFunctions requires ICanvasProvider");
        }

        /// <summary>
        /// Initialization method that sets up listeners for relevant events.
        /// Phase 36/109: Subscribes to EventBus only - static events removed.
        /// </summary>
        private void Start()
        {
            // Phase 36/109: Subscribe to EventBus
            _fieldPlayRequestedSubscription = _eventBus.Subscribe<FieldCardPlayRequestedEvent>(OnFieldCardPlayRequested);
        }

        /// <summary>
        /// Called when the object is being destroyed and unsubscribes from events.
        /// Phase 36: Disposes EventBus subscriptions.
        /// </summary>
        private void OnDestroy()
        {
            _fieldPlayRequestedSubscription?.Dispose();
        }

        /// <summary>
        /// Event handler for FieldCardPlayRequestedEvent from EventBus.
        /// Phase 36: Replaces static UnityEvent listener.
        /// </summary>
        private void OnFieldCardPlayRequested(FieldCardPlayRequestedEvent evt)
        {
            if (evt.FieldCard is InGameFieldCard fieldCard)
            {
                PutFieldCard(fieldCard);
            }
        }

        /// <summary>
        /// Places a field card onto the game field and applies its associated effects.
        /// Phase 6: Delegates to CardPlacementService.
        /// Phase 144: Publishes CardPlayedEvent for ability triggers.
        /// </summary>
        /// <param name="fieldCard">The field card to be placed on the field.</param>
        private void PutFieldCard(InGameFieldCard fieldCard)
        {
            var own = _cardCollectionService.GetCurrentPlayerCards();
            var other = _cardCollectionService.GetOpponentPlayerCards();

            // F67: a field card can be laid on a free side only, either one. The tutorial plays its own script.
            if (TutorialScene.IsActive || (own.FieldCard == null && other.FieldCard != null))
            {
                Lay(fieldCard, false);
            }
            else if (own.FieldCard == null)
            {
                _dialogService.ShowMessageBox(_canvasProvider.GetGameCanvas(), new MessageBoxOptions
                {
                    Title = Text(LocalizationKeys.QUESTION_TITLE),
                    Message = Text(LocalizationKeys.QUESTION_FIELD_SIDE_MESSAGE),
                    ShowPositiveButton = true,
                    PositiveButtonText = Text(LocalizationKeys.BUTTON_MY_FIELD),
                    ShowNegativeButton = true,
                    NegativeButtonText = Text(LocalizationKeys.BUTTON_OPPONENT_FIELD),
                    OnPositive = () => Lay(fieldCard, false),
                    OnNegative = () => Lay(fieldCard, true)
                });
            }
            else if (other.FieldCard == null)
            {
                _dialogService.ShowMessageBox(_canvasProvider.GetGameCanvas(), new MessageBoxOptions
                {
                    Title = Text(LocalizationKeys.QUESTION_TITLE),
                    Message = Text(LocalizationKeys.QUESTION_FIELD_ON_OPPONENT_SIDE_MESSAGE),
                    ShowPositiveButton = true,
                    ShowNegativeButton = true,
                    OnPositive = () => Lay(fieldCard, true),
                    OnNegative = () => { } // the card stays in the hand
                });
            }
            else
            {
                // Both sides hold a field card: the card is refused, as before.
                Lay(fieldCard, false);
            }
        }

        // MessageBoxBaseComponentExtensions.LocalizationService is what the message box itself reads its buttons from.
        private static string Text(LocalizationKeys key) =>
            MessageBoxBaseComponentExtensions.LocalizationService.GetLocalizedValue(key);

        /// <summary>The side is chosen: the other player may react, then the card is laid.</summary>
        private void Lay(InGameFieldCard fieldCard, bool onOpponentSide)
        {
            _reactionGate.DeclarePlay(_cardPlacementService, fieldCard,
                play: () => AfterLay(fieldCard, _cardPlacementService.PlaceFieldCardOnSide(fieldCard, onOpponentSide)),
                cancelled: () => miniCardMenu.SetActive(false),
                onOpponentSide);
        }

        private void AfterLay(InGameFieldCard fieldCard, bool success)
        {
            if (success)
            {
                // Hide mini card menu on successful placement
                miniCardMenu.SetActive(false);

                // Phase 144: Publish CardPlayedEvent to trigger abilities
                _eventBus.Publish(new CardPlayedEvent
                {
                    CardId = Guid.NewGuid(),
                    Owner = fieldCard.CardOwner,
                    CardType = CardType.Field,
                    CardTitle = fieldCard.Title,
                    Card = fieldCard
                });
            }
            // Note: No warning shown for field cards - original logic just returns silently
        }
    }
}