using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cards;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Domain;
using JDG.Infrastructure.Cards;
using JDG.Presentation.Presenters;
using Sound;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using JDG.Application;
using JDG.Application.Abilities;
using JDG.Application.Services;
using JDG.Domain.Events;
using JDG.Infrastructure.Services;

/// <summary>
/// Phase 17-18: Removed CardManager singleton dependency via Phase 4 services.
/// Phase 28: Uses IPlayerStatusProvider instead of PlayerManager.Instance.
/// Phase 34: Uses ILocalizationService instead of LocalizationSystem.Instance.
/// Phase 35: Uses IDialogService instead of MessageBox/CardSelector.Instance.
/// Phase 8: Uses IAudioService instead of AudioSystem.Instance.
/// Phase 127: Removed UIManager - uses presenters directly.
/// </summary>
public class GameLoop : MonoBehaviour
{
    // Phase 127: SerializeField references for presenter construction
    [SerializeField] private GameObject bigImageCard;
    [SerializeField] protected GameObject nextPhaseButton;
    // Phase 136: Removed canvasTransform SerializeField - now uses ICanvasProvider
    // Phase 122: Changed to protected so TutoPlayerGameLoop can access for HighlightRequestedEvent
    protected IEventBus _eventBus;
    protected GameStateService _gameStateService;
    protected IRaycastService _raycastService;
    protected IInvocationMenuService _invocationMenuService;
    protected IRoundDisplayService _roundDisplayService;

    // Phase 17-18: Phase 4 services replacing CardManager
    // Changed to protected so TutoPlayerGameLoop can access them
    protected ICombatService _combatService;
    protected ICardCollectionService _cardCollectionService;
    protected ITurnService _turnService;
    protected ICardDrawService _cardDrawService;

    // Phase 127: Direct presenters replacing UIManager
    protected CardDisplayPresenter _cardDisplayPresenter;
    protected DialogPresenter _dialogPresenter;
    protected CardSelectorPresenter _cardSelectorPresenter;

    // Phase 127: ICardVisualService for CardDisplayPresenter
    protected ICardVisualService _cardVisualService;

    // Phase 19-20: Injected InputManager (protected so TutoPlayerGameLoop can access)
    protected InputManager _inputManager;

    // Phase 28: IPlayerStatusProvider instead of PlayerManager.Instance
    protected IPlayerStatusProvider _playerStatusProvider;

    // Phase 34: ILocalizationService instead of LocalizationSystem.Instance
    protected ILocalizationService _localizationService;

    // Phase 35: IDialogService instead of MessageBox/CardSelector.Instance
    protected IDialogService _dialogService;

    // Phase 8: IAudioService instead of AudioSystem.Instance
    protected IAudioService _audioService;

    // Phase 55: ISceneLoaderService instead of SceneLoaderSystem static calls
    protected ISceneLoaderService _sceneLoaderService;

    // Phase 136: ICanvasProvider instead of SerializeField canvasTransform
    protected ICanvasProvider _canvasProvider;

    // Phase 141: IAbilityExecutor for equipment ability execution with sync
    protected IAbilityExecutor _abilityExecutor;

    // Reactive Contre window support: pauses turn flow (board touch + next-phase button)
    // while the waiting player may react with a Contre card.
    protected IContreReactionWindowService _contreReactionWindowService;
    private ContreWindowButtonGate _contreWindowButtonGate;
    private JDG.Application.Abilities.Contre.IAttackReactionGate _attackReactionGate;

    // Phase 144: Store subscriptions for proper disposal
    private IDisposable _longTouchSubscription;
    private IDisposable _touchStartedSubscription;
    private IDisposable _touchEndedSubscription;
    private IDisposable _backPressedSubscription;
    private IDisposable _gameOverSubscription;
    private IDisposable _attackExecutedSubscription;
    private IDisposable _reactionWindowOpenedSubscription;
    private IDisposable _reactionWindowClosedSubscription;
    private IDisposable _handoffEndedSubscription;
    private IDisposable _contreResolvedSubscription;
    private IDisposable _cardPlayedSubscription;
    private IDisposable _healthChangedSubscription;

    // Phase 158: Guard to prevent multiple GameOver() calls causing duplicate scene loads
    private bool _isGameOverTriggered;

    // Stays true once the player chose to leave: the scene is still there while the menu loads
    private bool _pauseMenuOpen;

    private InGameMenuScript _cardMenu;

    /// <summary>Set by GameSceneScope once the scene is injected.</summary>
    public void SetCardMenu(InGameMenuScript cardMenu) => _cardMenu = cardMenu;

    // What holds the turn, besides an open reaction window (see RefreshTurnFlow)
    private bool _waitingForDefender; // the defending player is choosing who takes the attack
    private bool _targetSelectorOpen; // the attacking player is choosing a target
    private bool _handoffVisible;     // the pass-the-phone overlay covers the board

