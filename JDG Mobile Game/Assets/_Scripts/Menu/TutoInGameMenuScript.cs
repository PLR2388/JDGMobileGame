using System;
using System.Linq;
using Cards;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Services;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using JDG.Infrastructure.Services;
using OnePlayer;
using OnePlayer.DialogueBox;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;

/// <summary>
/// Represents the tutorial version of the in-game menu.
/// Phase 17-18: Inherits ICardCollectionService from base class.
/// Phase 34: Inherits ILocalizationService from base class.
/// Phase 90: Uses ITutorialStateService instead of DialogueTutoHandler.Instance.
/// </summary>
public class TutoInGameMenuScript : InGameMenuScript
{
    private const int CardDialogChangeIndex = 36;
    private const int LineOfTheInvocation = 13;
    private const int LineOfTheEffect = 38;
    private const int LineOfTheContre = 41;
    private const int PutCardIndex = 38;

    // Phase 90: Tutorial state service replaces DialogueTutoHandler singleton
    private ITutorialStateService _tutorialStateService;

    // Phase 109: EventBus subscription for card click events
    private IDisposable _tutoCardClickedSubscription;

    private TextMeshProUGUI buttonTextMeshProUGUI;
    private Button button;
    private HighLightButton highLightButton;
    private HighLightButton putCardHighLightButton;

    /// <summary>
    /// Phase 90: VContainer injection for tutorial-specific dependencies.
    /// Phase 133: Renamed from ConstructTutorial to Construct for VContainer compatibility.
    /// Phase 144: Fixed to inject ALL base class dependencies including _eventBus.
    /// Phase 166: Added ICardCollectionProvider for CardHandler migration.
    /// Reactive window: Added IContreReactionWindowService, IDialogService, ICanvasProvider
    /// to match the updated InGameMenuScript.Construct so ContreCardHandler gets non-null deps.
    /// </summary>
    [Inject]
    public void Construct(
        ITutorialStateService tutorialStateService,
        ICardCollectionService cardCollectionService,
        ICardCollectionProvider cardCollectionProvider,
        IEventBus eventBus,
        IPlayerStatusProvider playerStatusService,
        ILocalizationService localizationService,
        GameStateService gameStateService,
        IContreReactionWindowService contreReactionWindowService,
        IDialogService dialogService,
        ICanvasProvider canvasProvider)
    {
        _tutorialStateService = tutorialStateService;
        _cardCollectionService = cardCollectionService;
        _cardCollectionProvider = cardCollectionProvider;
        _eventBus = eventBus;
        _playerStatusProvider = playerStatusService;
        _localizationService = localizationService;
        _gameStateService = gameStateService;
        _contreReactionWindowService = contreReactionWindowService;
        _dialogService = dialogService;
        _canvasProvider = canvasProvider;
    }

    /// <summary>
    /// Awake method to cache component references.
    /// </summary>
    private void Awake()
    {
        buttonTextMeshProUGUI = buttonText.GetComponent<TextMeshProUGUI>();
        button = inHandButton.GetComponent<Button>();
        highLightButton = inHandButton.GetComponent<HighLightButton>();
        putCardHighLightButton = putCardButton.GetComponent<HighLightButton>();
    }

    /// <summary>
    /// Initializes the state of UI and card handlers.
    /// Phase 109: Uses EventBus instead of static EventClick UnityEvent.
    /// </summary>
    private void Start()
    {
        miniMenuCard.SetActive(false);
        detailCardPanel.SetActive(false);
        _tutoCardClickedSubscription = _eventBus?.Subscribe<InGameCardClickedEvent>(OnTutoCardClicked);
        InitializeCardHandlers();
    }

    /// <summary>
    /// Event handler for InGameCardClickedEvent from EventBus.
    /// Phase 109: Replaces static UnityEvent listener.
    /// </summary>
    private void OnTutoCardClicked(InGameCardClickedEvent evt)
    {
        // A window is waiting for an answer: the cards of the hand behind it do not answer
        if (OpenDialogWindow.AnyOpen) return;

        if (evt.Card is InGameCard card)
        {
            ClickOnCard(card, GetClickPosition(evt));
        }
    }

    /// <summary>
    /// Cleanup EventBus subscription on destroy.
    /// Phase 109: Added for proper resource cleanup.
    /// </summary>
    private void OnDestroy()
    {
        _tutoCardClickedSubscription?.Dispose();
    }
    
    /// <summary>
    /// Handles the logic when a card is clicked.
    /// </summary>
    /// <param name="card">The in-game card that was clicked.</param>
    /// <param name="clickPosition">Where it was clicked, in screen pixels.</param>
    private void ClickOnCard(InGameCard card, Vector3 clickPosition)
    {
        // Phase 90: Use injected service instead of singleton
        var currentIndex = _tutorialStateService?.CurrentDialogIndex ?? 0;
        var authorizedCard = currentIndex >= LineOfTheContre
            ? CardNameMappings.CardNameMap[CardNames.LElfette]
            : currentIndex > CardDialogChangeIndex
            ? CardNameMappings.CardNameMap[CardNames.MusiqueDeMegaDrive]
            : CardNameMappings.CardNameMap[CardNames.ClichéRaciste];
        if (card.Title != authorizedCard) return;
        CurrentSelectedCard = card;
        if (CardHandlerMap.TryGetValue(card.Type, out var handler))
        {
            handler.HandleCard(card);
        }
        else
        {
            Debug.LogError($"Unexpected card type: {card.Type}");
        }

        putCardHighLightButton.isActivated = true;
        DisplayMiniMenuCardAtPosition(clickPosition);
    }

