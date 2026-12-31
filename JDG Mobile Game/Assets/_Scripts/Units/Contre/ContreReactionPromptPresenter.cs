using System;
using JDG.Application;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Application.Repositories;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;

namespace Cards.ContreCards
{
    /// <summary>
    /// Hot-seat handoff for the reactive Contre window. The active player's screen must not leak
    /// the defender's cards, so on window open an opaque full-screen overlay says only that a
    /// reaction is possible ("Passe-lui le téléphone"). The defender then taps "Voir mes cartes"
    /// (opens <see cref="ContreCardPickerPresenter"/> over the overlay) or "Passer". When the
    /// window closes, a return screen hands the phone back to the active player.
    /// The overlay is built at runtime; the scene banner fields are kept only for compatibility.
    /// </summary>
    public class ContreReactionPromptPresenter : MonoBehaviour
    {
        private const int OverlaySortingOrder = 500;
        private const float FrameWidth = 6f;

        /// <summary>The second tap of a double tap lands on the screen that replaced the first one: it is not taken.</summary>
        internal const float DoubleTapSeconds = 0.4f;

        // The purple of the Contre cards, lighter than on them: 5.4:1 under white text, 3.5:1 on the dark screen
        private static readonly Color ContrePurple = new Color(0.51f, 0.31f, 0.77f, 1f);
        private static readonly Color ScreenColor = new Color(0.06f, 0.06f, 0.09f, 1f);

        [SerializeField] private GameObject bannerRoot;
        [SerializeField] private TextMeshProUGUI bannerText;
        [SerializeField] private Button passButton;
        [SerializeField] private Button respondButton;
        [SerializeField] protected ContreCardPickerPresenter cardPicker;

        private ILocalizationService _localizationService;
        private IContreReactionWindowService _reactionWindowService;
        private IEventBus _eventBus;
        private IGameStateRepository _gameState;

        private IDisposable _windowOpenedSubscription;
        private IDisposable _windowClosedSubscription;
        private IDisposable _turnChangedSubscription;
        private IDisposable _phaseChangedSubscription;

        private GameObject _overlay;
        protected TextMeshProUGUI _message;
        protected Button _primary;
        private TextMeshProUGUI _primaryLabel;
        private Button _secondary;
        private TextMeshProUGUI _secondaryLabel;
        private CardOwner? _activePlayer;
        private CardOwner? _phoneHolder;
        private bool _isDuelOver;
        private float _nextPressAllowedAt;

        /// <summary>True while the opaque handoff overlay covers the screen.</summary>
        public bool IsOverlayVisible => _overlay != null && _overlay.activeSelf;

        /// <summary>True while the overlay shows the "a reaction is possible" screen.</summary>
        public bool IsReactScreen { get; private set; }

        [Inject]
        public void Construct(
            ILocalizationService localizationService,
            IContreReactionWindowService reactionWindowService,
            IEventBus eventBus,
            IGameStateRepository gameState)
        {
            _localizationService = localizationService;
            _reactionWindowService = reactionWindowService;
            _eventBus = eventBus;
            _gameState = gameState;
        }

        private void Start()
        {
            _windowOpenedSubscription = _eventBus.Subscribe<ContreReactionWindowOpenedEvent>(OnWindowOpened);
            _windowClosedSubscription = _eventBus.Subscribe<ContreReactionWindowClosedEvent>(OnWindowClosed);
            _turnChangedSubscription = _eventBus.Subscribe<PlayerTurnChangedEvent>(OnPlayerTurnChanged);
            _phaseChangedSubscription = _eventBus.Subscribe<PhaseChangedEvent>(OnPhaseChanged);

            // Legacy scene banner is superseded by the runtime overlay.
            if (bannerRoot != null) bannerRoot.SetActive(false);
            if (passButton != null) passButton.gameObject.SetActive(false);
            if (respondButton != null) respondButton.gameObject.SetActive(false);

            if (cardPicker != null) cardPicker.Cancelled += OnPickerCancelled;
        }

        private void OnDestroy()
        {
            _windowOpenedSubscription?.Dispose();
            _windowClosedSubscription?.Dispose();
            _turnChangedSubscription?.Dispose();
            _phaseChangedSubscription?.Dispose();
            if (cardPicker != null) cardPicker.Cancelled -= OnPickerCancelled;
            if (_overlay != null) Destroy(_overlay);
        }