    /// <summary>
    /// VContainer injection point. Called before Start().
    /// Phase 17-18: Added Phase 4 services to replace CardManager.Instance.
    /// Phase 28: Added IPlayerStatusProvider to replace PlayerManager.Instance.
    /// Phase 34: Added ILocalizationService to replace LocalizationSystem.Instance.
    /// Phase 35: Added IDialogService to replace MessageBox/CardSelector.Instance.
    /// Phase 8: Added IAudioService to replace AudioSystem.Instance.
    /// Phase 55: Added ISceneLoaderService to replace SceneLoaderSystem static calls.
    /// Phase 127: Removed UIManager, added ICardVisualService for presenters.
    /// Phase 136: Added ICanvasProvider to replace SerializeField canvasTransform.
    /// Phase 141: Added IAbilityExecutor for equipment ability execution with sync.
    /// </summary>
    [Inject]
    public void Construct(
        IEventBus eventBus,
        GameStateService gameStateService,
        IRaycastService raycastService,
        IInvocationMenuService invocationMenuService,
        IRoundDisplayService roundDisplayService,
        ICombatService combatService,
        ICardCollectionService cardCollectionService,
        ITurnService turnService,
        ICardDrawService cardDrawService,
        InputManager inputManager,
        IPlayerStatusProvider playerStatusProvider,
        ILocalizationService localizationService,
        IDialogService dialogService,
        IAudioService audioService,
        ISceneLoaderService sceneLoaderService,
        ICardVisualService cardVisualService,
        ICanvasProvider canvasProvider,
        IAbilityExecutor abilityExecutor,
        IContreReactionWindowService contreReactionWindowService,
        JDG.Application.Abilities.Contre.IAttackReactionGate attackReactionGate)
    {
        _attackReactionGate = attackReactionGate;
        _eventBus = eventBus;
        _gameStateService = gameStateService;
        _raycastService = raycastService;
        _invocationMenuService = invocationMenuService;
        _roundDisplayService = roundDisplayService;
        _combatService = combatService;
        _cardCollectionService = cardCollectionService;
        _turnService = turnService;
        _cardDrawService = cardDrawService;
        _inputManager = inputManager;
        _playerStatusProvider = playerStatusProvider;
        _localizationService = localizationService;
        _dialogService = dialogService;
        _audioService = audioService;
        _sceneLoaderService = sceneLoaderService;
        _cardVisualService = cardVisualService;
        _canvasProvider = canvasProvider;
        _abilityExecutor = abilityExecutor;
        _contreReactionWindowService = contreReactionWindowService;
    }

    // Start is called before the first frame update
    protected virtual void Start()
    {
        // Phase 127: Initialize presenters (replacing UIManager)
        // Phase 136: Get canvas from ICanvasProvider instead of SerializeField
        // Phase 147: Added null check for canvas to prevent presenter crashes
        // Phase 156: Throw exception instead of silent return - game cannot function without UI
        var canvas = _canvasProvider.GetGameCanvas() as Transform;
        if (canvas == null)
        {
            throw new System.InvalidOperationException(
                "GameLoop: Canvas is null! Game cannot function without UI. " +
                "Ensure ICanvasProvider is properly configured in GameSceneScope and a Canvas exists in the scene.");
        }
        _cardDisplayPresenter = new CardDisplayPresenter(bigImageCard, _cardVisualService);
        _dialogPresenter = new DialogPresenter(canvas, _localizationService, _dialogService);
        _cardSelectorPresenter = new CardSelectorPresenter(canvas, nextPhaseButton, _localizationService, _dialogService);

        // Subscribe to EventBus events instead of static UnityEvents
        // Phase 144: Store subscriptions for disposal in OnDestroy
        _longTouchSubscription = _eventBus.Subscribe<LongTouchEvent>(OnLongTouch);
        _touchStartedSubscription = _eventBus.Subscribe<TouchStartedEvent>(OnTouch);
        _touchEndedSubscription = _eventBus.Subscribe<TouchEndedEvent>(OnReleaseTouch);
        _backPressedSubscription = _eventBus.Subscribe<BackButtonPressedEvent>(OnBackPressed);
        // Phase 144: Subscribe to GameOverEvent to handle game ending
        _gameOverSubscription = _eventBus.Subscribe<GameOverEvent>(OnGameOver);
        _attackExecutedSubscription = _eventBus.Subscribe<AttackExecutedEvent>(OnAttackExecuted);

        // Reactive Contre window: pause turn flow (board touch + next-phase button) while a
        // window is open, so the active player can't advance the turn out from under the
        // waiting player's reaction.
        _contreWindowButtonGate = new ContreWindowButtonGate(nextPhaseButton);
        _reactionWindowOpenedSubscription = _eventBus.Subscribe<ContreReactionWindowOpenedEvent>(OnContreReactionWindowOpened);
        _reactionWindowClosedSubscription = _eventBus.Subscribe<ContreReactionWindowClosedEvent>(OnContreReactionWindowClosed);
        _handoffEndedSubscription = _eventBus.Subscribe<ContreHandoffEndedEvent>(OnContreHandoffEnded);
        _contreResolvedSubscription = _eventBus.Subscribe<ContreCardResolvedEvent>(OnContreCardResolved);
        // An effect card can take the last life points outside an attack; this event comes once the card is on the board
        _cardPlayedSubscription = _eventBus.Subscribe<CardPlayedEvent>(_ => HandlePlayerDeath());
        _healthChangedSubscription = _eventBus.Subscribe<PlayerHealthChangedEvent>(evt =>
        {
            if (evt.NewHealth <= 0f) StartCoroutine(EndTheDuelOnceTheWindowsClose());
        });

        // Defer Draw() to next frame to ensure all Start() methods complete first.
        // This fixes the race condition where Draw() might run before PlayerCards.Start()
        // has finished setting up hand cards and collection change handlers.
        StartCoroutine(DeferredDraw());
    }

