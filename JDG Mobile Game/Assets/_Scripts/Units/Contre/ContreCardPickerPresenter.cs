using System.Collections.Generic;
using System.Linq;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;

namespace Cards.ContreCards
{
    /// <summary>
    /// Dedicated "which Contre card do you want to play?" picker, shown when the waiting player
    /// taps "Répondre" during a reactive Contre window.
    ///
    /// Deliberately does NOT reuse the shared <see cref="IDialogService.ShowCardSelector"/>
    /// popup: that component renders every card at a small fixed size regardless of how few are
    /// shown, and its fixed-height frame doesn't leave room for a full title - both caused a
    /// genuinely unreadable dialog on a real phone (confirmed by screenshot). The waiting player
    /// is choosing between at most 3-4 cards, and needs to actually read what each one does
    /// before choosing - closer to how Hearthstone's Discover or Slay the Spire's card-reward
    /// screen present a small choice set: a few large, fully-readable cards side by side, each
    /// directly tappable to confirm, rather than a cramped scroll strip.
    ///
    /// Reuses the same card-render prefab as the hand tray (<see cref="CardDisplay"/> on
    /// Assets/Prefabs/Card.prefab), just scaled up and laid out for a handful of cards instead
    /// of a full hand.
    /// </summary>
    public class ContreCardPickerPresenter : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private Transform cardsContainer;
        [SerializeField] private GameObject cardPrefab;
        [SerializeField] private Button cancelButton;

        // Canvas units of the game canvas, 2340 wide and about 1000 high at least: 20 + 100 + 20 + cards + 20 + 176 + 20
        private const float Margin = 20f;
        private const float TitleHeight = 100f;
        private const float BackButtonHeight = 176f; // 48 dp on a small phone, 640 dp wide
        private const float BackButtonWidth = 420f;
        private const float BackLabelSize = 44f;

        // Enlarged long-press preview overlay, built lazily on first use and reused afterwards.
        private GameObject _zoomOverlay;
        private CardDisplay _zoomCardDisplay;

        private ILocalizationService _localizationService;
        private IContreReactionWindowService _reactionWindowService;
        private IContreCardZones _contreCardZones;
        private IEventBus _eventBus;
        private IObjectResolver _container;
        private IContreEligibility _eligibility;

        /// <summary>The Contre card played once its player has chosen the cards it acts on. Null in the first step.</summary>
        private IInGameCard _contreToPlay;

        private readonly List<GameObject> _spawnedSlots = new List<GameObject>();
        private float _nextPressAllowedAt;

        [Inject]
        public void Construct(
            ILocalizationService localizationService,
            IContreReactionWindowService reactionWindowService,
            IContreCardZones contreCardZones,
            IEventBus eventBus,
            IObjectResolver container,
            IContreEligibility eligibility = null)
        {
            _eligibility = eligibility;
            _localizationService = localizationService;
            _reactionWindowService = reactionWindowService;
            _contreCardZones = contreCardZones;
            _eventBus = eventBus;
            _container = container;
        }

