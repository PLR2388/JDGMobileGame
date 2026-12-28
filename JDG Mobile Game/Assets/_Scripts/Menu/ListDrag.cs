using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Tells what a finger does to the list it drags. It handles the drag alone: a press it handled would no longer be a click
/// for the cards of the list. Add it after the ScrollRect, which then has already moved the list when Moved is told.
/// </summary>
public sealed class ListDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public event System.Action Began;
    public event System.Action Moved;
    public event System.Action Ended;

    public void OnBeginDrag(PointerEventData eventData) => Began?.Invoke();

    public void OnDrag(PointerEventData eventData) => Moved?.Invoke();

    public void OnEndDrag(PointerEventData eventData) => Ended?.Invoke();
}
