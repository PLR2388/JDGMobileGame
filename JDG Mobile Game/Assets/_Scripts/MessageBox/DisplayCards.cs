using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Cards;
using JDG.Infrastructure.Cards;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using JDG.Application.Services;

/// <summary>
/// Phase 9: Removed CardPoolManager singleton dependency via DI.
/// Phase 41: Migrated to clean JDG.Application.Services.ICardSelectionService.
/// Phase 91: Converted from StaticInstance<T> to regular MonoBehaviour.
/// All dependencies are injected via VContainer.
/// Phase 143: Added CardToHighlight for tutorial attack flow.
/// </summary>
public class DisplayCards : MonoBehaviour
{
    private readonly ObservableCollection<InGameCard> _cardsList = new ObservableCollection<InGameCard>();
    private readonly List<GameObject> associatedGameObject = new List<GameObject>();

    // Phase 9 & 41: Injected dependencies
    private ICardPoolService _cardPoolService;
    private ICardSelectionService _cardSelectionService;

    /// <summary>
    /// Phase 143: Card name to highlight in the selector for tutorial.
    /// Set before showing the selector, cleared after selection.
    /// </summary>
    public static string CardToHighlight { get; set; }

    /// <summary>
    /// Sets the list of cards to be displayed and triggers the card display.
    /// </summary>
    public List<InGameCard> CardsList
    {
        set
        {
            _cardsList.Clear();
            foreach (var card in value)
            {
                _cardsList.Add(card);
            }
            DisplayNewCards(_cardsList);
        }
    }

    /// <summary>
    /// VContainer method injection for dependencies.
    /// Phase 9: Inject services instead of using singletons.
    /// Phase 41: Migrated to clean JDG.Application.Services.ICardSelectionService.
    /// </summary>
    [Inject]
    public void Construct(ICardPoolService cardPoolService, ICardSelectionService cardSelectionService)
    {
        _cardPoolService = cardPoolService;
        _cardSelectionService = cardSelectionService;
    }

    /// <summary>
    /// Sets up event listener on start.
    /// </summary>
    private void Start()
    {
        _cardsList.CollectionChanged += CardList_CollectionChanged;
    }

    /// <summary>
    /// Reverts all changes and cleans up before destruction.
    /// </summary>
    private void OnDestroy()
    {
        ReleaseCards();
        _cardsList.CollectionChanged -= CardList_CollectionChanged;
    }

    /// <summary>
    /// Phase 167: Gives every card object of this window back to the pool. Must run before the window is
    /// destroyed, otherwise Unity destroys the card objects with their parent. A second call does nothing.
    /// </summary>
    public void ReleaseCards()
    {
        // The pool goes with its scene, and the cards of the window with them
        var holder = gameObject.scene.isLoaded ? _cardPoolService?.CardPoolHolder : null;
        foreach (var cardGameObject in associatedGameObject)
        {
            if (cardGameObject == null) continue;

            // Phase 9: Use injected service instead of CardPoolManager.Instance
            if (holder != null)
            {
                cardGameObject.transform.SetParent(holder, false);
            }

            // Phase 9: Use injected service instead of CardSelectionManager.Instance
            _cardSelectionService?.UnselectCard(cardGameObject.GetComponent<CardDisplay>().InGameCard);

            cardGameObject.SetActive(false);
        }
        associatedGameObject.Clear();
    }

    /// <summary>
    /// Displays new cards from the given list.
    /// Phase 140: Added tracing for debugging missing card display.
    /// </summary>
    /// <param name="newItems">List of new cards to be displayed.</param>
    private void DisplayNewCards(IList newItems)
    {
#if UNITY_EDITOR
        Debug.Log($"DisplayCards.DisplayNewCards() - START, count: {newItems?.Count ?? -1}");
#endif
        foreach (var card in newItems)
        {
            var inGameCard = card as InGameCard;
#if UNITY_EDITOR
            Debug.Log($"DisplayCards.DisplayNewCards() - Card: {inGameCard?.Title ?? "NULL"}, Type: {card?.GetType().FullName ?? "NULL"}");
#endif

            // Phase 9: Use injected service instead of CardPoolManager.Instance
            var newCardObject = _cardPoolService?.GetPooledObject(inGameCard);
#if UNITY_EDITOR
            Debug.Log($"DisplayCards.DisplayNewCards() - GetPooledObject returned: {(newCardObject != null ? "FOUND" : "NULL")}");
#endif

            if (newCardObject != null)
            {
                newCardObject.transform.SetParent(transform, false);
                newCardObject.SetActive(true);
                associatedGameObject.Add(newCardObject);
#if UNITY_EDITOR
                Debug.Log($"DisplayCards.DisplayNewCards() - Card displayed successfully: {inGameCard?.Title}");
#endif
            }
            else
            {
                Debug.LogWarning($"DisplayCards.DisplayNewCards() - Card NOT in pool! Cannot display: {inGameCard?.Title ?? "NULL"}");
            }
        }
        UpdateRectSize();
    }

    /// <summary>
    /// Handles changes to the card collection.
    /// </summary>
    private void CardList_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                DisplayNewCards(e.NewItems);
                break;
            case NotifyCollectionChangedAction.Move:
                break;
            case NotifyCollectionChangedAction.Remove:
                HideCard(e.OldItems);
                break;
            case NotifyCollectionChangedAction.Replace:
                break;
            case NotifyCollectionChangedAction.Reset:
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
        UpdateRectSize();
    }
    
    /// <summary>
    /// Hides the specified cards.
    /// </summary>
    /// <param name="e">List of cards to be hidden.</param>
    private void HideCard(IList e)
    {
        foreach (var card in e)
        {
            // Phase 9: Use injected service instead of CardPoolManager.Instance
            _cardPoolService?.GetPooledObject(card as InGameCard)?.SetActive(false);
        }
    }

    /// <summary>
    /// Updates the size of the card display area based on the number of cards.
    /// </summary>
    private void UpdateRectSize()
    {
        var rectTransform = GetComponent<RectTransform>();
        var grid = GetComponent<GridLayoutGroup>();
        // The very width of the row: the window centres a list narrower than itself, and a longer one ends at its last card
        rectTransform.sizeDelta = new Vector2((grid.cellSize.x + grid.spacing.x) * _cardsList.Count - grid.spacing.x, rectTransform.sizeDelta.y);
    }
}