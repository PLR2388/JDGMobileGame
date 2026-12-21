using System;
using System.Collections.Generic;
using System.Linq;
using Cards;
using JDG.Infrastructure.Cards;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using VContainer;
using JDG.Application;
using JDG.Application.Services;
using JDG.Domain.Events;

/// <summary>
/// Displays card selector dialogs for card selection.
/// Phase 9: Removed CardSelectionManager singleton dependency via DI.
/// Phase 41: Migrated to clean ICardSelectionService with EventBus.
/// Phase 52: Marked obsolete - use IDialogService via dependency injection instead.
/// Phase 94: Removed StaticInstance inheritance - now a regular MonoBehaviour.
/// Phase 121: Removed static NumberedCardEvent - now published via EventBus.
/// Phase 138: Added IObjectResolver to inject dynamically instantiated DisplayCards.
/// </summary>
public class CardSelector : MonoBehaviour, IMessageBoxBaseComponent
{
    #region Fields and Properties

    [SerializeField] private GameObject prefab;

    private bool displayNumberOnCard = false;

    // Phase 41: Migrated to clean ICardSelectionService with EventBus
    private ICardSelectionService _cardSelectionService;
    private IEventBus _eventBus;
    private IDisposable _selectionChangedSubscription;

    // Phase 138: Container reference for injecting dynamically instantiated components
    private VContainer.IObjectResolver _container;

    #endregion

    /// <summary>
    /// VContainer method injection for dependencies.
    /// Phase 9: Inject ICardSelectionService instead of using singleton.
    /// Phase 41: Migrated to clean JDG.Application.Services.ICardSelectionService.
    /// Phase 138: Added IObjectResolver for injecting dynamically instantiated DisplayCards.
    /// Phase 146: Moved EventBus subscription here from Start() to avoid race conditions.
    /// Phase 156: Added null checks to fail early if DI is not properly configured.
    /// </summary>
    [Inject]
    public void Construct(ICardSelectionService cardSelectionService, IEventBus eventBus, VContainer.IObjectResolver container)
    {
        _cardSelectionService = cardSelectionService ?? throw new ArgumentNullException(
            nameof(cardSelectionService), "CardSelector requires ICardSelectionService");
        _eventBus = eventBus ?? throw new ArgumentNullException(
            nameof(eventBus), "CardSelector requires IEventBus for event subscriptions");
        _container = container ?? throw new ArgumentNullException(
            nameof(container), "CardSelector requires IObjectResolver for injecting dynamically created components");

        // Phase 146: Subscribe immediately in Construct() to avoid missing events between
        // VContainer injection and Unity's Start() callback.
        _selectionChangedSubscription = _eventBus.Subscribe<CardSelectionChangedEvent>(OnSelectionChangedEvent);
    }

    #region Unity Callbacks

    /// <summary>
    /// EventBus handler for selection changed.
    /// Phase 41: Replaces UnityEvent SelectionChanged listener.
    /// </summary>
    private void OnSelectionChangedEvent(CardSelectionChangedEvent evt)
    {
        SelectionChanged();
    }

    #endregion

    #region Private Methods

    private void SelectionChanged()
    {
        InvokeNumberedEventIfRequired();
    }

    /// <summary>
    /// If the display number on card feature is enabled, it publishes CardNumberedEvent
    /// for each card in the list with its corresponding order.
    /// Phase 41: Cast from object to InGameCard for clean interface.
    /// Phase 121: Changed from static UnityEvent.Invoke to EventBus.Publish.
    /// </summary>
    private void InvokeNumberedEventIfRequired()
    {
        if (displayNumberOnCard)
        {
            var selectedCards = _cardSelectionService.SelectedCards;
            for (var i = 0; i < selectedCards.Count; i++)
            {
                if (selectedCards[i] is InGameCard card)
                {
                    _eventBus?.Publish(new CardNumberedEvent { Card = card, Number = i + 1 });
                }
            }
        }
    }