        private void Start()
        {
            if (cancelButton != null)
            {
                cancelButton.onClick.AddListener(OnCancelClicked);
                var label = cancelButton.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null) ContreReactionPromptPresenter.DrawAsSecondary(cancelButton, label);
            }
            if (panelRoot != null)
            {
                panelRoot.SetActive(false);
            }
        }

        /// <summary>Raised when the player backs out of the picker (Retour).</summary>
        public event System.Action Cancelled;

        private void OnCancelClicked()
        {
            if (Time.unscaledTime < _nextPressAllowedAt) return;

            // From the second step, back to the choice of the Contre card
            if (_contreToPlay != null)
            {
                Hide();
                Show();
                return;
            }

            Hide();
            Cancelled?.Invoke();
        }

        private void OnDestroy()
        {
            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveListener(OnCancelClicked);
            }
            ClearSlots();
            if (_zoomOverlay != null)
            {
                Destroy(_zoomOverlay);
                _zoomOverlay = null;
            }
        }

        /// <summary>
        /// Populates the picker with the waiting player's Contre-type hand cards, or with the invocations that may protect
        /// the attacked one when that is what the window asks, and shows it.
        /// Closes the reactive window entirely if that hand no longer has any (e.g. the card was
        /// discarded by some other effect between the window opening and the player tapping
        /// Répondre) rather than showing an empty picker.
        /// </summary>
        public void Show()
        {
            if (_reactionWindowService == null || !_reactionWindowService.IsOpen) return;
            var waitingPlayer = _reactionWindowService.WaitingPlayer;
            if (waitingPlayer == null) return;

            var trigger = _reactionWindowService.CurrentTrigger;
            var isProtectorChoice = trigger.Kind == ContreTrigger.ProtectorChoice;
            var cards = _reactionWindowService.EligibleCards
                .Where(card => isProtectorChoice || card.Type == CardType.Contre)
                .ToList();

            if (cards.Count == 0)
            {
                _reactionWindowService.Close();
                return;
            }

            if (titleText != null)
            {
                titleText.SetText(isProtectorChoice
                    ? string.Format(_localizationService.GetLocalizedValue(LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_PROTECTOR),
                        ((IInGameCard)trigger.Target).Title)
                    : _localizationService.GetLocalizedValue(LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_CONTRE_REACTION));
            }

            LayOutPanel();
            BuildSlots(cards, isProtectorChoice ? (System.Action<IInGameCard>)OnProtectorChosen : OnCardChosen);

            if (panelRoot != null)
            {
                // Render above the opaque handoff overlay (sortingOrder 500).
                // Shown first: a nested canvas ignores overrideSorting while it is inactive.
                panelRoot.SetActive(true);
                if (!panelRoot.TryGetComponent<Canvas>(out var canvas)) canvas = panelRoot.AddComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = 600;
                if (!panelRoot.TryGetComponent<GraphicRaycaster>(out _)) panelRoot.AddComponent<GraphicRaycaster>();
            }
        }

        /// <summary>
        /// The panel fills the safe area of the screen: the title at the top, Retour at the bottom, the cards between.
        /// </summary>
        private void LayOutPanel()
        {
            if (panelRoot == null || !(panelRoot.transform is RectTransform panel)) return;
            panel.localScale = Vector3.one;
            SafeAreaAnchors.Place(panel, Vector2.zero, Vector2.one);

            if (titleText != null)
            {
                titleText.rectTransform.anchoredPosition = new Vector2(0f, -Margin);
                titleText.rectTransform.sizeDelta = new Vector2(-2f * Margin, TitleHeight);
            }

            if (cancelButton != null)
            {
                var back = (RectTransform)cancelButton.transform;
                back.anchoredPosition = new Vector2(0f, Margin);
                back.sizeDelta = new Vector2(BackButtonWidth, BackButtonHeight);
                var label = cancelButton.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null)
                {
                    label.fontSize = BackLabelSize;
                    label.SetText(_localizationService.GetLocalizedValue(LocalizationKeys.BUTTON_BACK));
                }
            }

            var scroll = cardsContainer != null ? cardsContainer.GetComponentInParent<ScrollRect>(true) : null;
            if (scroll != null)
            {
                var row = (RectTransform)scroll.transform;
                row.anchorMin = Vector2.zero;
                row.anchorMax = Vector2.one;
                row.offsetMin = new Vector2(2f * Margin, BackButtonHeight + 2f * Margin);
                row.offsetMax = new Vector2(-2f * Margin, -(TitleHeight + 2f * Margin));
            }
        }

        /// <summary>The game itself presses (tutorial): the double tap rule is for fingers, and counts real time.</summary>
        public void TakePressesNow() => _nextPressAllowedAt = 0f;

        /// <summary>The card of the row that has this title.</summary>
        public ContreCardPickerCardInteraction CardNamed(string title) => _spawnedSlots
            .Select(slot => slot.GetComponentInChildren<ContreCardPickerCardInteraction>())
            .First(card => card.GetComponent<CardDisplay>().InGameCard.Title == title);

        public void Hide()
        {
            _contreToPlay = null;
            HideZoomPreview();
            ClearSlots();
            if (panelRoot != null)
            {
                panelRoot.SetActive(false);
            }
        }

        private void BuildSlots(IReadOnlyList<IInGameCard> cards, System.Action<IInGameCard> onChosen)
        {
            _nextPressAllowedAt = Time.unscaledTime + ContreReactionPromptPresenter.DoubleTapSeconds;
            ClearSlots();
            if (cardPrefab == null || cardsContainer == null) return;

            ((RectTransform)cardsContainer).anchoredPosition = Vector2.zero; // the row may have been scrolled in the other step

            // Sized ~15% larger than the original 400x560 now that the "Choisir" button is
            // gone and cards are directly tappable - there's no button row to budget height for.
            // Smaller only on a screen too low for them (very long phone).
            var cardHeight = Mathf.Min(644f, ((RectTransform)cardsContainer.parent).rect.height);
            var cardWidth = cardHeight * 460f / 644f;

            foreach (var card in cards)
            {
                var slot = new GameObject("ContreCardSlot", typeof(RectTransform), typeof(LayoutElement), typeof(VerticalLayoutGroup));
                slot.layer = cardsContainer.gameObject.layer;
                slot.transform.SetParent(cardsContainer, false);

                // Card.prefab's own RectTransform stretches to (parent width - 2700px) - fine in
                // its original full-width detail-view context, but inside a narrow scroll-row
                // slot that resolves to a negative/zero width and the card silently vanishes.
                // Give the slot (and the card within it) an explicit, self-contained size instead
                // of depending on that stretch behaving well inside an arbitrary parent.
                var slotHeight = cardHeight;

                var slotRect = slot.GetComponent<RectTransform>();
                slotRect.sizeDelta = new Vector2(cardWidth, slotHeight);
                var slotSizing = slot.GetComponent<LayoutElement>();
                slotSizing.preferredWidth = cardWidth;
                slotSizing.preferredHeight = slotHeight;

                var slotLayout = slot.GetComponent<VerticalLayoutGroup>();
                slotLayout.childAlignment = TextAnchor.UpperCenter;
                slotLayout.spacing = 0f;
                slotLayout.childControlWidth = false;
                slotLayout.childControlHeight = false;
                slotLayout.childForceExpandWidth = false;
                slotLayout.childForceExpandHeight = false;

                var cardInstance = Instantiate(cardPrefab, slot.transform);
                cardInstance.transform.localScale = Vector3.one;
                var cardRect = cardInstance.GetComponent<RectTransform>();
                if (cardRect != null)
                {
                    cardRect.anchorMin = new Vector2(0.5f, 0.5f);
                    cardRect.anchorMax = new Vector2(0.5f, 0.5f);
                    cardRect.pivot = new Vector2(0.5f, 0.5f);
                    cardRect.anchoredPosition = Vector2.zero;
                    cardRect.sizeDelta = new Vector2(cardWidth, cardHeight);
                }
                var cardDisplay = cardInstance.GetComponent<CardDisplay>();
                if (cardDisplay != null)
                {
                    _container?.Inject(cardDisplay);
                    if (card is InGameCard inGameCard)
                    {
                        cardDisplay.InGameCard = inGameCard;
                    }
                }

                // Cards are directly tappable now (no separate "Choisir" button): short tap
                // selects the card, long-press shows an enlarged preview instead.
                var interaction = cardInstance.AddComponent<ContreCardPickerCardInteraction>();
                var capturedCard = card;
                interaction.Configure(
                    onTapSelected: () =>
                    {
                        if (Time.unscaledTime >= _nextPressAllowedAt) onChosen(capturedCard);
                    },
                    onLongPressStart: () => ShowZoomPreview(capturedCard),
                    onLongPressEnd: HideZoomPreview);

                _spawnedSlots.Add(slot);
            }
        }

        private void OnProtectorChosen(IInGameCard protector)
        {
            _reactionWindowService.Choose(protector);
            Hide();
        }

        private void OnCardChosen(IInGameCard chosenCard)
        {
            var waitingPlayer = _reactionWindowService?.WaitingPlayer;
            if (chosenCard == null || waitingPlayer == null) return;

            var trigger = _reactionWindowService.CurrentTrigger;
            var choices = _eligibility?.ChoicesFor(chosenCard, waitingPlayer.Value, trigger);
            if (choices != null)
            {
                var count = _eligibility.ChoiceCountFor(chosenCard, waitingPlayer.Value, trigger);
                if (choices.Count > count)
                {
                    _contreToPlay = chosenCard;
                    AskTargets(choices, count, new List<IInGameCard>());
                    return;
                }
            }

            AskNextOrPlay(chosenCard, choices);
        }

        /// <summary>
        /// Once its invocation is chosen, Kenavo ! asks which card it attacks, when there is more than one. The other cards
        /// are played.
        /// </summary>
        private void AskNextOrPlay(IInGameCard contreCard, IReadOnlyList<IInGameCard> chosen)
        {
            var next = _eligibility?.NextChoicesFor(contreCard, _reactionWindowService.WaitingPlayer.Value,
                _reactionWindowService.CurrentTrigger, chosen);
            if (next == null || next.Count < 2)
            {
                Play(contreCard, chosen); // a card alone is taken by the effect itself
                return;
            }

            _contreToPlay = contreCard;
            if (titleText != null)
            {
                titleText.SetText(string.Format(_localizationService.GetLocalizedValue(
                    LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_CONTRE_ATTACKED), chosen[0].Title));
            }
            BuildSlots(next, target => Play(contreCard, chosen.Append(target).ToList()));
        }

        /// <summary>The cards the Contre card acts on, tapped one after the other: a chosen card leaves the row.</summary>
        private void AskTargets(IReadOnlyList<IInGameCard> choices, int left, List<IInGameCard> chosen)
        {
            if (titleText != null)
            {
                var title = left > 1
                    ? LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_CONTRE_TARGETS
                    : LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_CONTRE_TARGET;
                titleText.SetText(string.Format(_localizationService.GetLocalizedValue(title), _contreToPlay.Title, left));
            }

            BuildSlots(choices, target =>
            {
                chosen.Add(target);
                if (left > 1) AskTargets(choices.Where(card => !ReferenceEquals(card, target)).ToList(), left - 1, chosen);
                else AskNextOrPlay(_contreToPlay, chosen);
            });
        }

        private void Play(IInGameCard contreCard, IReadOnlyList<IInGameCard> targets)
        {
            var waitingPlayer = _reactionWindowService?.WaitingPlayer;
            if (contreCard == null || waitingPlayer == null) return;

            _eventBus.Publish(new ContreCardPlayRequestedEvent
            {
                ContreCard = contreCard,
                Owner = waitingPlayer.Value,
                ChosenCards = targets
            });

            Hide();
        }

        private void ClearSlots()
        {
            foreach (var slot in _spawnedSlots)
            {
                if (slot != null)
                {
                    Destroy(slot);
                }
            }
            _spawnedSlots.Clear();
        }

        /// <summary>
        /// Shows an enlarged, non-interactive preview of the given card as a full-screen overlay
        /// on top of the picker panel. Built lazily on first use as the last child of the panel, whose
        /// canvas is above the handoff overlay: anywhere else in the scene canvas it would be under it.
        /// </summary>
        private void ShowZoomPreview(IInGameCard card)
        {
            if (card == null) return;
            EnsureZoomOverlay();
            if (_zoomCardDisplay != null && card is InGameCard inGameCard)
            {
                _zoomCardDisplay.InGameCard = inGameCard;
            }
            _zoomOverlay.transform.SetAsLastSibling();
            _zoomOverlay.SetActive(true);
        }

        private void HideZoomPreview()
        {
            if (_zoomOverlay != null)
            {
                _zoomOverlay.SetActive(false);
            }
        }

        private void EnsureZoomOverlay()
        {
            if (_zoomOverlay != null || cardPrefab == null) return;

            var overlayParent = panelRoot != null ? panelRoot.transform : cardsContainer;

            _zoomOverlay = new GameObject("ContreCardZoomOverlay", typeof(RectTransform), typeof(Image));
            _zoomOverlay.layer = overlayParent.gameObject.layer;
            _zoomOverlay.transform.SetParent(overlayParent, false);
            var overlayRect = _zoomOverlay.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.sizeDelta = Vector2.zero;
            overlayRect.anchoredPosition = Vector2.zero;

            var backdrop = _zoomOverlay.GetComponent<Image>();
            backdrop.color = new Color(0f, 0f, 0f, 0.75f);

            // As high as the panel, same 5:7 ratio as the picker cards
            var previewHeight = Mathf.Min(1260f, ((RectTransform)overlayParent).rect.height - 2f * Margin);
            var previewWidth = previewHeight * 5f / 7f;

            var previewInstance = Instantiate(cardPrefab, _zoomOverlay.transform);
            previewInstance.name = "ZoomedCard";
            previewInstance.transform.localScale = Vector3.one;
            var previewRect = previewInstance.GetComponent<RectTransform>();
            if (previewRect != null)
            {
                previewRect.anchorMin = new Vector2(0.5f, 0.5f);
                previewRect.anchorMax = new Vector2(0.5f, 0.5f);
                previewRect.pivot = new Vector2(0.5f, 0.5f);
                previewRect.anchoredPosition = Vector2.zero;
                previewRect.sizeDelta = new Vector2(previewWidth, previewHeight);
            }

            _zoomCardDisplay = previewInstance.GetComponent<CardDisplay>();
            if (_zoomCardDisplay != null)
            {
                _container?.Inject(_zoomCardDisplay);
            }

            _zoomOverlay.SetActive(false);
        }
    }
}
