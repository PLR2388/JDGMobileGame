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
    public sealed class CardListSnap : MonoBehaviour, IBeginDragHandler, IEndDragHandler
    {
        private const float Seconds = 0.15f;

        private ScrollRect _scroll;
        private Coroutine _move;

        private void Awake()
        {
            _scroll = GetComponent<ScrollRect>();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_move == null)
                return;
            StopCoroutine(_move);
            _move = null;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            var content = _scroll.content;
            if (content == null || content.childCount < 2)
                return;

            var view = (RectTransform)(_scroll.viewport != null ? _scroll.viewport : transform);
            var range = content.rect.width - view.rect.width;
            var pitch = Mathf.Abs(content.GetChild(1).localPosition.x - content.GetChild(0).localPosition.x);
            if (range <= 0f || pitch <= 0f)
                return;

            var velocity = _scroll.inertia ? _scroll.velocity.x : 0f;
            var target = CardListSnapping.Target(_scroll.horizontalNormalizedPosition, velocity, _scroll.decelerationRate, range, pitch);
            _move = StartCoroutine(MoveTo(target));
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
    }
}