    /// <summary>
    /// Returns the "DescriptionText" GameObject child of the provided parent GameObject.
    /// </summary>
    private GameObject GetDescriptionTextGameObject(GameObject parent)
    {
        var descriptionTextTransform = parent.transform.GetChild(0).Find("DescriptionText");
        return descriptionTextTransform.gameObject;
    }

    /// <summary>
    /// Returns the child GameObject of the provided parent GameObject by name.
    /// </summary>
    private GameObject GetChildGameObject(GameObject parent, string childName)
    {
        return parent.transform.GetChild(0).Find(childName)?.gameObject;
    }

    /// <summary>
    /// Returns the Button component of a child GameObject by name from the provided parent GameObject.
    /// </summary>
    private Button GetButton(GameObject parent, string childName)
    {
        var buttonTransform = parent.transform.GetChild(0).Find(childName);
        return buttonTransform.GetComponent<Button>();
    }


    /// <summary>
    /// Returns the DisplayCards component of the "Container" child GameObject from the provided parent GameObject.
    /// </summary>
    private DisplayCards GetDisplayCards(GameObject parent)
    {
        var containerTransform = parent.transform.GetChild(0).GetChild(0).Find("Container");
        return containerTransform.GetComponent<DisplayCards>();
    }

    /// <summary>
    /// Phase 167: Gives the window's card objects back to the pool, then destroys the window.
    /// Destroying first would destroy the pooled card objects with it.
    /// </summary>
    private void CloseWindow(GameObject window)
    {
        // The tutorial keeps the window of the release 2.1.1 (its play-through pins the fault that a card of a closed
        // window cannot be chosen again).
        if (!TutorialScene.IsActive) GetDisplayCards(window)?.ReleaseCards();
        Destroy(window);
    }

