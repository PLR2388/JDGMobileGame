using System;
using Cards.ContreCards;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using UnityEngine;
using UnityEngine.Events;
using VContainer;

namespace _Scripts.Cards.InvocationCards
{
    /// <summary>
    /// Handles the operations related to invocation cards, including placing them on the field,
    /// canceling their effects, and more.
    /// Phase 6: Refactored to delegate business logic to ICardPlacementService.
    /// Phase 23: Migrated static UnityEvent to EventBus (CancelInvocationEvent).
    /// Phase 24-25: Removed ServiceLocator, using VContainer DI.
    /// Phase 34: Uses ILocalizationService instead of LocalizationSystem.Instance.
    /// Phase 35: Uses IDialogService instead of MessageBox.Instance.
    /// Phase 36: Subscribes to InvocationCardPlayRequestedEvent via EventBus.
    /// </summary>
    public class InvocationFunctions : MonoBehaviour
    {
        [SerializeField] protected Transform canvas;

        // Phase 24-25: Injected via VContainer (protected so TutoInvocationFunctions can access)
        protected ICardPlacementService _cardPlacementService;

        // Phase 23: EventBus for static UnityEvent migration
        private IEventBus _eventBus;
        private IDisposable _invocationCancelledSubscription;
        // Phase 36: EventBus subscription for card play request
        private IDisposable _invocationPlayRequestedSubscription;
        private IDisposable _refusalToTell;

        protected ICardCollectionService _cardCollectionService;

        // Phase 34: ILocalizationService (protected so TutoInvocationFunctions can access)
        protected ILocalizationService _localizationService;

        // Phase 35: IDialogService (protected so TutoInvocationFunctions can access)
        protected IDialogService _dialogService;

        // Contre cards: null (no reaction, the card is played at once) until GameSceneScope sets it
        protected IAttackReactionGate _reactionGate;

        /// <summary>Set by GameSceneScope, not injected: the invocation card component also works without the Contre cards.</summary>
        public void SetReactionGate(IAttackReactionGate reactionGate) => _reactionGate = reactionGate;

        /// <summary>
        /// VContainer method injection for dependencies.
        /// Phase 23: Inject IEventBus for static UnityEvent migration.
        /// Phase 24-25: Inject ICardPlacementService instead of ServiceLocator.
        /// Phase 34: Inject ILocalizationService instead of LocalizationSystem.Instance.
        /// Phase 35: Inject IDialogService instead of MessageBox.Instance.
        /// Phase 156: Added null checks for injected dependencies.
        /// </summary>
        [Inject]
        public void Construct(
            ICardPlacementService cardPlacementService,
            ICardCollectionService cardCollectionService,
            IEventBus eventBus,
            ILocalizationService localizationService,
            IDialogService dialogService)
        {
            _cardPlacementService = cardPlacementService ?? throw new System.ArgumentNullException(
                nameof(cardPlacementService), "InvocationFunctions requires ICardPlacementService");
            _cardCollectionService = cardCollectionService ?? throw new System.ArgumentNullException(
                nameof(cardCollectionService), "InvocationFunctions requires ICardCollectionService");
            _eventBus = eventBus ?? throw new System.ArgumentNullException(
                nameof(eventBus), "InvocationFunctions requires IEventBus for event subscriptions");
            _localizationService = localizationService ?? throw new System.ArgumentNullException(
                nameof(localizationService), "InvocationFunctions requires ILocalizationService");
            _dialogService = dialogService ?? throw new System.ArgumentNullException(
                nameof(dialogService), "InvocationFunctions requires IDialogService for warnings");
        }


        /// <summary>
        /// Sets up the initial state and event listeners.
        /// Phase 23: Subscribes to EventBus events.
        /// Phase 36/109: Subscribes to EventBus only - static events removed.
        /// </summary>
        private void Start()
        {
            // Phase 36/109: Subscribe to EventBus
            _invocationPlayRequestedSubscription = _eventBus.Subscribe<InvocationCardPlayRequestedEvent>(OnInvocationCardPlayRequested);
            _invocationCancelledSubscription = _eventBus.Subscribe<InvocationCancelledEvent>(OnInvocationCancelled);
        }