        private void OnWindowOpened(ContreReactionWindowOpenedEvent evt)
        {
            // The first open of a window: mostly for the other player, for the active one at the end of their turn
            if (!IsOverlayVisible || _activePlayer == null)
            {
                _activePlayer = _gameState.CurrentPlayer.ToCardOwner();
                // Under a return screen that was not pressed, the other player still has it
                if (!IsOverlayVisible) _phoneHolder = _activePlayer;
            }
            // In their own turn the active player takes the phone back first: "Continuer" shows them their screen
            var isPhoneOnItsWay = IsOverlayVisible && evt.WaitingPlayer == _activePlayer && !IsReactScreen;
            // In a chain the picker of the other player is still open: it goes once this screen is up.
            if (!isPhoneOnItsWay) ShowReactScreen(evt.WaitingPlayer);
            cardPicker?.Hide();
        }

        private void OnWindowClosed(ContreReactionWindowClosedEvent evt)
        {
            var active = _activePlayer ?? evt.WaitingPlayer.Opponent();
            if (!evt.IsAnotherNext) _activePlayer = null;
            // GameLoop may have ended the duel on this same close, before this presenter got it
            if (!_isDuelOver && !(evt.IsAnotherNext && _phoneHolder == active)) ShowReturnScreen(active);
            cardPicker?.Hide();
        }

        /// <summary>
        /// The turn may pass as soon as the window closes (end of turn, Classe de Segpa): the phone, and the hand the
        /// board gives access to, are then for the player whose turn starts.
        /// </summary>
        private void OnPlayerTurnChanged(PlayerTurnChangedEvent evt)
        {
            if (IsOverlayVisible && !IsReactScreen) ShowReturnScreen(evt.NewPlayer);
        }

        /// <summary>
        /// The duel is over: nothing covers its result. The window service got this event first, and its close has just
        /// shown the return screen.
        /// </summary>
        private void OnPhaseChanged(PhaseChangedEvent evt)
        {
            if (evt.NewPhase != Phase.GameOver) return;
            _isDuelOver = true;
            if (IsOverlayVisible) HideOverlay();
        }

        private void OnPickerCancelled()
        {
            if (_reactionWindowService != null && _reactionWindowService.IsOpen
                && _reactionWindowService.WaitingPlayer.HasValue)
            {
                ShowReactScreen(_reactionWindowService.WaitingPlayer.Value);
            }
        }

        protected virtual void ShowReactScreen(CardOwner waiting)
        {
            EnsureOverlay();
            IsReactScreen = true;
            var trigger = _reactionWindowService.CurrentTrigger;
            var reason = trigger.Kind == ContreTrigger.EndOfTurn && waiting == _activePlayer
                ? "CONTRE_REASON_OWN_END_OF_TURN"
                : ReasonKey(trigger);
            // The first text says the same without the phone to pass
            _message.SetText(string.Format(Loc(_phoneHolder == waiting ? "CONTRE_TUTORIAL_REACT" : "CONTRE_HANDOFF_REACT"), PlayerNumber(waiting))
                             + (reason == null ? "" : "\n" + string.Format(Loc(reason), (trigger.Target as IInGameCard)?.Title)));
            _phoneHolder = waiting;
            Bind(_primary, _primaryLabel, Loc("CONTRE_HANDOFF_SEE"), OnSeeCardsClicked);
            Bind(_secondary, _secondaryLabel, Loc("CONTRE_HANDOFF_PASS"), OnPassClicked);
            _secondary.gameObject.SetActive(trigger.Kind != ContreTrigger.ProtectorChoice); // a choice to make, not a reaction
            ShowOverlay();
        }

        protected virtual void ShowReturnScreen(CardOwner active)
        {
            EnsureOverlay();
            IsReactScreen = false;
            _message.SetText(string.Format(Loc(_phoneHolder == active ? "CONTRE_HANDOFF_YOUR_TURN" : "CONTRE_HANDOFF_RETURN"), PlayerNumber(active)));
            Bind(_primary, _primaryLabel, Loc("CONTRE_HANDOFF_CONTINUE"), () => OnContinueClicked(active));
            _secondary.gameObject.SetActive(false);
            ShowOverlay();
        }

        /// <summary>What is answered: two windows in a row must not look like one that did not take the tap.</summary>
        private static string ReasonKey(ContreTriggerInfo trigger) => trigger.Kind switch
        {
            ContreTrigger.AttackDeclared => "CONTRE_REASON_ATTACK_DECLARED",
            ContreTrigger.CardPlayed => "CONTRE_REASON_CARD_PLAYED",
            ContreTrigger.CardDied => "CONTRE_REASON_CARD_DIED",
            ContreTrigger.PlayerDamaged => trigger.IsLethal ? "CONTRE_REASON_LAST_LIFE" : "CONTRE_REASON_PLAYER_DAMAGED",
            ContreTrigger.AttackResolved => "CONTRE_REASON_ATTACK_RESOLVED",
            ContreTrigger.ContrePlayed => "CONTRE_REASON_CONTRE_PLAYED",
            ContreTrigger.EndOfTurn => "CONTRE_REASON_END_OF_TURN",
            ContreTrigger.SpecialSummon => "CONTRE_REASON_SPECIAL_SUMMON",
            ContreTrigger.ProtectorChoice => "CONTRE_REASON_PROTECTOR_CHOICE",
            _ => null
        };