    /// <summary>
    /// Waits one frame before drawing the first card, ensuring all MonoBehaviour
    /// Start() methods have completed their initialization.
    /// </summary>
    private IEnumerator DeferredDraw()
    {
        yield return null; // Wait one frame
        Draw();
    }

    /// <summary>
    /// Phase 144: Fixed - subscriptions must be manually disposed.
    /// </summary>
    protected virtual void OnDestroy()
    {
        _longTouchSubscription?.Dispose();
        _touchStartedSubscription?.Dispose();
        _touchEndedSubscription?.Dispose();
        _backPressedSubscription?.Dispose();
        _gameOverSubscription?.Dispose();
        _attackExecutedSubscription?.Dispose();
        _reactionWindowOpenedSubscription?.Dispose();
        _reactionWindowClosedSubscription?.Dispose();
        _handoffEndedSubscription?.Dispose();
        _contreResolvedSubscription?.Dispose();
        _cardPlayedSubscription?.Dispose();
        _healthChangedSubscription?.Dispose();
    }

    /// <summary>
    /// The only place that turns the board touch and the next-phase button on or off: both are off while
    /// anything holds the turn. Call it after each change of one of these states.
    /// </summary>
    private void RefreshTurnFlow()
    {
        var isHeld = _contreReactionWindowService.IsOpen || _handoffVisible || _waitingForDefender || _targetSelectorOpen;

        if (isHeld) _inputManager.DisableDetectionTouch();
        else _inputManager.EnableDetectionTouch();
        _contreWindowButtonGate.SetBlocked(isHeld);
    }

    /// <summary>
    /// Reactive Contre window opened: the overlay covers the board from now until the active player has the phone back.
    /// </summary>
    private void OnContreReactionWindowOpened(ContreReactionWindowOpenedEvent evt)
    {
        _handoffVisible = true;
        RefreshTurnFlow();
    }

    private void OnContreReactionWindowClosed(ContreReactionWindowClosedEvent evt)
    {
        HandlePlayerDeath(); // the last chance may have been passed
        RefreshTurnFlow();
    }

    private void OnContreHandoffEnded(ContreHandoffEndedEvent evt)
    {
        _handoffVisible = false;
        RefreshTurnFlow();
    }

    /// <summary>
    /// A Contre card can take the last life points outside an attack, or stop an attacker that had attacks left
    /// (Écran de fin nul): the attack button of the open menu follows.
    /// </summary>
    private void OnContreCardResolved(ContreCardResolvedEvent evt)
    {
        if (_gameStateService.CurrentPhase == JDG.Domain.Phase.Attack) _invocationMenuService.UpdateAttackButton();
        HandlePlayerDeath();
    }

    /// <summary>
    /// The last life points can be paid in a choice window. The frame of wait lets the rule that takes them end: it may take
    /// those of the other player too.
    /// </summary>
    private IEnumerator EndTheDuelOnceTheWindowsClose()
    {
        yield return null;
        while (OpenDialogWindow.AnyOpen) yield return null;
        HandlePlayerDeath();
    }

    #region UI Interaction
    private float _nextPressAllowedAt;

