using System.Collections.Generic;
using System.Linq;
using Cards;
using JDG.Application;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Infrastructure.Cards;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Implementation of IRaycastService.
/// Performs raycasting to detect card interactions using Unity's physics system.
///
/// Note: This service is in the default assembly because it depends on legacy types
/// (InGameCard, PhysicalCardDisplay). It will be moved to JDG.Infrastructure once
/// legacy card types are migrated to the Domain layer.
///
/// Part of Phase 1 migration - replaces CardRaycastManager singleton with DI.
/// Phase 166: Returns IInGameCard interface. InGameCard already implements IInGameCard.
/// </summary>
public class RaycastService : IRaycastService
{
    private readonly IInputService _inputService;
    private readonly IEventBus _eventBus;
    private readonly Camera _mainCamera;

    public RaycastService(IInputService inputService, IEventBus eventBus)
    {
        _inputService = inputService;
        _eventBus = eventBus;
        _mainCamera = Camera.main;

        if (_mainCamera == null)
        {
            Debug.LogError("RaycastService: Main camera is not set in the scene.");
        }
    }

    /// <summary>
    /// Retrieves the face-up card under the user's current touch or click position.
    /// </summary>
    /// <returns>The IInGameCard being touched or null if no face-up card is detected.</returns>
    [CanBeNull]
    public IInGameCard GetTouchedCard()
    {
        if (_mainCamera == null)
        {
            Debug.LogWarning("RaycastService: Cannot raycast without a main camera.");
            return null;
        }

        var touchPosition = GetTouchPosition();
        if (touchPosition == null) return null;

        var card = CardsUnder(touchPosition.Value).FirstOrDefault();
        return card == null ? null : card.Card;
    }

    /// <summary>
    /// Retrieves the face-up card that the player sees under the touch.
    /// </summary>
    [CanBeNull]
    public IInGameCard GetTouchedVisibleCard()
    {
        var touchPosition = GetTouchPosition();
        if (_mainCamera == null || touchPosition == null || IsTouchOverUI()) return null;

        var card = CardsUnder(touchPosition.Value).FirstOrDefault();
        return card == null ? null : card.Card;
    }

    /// <summary>
    /// Retrieves the face-down card under the touch: the top of a deck or of a yellow bin.
    /// </summary>
    [CanBeNull]
    public IInGameCard GetTouchedFaceDownCard()
    {
        var touchPosition = GetTouchPosition();
        if (_mainCamera == null || touchPosition == null) return null;

        var card = DisplaysUnder(touchPosition.Value).FirstOrDefault(display => display.IsFaceHidden);
        return card == null ? null : card.Card;
    }

    public bool IsTouchOverUI() => GetTouchPosition() is { } touchPosition && IsOverUI(touchPosition);

    /// <summary>
    /// The hand and the windows do not switch off the touches of the board behind them.
    /// </summary>
    public static bool IsOverUI(Vector3 screenPosition)
    {
        var eventSystem = EventSystem.current;
        if (eventSystem == null) return false;

        var hits = new List<RaycastResult>();
        eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = screenPosition }, hits);
        return hits.Count > 0;
    }

    /// <summary>
    /// The face-up cards under a point of the screen, the one drawn above the others first. Overlapping cards lie at the
    /// same height: a single raycast would return any of them. The face-down cards of a deck or a yellow bin are left out:
    /// the ray crosses the whole pile.
    /// </summary>
    private IEnumerable<PhysicalCardDisplay> CardsUnder(Vector3 screenPosition) =>
        DisplaysUnder(screenPosition)
            .Where(display => !display.IsFaceHidden)
            .OrderByDescending(display => display.SortingOrder);

    /// <summary>All the cards under a point of the screen, the nearest first.</summary>
    private IEnumerable<PhysicalCardDisplay> DisplaysUnder(Vector3 screenPosition) =>
        Physics.RaycastAll(_mainCamera.ScreenPointToRay(screenPosition))
            .OrderBy(hit => hit.distance)
            .Select(hit => hit.transform.GetComponent<PhysicalCardDisplay>())
            .Where(display => display != null);

    private Vector3? GetTouchPosition()
    {
        var domainPosition = _inputService.GetCurrentTouchPosition();
        if (domainPosition == null) return null;

        // Convert domain Vector2 to Unity Vector3
        return new Vector3(domainPosition.Value.X, domainPosition.Value.Y, 0);
    }
}
