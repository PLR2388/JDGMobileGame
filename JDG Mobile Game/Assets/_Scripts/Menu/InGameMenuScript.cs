using System;
using System.Collections.Generic;
using Cards;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Services;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using JDG.Infrastructure.Cards.Handlers;
using JDG.Infrastructure.Services;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VContainer;

/// <summary>
/// Manages in-game card interactions, handling events, and displaying UI elements related to cards.
/// Phase 17-18: Removed CardManager singleton dependency via ICardCollectionService.
/// Phase 23: Migrated HandCardChange invocations to EventBus.
/// Phase 28: Added IPlayerStatusProvider for player status access in card handlers.
/// Phase 34: Uses ILocalizationService instead of LocalizationSystem.Instance.
/// Phase 109: Fully migrated to EventBus - removed all static UnityEvents.
/// Phase 166: Implements ICardMenuView to decouple CardHandlers from this MonoBehaviour.
/// </summary>
public class InGameMenuScript : MonoBehaviour, ICardMenuView
{
    // Phase 17-18: Injected dependency (protected so TutoInGameMenuScript can access)
    protected ICardCollectionService _cardCollectionService;

    // Phase 166: Clean interface for card collection access (used by CardHandlers)
    protected ICardCollectionProvider _cardCollectionProvider;

    // Phase 28: Injected player status provider
    protected IPlayerStatusProvider _playerStatusProvider;

    // Phase 23: EventBus for hand card display events
    protected IEventBus _eventBus;

    // Phase 34: ILocalizationService instead of LocalizationSystem.Instance
    protected ILocalizationService _localizationService;

    // Phase 135: GameStateService for phase/state validation
    protected GameStateService _gameStateService;

    // F58: card rules of the effect cards carried out on the screen (null where there is none)
    protected IEffectCardScreen _effectCardScreen;
    // Reactive Contre window support: lets the waiting (non-active) player play a Contre
    // card during the opponent's turn.
    protected IContreReactionWindowService _contreReactionWindowService;
    protected IDialogService _dialogService;
    protected ICanvasProvider _canvasProvider;

    // Contre cards: tells which cards cannot be played this turn (Slime). Null where there is none.
    private IContreBoard _contreBoard;

    /// <summary>Set by GameSceneScope once the scene is injected.</summary>
    public void SetContreBoard(IContreBoard contreBoard) => _contreBoard = contreBoard;

    // Phase 109: EventBus subscription for card click events
    private IDisposable _cardClickedSubscription;
    // Serialized fields for UI components
    [SerializeField] protected TextMeshProUGUI buttonText;
    [SerializeField] protected GameObject handScreen;
    [SerializeField] protected GameObject miniMenuCard;
    [SerializeField] protected GameObject detailCardPanel;
    [SerializeField] private TextMeshProUGUI detailButtonText;
    [SerializeField] protected GameObject inHandButton;
    [SerializeField] protected GameObject backgroundInformation;

    // Used in CardHandler
    [SerializeField] public TextMeshProUGUI putCardButtonText;
    [SerializeField] public Button putCardButton;

    /// <summary>
    /// Represents the currently selected in-game card.
    /// </summary>
    protected InGameCard CurrentSelectedCard;

    [SerializeField] protected GameObject invocationMenu;

    // Phase 109: Static events removed - all card interactions now use EventBus.
    // EventClick → InGameCardClickedEvent
    // InvocationCardEvent → InvocationCardPlayRequestedEvent
    // FieldCardEvent → FieldCardPlayRequestedEvent
    // EffectCardEvent → EffectCardPlayRequestedEvent
    // EquipmentCardEvent → EquipmentCardPlayRequestedEvent

    /// <summary>
    /// Phase 135: Helper method for CardHandlers to check if card interaction is allowed.
    /// </summary>
    /// <returns>True if cards can be interacted with, false otherwise.</returns>
    public bool CanInteractWithCards()
    {
        if (_gameStateService == null) return true; // Allow if no validation available
        if (_gameStateService.IsGameOver) return false;
        return true;
    }