    /// <summary>
    /// Action when back is pressed: closes what is on top (the detail of a card, the menu of a card, the hand), else asks to
    /// leave the game. Pressed again, it answers "Non".
    /// </summary>
    protected void OnBackPressed(BackButtonPressedEvent evt)
    {
        if (_isGameOverTriggered) return;
        if (_pauseMenuOpen)
        {
            AnswerNonToThePauseMenu();
            return;
        }
        // The overlay of a reaction covers the board: the pause menu would open behind it
        if (_contreReactionWindowService.IsOpen || _handoffVisible) return;
        // A window is waiting for an answer: the question of leaving does not open over it
        if (OpenDialogWindow.AnyOpen) return;
        if (_cardMenu != null)
        {
            if (_cardMenu.CloseDetailCard()) return;
            if (_cardMenu.IsMenuOfACardOpen)
            {
                HideCardMenus();
                return;
            }
            if (_cardMenu.CloseHand()) return;
        }

        void PositiveAction()
        {
            // Phase 55: Use ISceneLoaderService instead of SceneLoaderSystem
            _sceneLoaderService.LoadMainScreen();
        }

        // Phase 127: Use DialogPresenter directly instead of UIManager
        _pauseMenuOpen = true;
        _dialogPresenter.ShowPauseMenu(PositiveAction, () => _pauseMenuOpen = false);
    }

    /// <summary>The window is gone once the player chose to leave: the key then does nothing while the menu loads.</summary>
    private static void AnswerNonToThePauseMenu()
    {
        var window = FindFirstObjectByType<OpenDialogWindow>();
        if (window == null) return;
        window.GetComponentsInChildren<Button>().First(button => button.name == MessageBoxBaseComponentConstants.NegativeButton).onClick.Invoke();
    }

    /// <summary>
    /// A window or another menu is about to open: the menus of the cards would stay drawn behind or beside it
    /// </summary>
    private void HideCardMenus()
    {
        HideInvocationMenu();
        if (_cardMenu != null) _cardMenu.HideMiniMenuCard();
    }

    /// <summary>
    /// Closes the menu of a card of the board. The player touches the card again to get it back.
    /// </summary>
    protected virtual void HideInvocationMenu() => _invocationMenuService.Hide();

    /// <summary>
    /// When user just stops to touch the screen
    /// </summary>
    protected void OnReleaseTouch(TouchEndedEvent evt)
    {
        // Phase 127: Use CardDisplayPresenter directly instead of UIManager
        _cardDisplayPresenter.HideCard();
    }

    private bool _pressBeganOnTheBoard;

    /// <summary>
    /// When user just touches the screen
    /// </summary>
    private void OnTouch(TouchStartedEvent evt)
    {
        _pressBeganOnTheBoard = false;
        // The board does not answer behind a window that waits for an answer, nor under the hand, a button or a text
        if (OpenDialogWindow.AnyOpen || _raycastService.IsTouchOverUI()) return;
        // Nor beside the detail of a card, whose buttons are the menu that a touch closes
        if (_cardMenu != null && _cardMenu.IsDetailOpen) return;

        _pressBeganOnTheBoard = true;
        var closesAMenu = _cardMenu != null && _cardMenu.IsMenuOfACardOpen;
        HideCardMenus();
        var cardTouch = _raycastService.GetTouchedCard();
        var currentOwner = _gameStateService.CurrentPlayer.ToCardOwner();
        if (cardTouch != null)
        {
            switch (_gameStateService.CurrentPhase)
            {
                case JDG.Domain.Phase.Choose:
                {
                    HandleSingleTouch(cardTouch, currentOwner, false);
                }
                    break;
                case JDG.Domain.Phase.Attack:
                {
                    HandleSingleTouch(cardTouch, currentOwner, true);
                }

                    break;
            }
        }
        else if (!closesAMenu)
        {
            ShowTouchedYellowBin();
        }
    }

    /// <summary>
    /// Shows the cards of the touched yellow bin, of either player, the last one thrown away first. Nothing can be chosen.
    /// </summary>
    protected virtual void ShowTouchedYellowBin()
    {
        if (_isGameOverTriggered || _gameStateService.CurrentPhase is not (JDG.Domain.Phase.Choose or JDG.Domain.Phase.Attack)) return;
        if (_raycastService.GetTouchedFaceDownCard() is not InGameCard card) return;

        var side = new[] { _cardCollectionService.GetCurrentPlayerCards(), _cardCollectionService.GetOpponentPlayerCards() }
            .FirstOrDefault(each => each.YellowCards.Contains(card));
        if (side == null) return;

        _dialogService.ShowCardSelector(_canvasProvider.GetGameCanvas(), new CardSelectorOptions
        {
            Title = string.Format(_localizationService.GetLocalizedValue(LocalizationKeys.CARDS_SELECTOR_TITLE_YELLOW_BIN), side.IsPlayerOne ? 1 : 2),
            Cards = side.YellowCards.Reverse().Cast<object>().ToList(),
            ShowOkButton = true,
            NumberCardSelection = 0 // only to look at the cards
        });
    }

