using JDG.Application.Cards;
using JDG.Application.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JDG.Presentation.Presenters
{
    /// <summary>
    /// Presenter for displaying cards in a large view (MVP pattern).
    /// Replaces UIManager's large card display responsibility.
    /// Part of Phase 5 - UIManager decomposition.
    /// Phase 39: Updated to use IInGameCard + ICardVisualService for migration to JDG.Presentation.
    /// Phase 43: Migrated to JDG.Presentation - removed legacy fallback.
    /// </summary>
    public class CardDisplayPresenter
    {
        private const float NoteHeight = 90f;

        private readonly GameObject _bigImageCard;
        private readonly Image _bigImageCardImage;
        private readonly ICardVisualService _cardVisualService;
        private TextMeshProUGUI _note;

        /// <summary>
        /// Creates a new CardDisplayPresenter with dependency injection.
        /// Phase 43: ICardVisualService is now required (legacy fallback removed).
        /// </summary>
        /// <param name="bigImageCard">The GameObject for displaying the card</param>
        /// <param name="cardVisualService">Service for resolving card visuals (required)</param>
        public CardDisplayPresenter(GameObject bigImageCard, ICardVisualService cardVisualService)
        {
            _bigImageCard = bigImageCard;
            _cardVisualService = cardVisualService;
            if (_bigImageCard != null)
            {
                _bigImageCardImage = _bigImageCard.GetComponent<Image>();
            }
        }

        /// <summary>
        /// Displays the given card in the large card viewer.
        /// Phase 43: Uses ICardVisualService exclusively for material resolution.
        /// </summary>
        /// <param name="card">Card to be displayed.</param>
        /// <param name="note">Written over the picture; null writes nothing.</param>
        public void ShowCard(IInGameCard card, string note = null)
        {
            if (_bigImageCard == null || _bigImageCardImage == null || card == null)
                return;

            _bigImageCard.SetActive(true);

            // Get material via service
            var material = _cardVisualService?.GetMaterial(card) as Material;
            if (material != null)
            {
                _bigImageCardImage.material = material;
            }

            if (note != null && _note == null) _note = CreateNote();
            if (_note == null) return;

            _note.text = note;
            _note.transform.parent.gameObject.SetActive(note != null);
            if (note == null) return;

            // The band is as high as its lines
            var band = (RectTransform)_note.transform.parent;
            var written = _note.GetPreferredValues(note, band.sizeDelta.x, float.PositiveInfinity).y;
            band.sizeDelta = new Vector2(band.sizeDelta.x, Mathf.Max(NoteHeight, written + NoteHeight * 0.3f));
        }

        private TextMeshProUGUI CreateNote()
        {
            var picture = (RectTransform)_bigImageCard.transform;
            var band = CreateChild("Note", picture);
            // The picture is stretched by its scale: the band undoes it, or its letters would be stretched too
            var scale = picture.localScale;
            band.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f);
            band.anchorMin = band.anchorMax = new Vector2(0.5f, 0.5f);
            band.sizeDelta = new Vector2(picture.rect.width * scale.x, NoteHeight);
            band.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.8f);

            var text = CreateChild("Text", band).gameObject.AddComponent<TextMeshProUGUI>();
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.sizeDelta = Vector2.zero;
            text.fontSize = NoteHeight * 0.6f;
            text.alignment = TextAlignmentOptions.Center;
            return text;
        }

        private static RectTransform CreateChild(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        /// <summary>
        /// Hides the large card viewer.
        /// </summary>
        public void HideCard()
        {
            if (_bigImageCard != null)
            {
                _bigImageCard.SetActive(false);
            }
        }
    }
}