    /// <summary>
    /// Phase 135: Helper method for CardHandlers to check if card placement is allowed.
    /// </summary>
    /// <returns>True if cards can be placed, false otherwise.</returns>
    public bool CanPlaceCards()
    {
        if (_gameStateService == null) return true; // Allow if no validation available
        if (_gameStateService.IsGameOver) return false;
        if (_gameStateService.CurrentPhase != JDG.Domain.Phase.Choose) return false;
        return true;
    }

    /// <summary>
    /// Reactive Contre window: for CardType.Contre, interaction is also allowed while a
    /// reactive window is open (the waiting player is browsing their hand during the
    /// opponent's turn). All other card types behave exactly like CanInteractWithCards().
    /// </summary>
    private bool IsContreWindowOpen => _contreReactionWindowService != null && _contreReactionWindowService.IsOpen;

    public bool CanInteractWithCards(CardType cardType)
    {
        return ContreCardPlayRules.CanInteract(cardType, IsContreWindowOpen, CanInteractWithCards());
    }

    /// <summary>
    /// Reactive Contre window: for CardType.Contre, placement is only allowed while a reactive
    /// window is open (real "Joueur du Grenier" rule: Contre cards are reactive-only, never
    /// playable as a normal card on your own turn). Bypasses the own-turn/Choose-phase gate so a
    /// reactive Contre can be played during the opponent's Attack phase, but - unlike other card
    /// types - does NOT fall back to the own-turn check when no window is open; it's simply
    /// blocked. All other card types behave exactly like CanPlaceCards().
    /// </summary>
    public bool CanPlaceCards(CardType cardType)
    {
        return ContreCardPlayRules.CanPlace(cardType, IsContreWindowOpen,
            _gameStateService != null && _gameStateService.IsGameOver,
            cardType == CardType.Contre ? false : CanPlaceCards());
    }

    /// <summary>
    /// Phase 166: ICardMenuView implementation - sets the put card button text.
    /// </summary>
    public void SetPutCardButtonText(string text)
    {
        putCardButtonText.SetText(text);
    }

    /// <summary>
    /// Phase 166: ICardMenuView implementation - sets the put card button interactability.
    /// </summary>
    public void SetPutCardButtonInteractable(bool interactable)
    {
        putCardButton.interactable = interactable;
    }

    private const float ButtonGroupPosX = 640f; // the buttons are 600 on its left: 40 stay free along the edge of the screen
    private const float ButtonGroupPosY = 400f;
    private const float ButtonGroupPosZ = 0f;

    private const float PaddingX = 490f;
    private const float PaddingY = -350f;
    private const float PaddingZ = 0f;

    private readonly Vector3 buttonGroupPosition = new Vector3(ButtonGroupPosX, ButtonGroupPosY, ButtonGroupPosZ);
    private readonly Vector3 padding = new Vector3(PaddingX, PaddingY, PaddingZ);

    /// <summary>
    /// Dictionary mapping card types to their respective handlers.
    /// </summary>
    protected readonly Dictionary<CardType, CardHandler> CardHandlerMap = new Dictionary<CardType, CardHandler>();

    /// <summary>
    /// VContainer method injection for dependencies.
    /// Phase 17-18: Inject ICardCollectionService instead of CardManager.Instance.
    /// Phase 23: Inject IEventBus for hand card display events.
    /// Phase 28: Inject IPlayerStatusProvider for player status access.
    /// Phase 34: Inject ILocalizationService instead of LocalizationSystem.Instance.
    /// Phase 135: Inject GameStateService for phase/state validation.
    /// Phase 166: Inject ICardCollectionProvider for CardHandler migration.
    /// </summary>
    [Inject]
    public void Construct(
        ICardCollectionService cardCollectionService,
        ICardCollectionProvider cardCollectionProvider,
        IEventBus eventBus,
        IPlayerStatusProvider playerStatusProvider,
        ILocalizationService localizationService,
        GameStateService gameStateService,
        IEffectCardScreen effectCardScreen,
        IContreReactionWindowService contreReactionWindowService,
        IDialogService dialogService,
        ICanvasProvider canvasProvider)
    {
        _effectCardScreen = effectCardScreen; // F58: the card rules of the effect cards carried out on the screen
        _cardCollectionService = cardCollectionService;
        _cardCollectionProvider = cardCollectionProvider;
        _eventBus = eventBus;
        _playerStatusProvider = playerStatusProvider;
        _localizationService = localizationService;
        _gameStateService = gameStateService;
        _contreReactionWindowService = contreReactionWindowService;
        _dialogService = dialogService;
        _canvasProvider = canvasProvider;
    }