        /// <summary>
        /// The canvas is 2340 units wide and about 1000 (very long phone) to 1755 (4:3 tablet) high: a button is at
        /// least 830 x 180 units, more than 48 dp (176 units on a small phone, 640 dp wide).
        /// </summary>
        private void ShowOverlay()
        {
            SafeAreaAnchors.Place(_message.rectTransform, new Vector2(0.1f, 0.58f), new Vector2(0.9f, 0.95f));
            SafeAreaAnchors.Place((RectTransform)_primary.transform, new Vector2(0.3f, 0.34f), new Vector2(0.7f, 0.52f));
            SafeAreaAnchors.Place((RectTransform)_secondary.transform, new Vector2(0.3f, 0.1f), new Vector2(0.7f, 0.28f));
            _overlay.SetActive(true);
            _nextPressAllowedAt = Time.unscaledTime + DoubleTapSeconds;
        }

        private void OnSeeCardsClicked()
        {
            cardPicker?.Show();
        }

        private void OnPassClicked()
        {
            _reactionWindowService?.Close();
        }

        /// <summary>The active player has the phone: their own reaction, when one waits for them, or the board.</summary>
        private void OnContinueClicked(CardOwner active)
        {
            _phoneHolder = active;
            if (_reactionWindowService.IsOpen && _reactionWindowService.WaitingPlayer == active) ShowReactScreen(active);
            else HideOverlay();
        }

        protected void HideOverlay()
        {
            if (_overlay != null) _overlay.SetActive(false);
            _eventBus.Publish(new ContreHandoffEndedEvent());
        }

        protected string Loc(string key) => _localizationService.GetLocalizedValue(key);

        protected static int PlayerNumber(CardOwner owner) => owner == CardOwner.Player1 ? 1 : 2;

        /// <summary>The game itself presses (tutorial): the double tap rule is for fingers, and counts real time.</summary>
        protected void TakePressesNow() => _nextPressAllowedAt = 0f;

        private void Bind(Button button, TextMeshProUGUI label, string text, UnityEngine.Events.UnityAction action)
        {
            label.SetText(text);
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() =>
            {
                if (Time.unscaledTime >= _nextPressAllowedAt) action();
            });
        }

        private void EnsureOverlay()
        {
            if (_overlay != null) return;

            _overlay = new GameObject("ContreHandoffOverlay", typeof(RectTransform));
            var canvas = _overlay.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = OverlaySortingOrder;
            var scaler = _overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // As the canvas of the game scene
            scaler.referenceResolution = new Vector2(2340, 1080);
            scaler.matchWidthOrHeight = 0f;
            _overlay.AddComponent<GraphicRaycaster>();

            var bg = _overlay.AddComponent<Image>();
            bg.color = ScreenColor; // fully opaque
            bg.raycastTarget = true;

            _message = CreateText("Message", 56f);
            (_primary, _primaryLabel) = CreateButton("Primary");
            (_secondary, _secondaryLabel) = CreateButton("Secondary");
            DrawAsSecondary(_secondary, _secondaryLabel);
            _overlay.SetActive(false);
        }

        private TextMeshProUGUI CreateText(string name, float size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_overlay.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (bannerText != null) tmp.font = bannerText.font;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            return tmp;
        }

        private (Button, TextMeshProUGUI) CreateButton(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_overlay.transform, false);
            var img = go.AddComponent<Image>();
            img.color = ContrePurple;
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            var label = CreateText(name + "Label", 44f);
            label.transform.SetParent(go.transform, false);
            return (button, label);
        }

        /// <summary>A button that is not the main answer ("Passer", "Retour"): the purple is only its frame.</summary>
        internal static void DrawAsSecondary(Button button, TextMeshProUGUI label)
        {
            button.targetGraphic.color = ContrePurple;
            label.color = Color.white;

            var inside = new GameObject("Inside", typeof(RectTransform), typeof(Image));
            inside.transform.SetParent(button.transform, false);
            inside.transform.SetAsFirstSibling(); // under the label
            var rt = (RectTransform)inside.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.one * FrameWidth; rt.offsetMax = Vector2.one * -FrameWidth;
            var image = inside.GetComponent<Image>();
            image.color = ScreenColor;
            image.raycastTarget = false;
        }
    }
}
