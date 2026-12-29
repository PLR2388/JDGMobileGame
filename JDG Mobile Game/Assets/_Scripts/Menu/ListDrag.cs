using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Tells what a finger does to the list it drags, and makes the list follow a quick flick. It handles the drag alone: a press it
/// handled would no longer be a click for the cards of the list. Add it after the ScrollRect, which then has already moved the
/// list when Moved is told.
/// </summary>
public sealed class ListDrag : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public const float LeastMove = 10f; // less is a tap that slips, not a player who moves the list
    private const float FlickSeconds = 0.3f;

    public event System.Action Began;
    public event System.Action Moved;
    public event System.Action Ended;

    /// <summary>The finger has left and the list goes on by itself to where the finger went.</summary>
    public event System.Action Flicked;

    private ScrollRect _list;
    private float _placeBeforeTheFinger;
    private float _fingerDownAt;
    private int _finger; // the last one that came down: what is remembered of the list is of its press

    private void Awake() => _list = GetComponent<ScrollRect>();

    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        _placeBeforeTheFinger = _list.content.anchoredPosition.x;
        _fingerDownAt = Time.unscaledTime;
        _finger = eventData.pointerId;
        StartCoroutine(FlickWithoutADrag(eventData));
    }

    public void OnBeginDrag(PointerEventData eventData) => Began?.Invoke();

    public void OnDrag(PointerEventData eventData) => Moved?.Invoke();

    public void OnEndDrag(PointerEventData eventData)
    {
        Ended?.Invoke();
        if (eventData.pointerId == _finger && Time.unscaledTime - _fingerDownAt <= FlickSeconds) FollowTheFlick(eventData);
    }

    /// <summary>
    /// A finger that moves and leaves between two frames begins no drag, and only its press is told: its last place is read when
    /// the event system lets it go.
    /// </summary>
    private IEnumerator FlickWithoutADrag(PointerEventData finger)
    {
        while (finger.pointerDrag == gameObject && !finger.dragging) yield return null;
        // as near as this the card under the finger is clicked
        if (finger.dragging || Vector2.Distance(finger.pressPosition, finger.position) <= EventSystem.current.pixelDragThreshold) yield break;

        FollowTheFlick(finger);
    }

    /// <summary>
    /// The list follows a drag only from its second frame, and a flick lasts a few: the way it has not gone when the finger leaves
    /// becomes speed, which its inertia turns into that way.
    /// </summary>
    private void FollowTheFlick(PointerEventData finger)
    {
        var view = _list.viewport != null ? _list.viewport : (RectTransform)_list.transform;
        var range = _list.content.rect.width * _list.content.localScale.x - view.rect.width;
        if (range <= 0f) return;

        var way = (finger.position.x - finger.pressPosition.x) / _list.transform.lossyScale.x;
        var place = _list.content.anchoredPosition.x;
        var firstCard = place + _list.horizontalNormalizedPosition * range;
        var start = Mathf.Clamp(_placeBeforeTheFinger, firstCard - range, firstCard);
        var target = Mathf.Clamp(start + way, firstCard - range, firstCard);
        if (Mathf.Abs(target - start) <= LeastMove || (target - place) * way <= 0f) return;

        // Past its end by any hair, as for seconds after a push, the list is brought back there by its spring, which takes the speed away
        place = Mathf.Clamp(place, firstCard - range + 1f, firstCard - 1f);
        _list.content.anchoredPosition = new Vector2(place, _list.content.anchoredPosition.y);

        var missing = target - place;
        var speed = -missing * Mathf.Log(_list.decelerationRate);
        if (Mathf.Abs(_list.velocity.x) < Mathf.Abs(speed)) _list.velocity = new Vector2(speed, 0f);
        Flicked?.Invoke();
    }
}