    /// <summary>
    /// Display a menu and set attacker if user touches a card he owns.
    /// Phase 166: Changed parameter to IInGameCard (from concrete InGameCard).
    /// </summary>
    /// <param name="cardTouch">Current card touched</param>
    /// <param name="currentOwner">Owner associated to the current player</param>
    /// <param name="isAttackPhase">Is the touch happen during attack phase</param>
    protected virtual void HandleSingleTouch(IInGameCard cardTouch, CardOwner currentOwner, bool isAttackPhase)
    {

        if (cardTouch is InGameInvocationCard invocationCard)
        {
            if (invocationCard.CardOwner == currentOwner || invocationCard.IsControlled)
            {
                // Phase 17-18: Use ICombatService instead of CardManager.Instance
                _combatService.Attacker = invocationCard;
                // Phase 9: Use injected service instead of InvocationMenuManager.Instance
                _invocationMenuService.Display(isAttackPhase);
            }
        }
    }

    /// <summary>
    /// Called when user touches during a long time
    /// </summary>
    protected void OnLongTouch(LongTouchEvent evt)
    {
        // A slow press on "Attaquer" is a press: its menu stays until the finger is lifted
        if (!_pressBeganOnTheBoard) return;

        HideInvocationMenu();
        var cardTouch = _raycastService.GetTouchedVisibleCard();
        if (cardTouch != null)
        {
            // Phase 127: Use CardDisplayPresenter directly instead of UIManager
            _cardDisplayPresenter.ShowCard(cardTouch, NoteOn(cardTouch as InGameInvocationCard));
        }
    }

