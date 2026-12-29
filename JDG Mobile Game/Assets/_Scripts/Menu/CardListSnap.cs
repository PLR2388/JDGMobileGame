using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Menu
{
    /// <summary>
    /// The list of the card choice comes to rest on a card, as a thumb that lets go near one would want: the
    /// card the list would reach by its own inertia, whatever the frame rate that decides how far inertia goes.
    /// Without it a card of the list stops a few hundredths of the screen off from one swipe to the next, and
    /// the error adds up: after a dozen swipes the card before the first one shows at the edge of the screen.
    /// shortcut: content and viewport are taken at the same scale, as they are on this canvas; measure them in
    /// world units if the list is ever scaled.
    /// </summary>
    public sealed class CardListSnap : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IEndDragHandler
    {
        private const float Seconds = 0.15f;

        private ScrollRect _scroll;
        private Coroutine _move;
        private float _target;
        private float _restBeforeTheFinger;
        private float _fingerDownAt;

        private void Awake()
        {
            _scroll = GetComponent<ScrollRect>();
        }

        // The list opens at its first card, not where the last visit left it
        private void OnEnable() => GoToStart();

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            _restBeforeTheFinger = _move != null ? _target : _scroll.horizontalNormalizedPosition;
            _fingerDownAt = Time.unscaledTime;
            StartCoroutine(FlickWithoutADrag(eventData));
        }

        /// <summary>
        /// A finger that moves and leaves between two frames begins no drag, and only its press is told: its last place is
        /// read when the event system lets it go.
        /// </summary>
        private IEnumerator FlickWithoutADrag(PointerEventData finger)
        {
            while (finger.pointerDrag == gameObject && !finger.dragging) yield return null;
            if (finger.dragging || finger.position == finger.pressPosition) yield break;

            StopMove();
            ComeToRest(finger, _restBeforeTheFinger, 0f);
        }

        public void OnBeginDrag(PointerEventData eventData) => StopMove();

        /// <summary>Puts the list at its first card, even while it still moves after a swipe.</summary>
        public void GoToStart()
        {
            StopMove();
            _scroll.StopMovement();
            _scroll.horizontalNormalizedPosition = 0f;
        }

        private void StopMove()
        {
            if (_move == null)
                return;
            StopCoroutine(_move);
            _move = null;
        }

        public void OnEndDrag(PointerEventData eventData) =>
            ComeToRest(eventData, _scroll.horizontalNormalizedPosition, _scroll.inertia ? _scroll.velocity.x : 0f);

        private void ComeToRest(PointerEventData eventData, float position, float velocity)
        {
            var content = _scroll.content;
            if (content == null || content.childCount < 2)
                return;

            var view = (RectTransform)(_scroll.viewport != null ? _scroll.viewport : transform);
            var range = content.rect.width - view.rect.width;
            var pitch = Mathf.Abs(content.GetChild(1).localPosition.x - content.GetChild(0).localPosition.x);
            if (range <= 0f || pitch <= 0f)
                return;

            var target = CardListSnapping.Target(position, velocity, _scroll.decelerationRate, range, pitch);
            var finger = (eventData.position.x - eventData.pressPosition.x) / content.lossyScale.x;
            _target = CardListSnapping.AfterFlick(_restBeforeTheFinger, target, finger, Time.unscaledTime - _fingerDownAt, range, pitch);
            _move = StartCoroutine(MoveTo(_target));
        }

        private IEnumerator MoveTo(float target)
        {
            var from = _scroll.horizontalNormalizedPosition;
            for (var elapsed = 0f; elapsed < Seconds; elapsed += Time.unscaledDeltaTime)
            {
                _scroll.StopMovement();
                _scroll.horizontalNormalizedPosition = Mathf.Lerp(from, target, elapsed / Seconds);
                yield return null;
            }

            _scroll.StopMovement();
            _scroll.horizontalNormalizedPosition = target;
            _move = null;
        }
    }

    public static class CardListSnapping
    {
        /// <summary>
        /// The normalized position (0 to 1) of the card nearest to where the list stops if left alone.
        /// <paramref name="velocity"/> is that of the content in units per second (negative: it goes left),
        /// <paramref name="range"/> the length the list can scroll and <paramref name="pitch"/> the distance between two cards.
        /// </summary>
        public static float Target(float normalized, float velocity, float decelerationRate, float range, float pitch)
        {
            // inertia carries on for velocity / ln(rate) before it stops: the content goes left when velocity < 0
            var carry = decelerationRate > 0f && decelerationRate < 1f ? velocity / Mathf.Log(decelerationRate) : 0f;
            var stops = normalized * range + carry;
            var card = Mathf.Round(stops / pitch) * pitch;
            // the end of the list is a resting place too: the last card is whole there
            return range - stops < Mathf.Abs(stops - card) ? 1f : Mathf.Clamp01(card / range);
        }

        private const float FlickSeconds = 0.3f;
        private const float FlickShareOfACard = 0.1f; // less is a tap that slips

        /// <summary>
        /// A quick flick turns at least one card, the way the finger went. The list alone cannot tell: it moves only from the second frame of a drag, and
        /// after a few frames its velocity is far under that of the finger.
        /// <paramref name="finger"/> is how far the finger went, in the units of the list (negative: to the left).
        /// </summary>
        public static float AfterFlick(float start, float target, float finger, float seconds, float range, float pitch)
        {
            var card = Target(start, 0f, 0f, range, pitch);
            if (seconds > FlickSeconds || Mathf.Abs(finger) < FlickShareOfACard * pitch) return target;

            var next = Target(Mathf.Clamp01(card - Mathf.Sign(finger) * pitch / range), 0f, 0f, range, pitch);
            return finger < 0f ? Mathf.Max(target, next) : Mathf.Min(target, next);
        }
    }
}