    /// <summary>
    /// Initializes handlers for different types of cards.
    /// Phase 166: Uses ICardMenuView (this) and ICardCollectionProvider for clean architecture.
    /// Removed IPlayerStatusProvider (unused by handlers).
    /// </summary>
    protected void InitializeCardHandlers()
    {
        CardHandlerMap[CardType.Invocation] = new InvocationCardHandler(this, _cardCollectionProvider, _localizationService, _eventBus);
        CardHandlerMap[CardType.Effect] = new EffectCardHandler(this, _cardCollectionProvider, _localizationService, _eventBus, _effectCardScreen);
        CardHandlerMap[CardType.Contre] = new ContreCardHandler(this, _cardCollectionProvider, _localizationService, _eventBus, _contreReactionWindowService, _dialogService, _canvasProvider);
        CardHandlerMap[CardType.Field] = new FieldCardHandler(this, _cardCollectionProvider, _localizationService, _eventBus);
        CardHandlerMap[CardType.Equipment] = new EquipmentCardHandler(this, _cardCollectionProvider, _localizationService, _eventBus);
        if (handScreen.TryGetComponent<ScrollRect>(out var handList)) CloseTheMenuWhenThePlayerMoves(handList);
    }

    /// <summary>
    /// Unity's start method, called before the first frame update. Initializes UI states and card handlers.
    /// Phase 109: Subscribes to InGameCardClickedEvent via EventBus instead of static event.
    /// </summary>
    private void Start()
    {
        miniMenuCard.SetActive(false);
        detailCardPanel.SetActive(false);
        // Phase 109: Subscribe to EventBus instead of static event
        _cardClickedSubscription = _eventBus?.Subscribe<InGameCardClickedEvent>(OnCardClicked);
        InitializeCardHandlers();
    }

    /// <summary>
    /// Cleanup method. Unsubscribes from events when the object is destroyed.
    /// Phase 109: Disposes EventBus subscriptions.
    /// </summary>
    private void OnDestroy()
    {
        _cardClickedSubscription?.Dispose();
    }

    /// <summary>
    /// Event handler for InGameCardClickedEvent from EventBus.
    /// Phase 109: Replaces static UnityEvent listener.
    /// </summary>
    private void OnCardClicked(InGameCardClickedEvent evt)
    {
        // A window is waiting for an answer: the cards of the hand behind it do not answer
        if (OpenDialogWindow.AnyOpen) return;

        if (evt.Card is InGameCard card)
        {
            ClickOnCard(card, GetClickPosition(evt));
        }
    }

    /// <summary>
    /// Handles the event of clicking on a card.
    /// Phase 135: Added game state validation.
    /// </summary>
    /// <param name="card">The card that was clicked on.</param>
    /// <param name="clickPosition">Where it was clicked on, in screen pixels.</param>
    private void ClickOnCard(InGameCard card, Vector3 clickPosition)
    {
        // Phase 135: Validate game state before handling card click
        if (_gameStateService != null && _gameStateService.IsGameOver)
        {
#if UNITY_EDITOR
            Debug.Log("InGameMenuScript: Cannot interact with card - game is over");
#endif
            return;
        }

        // Reactive Contre window: while a window is open, the waiting player may only act on a
        // Contre card. Block any other card tap with a warning instead of dispatching further.
        if (ContreCardPlayRules.IsBlockedByOpenWindow(card.Type, IsContreWindowOpen))
        {
            ShowWarning(LocalizationKeys.WARNING_CONTRE_ONLY_ALLOWED_MESSAGE);
            return;
        }

        CurrentSelectedCard = card;
        if (CardHandlerMap.TryGetValue(card.Type, out var handler))
        {
            handler.HandleCard(card);
        }
        else
        {
            Debug.LogError($"Unexpected card type: {card.Type}");
        }

        DisplayMiniMenuCardAtPosition(clickPosition);
    }