        /// <summary>
        /// Cleanup method. Unsubscribes from events when the object is destroyed.
        /// Phase 23: Disposes EventBus subscriptions.
        /// Phase 36: Disposes InvocationCardPlayRequestedEvent subscription.
        /// </summary>
        private void OnDestroy()
        {
            _invocationCancelledSubscription?.Dispose();
            _invocationPlayRequestedSubscription?.Dispose();
            _refusalToTell?.Dispose();
        }

        /// <summary>
        /// Event handler for InvocationCardPlayRequestedEvent from EventBus.
        /// Phase 36: Replaces static UnityEvent listener.
        /// </summary>
        private void OnInvocationCardPlayRequested(InvocationCardPlayRequestedEvent evt)
        {
            if (evt.InvocationCard is InGameInvocationCard invocationCard)
            {
                // Nothing to do when it is cancelled: the menu that asked for the play hides itself
                _reactionGate.DeclarePlay(_cardPlacementService, invocationCard,
                    play: afterReaction => PutInvocationCard(invocationCard, afterReaction),
                    cancelled: () => { });
            }
        }

        /// <summary>
        /// Event handler for InvocationCancelledEvent from EventBus.
        /// Phase 23: Replaces static UnityEvent listener.
        /// </summary>
        private void OnInvocationCancelled(InvocationCancelledEvent evt)
        {
            if (evt.CancelledCard is InGameInvocationCard invocationCard)
            {
                _cardPlacementService.HandleInvocationCancelEffect(invocationCard);
            }
        }

        /// <summary>
        /// Places the invocation card on the field and applies its effect.
        /// Phase 6: Delegates to CardPlacementService.
        /// Phase 35: Uses IDialogService instead of MessageBox.Instance.
        /// Phase 144: Publishes CardPlayedEvent for OnSummon ability triggers.
        /// </summary>
        /// <param name="invocationCard">The invocation card to place on the field.</param>
        /// <param name="afterReaction">The other player was asked first: the player is told when the card is refused.</param>
        private void PutInvocationCard(InGameInvocationCard invocationCard, bool afterReaction)
        {
            // The answers of both players may have taken what the card needs since the menu offered it: it stays in the hand
            var canBeSummoned = invocationCard.CanBeSummoned(_cardCollectionService.GetCurrentPlayerCards(), _cardCollectionService.GetOpponentPlayerCards());
            bool success = canBeSummoned && _cardPlacementService.PlaceInvocationCard(invocationCard, canvas);

            if (success)
            {
                // Phase 144: Publish CardPlayedEvent to trigger OnSummon abilities
                _eventBus.Publish(new CardPlayedEvent
                {
                    CardId = Guid.NewGuid(), // Unique ID for this play event
                    Owner = invocationCard.CardOwner,
                    CardType = CardType.Invocation,
                    CardTitle = invocationCard.Title,
                    Card = invocationCard
                });
            }
            else if (afterReaction && !canBeSummoned)
            {
                _refusalToTell = _eventBus.TellItStaysInTheHand(_cardPlacementService, _dialogService, _localizationService, canvas, invocationCard);
            }
            else if (_cardCollectionService.GetCurrentPlayerCards().InvocationCards.Count >= CardPlacementService.MaxInvocations)
            {
                // Out of its phase or after the end, a card is refused without a word, as "Poser la carte" does
                // Phase 34: Use injected ILocalizationService
                // Phase 35: Use injected IDialogService instead of MessageBox.Instance
                _dialogService.ShowMessageBox(canvas, new MessageBoxOptions
                {
                    Title = _localizationService.GetLocalizedValue(LocalizationKeys.WARNING_TITLE),
                    Message = _localizationService.GetLocalizedValue(LocalizationKeys.WARNING_LIMIT_INVOCATION_CARDS),
                    ShowOkButton = true
                });
            }
        }
    }
}