    /// <summary>What the picture of an invocation does not tell: its combination and its lost bonus effect, a line or two each; null for nothing.</summary>
    private string NoteOn(InGameInvocationCard card)
    {
        var lines = new List<string>();
        if (card?.CombinedWith is { } other)
            lines.Add(string.Format(_localizationService.GetLocalizedValue(LocalizationKeys.CARD_COMBINED), other.Title,
                _localizationService.WithDecimalMark(card.Attack), _localizationService.WithDecimalMark(card.Defense)));
        if (card is { HasBonusEffect: false }) lines.Add(_localizationService.GetLocalizedValue(LocalizationKeys.CARD_NO_BONUS_EFFECT));
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    /// <summary>
    /// Called when user presses the next phase button.
    /// Note: Attack phase skip for Player 1 on Turn 1 is handled automatically by GameStateService.NextPhase().
    /// </summary>
    protected virtual void NextRound()
    {
        // A window is waiting for an answer: the phase does not pass behind it, nor while the turn that ends waits for one
        if (OpenDialogWindow.AnyOpen || _gameStateService.CurrentPhase == JDG.Domain.Phase.End) return;

        // A double tap is one press: it does not pass two phases
        if (Time.unscaledTime < _nextPressAllowedAt) return;
        _nextPressAllowedAt = Time.unscaledTime + 0.5f;

        GoToNextPhase();
    }

    /// <summary>
    /// What the next phase button does. The answer to a window also comes here, while that window is still closing.
    /// </summary>
    private void GoToNextPhase()
    {
        // Life paid in a choice window is lost after the card was put down
        HandlePlayerDeath();
        if (_isGameOverTriggered) return;

        // Phase 9: Use injected service instead of InvocationMenuManager.Instance
        _invocationMenuService.Hide();

        // NextPhase() automatically skips Attack phase for Player 1 on Turn 1
        _gameStateService.NextPhase();

        // Check if attack is blocked by card effects
        var attackIsCancelled = _gameStateService.CurrentPhase == JDG.Domain.Phase.Attack && _combatService.IsAttackPhaseSkipped;
        if (attackIsCancelled)
        {
            _gameStateService.SetPhase(JDG.Domain.Phase.End);
        }

        if (_gameStateService.CurrentPhase == JDG.Domain.Phase.End)
        {
            StartCoroutine(EndTheTurnOnceAnswered(attackIsCancelled));
            return;
        }

        // Phase 9: Use injected service instead of RoundDisplayManager.Instance
        _roundDisplayService.AdaptUIToPhaseIdInNextRound(true);
        if (_gameStateService.CurrentPhase == JDG.Domain.Phase.Attack) PlayAttackMusic();
    }

    /// <summary>
    /// What the end of a turn tells or asks is for the player whose turn ends: the board turns to the other one after the
    /// last answer, at once when there is none.
    /// </summary>
    private IEnumerator EndTheTurnOnceAnswered(bool attackIsCancelled)
    {
        if (attackIsCancelled) TellWhichCardCancelsTheAttack();
        while (OpenDialogWindow.AnyOpen) yield return null;

        // Both players may react to the end of the turn before it passes, the other one first
        if (_attackReactionGate != null)
        {
            var player = _gameStateService.CurrentPlayer.ToCardOwner();
            foreach (var notAsked in new[] { player, player.Opponent() })
            {
                var reactionIsOver = false;
                _attackReactionGate.DeclareEndOfTurn(notAsked, () => reactionIsOver = true);
                while (!reactionIsOver) yield return null;
                // The turn passes once, and not after the end of the game
                if (_isGameOverTriggered || _gameStateService.CurrentPlayer.ToCardOwner() != player) yield break;
            }
        }

        _turnService.HandleEndTurn();
        while (OpenDialogWindow.AnyOpen) yield return null;

        // An answer can cost the last star
        HandlePlayerDeath();
        if (_isGameOverTriggered) yield break;

        if (_turnService.WinnerOnceThePileIsEmpty() is { } winner)
        {
            GameOver(winner);
            yield break;
        }

        _roundDisplayService.AdaptUIToPhaseIdInNextRound(true);
        _gameStateService.HandleEndTurn(_turnService.SendAwayWhatCannotStay);
        Draw();
    }

    private void TellWhichCardCancelsTheAttack()
    {
        var card = _cardCollectionService.GetOpponentPlayerCards().EffectCards.FirstOrDefault(each =>
            each.EffectAbilityNames.Contains(JDG.Domain.Enums.EffectAbilityName.ManiabilitePourrieSkipAttackForOpponent));
        if (card == null) return;

        _dialogService.ShowMessageBox(_canvasProvider.GetGameCanvas(), new MessageBoxOptions
        {
            Title = _localizationService.GetLocalizedValue(LocalizationKeys.INFORMATION_TITLE),
            Message = string.Format(_localizationService.GetLocalizedValue(LocalizationKeys.INFORMATION_ATTACK_CANCELLED_MESSAGE), card.Title),
            ShowOkButton = true
        });
    }

    #endregion

    #region Phase Behavior

    /// <summary>
    /// Called when choose phase starts
    /// </summary>
    protected virtual void ChoosePhase()
    {
        // Phase 9: Use injected service instead of InvocationMenuManager.Instance
        _invocationMenuService.Enable();
        ChoosePhaseMusic();
    }

    /// <summary>
    /// Choose the right Choose music
    /// Phase 8: Uses IAudioService instead of AudioSystem.Instance.
    /// </summary>
    protected void ChoosePhaseMusic()
    {
        // Phase 17-18: Use ICardCollectionService instead of CardManager.Instance
        var currentFieldCard = _cardCollectionService.GetCurrentPlayerCards().FieldCard;
        if (currentFieldCard == null)
        {
            // Phase 8: Use IAudioService instead of AudioSystem.Instance
            _audioService.PlayMusic(nameof(Music.DrawPhase));
        }
        else
        {
            // Phase 8: Use IAudioService instead of AudioSystem.Instance
            _audioService.PlayFamilyMusic(currentFieldCard.Family);
        }
    }

    /// <summary>
    /// Ends the game once and announces the winner
    /// Phase 55: Uses ISceneLoaderService instead of SceneLoaderSystem.
    /// Phase 158: Added guard to prevent duplicate calls from multiple sources.
    /// </summary>
    private void GameOver(CardOwner winner)
    {
        // Phase 158: Guard against duplicate GameOver calls (can come from multiple sources:
        // HandlePlayerDeath(), the empty pile, GameOverEvent, etc.)
        if (_isGameOverTriggered)
        {
#if UNITY_EDITOR
            Debug.Log("GameLoop.GameOver: Already triggered, ignoring duplicate call");
#endif
            return;
        }
        _isGameOverTriggered = true;

        _gameStateService.SetPhase(JDG.Domain.Phase.GameOver);
        AnnounceWinner(winner);
    }

    /// <summary>
    /// The board stays until the result is read: Ok is the way back to the menu. NotDefined is a draw.
    /// </summary>
    protected virtual void AnnounceWinner(CardOwner winner)
    {
        HideCardMenus();
        var message = winner == CardOwner.NotDefined
            ? _localizationService.GetLocalizedValue(LocalizationKeys.GAME_OVER_DRAW_MESSAGE)
            : string.Format(_localizationService.GetLocalizedValue(LocalizationKeys.GAME_OVER_WINNER_MESSAGE),
                _localizationService.GetLocalizedValue(winner == CardOwner.Player1
                    ? LocalizationKeys.PLAYER_ONE
                    : LocalizationKeys.PLAYER_TWO));

        _dialogService.ShowMessageBox(_canvasProvider.GetGameCanvas(), new MessageBoxOptions
        {
            Title = _localizationService.GetLocalizedValue(LocalizationKeys.GAME_OVER_TITLE),
            Message = message,
            ShowOkButton = true,
            OnOk = _sceneLoaderService.LoadMainScreen
        });
    }

    private static CardOwner Opponent(CardOwner owner) =>
        owner == CardOwner.Player1 ? CardOwner.Player2 : CardOwner.Player1;

    /// <summary>
    /// Handler for GameOverEvent from EventBus.
    /// Phase 144: Subscribes to GameOverEvent to trigger game over flow.
    /// </summary>
    private void OnGameOver(GameOverEvent evt)
    {
#if UNITY_EDITOR
        Debug.Log($"GameLoop.OnGameOver: Winner = {evt.Winner}, Reason = {evt.Reason}");
#endif
        GameOver(evt.Winner);
    }

    /// <summary>
    /// Play the attack music
    /// Phase 8: Uses IAudioService instead of AudioSystem.Instance.
    /// </summary>
    protected void PlayAttackMusic()
    {
        // Phase 8: Use IAudioService instead of AudioSystem.Instance
        _audioService.PlayMusic(nameof(Music.Fight));
    }

    /// <summary>
    /// Display all available opponent after pressing Attack button.
    /// Defense-in-depth: Uses GameStateService.ShouldSkipAttackPhase for Turn 1 restriction.
    /// </summary>
    protected void DisplayAvailableOpponent()
    {
        // A window is waiting for an answer: "Attaquer" does not open a second one over it
        if (OpenDialogWindow.AnyOpen) return;

        // Defense-in-depth: Block attack if attack phase should be skipped
        if (_gameStateService.ShouldSkipAttackPhase)
        {
#if UNITY_EDITOR
            Debug.Log("GameLoop: Attack blocked - Player 1 cannot attack on Turn 1");
#endif
            return;
        }

#if UNITY_EDITOR
        Debug.Log("GameLoop.DisplayAvailableOpponent: Called");
#endif
        // Phase 17-18: Use ICombatService instead of CardManager.Instance
        var notEmptyOpponent = _combatService.BuildValidTargets();
#if UNITY_EDITOR
        Debug.Log($"GameLoop.DisplayAvailableOpponent: Found {notEmptyOpponent?.Count ?? 0} valid targets");
#endif
        HideCardMenus();
        _targetSelectorOpen = true;
        RefreshTurnFlow();
        DisplayOpponentMessageBox(notEmptyOpponent);
    }

    /// <summary>
    /// F60: the "Action spéciale" button of the invocation menu. Hides the menu, then the combat service
    /// carries out the action of the touched card (the SpecialButton of Game.unity calls it).
    /// </summary>
    public void UseSpecialAction()
    {
        if (OpenDialogWindow.AnyOpen) return;

        HideCardMenus();
        _combatService.UseSpecialAction();
    }

    /// <summary>
    /// Display the MessageBox with the available opponents.
    /// Phase 127: Uses CardSelectorPresenter directly with interface types.
    /// Phase 140: Added tracing for debugging target display.
    /// Phase 166: Changed parameter to IReadOnlyList{IInGameCard} to match BuildValidTargets().
    /// </summary>
    /// <param name="invocationCards">Available opponents list</param>
    private void DisplayOpponentMessageBox(IReadOnlyList<IInGameCard> invocationCards)
    {
#if UNITY_EDITOR
        Debug.Log($"GameLoop.DisplayOpponentMessageBox() - START, count: {invocationCards?.Count ?? -1}");
        if (invocationCards != null)
        {
            foreach (var card in invocationCards)
            {
                Debug.Log($"GameLoop.DisplayOpponentMessageBox() - Card: {card?.Title ?? "NULL"}, Type: {card?.GetType().FullName ?? "NULL"}");
            }
        }
#endif
        void OnCardSelected(IInGameInvocationCard selectedCard)
        {
            _targetSelectorOpen = false;
            if (selectedCard != null)
            {
                // Phase 166: Opponent is now IInGameInvocationCard, no cast needed
                _combatService.Opponent = selectedCard;
                DeclareAttack(selectedCard);
            }
            RefreshTurnFlow();
        }

        void OnCancelled()
        {
            _targetSelectorOpen = false;
            RefreshTurnFlow();
        }

        // Phase 127: Use CardSelectorPresenter directly with interface types
        _cardSelectorPresenter.ShowOpponentSelector(invocationCards, OnCardSelected, OnCancelled);
    }

    /// <summary>
    /// Compute Attack after player chooses an opponent
    /// </summary>
    private void DeclareAttack(IInGameInvocationCard target)
    {
        var attacker = _combatService.Attacker;
        var isDirect = target.Title == CardNameMappings.CardNameMap[CardNames.Player];
        var info = new JDG.Domain.Events.ContreTriggerInfo
        {
            Actor = _gameStateService.CurrentPlayer.ToCardOwner(),
            Attacker = attacker,
            Target = target,
            IsDirect = isDirect
        };

        var phase = _gameStateService.CurrentPhase;

        _combatService.DeclareAttack();
        _attackReactionGate.Declare(info, outcome =>
        {
            // The window was closed by the end of the phase, of the turn or of the game: there is no attack any more
            if (_gameStateService.CurrentPhase != phase || _gameStateService.CurrentPlayer.ToCardOwner() != info.Actor)
                return;

            // The invocation that came to take the attack may have left since (Le cancer): the attack goes on where it was declared
            var finalTarget = outcome.RedirectTarget is IInGameInvocationCard redirected && IsDefenderInPlay(redirected) ? redirected : target;
            if (outcome.Cancelled || !CanStillFight(attacker, finalTarget))
            {
                // Attack consumed without damage
                _combatService.SpendDeclaredAttack();
                _invocationMenuService.UpdateAttackButton();
                HandlePlayerDeath();
                if (outcome.EndAttackPhase && !_isGameOverTriggered) GoToNextPhase();
                return;
            }

            _combatService.Opponent = finalTarget;
            ComputeAttack();

            // The defending player is choosing who takes the attack: the turn waits (OnAttackExecuted resumes it)
            if (_combatService.IsAttackPending)
            {
                _waitingForDefender = true;
                _invocationMenuService.Hide();
                RefreshTurnFlow();
            }
        });
    }

    /// <summary>
    /// A reaction may have moved the two cards of the attack: the attacker must still be on its board, and the target
    /// on the defending one (or be the player).
    /// </summary>
    private bool CanStillFight(IInGameInvocationCard attacker, IInGameInvocationCard target)
    {
        return IsAttackerInPlay(attacker)
               && (target.Title == CardNameMappings.CardNameMap[CardNames.Player] || IsDefenderInPlay(target));
    }

    private bool IsDefenderInPlay(IInGameInvocationCard defender) =>
        _cardCollectionService.GetOpponentPlayerCards().InvocationCards.Any(card => ReferenceEquals(card, defender));

    private bool IsAttackerInPlay(IInGameInvocationCard attacker) =>
        _cardCollectionService.GetCurrentPlayerCards().InvocationCards.Any(card => ReferenceEquals(card, attacker));

    protected void ComputeAttack()
    {
        // Phase 17-18: Use ICombatService instead of CardManager.Instance
        _combatService.HandleAttack();
        // Phase 9: Use injected service instead of InvocationMenuManager.Instance
        _invocationMenuService.UpdateAttackButton();
        HandlePlayerDeath();
    }

    /// <summary>
    /// An attack may be resolved after ComputeAttack, once the protector of the target is chosen.
    /// </summary>
    private void OnAttackExecuted(AttackExecutedEvent evt)
    {
        // Only then: the tutorial gets this event too, and drives the touch and the button itself
        if (_waitingForDefender)
        {
            _waitingForDefender = false;
            RefreshTurnFlow();
        }

        HandlePlayerDeath();
    }

    /// <summary>
    /// Check if one of the player die
    /// </summary>
    private void HandlePlayerDeath()
    {
        // The player who has just lost the last life points may still save themselves; the close of the window comes back here
        if (_contreReactionWindowService.IsLastChance) return;

        // Check if one player die
        var playerStatus = _playerStatusProvider.GetCurrentPlayerStatus();
        var opponentPlayerStatus = _playerStatusProvider.GetOpponentPlayerStatus();

        // Phase 148: Add null checks to prevent NullReferenceException
        if (playerStatus == null || opponentPlayerStatus == null)
        {
            Debug.LogWarning("GameLoop.HandlePlayerDeath: PlayerStatus or OpponentPlayerStatus is null");
            return;
        }

        var currentIsDead = playerStatus.GetCurrentHealth() <= 0;
        var opponentIsDead = opponentPlayerStatus.GetCurrentHealth() <= 0;
        if (!currentIsDead && !opponentIsDead) return;

        var current = _gameStateService.CurrentPlayer.ToCardOwner();
        GameOver(currentIsDead && opponentIsDead ? CardOwner.NotDefined
            : currentIsDead ? Opponent(current) : current);
    }

    /// <summary>
    /// Draw a card during draw phase
    /// </summary>
    protected void Draw()
    {
        DoDraw();
        _gameStateService.StartNewTurn();
        _gameStateService.NextPhase();

        ChoosePhase();
        // Phase 9: Use injected service instead of RoundDisplayManager.Instance
        // Phase 34: Use injected ILocalizationService instead of LocalizationSystem.Instance
        _roundDisplayService.SetRoundText(
            _localizationService.GetLocalizedValue(LocalizationKeys.PHASE_CHOOSE)
        );
    }

    /// <summary>
    /// Do the actual draw
    /// </summary>
    private void DoDraw()
    {
        // Phase 17-18: Use ITurnService instead of CardManager.Instance
        _turnService.OnTurnStart();

        // Phase 17-18: Use ICardDrawService instead of CardManager.Instance
        _cardDrawService.DrawCard();
    }

    /// <summary>
    /// The end of a turn of the tutorial, whose script asks nothing then
    /// </summary>
    protected void EndTurnPhase()
    {
        // Phase 17-18: Use ITurnService instead of CardManager.Instance
        _turnService.HandleEndTurn();
        _gameStateService.HandleEndTurn();
        Draw();
    }

    #endregion

}