    /// <summary>
    /// Shows a blocking warning: a non-Contre card tapped while a reactive window is open, a card held back by Slime.
    /// </summary>
    private void ShowWarning(LocalizationKeys message)
    {
        if (_dialogService == null) return;
        var canvas = _canvasProvider?.GetGameCanvas();
        _dialogService.ShowMessageBox(canvas, new MessageBoxOptions
        {
            Title = _localizationService.GetLocalizedValue(LocalizationKeys.WARNING_TITLE),
            Message = _localizationService.GetLocalizedValue(message),
            ShowOkButton = true
        });
    }

    /// <summary>
    /// Gets the position of the finger that tapped the card, in screen pixels: another one may be on the screen.
    /// </summary>
    protected static Vector3 GetClickPosition(InGameCardClickedEvent evt) =>
        evt.Position is { } position ? new Vector3(position.X, position.Y) : InputManager.TouchPosition;

    /// <summary>
    /// Displays a mini-menu at the specified position, usually next to the clicked card.
    /// </summary>
    /// <param name="mousePosition">The position where the mini-menu should appear.</param>
    protected void DisplayMiniMenuCardAtPosition(Vector3 mousePosition)
    {
        // The menu of a card of the board would stay behind the window that "Poser la carte" opens
        invocationMenu.SetActive(false);
        PlaceMiniMenu(mousePosition + padding * CanvasScale);
        RememberThePlaceOfTheHand(); // another finger may already be moving it
        if (!miniMenuCard.activeSelf)
        {
            miniMenuCard.SetActive(true);
        }
    }

    /// <summary>Pixels per canvas unit: the canvas is an overlay, so its scale is the one of everything in it.</summary>
    private float CanvasScale => miniMenuCard.transform.lossyScale.x;

    /// <summary>
    /// Moves the mini-menu to a position in screen pixels, then back inside the screen if one of its buttons is out of it.
    /// </summary>
    private void PlaceMiniMenu(Vector3 screenPosition)
    {
        var menu = miniMenuCard.transform;
        menu.position = screenPosition;

        var min = Vector3.positiveInfinity;
        var max = Vector3.negativeInfinity;
        var corners = new Vector3[4];
        foreach (RectTransform button in menu)
        {
            button.GetWorldCorners(corners);
            min = Vector3.Min(min, corners[0]);
            max = Vector3.Max(max, corners[2]);
        }

        var screen = Screen.safeArea;
        menu.position += new Vector3(
            Mathf.Max(screen.xMin - min.x, 0f) + Mathf.Min(screen.xMax - max.x, 0f),
            Mathf.Max(screen.yMin - min.y, 0f) + Mathf.Min(screen.yMax - max.y, 0f));
    }

    /// <summary>
    /// Hides the menu of a card of the hand. The player touches the card again to get it back.
    /// </summary>
    public void HideMiniMenuCard() => miniMenuCard.SetActive(false);

    public bool IsDetailOpen => detailCardPanel.activeSelf;

    /// <summary>The menu of a card of the hand or of the board.</summary>
    public bool IsMenuOfACardOpen => miniMenuCard.activeSelf || invocationMenu.activeSelf;

    private ScrollRect _handList;
    private float _handPlace;

