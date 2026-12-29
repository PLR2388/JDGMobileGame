using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Cards.ContreCards
{
    /// <summary>
    /// Tap-to-select / long-press-to-preview interaction for a single card slot in the Contre
    /// reaction picker (<see cref="ContreCardPickerPresenter"/>). Attached directly to the card's
    /// root GameObject (the one carrying <see cref="CardDisplay"/> and its Image), replacing the
    /// separate "Choisir" button that used to sit under each card: a short tap selects the card,
    /// a press held past <see cref="longPressThreshold"/> shows an enlarged preview instead of
    /// selecting, and releasing dismisses that preview without selecting the card.
    ///
    /// Also implements the drag-handler interfaces (<see cref="IBeginDragHandler"/>,
    /// <see cref="IDragHandler"/>, <see cref="IEndDragHandler"/>,
    /// <see cref="IInitializePotentialDragHandler"/>) purely so the horizontal
    /// <see cref="ScrollRect"/> this card sits inside keeps working. Without them, Unity's
    /// PointerInputModule resolves `pointerPress` (this card, since it has
    /// IPointerDownHandler/IPointerUpHandler) and `pointerDrag` (bubbled up to the ScrollRect,
    /// the nearest ancestor with IDragHandler) to two *different* GameObjects. The moment a swipe
    /// crosses the drag threshold, ProcessDrag sees pointerPress != pointerDrag and auto-fires
    /// OnPointerUp on this card - which used to unconditionally select the card and close the
    /// picker mid-swipe, making the scroll strip effectively unusable. Implementing IDragHandler
    /// here makes this card itself the drag target (pointerPress == pointerDrag, so that early
    /// auto pointer-up never fires), and each handler just forwards straight to the ScrollRect
    /// found on an ancestor so the scroll behaves exactly as if this component didn't exist.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class ContreCardPickerCardInteraction : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IInitializePotentialDragHandler
    {
        [SerializeField] private float longPressThreshold = 0.35f;

        private System.Action _onTapSelected;
        private System.Action _onLongPressStart;
        private System.Action _onLongPressEnd;

        private Coroutine _longPressRoutine;
        private bool _longPressTriggered;
        private bool _dragInProgress;
        private ScrollRect _ancestorScrollRect;

        private void Awake()
        {
            _ancestorScrollRect = GetComponentInParent<ScrollRect>();
        }

        /// <summary>
        /// Wires the three callbacks this slot needs. Must be called right after the component is
        /// added (the presenter does this once per spawned card, replacing what used to be a
        /// Button.onClick.AddListener call).
        /// </summary>
        public void Configure(System.Action onTapSelected, System.Action onLongPressStart, System.Action onLongPressEnd)
        {
            _onTapSelected = onTapSelected;
            _onLongPressStart = onLongPressStart;
            _onLongPressEnd = onLongPressEnd;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _longPressTriggered = false;
            _dragInProgress = false;
            if (_longPressRoutine != null)
            {
                StopCoroutine(_longPressRoutine);
            }
            _longPressRoutine = StartCoroutine(WatchForLongPress());
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_longPressRoutine != null)
            {
                StopCoroutine(_longPressRoutine);
                _longPressRoutine = null;
            }

            // A horizontal swipe was in progress: this was a scroll gesture, not a tap or a
            // long-press, so don't select the card or dismiss any zoom preview.
            if (_dragInProgress)
            {
                _dragInProgress = false;
                _longPressTriggered = false;
                return;
            }

            if (_longPressTriggered)
            {
                _onLongPressEnd?.Invoke();
            }
            else
            {
                _onTapSelected?.Invoke();
            }
            _longPressTriggered = false;
        }

        /// <summary>Forwarded to the ancestor ScrollRect so drag-to-scroll keeps working.</summary>
        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            _ancestorScrollRect?.OnInitializePotentialDrag(eventData);
        }

        /// <summary>
        /// A real drag/swipe just started: cancel the long-press timer (it's not a press-and-hold
        /// anymore) and forward to the ScrollRect so it can begin scrolling.
        /// </summary>
        public void OnBeginDrag(PointerEventData eventData)
        {
            _dragInProgress = true;
            if (_longPressTriggered) _onLongPressEnd?.Invoke(); // the release of a swipe does not close the large card
            _longPressTriggered = false;
            if (_longPressRoutine != null)
            {
                StopCoroutine(_longPressRoutine);
                _longPressRoutine = null;
            }
            _ancestorScrollRect?.OnBeginDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            _ancestorScrollRect?.OnDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _ancestorScrollRect?.OnEndDrag(eventData);
        }

        private IEnumerator WatchForLongPress()
        {
            yield return new WaitForSeconds(longPressThreshold);
            _longPressTriggered = true;
            _onLongPressStart?.Invoke();
        }

        private void OnDisable()
        {
            if (_longPressRoutine != null)
            {
                StopCoroutine(_longPressRoutine);
                _longPressRoutine = null;
            }
            _longPressTriggered = false;
            _dragInProgress = false;
        }
    }
}