    /// <summary>
    /// Handles the "Put Card" action, triggering the appropriate event based on the card's type.
    /// Phase 146: Changed from 'new' to 'override' to fix method hiding bug.
    /// Phase 148: Moved DialogueTriggerCompletedEvent to HideHand (triggered when closing highlighted hand).
    /// </summary>
    public override void ClickPutCard()
    {
        if (OpenDialogWindow.AnyOpen) return;

        if (CardHandlerMap.TryGetValue(CurrentSelectedCard.Type, out var handler))
        {
            handler.HandleCardPut(CurrentSelectedCard);
        }
        else
        {
            Debug.LogError($"Unexpected card type: {CurrentSelectedCard.Type}");
        }

        miniMenuCard.SetActive(false);

        if (CurrentSelectedCard.Title == CardNameMappings.CardNameMap[CardNames.MusiqueDeMegaDrive])
        {
            // Phase 122: Publish via EventBus
            _eventBus?.Publish(new HighlightRequestedEvent { Element = (int)HighlightElement.InHandButton, IsActivated = true });
        }

        CloseDetailCard();

        // The answer of the opponent comes at once: the board is there when its screens leave
        if (CurrentSelectedCard.Title == CardNameMappings.CardNameMap[CardNames.LElfette]) HideHand();
    }
    
    /// <summary>
    /// Toggles between showing and hiding the hand card display.
    /// </summary>
    public new void ClickHandCard()
    {
        // A window is waiting for an answer: the hand stays as it is behind it
        if (OpenDialogWindow.AnyOpen) return;

        invocationMenu.SetActive(false);
        if (handScreen.activeSelf)
        {
            HideHand();
        }
        else
        {
            DisplayHand();
        }
    }
    
    /// <summary>
    /// Sets the visibility of the hand.
    /// </summary>
    /// <param name="isVisible">Whether the hand should be visible.</param>
    private void SetHandVisibility(bool isVisible)
    {
        handScreen.SetActive(isVisible);
        backgroundInformation.SetActive(!isVisible);
    }

    /// <summary>
    /// Updates the button text based on the given localization key.
    /// Phase 34: Uses inherited _localizationService instead of LocalizationSystem.Instance.
    /// </summary>
    /// <param name="key">Localization key for the button text.</param>
    private void UpdateButtonText(LocalizationKeys key)
    {
        buttonTextMeshProUGUI.text = _localizationService.GetLocalizedValue(key);
    }

    /// <summary>
    /// Deactivates the button interactivity and highlighting.
    /// </summary>
    private void UnselectButton()
    {
        button.interactable = false;
        highLightButton.isActivated = false;
    }

    /// <summary>
    /// Displays hand cards
    /// </summary>
    private void DisplayHand()
    {
        SetHandVisibility(true);
        UpdateButtonText(LocalizationKeys.BUTTON_BACK);
        UnselectButton();
        // Phase 17-18: Use ICardCollectionService from base class instead of CardManager.Instance
        // Phase 23: Publish to EventBus instead of static UnityEvent
        var playerCards = _cardCollectionService.GetCurrentPlayerCards();
        var domainOwner = playerCards.IsPlayerOne ? JDG.Domain.CardOwner.Player1 : JDG.Domain.CardOwner.Player2;
        _eventBus.Publish(new JDG.Domain.Events.HandCardsDisplayChangedEvent
        {
            Player = domainOwner,
            HandCards = playerCards.HandCards
        });
        ShowFirstCardOfHand();
        ShowTheAskedCard(playerCards.HandCards.ToList().FindIndex(card => card.Title == AskedCard()), playerCards.HandCards.Count);
    }

    /// <summary>
    /// The card that the current line waits for; null when it waits for none.
    /// </summary>
    private string AskedCard() => _tutorialStateService?.CurrentDialogIndex switch
    {
        LineOfTheInvocation => CardNameMappings.CardNameMap[CardNames.ClichéRaciste],
        LineOfTheEffect => CardNameMappings.CardNameMap[CardNames.MusiqueDeMegaDrive],
        LineOfTheContre => CardNameMappings.CardNameMap[CardNames.LElfette],
        _ => null
    };

    /// <summary>
    /// A card that is not whole on the screen comes to the right end of it: the list moves no further.
    /// </summary>
    private void ShowTheAskedCard(int index, int count)
    {
        if (index < 0 || !handScreen.TryGetComponent<ScrollRect>(out var handList)) return;

        LayoutRebuilder.ForceRebuildLayoutImmediate(handList.content); // the cards have just been created
        var view = (RectTransform)handList.transform;
        var card = (RectTransform)handList.content.GetChild(index);
        if (view.InverseTransformPoint(card.TransformPoint(card.rect.max)).x <= view.rect.xMax) return;

        var width = handList.content.rect.width * handList.content.localScale.x;
        handList.horizontalNormalizedPosition = (width / count * (index + 1) - view.rect.width) / (width - view.rect.width);
    }

    /// <summary>
    /// Hides hand cards
    /// </summary>
    private void HideHand()
    {
        // Phase 148: Publish PutCard trigger when InHandButton was highlighted (player followed tutorial guidance)
        if (highLightButton.isActivated)
        {
            _eventBus?.Publish(new DialogueTriggerCompletedEvent { TriggerType = (int)NextDialogueTrigger.PutCard });
        }

        SetHandVisibility(false);
        UpdateButtonText(LocalizationKeys.BUTTON_HAND);
        UnselectButton();

        miniMenuCard.SetActive(false);
        detailCardPanel.SetActive(false);

        // Phase 90: Use injected service instead of singleton
        if (_tutorialStateService?.CurrentDialogIndex == PutCardIndex)
        {
            // Phase 123: Publish via EventBus instead of static TriggerDoneEvent
            _eventBus?.Publish(new DialogueTriggerCompletedEvent { TriggerType = (int)NextDialogueTrigger.PutEffectCard });
        }
    }
}