    /// <summary>
    /// The menu does not follow the list: it would lie over another card and act on the first one. The finger is what is
    /// listened to: onValueChanged also tells the moves the list makes by itself, as when it settles after a swipe.
    /// </summary>
    private void CloseTheMenuWhenThePlayerMoves(ScrollRect handList)
    {
        _handList = handList;
        var drag = handList.gameObject.AddComponent<ListDrag>();
        drag.Began += RememberThePlaceOfTheHand;
        drag.Moved += CloseTheMenuOfACardThatMoved;
        drag.Ended += KeepTheHandUnderItsMenu;
        drag.Flicked += HideMiniMenuCard;

        // A press beside the handle moves the list at once: its place is taken when the finger arrives, just before
        var bar = handList.horizontalScrollbar.gameObject.AddComponent<EventTrigger>();
        Listen(bar, EventTriggerType.PointerEnter, RememberThePlaceOfTheHand);
        Listen(bar, EventTriggerType.PointerDown, CloseTheMenuOfACardThatMoved);
        Listen(bar, EventTriggerType.Drag, CloseTheMenuOfACardThatMoved);
    }

    private static void Listen(EventTrigger trigger, EventTriggerType type, System.Action action)
    {
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(_ => action());
        trigger.triggers.Add(entry);
    }

    private void RememberThePlaceOfTheHand()
    {
        if (_handList != null) _handPlace = _handList.content.anchoredPosition.x;
    }

    private void CloseTheMenuOfACardThatMoved()
    {
        if (Mathf.Abs(_handList.content.anchoredPosition.x - _handPlace) > ListDrag.LeastMove) HideMiniMenuCard();
    }

    /// <summary>A finger that hardly moved the list would still throw it, and it would slide on under the menu.</summary>
    private void KeepTheHandUnderItsMenu()
    {
        if (miniMenuCard.activeSelf) _handList.StopMovement();
    }

    /// <summary>
    /// Does what "Retour" does on the open hand. False when the hand is closed, or when the tutorial holds it open.
    /// </summary>
    public bool CloseHand()
    {
        var button = inHandButton.GetComponent<Button>();
        if (!handScreen.activeSelf || !button.interactable) return false;

        button.onClick.Invoke();
        return true;
    }

    /// <summary>
    /// Handles the "Put Card" action, triggering the appropriate event based on the card's type.
    /// Phase 135: Added phase and game state validation.
    /// Phase 146: Made virtual to allow TutoInGameMenuScript to override and publish dialogue events.
    /// </summary>
    public virtual void ClickPutCard()
    {
        if (OpenDialogWindow.AnyOpen) return;

        // Reactive Contre window: a reactive Contre play is expected to happen OUTSIDE the
        // Choose phase (e.g. during the opponent's Attack phase), so the own-turn/Choose-phase
        // gate below is skipped specifically when the window is open and the selected card is Contre.
        var isReactiveContrePlay = _contreReactionWindowService != null
            && _contreReactionWindowService.IsOpen
            && CurrentSelectedCard != null
            && CurrentSelectedCard.Type == CardType.Contre;

        // Phase 135: Validate game state before placing card
        if (_gameStateService != null && !isReactiveContrePlay)
        {
            if (_gameStateService.IsGameOver)
            {
#if UNITY_EDITOR
                Debug.Log("InGameMenuScript: Cannot place card - game is over");
#endif
                return;
            }
            if (_gameStateService.CurrentPhase != JDG.Domain.Phase.Choose)
            {
#if UNITY_EDITOR
                Debug.Log($"InGameMenuScript: Cannot place card - current phase is {_gameStateService.CurrentPhase}, must be Choose phase");
#endif
                return;
            }
        }
        else if (_gameStateService != null && _gameStateService.IsGameOver)
        {
            // Even a reactive Contre must still respect game-over.
#if UNITY_EDITOR
            Debug.Log("InGameMenuScript: Cannot place card - game is over");
#endif
            return;
        }

        if (_contreBoard != null && _contreBoard.IsPlayForbidden(CurrentSelectedCard))
        {
            ShowWarning(LocalizationKeys.WARNING_CONTRE_PLAY_FORBIDDEN_MESSAGE);
        }
        else if (CardHandlerMap.TryGetValue(CurrentSelectedCard.Type, out var handler))
        {
            handler.HandleCardPut(CurrentSelectedCard);
        }
        else
        {
            Debug.LogError($"Unexpected card type: {CurrentSelectedCard.Type}");
        }

        miniMenuCard.SetActive(false);
        CloseDetailCard();
    }

