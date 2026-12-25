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

    #region UI Interaction

    /// <summary>
    /// Action when back is pressed: closes the detail of a card, else asks to leave the game, once
    /// </summary>
    protected void OnBackPressed(BackButtonPressedEvent evt)
    {
        if (_pauseMenuOpen || _isGameOverTriggered) return;
        // The overlay of a reaction covers the board: the pause menu would open behind it
        if (_contreReactionWindowService.IsOpen || _handoffVisible) return;
        if (_cardMenu != null && _cardMenu.CloseDetailCard()) return;

        void PositiveAction()
        {
            // Phase 55: Use ISceneLoaderService instead of SceneLoaderSystem
            _sceneLoaderService.LoadMainScreen();
        }

        // Phase 127: Use DialogPresenter directly instead of UIManager
        _pauseMenuOpen = true;
        _dialogPresenter.ShowPauseMenu(PositiveAction, () => _pauseMenuOpen = false);
    }

    /// <summary>
    /// When user just stops to touch the screen
    /// </summary>
    protected void OnReleaseTouch(TouchEndedEvent evt)
    {
        // Phase 127: Use CardDisplayPresenter directly instead of UIManager
        _cardDisplayPresenter.HideCard();
    }

    /// <summary>
    /// When user just touches the screen
    /// </summary>
    private void OnTouch(TouchStartedEvent evt)
    {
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
        // Phase 9: Use injected service instead of InvocationMenuManager.Instance
        _invocationMenuService.Hide();
        var cardTouch = _raycastService.GetTouchedCard();
        if (cardTouch != null)
        {
            // Phase 127: Use CardDisplayPresenter directly instead of UIManager
            _cardDisplayPresenter.ShowCard(cardTouch);
        }
    }

    /// <summary>
    /// Called when user presses the next phase button.
    /// Note: Attack phase skip for Player 1 on Turn 1 is handled automatically by GameStateService.NextPhase().
    /// </summary>
    protected virtual void NextRound()
    {
        // A window is waiting for an answer: the phase does not pass behind it
        if (OpenDialogWindow.AnyOpen) return;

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
        var playerStatus = _playerStatusProvider.GetCurrentPlayerStatus();
        if (_gameStateService.CurrentPhase == JDG.Domain.Phase.Attack && playerStatus.BlockAttack)
        {
            _gameStateService.SetPhase(JDG.Domain.Phase.End);
        }

        // Phase 9: Use injected service instead of RoundDisplayManager.Instance
        _roundDisplayService.AdaptUIToPhaseIdInNextRound(true);

        switch (_gameStateService.CurrentPhase)
        {
            case JDG.Domain.Phase.Attack:
                PlayAttackMusic();
                break;
            case JDG.Domain.Phase.End:
                if (_attackReactionGate != null)
                {
                    var player = _gameStateService.CurrentPlayer.ToCardOwner();
                    _attackReactionGate.DeclareEndOfTurn(player, () =>
                    {
                        // The turn passes once, and not after the end of the game
                        if (_isGameOverTriggered || _gameStateService.CurrentPlayer.ToCardOwner() != player) return;
                        EndTurnPhase();
                    });
                }
                else
                {
                    EndTurnPhase();
                }
                break;
        }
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
        // HandlePlayerDeath(), OnNoCards() callback, GameOverEvent, etc.)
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

        _invocationMenuService.Hide();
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

        _attackReactionGate.Declare(info, outcome =>
        {
            // The window was closed by the end of the phase, of the turn or of the game: there is no attack any more
            if (_gameStateService.CurrentPhase != phase || _gameStateService.CurrentPlayer.ToCardOwner() != info.Actor)
                return;

            var finalTarget = outcome.RedirectTarget as IInGameInvocationCard ?? target;
            if (outcome.Cancelled || !CanStillFight(attacker, finalTarget))
            {
                // Attack consumed without damage. A card that left the board has none to spend when it is put down again.
                if (IsAttackerInPlay(attacker)) attacker.AttackTurnDone();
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
               && (target.Title == CardNameMappings.CardNameMap[CardNames.Player]
                   || _cardCollectionService.GetOpponentPlayerCards().InvocationCards.Any(card => ReferenceEquals(card, target)));
    }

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
        // The empty pile ended the game: no turn starts behind the result
        if (_isGameOverTriggered) return;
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

        void OnNoCards()
        {
            GameOver(Opponent(_gameStateService.CurrentPlayer.ToCardOwner()));
        }

        // Phase 17-18: Use ICardDrawService instead of CardManager.Instance
        _cardDrawService.DrawCard(OnNoCards);
    }

    /// <summary>
    /// Called when a turn end for a player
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