    /// <summary>
    /// Configures the provided button to invoke the specified action and optionally destroy the provided GameObject.
    /// </summary>
    private void ConfigureButton(Button button, UnityAction action, GameObject gameObjectToDestroy)
    {
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() =>
        {
            action?.Invoke();
            if (gameObjectToDestroy != null)
                CloseWindow(gameObjectToDestroy);
        });
    }

    /// <summary>
    /// Configures the OK, Positive, and Negative buttons for the card selector.
    /// Phase 41: Cast from object to InGameCard for clean interface.
    /// </summary>
    private void ConfigureButtons(GameObject newGameObject, UIConfig config, CardSelectorConfig cardSelectorConfig)
    {
        var okBtn = GetButton(newGameObject, "OkButton");
        var positiveBtn = GetButton(newGameObject, "PositiveButton");
        var negativeBtn = GetButton(newGameObject, "NegativeButton");

        UnityAction okAction = () =>
        {
            var selectedCards = _cardSelectionService.SelectedCards;
            var singleCard = selectedCards.Count > 0
                ? selectedCards[0] as InGameCard
                : null;
            var multipleCards = selectedCards.OfType<InGameCard>().ToList();
            cardSelectorConfig?.OkActions.SingleAction?.Invoke(singleCard);
            cardSelectorConfig?.OkActions.MultipleAction?.Invoke(multipleCards);
            switch (cardSelectorConfig?.NumberCardSelection)
            {
                case 1:
                {
                    DestroyGameObjectSingleCard(newGameObject);
                    break;
                }
                case 0:
                    CloseWindow(newGameObject);
                    break;
                default:
                {
                    DestroyGameObjectMultipleSelectedCards(newGameObject, cardSelectorConfig);
                    break;
                }
            }
        };
        ConfigureButton(okBtn, okAction, null);

        UnityAction positiveAction = () =>
        {
            var selectedCards = _cardSelectionService.SelectedCards;
            var singleCard = selectedCards.Count > 0
                ? selectedCards[0] as InGameCard
                : null;
            var multipleCards = selectedCards.OfType<InGameCard>().ToList();
            cardSelectorConfig?.PositiveActions.SingleAction?.Invoke(singleCard);
            cardSelectorConfig?.PositiveActions.MultipleAction?.Invoke(multipleCards);
            if (cardSelectorConfig?.NumberCardSelection == 1)
            {
                DestroyGameObjectSingleCard(newGameObject);
            }
            else
            {
                DestroyGameObjectMultipleSelectedCards(newGameObject, cardSelectorConfig);
            }
        };
        ConfigureButton(positiveBtn, positiveAction, null);
        ConfigureButton(negativeBtn, config.NegativeAction, newGameObject);
    }

    /// <summary>
    /// Destroys the provided GameObject if a single card is selected.
    /// </summary>
    private void DestroyGameObjectSingleCard(GameObject newGameObject)
    {
        if (_cardSelectionService.SelectedCards.Count > 0)
        {
            _cardSelectionService.ClearSelection();
            CloseWindow(newGameObject);
        }
    }

    /// <summary>
    /// Destroys the provided GameObject if the count of multiple selected cards matches the specified configuration.
    /// </summary>
    private void DestroyGameObjectMultipleSelectedCards(GameObject newGameObject, CardSelectorConfig cardSelectorConfig)
    {
        if (_cardSelectionService.SelectedCards.Count == cardSelectorConfig?.NumberCardSelection)
        {
            _cardSelectionService.ClearSelection();
            CloseWindow(newGameObject);
        }
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// Configures and sets values for the card selector using the provided UIConfig.
    /// </summary>
    public void SetNewValueGameObject(GameObject newGameObject, UIConfig config)
    {
        this.SetValueGameObject(newGameObject, config);
        var cardSelectorConfig = config as CardSelectorConfig;

        GetChildGameObject(newGameObject, "Cards").SetActive(true);
        var description = GetDescriptionTextGameObject(newGameObject);
        description.SetActive(false);
        // F64: the window shows no description; its hidden DescriptionText carries the title, so the title of a
        // window can be read from its DescriptionText as the one of a message box (and not stay "New Text")
        if (description.TryGetComponent<TMPro.TMP_Text>(out var descriptionText))
            descriptionText.text = cardSelectorConfig?.Title;

        var displayCardsScript = GetDisplayCards(newGameObject);
        displayCardsScript.CardsList = cardSelectorConfig?.Cards;

        displayNumberOnCard = cardSelectorConfig?.ShowOrder == true;
        _cardSelectionService.MultipleSelectionLimit = cardSelectorConfig?.NumberCardSelection ?? 0;
        _cardSelectionService.MultipleCardSelection = cardSelectorConfig?.NumberCardSelection > 1;

        ConfigureButtons(newGameObject, config, cardSelectorConfig);
    }

    /// <summary>
    /// Creates and initializes a new card selection instance on the provided canvas using the specified configuration.
    /// Phase 138: Injects DisplayCards component after instantiation to fix DI for dynamically created prefabs.
    /// </summary>
    public void CreateCardSelection(Transform canvas, CardSelectorConfig config)
    {
        var message = Instantiate(prefab);
        message.SetActive(true);
        message.transform.SetParent(canvas);

        // Phase 138: Inject DisplayCards component that was dynamically instantiated
        // This fixes the issue where DisplayCards._cardPoolService was null because
        // VContainer only injects scene objects at startup, not runtime instantiated prefabs.
        var displayCardsScript = GetDisplayCards(message);
        if (displayCardsScript != null && _container != null)
        {
            _container.Inject(displayCardsScript);
        }

        SetNewValueGameObject(message, config);
    }

    /// <summary>
    /// Cleanup and dispose of EventBus subscriptions.
    /// Phase 41: Added disposal for EventBus subscription.
    /// </summary>
    private void OnDestroy()
    {
        _selectionChangedSubscription?.Dispose();
    }

    #endregion
}