    /// <summary>
    /// Goes back from the card detail to the hand.
    /// </summary>
    /// <returns>False when the detail was not open.</returns>
    public bool CloseDetailCard()
    {
        if (!detailCardPanel.activeSelf) return false;

        detailButtonText.SetText(_localizationService.GetLocalizedValue(LocalizationKeys.BUTTON_DETAILS));
        miniMenuCard.SetActive(false);
        detailCardPanel.SetActive(false);
        handScreen.SetActive(true);
        inHandButton.SetActive(true);
        // Phase 17-18: Use ICardCollectionService instead of CardManager.Instance
        // Phase 23: Publish to EventBus instead of static UnityEvent
        var playerCards = _cardCollectionService.GetCurrentPlayerCards();
        var domainOwner = playerCards.IsPlayerOne ? JDG.Domain.CardOwner.Player1 : JDG.Domain.CardOwner.Player2;
        _eventBus.Publish(new HandCardsDisplayChangedEvent
        {
            Player = domainOwner,
            HandCards = playerCards.HandCards
        });
        return true;
    }

    /// <summary>
    /// Manages the card detail view, toggling between card details and hand view.
    /// </summary>
    public void DetailCardClick()
    {
        if (OpenDialogWindow.AnyOpen) return;

        if (!CloseDetailCard())
        {
            handScreen.SetActive(false);

            PlaceMiniMenu(buttonGroupPosition * CanvasScale);

            detailButtonText.SetText(_localizationService.GetLocalizedValue(LocalizationKeys.BUTTON_BACK));
            detailCardPanel.transform.GetChild(0).gameObject.GetComponent<CardDisplay>().InGameCard =
                CurrentSelectedCard;
            detailCardPanel.SetActive(true);
            inHandButton.SetActive(false);
        }
    }

    /// <summary>
    /// Toggles the hand card display on and off.
    /// </summary>
    public void ClickHandCard()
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
    /// Displays the hand cards.
    /// </summary>
    private void DisplayHand()
    {
        handScreen.SetActive(true);
        backgroundInformation.SetActive(false);
        buttonText.SetText(_localizationService.GetLocalizedValue(LocalizationKeys.BUTTON_BACK));
        // Phase 17-18: Use ICardCollectionService instead of CardManager.Instance
        // Phase 23: Publish to EventBus instead of static UnityEvent
        var playerCards = _cardCollectionService.GetCurrentPlayerCards();
        var domainOwner = playerCards.IsPlayerOne ? JDG.Domain.CardOwner.Player1 : JDG.Domain.CardOwner.Player2;
        _eventBus.Publish(new HandCardsDisplayChangedEvent
        {
            Player = domainOwner,
            HandCards = playerCards.HandCards
        });
        ShowFirstCardOfHand();
    }

    /// <summary>
    /// The list keeps its position while closed, in a game the other player's: a hand opens at its first card.
    /// </summary>
    protected void ShowFirstCardOfHand()
    {
        if (handScreen.TryGetComponent<ScrollRect>(out var handList)) handList.horizontalNormalizedPosition = 0f;
    }

    /// <summary>
    /// Hides the hand cards display.
    /// </summary>
    private void HideHand()
    {
        miniMenuCard.SetActive(false);
        detailCardPanel.SetActive(false);
        handScreen.SetActive(false);
        backgroundInformation.SetActive(true);
        buttonText.SetText(_localizationService.GetLocalizedValue(LocalizationKeys.BUTTON_HAND));
    }
}