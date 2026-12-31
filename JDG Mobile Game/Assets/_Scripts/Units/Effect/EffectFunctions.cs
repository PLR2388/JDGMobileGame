using System;
using System.Linq;
using Cards.ContreCards;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using UnityEngine;
using VContainer;

namespace Cards.EffectCards
{
    /// <summary>
    /// Handles the functionality related to effect cards within the game.
    /// Phase 6: Refactored to delegate business logic to ICardPlacementService.
    /// Phase 24-25: Removed ServiceLocator, using VContainer DI.
    /// Phase 34: Uses ILocalizationService instead of LocalizationSystem.Instance.
    /// Phase 35: Uses IDialogService instead of MessageBox.Instance.
    /// Phase 36: Subscribes to EffectCardPlayRequestedEvent via EventBus.
    /// </summary>
    public class EffectFunctions : MonoBehaviour
    {
        [SerializeField] private GameObject miniCardMenu;
        [SerializeField] private Transform canvas;

        // Phase 24-25: Injected via VContainer
        private ICardPlacementService _cardPlacementService;

        // Phase 34: Injected via VContainer
        private ILocalizationService _localizationService;

        // Phase 35: Injected via VContainer
        private IDialogService _dialogService;

        // Phase 36: EventBus for static UnityEvent migration
        private IEventBus _eventBus;
        private IDisposable _effectPlayRequestedSubscription;
        private IDisposable _refusalToTell;

        // F58: the effects carried out on the screen, and the two players they work on
        private IEffectCardScreen _effectCardScreen;
        private ICardCollectionProvider _cardCollectionProvider;

        // Contre cards: null (no reaction, the card is played at once) until GameSceneScope sets it
        private IAttackReactionGate _reactionGate;

        /// <summary>Set by GameSceneScope, not injected: the effect card component also works without the Contre cards.</summary>
        public void SetReactionGate(IAttackReactionGate reactionGate) => _reactionGate = reactionGate;

        [Inject]
        public void Construct(
            ICardPlacementService cardPlacementService,
            ILocalizationService localizationService,
            IDialogService dialogService,
            IEventBus eventBus,
            IEffectCardScreen effectCardScreen,
            ICardCollectionProvider cardCollectionProvider)
        {
            _cardPlacementService = cardPlacementService;
            _localizationService = localizationService;
            _dialogService = dialogService;
            _eventBus = eventBus;
            _effectCardScreen = effectCardScreen;
            _cardCollectionProvider = cardCollectionProvider;
        }

        /// <summary>
        /// Initialization method. Subscribes to relevant events.
        /// Phase 36/109: Subscribes to EventBus only - static events removed.
        /// </summary>
        private void Start()
        {
            // Phase 36/109: Subscribe to EventBus
            _effectPlayRequestedSubscription = _eventBus.Subscribe<EffectCardPlayRequestedEvent>(OnEffectCardPlayRequested);
        }

        /// <summary>
        /// Cleanup method. Unsubscribes from events when the object is destroyed.
        /// Phase 36: Disposes EventBus subscriptions.
        /// </summary>
        private void OnDestroy()
        {
            _effectPlayRequestedSubscription?.Dispose();
            _refusalToTell?.Dispose();
        }

        /// <summary>
        /// Event handler for EffectCardPlayRequestedEvent from EventBus.
        /// Phase 36: Replaces static UnityEvent listener.
        /// </summary>
        private void OnEffectCardPlayRequested(EffectCardPlayRequestedEvent evt)
        {
            if (evt.EffectCard is InGameEffectCard effectCard)
            {
                _reactionGate.DeclarePlay(_cardPlacementService, effectCard,
                    play: afterReaction => PutEffectCard(effectCard, afterReaction),
                    cancelled: () => miniCardMenu.SetActive(false));
            }
        }

        /// <summary>The condition and the cost of the effects carried out on the screen can be met now.</summary>
        private bool CanBeUsed(InGameEffectCard effectCard)
        {
            if (_effectCardScreen == null || _cardCollectionProvider == null) return true;

            var owner = _cardCollectionProvider.GetCurrentPlayerCardCollection();
            var opponent = _cardCollectionProvider.GetOpponentPlayerCardCollection();
            return effectCard.EffectAbilityNames.All(name =>
                !_effectCardScreen.Handles(name) || _effectCardScreen.CanUse(name, owner, opponent));
        }

        private void ApplyScreenEffects(InGameEffectCard effectCard)
        {
            if (_effectCardScreen == null || _cardCollectionProvider == null) return;

            var owner = _cardCollectionProvider.GetCurrentPlayerCardCollection();
            var opponent = _cardCollectionProvider.GetOpponentPlayerCardCollection();
            foreach (var name in effectCard.EffectAbilityNames)
            {
                if (_effectCardScreen.Handles(name))
                    _effectCardScreen.Apply(effectCard, name, owner, opponent, canvas);
            }
        }

        /// <summary>
        /// Processes the placement of an effect card on the field. If there are less than 4 effect cards on the field, it applies the card's effects.
        /// Otherwise, a warning is shown to the player.
        /// Phase 6: Delegates to CardPlacementService.
        /// Phase 35: Uses IDialogService instead of MessageBox.Instance.
        /// Phase 144: Publishes CardPlayedEvent for ability triggers.
        /// </summary>
        /// <param name="effectCard">The effect card the user put on the field.</param>
        /// <param name="afterReaction">The other player was asked first: the player is told when the card is refused.</param>
        private void PutEffectCard(InGameEffectCard effectCard, bool afterReaction)
        {
            // The answers of both players may have taken what the card needs since the menu offered it: it stays in the hand
            if (!CanBeUsed(effectCard))
            {
                miniCardMenu.SetActive(false);
                if (afterReaction)
                    _refusalToTell = _eventBus.TellItStaysInTheHand(_cardPlacementService, _dialogService, _localizationService, canvas, effectCard);
                return;
            }

            bool success = _cardPlacementService.PlaceEffectCard(effectCard, canvas);

            if (success)
            {
                // Hide mini card menu on successful placement
                miniCardMenu.SetActive(false);

                // F58: the effects carried out on the screen open their windows and apply what is chosen, once.
                // The card is already among the effect cards of its owner, the current player.
                ApplyScreenEffects(effectCard);

                // Phase 144: Publish CardPlayedEvent to trigger abilities
                _eventBus.Publish(new CardPlayedEvent
                {
                    CardId = Guid.NewGuid(),
                    Owner = effectCard.CardOwner,
                    CardType = CardType.Effect,
                    CardTitle = effectCard.Title,
                    Card = effectCard
                });
            }
            else
            {
                // Show warning if field is full (4 effects max)
                // Phase 34: Use injected ILocalizationService
                // Phase 35: Use injected IDialogService instead of MessageBox.Instance
                _dialogService.ShowMessageBox(canvas, new MessageBoxOptions
                {
                    Title = _localizationService.GetLocalizedValue(LocalizationKeys.WARNING_TITLE),
                    Message = _localizationService.GetLocalizedValue(LocalizationKeys.WARNING_LIMIT_EFFECT_CARDS),
                    ShowOkButton = true
                });
            }
        }
    }
}