using _Scripts.Cards.InvocationCards;
using Cards;
using Cards.FieldCards;
using Cards.EffectCards;
using Cards.EquipmentCards;
using Cards.InvocationCards;
using Cards.ContreCards;
using JDG.Application;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Infrastructure.Cards;
using JDG.Infrastructure.Services;
using OnePlayer;
using OnePlayer.DialogueBox;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using IPlayerRepository = JDG.Application.Repositories.IPlayerRepository;
using PlayerRepository = JDG.Infrastructure.Repositories.PlayerRepository;
using ScreenPlayerMirror = JDG.Bridge.ScreenPlayerMirror;

namespace JDG.DI
{
    /// <summary>
    /// VContainer lifetime scope for Game scene.
    /// Registers scene-specific services and handles MonoBehaviour injection.
    /// </summary>
    public class GameSceneScope : LifetimeScope
    {
        protected override void Awake()
        {
#if UNITY_EDITOR
            Debug.Log("GameSceneScope: Awake called");
#endif

            // Find SharedServicesScope in DontDestroyOnLoad
            var sharedScope = FindFirstObjectByType<SharedServicesScope>();
            if (sharedScope == null)
            {
                // SharedServicesScope not found - this happens when playing a scene directly
                // from Unity Editor without going through _preload scene.
                // Phase 148: Check static instance tracker before creating dynamically
                if (SharedServicesScope.InstanceExists)
                {
                    // Instance exists but not found - might be in a different Unity scene state
                    sharedScope = FindFirstObjectByType<SharedServicesScope>();
                }
                if (sharedScope == null)
                {
                    // Create SharedServicesScope dynamically to enable DI.
                    Debug.LogWarning("GameSceneScope: SharedServicesScope NOT FOUND! Creating dynamically for Editor playback...");
                    sharedScope = CreateSharedServicesScope();
                }
            }

            if (sharedScope != null)
            {
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Found SharedServicesScope, setting as parent");
#endif
                EnqueueParent(sharedScope);
            }
            else
            {
                Debug.LogError("GameSceneScope: Failed to create SharedServicesScope! DI will not work.");
                return;
            }

            base.Awake();
        }

        /// <summary>
        /// Creates SharedServicesScope dynamically when _preload scene wasn't loaded.
        /// This enables playing Game/TutoPlayerGame scenes directly from the Unity Editor.
        /// </summary>
        private SharedServicesScope CreateSharedServicesScope()
        {
#if UNITY_EDITOR
            Debug.Log("GameSceneScope: Creating SharedServicesScope dynamically...");
#endif

            var sharedScopeGO = new GameObject("SharedServicesScope (Dynamic)");
            var sharedScope = sharedScopeGO.AddComponent<SharedServicesScope>();

            // SharedServicesScope.Awake() is called immediately by Unity when AddComponent runs,
            // which sets up DontDestroyOnLoad and triggers VContainer's initialization.

#if UNITY_EDITOR
            Debug.Log("GameSceneScope: SharedServicesScope created and initialized");
#endif
            return sharedScope;
        }

        protected override void Configure(IContainerBuilder builder)
        {
#if UNITY_EDITOR
            Debug.Log("GameSceneScope: Configure called");
#endif

            // Phase 155: Validate all required scene components before registration
            ValidateRequiredSceneComponents();

            // ============================================
            // SCENE MONOBEHAVIOURS (must be registered first for services that depend on them)
            // ============================================

            // CardPoolManager - required by CardInstantiationService
            var cardPoolManager = FindFirstObjectByType<CardPoolManager>();
            if (cardPoolManager != null)
            {
                builder.RegisterInstance(cardPoolManager);
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Registered CardPoolManager instance");
#endif
            }
            else
            {
                Debug.LogError("GameSceneScope: CardPoolManager NOT FOUND in scene!");
            }

            // InvocationMenuManager - required by InvocationMenuService
            var invocationMenuManager = FindFirstObjectByType<InvocationMenuManager>();
            if (invocationMenuManager != null)
            {
                builder.RegisterInstance(invocationMenuManager);
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Registered InvocationMenuManager instance");
#endif
            }
            else
            {
                Debug.LogError("GameSceneScope: InvocationMenuManager NOT FOUND in scene! IInvocationMenuService will not work.");
            }

            // RoundDisplayManager - required by RoundDisplayService
            var roundDisplayManager = FindFirstObjectByType<RoundDisplayManager>();
            if (roundDisplayManager != null)
            {
                builder.RegisterInstance(roundDisplayManager);
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Registered RoundDisplayManager instance");
#endif
            }
            else
            {
                Debug.LogError("GameSceneScope: RoundDisplayManager NOT FOUND in scene! IRoundDisplayService will not work.");
            }

            // InputManager - required by InputService
            var inputManager = FindFirstObjectByType<InputManager>();
            if (inputManager != null)
            {
                builder.RegisterInstance(inputManager);
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Registered InputManager instance");
#endif
            }
            else
            {
                Debug.LogError("GameSceneScope: InputManager NOT FOUND in scene!");
            }

            // Phase 127: UIManager removed - GameLoop now uses presenters directly

            // Phase 94: MessageBox - required by DialogService
            // Phase 156: Throw exception if MessageBox is missing (required for dialogs)
            var messageBox = FindFirstObjectByType<MessageBox>();
            if (messageBox == null)
            {
                throw new System.InvalidOperationException(
                    "GameSceneScope: MessageBox NOT FOUND in scene! " +
                    "This component is required for DialogService to show dialogs. " +
                    "Ensure MessageBox exists in the Game scene.");
            }
            builder.RegisterInstance(messageBox);
#if UNITY_EDITOR
            Debug.Log("GameSceneScope: Registered MessageBox instance");
#endif

            // Phase 94: CardSelector - required by DialogService
            // Phase 156: Throw exception if CardSelector is missing (required for card selection)
            var cardSelector = FindFirstObjectByType<CardSelector>();
            if (cardSelector == null)
            {
                throw new System.InvalidOperationException(
                    "GameSceneScope: CardSelector NOT FOUND in scene! " +
                    "This component is required for DialogService to show card selections. " +
                    "Ensure CardSelector exists in the Game scene.");
            }
            builder.RegisterInstance(cardSelector);
#if UNITY_EDITOR
            Debug.Log("GameSceneScope: Registered CardSelector instance");
#endif

            // ============================================
            // SCENE-SPECIFIC SERVICES
            // These depend on MonoBehaviours that only exist in this scene
            // ============================================

            // Phase 86: ICardPoolService - wraps CardPoolManager for DI
            builder.Register<ICardPoolService, CardPoolService>(Lifetime.Scoped);

            // Phase 90: ITutorialStateService - replaces DialogueTutoHandler singleton
            builder.Register<ITutorialStateService, TutorialStateService>(Lifetime.Scoped);

            // ICardCollectionService + ICardCollectionProvider - requires PlayerCardManager from scene
            // Phase 166: CardCollectionServiceAdapter now implements both interfaces
            builder.Register<CardCollectionServiceAdapter>(Lifetime.Scoped);
            builder.Register<ICardCollectionService>(container => container.Resolve<CardCollectionServiceAdapter>(), Lifetime.Scoped);
            builder.Register<ICardCollectionProvider>(container => container.Resolve<CardCollectionServiceAdapter>(), Lifetime.Scoped);

            // Phase 144: Override ICardFactory from parent (SharedServicesScope) with scene-scoped version.
            // IMPORTANT: SharedServicesScope also registers ICardFactory but with null ICardCollectionService.
            // This scene-scoped registration OVERRIDES the parent scope registration, providing access to
            // ICardCollectionService (which requires PlayerCardManager from the scene).
            // VContainer scope resolution: child scope registrations take precedence over parent scope.
            // Phase 146: Added documentation explaining the intentional override pattern.
            builder.Register<ICardFactory>(container =>
            {
                return new CardFactory(
                    container.Resolve<IEventBus>(),
                    container.Resolve<ICardCollectionProvider>(),
                    container.Resolve<IAbilityProvider>(),
                    container.Resolve<IFieldAbilityProvider>(),
                    container.Resolve<IEquipmentAbilityProvider>(),
                    container.Resolve<IEffectAbilityProvider>(),
                    container.Resolve<IConditionProvider>()
                );
            }, Lifetime.Scoped);

            // IPlayerStatusProvider - requires PlayerManager from scene
            // Phase 156: Throw exception if PlayerManager is missing (required for gameplay)
            var playerManager = FindFirstObjectByType<PlayerManager>();
            if (playerManager == null)
            {
                throw new System.InvalidOperationException(
                    "GameSceneScope: PlayerManager NOT FOUND in scene! " +
                    "This component is required for ICardPlacementService, CombatService, and ITurnService. " +
                    "Ensure PlayerManager exists in the Game scene.");
            }
            builder.RegisterInstance<IPlayerStatusProvider>(playerManager);
#if UNITY_EDITOR
            Debug.Log("GameSceneScope: Registered PlayerManager as IPlayerStatusProvider");
#endif

            // Canvas Transform for CombatService
            // Phase 156: Throw exception if Canvas is missing (required for UI)
            var canvas = FindFirstObjectByType<Canvas>();
            if (canvas == null)
            {
                throw new System.InvalidOperationException(
                    "GameSceneScope: Canvas NOT FOUND in scene! " +
                    "This component is required for CombatService and CanvasProviderService. " +
                    "Ensure a Canvas exists in the Game scene.");
            }
            builder.RegisterInstance(canvas.transform).As<Transform>();
#if UNITY_EDITOR
            Debug.Log("GameSceneScope: Registered Canvas Transform");
#endif

            // Phase 84 Fix: Set canvas on the singleton CanvasProviderService from parent scope
            // (ICanvasProvider is now registered in SharedServicesScope, we just set the canvas here)
            // Phase 156: Removed null checks - canvas, messageBox, cardSelector now guaranteed non-null
            builder.RegisterBuildCallback(container =>
            {
                var canvasProvider = container.Resolve<CanvasProviderService>();
                canvasProvider.SetCanvas(canvas.transform);
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Set canvas on CanvasProviderService from parent scope");
#endif

                // Phase 94: Set MessageBox and CardSelector on DialogService from parent scope
                // Phase 156: Simplified since messageBox/cardSelector guaranteed non-null
                var dialogService = container.Resolve<IDialogService>() as DialogService;
                if (dialogService == null)
                {
                    throw new System.InvalidOperationException(
                        "GameSceneScope: Failed to resolve IDialogService as DialogService. " +
                        "Ensure DialogService is properly registered in SharedServicesScope.");
                }
                dialogService.SetDialogComponents(messageBox, cardSelector);
                // The async message boxes (the Fistiland question before the draw) need the canvas: without it they log an error and answer no.
                dialogService.SetCanvas(canvas.transform);
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Set dialog components on DialogService from parent scope");
#endif
            });

            // ICardPlacementService - depends on ICardCollectionService, IPlayerStatusProvider
            builder.Register<ICardPlacementService, CardPlacementService>(Lifetime.Scoped);

            // ============================================
            // CONTRE (COUNTER) CARD RESOLUTION
            // Wires ContreCardPlayRequestedEvent (published by ContreCardHandler) to real
            // counter-effect resolution. Depends on scene-scoped ICardCollectionService.
            // ============================================
            builder.Register<JDG.Application.Abilities.Contre.ContreAbilityRegistry>(Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.ContreAbilityResolver>(Lifetime.Scoped);
            builder.Register<Services.ContreCardZonesAdapter>(Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.IContreCardZones>(
                container => container.Resolve<Services.ContreCardZonesAdapter>(), Lifetime.Scoped);
            // The moves of the Contre cards on the boards, with the rules of EffectCardScreen, InvocationCardScreen and CombatService
            builder.Register<JDG.Application.Abilities.Contre.IContreBoard, Services.ContreBoardAdapter>(Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.ContreReactionTracker>(Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.IContreReactionSnapshot>(
                container => container.Resolve<JDG.Application.Abilities.Contre.ContreReactionTracker>(), Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.IContrePendingAction, JDG.Application.Abilities.Contre.ContrePendingAction>(Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.ContreCardResolutionService>(Lifetime.Scoped);

            // ============================================
            // CONTRE REACTION WINDOW (reactive "interrupt window")
            // Lets the waiting (non-active) player play a Contre card during the opponent's
            // turn, matching the real rule that Contre cards can be used at any time.
            //
            // Tutorial guardrail: the tutorial's "opponent" is scripted, not a second human able
            // to act on a Pass button, so the only window there is the one of the script (L'Elfette,
            // answered by TutoContreReactionPromptPresenter): the random cards of the two hands open
            // none. Known by its game loop: TutoSceneInitializer is in no scene.
            // ============================================
            var isTutorialScene = FindObjectsByType<TutoPlayerGameLoop>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length > 0;
            builder.Register<JDG.Application.Abilities.Contre.IContreEligibility, JDG.Application.Abilities.Contre.ContreEligibility>(Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.ContreReactionWindowService>(container =>
                new JDG.Application.Abilities.Contre.ContreReactionWindowService(
                    container.Resolve<IEventBus>(),
                    container.Resolve<JDG.Application.Abilities.Contre.IContreCardZones>(),
                    accepts: isTutorialScene
                        ? trigger => (trigger.PlayedCard as IInGameCard)?.Title == CardNameMappings.CardNameMap[CardNames.LElfette]
                        : null,
                    eligibility: container.Resolve<JDG.Application.Abilities.Contre.IContreEligibility>()),
                Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.IContreReactionWindowService>(
                container => container.Resolve<JDG.Application.Abilities.Contre.ContreReactionWindowService>(), Lifetime.Scoped);

            builder.Register<JDG.Application.Abilities.Contre.IAttackReactionGate, JDG.Application.Abilities.Contre.AttackReactionGate>(Lifetime.Scoped);
            builder.Register<JDG.Application.Abilities.Contre.ContreTriggerRouter>(Lifetime.Scoped);

            // Populate the registry and eagerly resolve the event subscribers so they start
            // observing the EventBus before gameplay begins.
            builder.RegisterBuildCallback(container =>
            {
                var contreRegistry = container.Resolve<JDG.Application.Abilities.Contre.ContreAbilityRegistry>();
                JDG.Application.Abilities.Contre.ContreAbilityRegistrar.RegisterAll(contreRegistry);

                // Resolving these activates their EventBus subscriptions (constructors subscribe).
                container.Resolve<JDG.Application.Abilities.Contre.ContreReactionTracker>();
                container.Resolve<JDG.Application.Abilities.Contre.ContreCardResolutionService>();
                container.Resolve<JDG.Application.Abilities.Contre.ContreReactionWindowService>();
                container.Resolve<JDG.Application.Abilities.Contre.ContreTriggerRouter>();

#if UNITY_EDITOR
                Debug.Log($"GameSceneScope: Contre resolution ready ({contreRegistry.Count} counter effects registered); " +
                    $"reaction windows {(isTutorialScene ? "for L'Elfette only (tutorial scene)" : "enabled")}");
#endif
            });

            // CombatService - depends on ICardCollectionService, IPlayerStatusProvider, Transform
            builder.Register<CombatService>(Lifetime.Scoped);
            builder.Register<ICombatService>(c => c.Resolve<CombatService>(), Lifetime.Scoped);
            builder.Register<ICombatQueryService>(c => c.Resolve<CombatService>(), Lifetime.Scoped);

            // ICardInstantiationService - depends on CardPoolManager (registered above)
            builder.Register<ICardInstantiationService, CardInstantiationService>(Lifetime.Scoped);

            // IDeckInitializationService - depends on IDeckManagementService (parent), ICardInstantiationService
            builder.Register<IDeckInitializationService, DeckInitializationService>(Lifetime.Scoped);

            // IInvocationMenuService - for UI menu
            builder.Register<IInvocationMenuService, InvocationMenuService>(Lifetime.Scoped);

            // IRoundDisplayService
            builder.Register<IRoundDisplayService, RoundDisplayService>(Lifetime.Scoped);

            // IInputService - depends on InputManager (registered above)
            builder.Register<IInputService, InputService>(Lifetime.Scoped);

            // IRaycastService - depends on IInputService
            builder.Register<IRaycastService, RaycastService>(Lifetime.Scoped);

            // Services that need PlayerCardManagers (player1 and player2)
            // Player one first, as the PlayerCards of each manager says (never the order Unity returns objects in)
            var playerCardManagers = PlayerCardManager.FindInPlayerOrder();
            if (playerCardManagers.Length < 2)
            {
                var errorMessage = $"GameSceneScope: Expected 2 PlayerCardManagers, found {playerCardManagers.Length}. " +
                    "Ensure both Player1 and Player2 GameObjects have PlayerCardManager components in the Game scene.";
                Debug.LogError(errorMessage);
                throw new System.InvalidOperationException(errorMessage);
            }

            // Player one first: see PlayerCardManager.FindInPlayerOrder()
            var player1CardManager = playerCardManagers[0];
            var player2CardManager = playerCardManagers[1];

            // F58: the card rules, choice windows and lifetimes of the effect cards carried out on the screen
            // F64: also the four cards Bloue touche, Quart de smiley sur la main, Filtre dégueulasse FMV and
            // Convocation au lycée; it takes the IAbilityExecutor singleton of the root scope (field bonus, field family)
            // One instance under both types: it holds what each effect card undoes when it leaves (ContreBoardAdapter takes the class)
            builder.Register<IEffectCardScreen, EffectCardScreen>(Lifetime.Scoped).AsSelf();

            // ITurnService - depends on GameStateService, PlayerCardManagers, IPlayerStatusProvider, ICardSyncService, Transform
            // Phase 151: Added ICardSyncService for SourceCard conversion in ability contexts
            // Phase 156: Note - lambdas capture MonoBehaviour references. This is safe because:
            // 1. GameSceneScope (LifetimeScope) is destroyed on scene unload
            // 2. VContainer disposes the container, releasing these lambdas
            // 3. Services are Scoped lifetime, destroyed with the container
            // F64: the effect card screen is the last-but-one argument: TurnService.HandleEndTurn calls its OnTurnEnd
            // (Convocation au lycée asks whether it is kept) and OnTurnStart moves the cards whose time ends.
            builder.Register<ITurnService>(container =>
            {
                return new TurnService(
                    container.Resolve<GameStateService>(),
                    player1CardManager,
                    player2CardManager,
                    container.Resolve<IPlayerStatusProvider>(),
                    container.Resolve<ICardSyncService>(),
                    container.Resolve<Transform>(),
                    container.Resolve<IEffectCardScreen>(),
                    container.Resolve<IInvocationCardScreen>()
                );
            }, Lifetime.Scoped);

            // ICardDrawService - depends on GameStateService, PlayerCardManagers
            // Phase 156: Same safety note as ITurnService above
            builder.Register<ICardDrawService>(container =>
            {
                // F59: the dialog service and the texts are for the Fistiland question before the draw
                return new CardDrawService(
                    container.Resolve<GameStateService>(),
                    player1CardManager,
                    player2CardManager,
                    container.Resolve<IDialogService>(),
                    container.Resolve<ILocalizationService>(),
                    container.Resolve<Transform>()
                );
            }, Lifetime.Scoped);

            // F57: what the two PlayerCards and the life points show, as the players of IPlayerRepository.
            // Attached to the repository in the build callback below. Disposing it detaches it.
            builder.Register<ScreenPlayerMirror>(container =>
            {
                return new ScreenPlayerMirror(
                    player1CardManager.GetComponent<PlayerCards>(),
                    player2CardManager.GetComponent<PlayerCards>(),
                    container.Resolve<IPlayerService>(),
                    container.Resolve<IPlayerRepository>() as PlayerRepository
                );
            }, Lifetime.Scoped);

#if UNITY_EDITOR
            Debug.Log("GameSceneScope: Registered ITurnService and ICardDrawService with PlayerCardManagers");
            Debug.Log("GameSceneScope: Scene-specific services registered");
#endif

            // ============================================
            // MANUAL INJECTION for scene MonoBehaviours
            // ============================================
            builder.RegisterBuildCallback(container =>
            {
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Injecting dependencies into scene MonoBehaviours...");
#endif

                // F57: a game starts with its two players at full life, and the players of IPlayerRepository
                // follow the screen from now on (before PlayerStatus reads its life points in Start).
                container.Resolve<IPlayerService>().ResetPlayers();

                // F58: GameStateService is a singleton of the shared scope, so a game would start with the phase, turn
                // and current player the previous game ended on (GameLoop.Draw expects Draw, turn 0, player one).
                container.Resolve<GameStateService>().ResetGame();
                var playerRepository = container.Resolve<IPlayerRepository>() as PlayerRepository;
                if (playerRepository == null)
                {
                    throw new System.InvalidOperationException(
                        "GameSceneScope: IPlayerRepository is not a PlayerRepository; the players of the game cannot follow the screen.");
                }
                playerRepository.Attach(container.Resolve<ScreenPlayerMirror>());

                // ============================================
                // CRITICAL ORDER DEPENDENCY - DO NOT REORDER
                // ============================================
                // TutoSceneInitializer MUST be injected FIRST (before PlayerCards)
                // to ensure tutorial decks are built when loading TutoPlayerGame directly from Editor.
                // Without this, PlayerCards.Construct() gets empty decks and GameOver() triggers.
                //
                // Phase 156: Added explicit check for tutorial scene
                var tutoInitializers = FindObjectsByType<TutoSceneInitializer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                if (tutoInitializers.Length > 0)
                {
#if UNITY_EDITOR
                    Debug.Log($"GameSceneScope: Tutorial scene detected ({tutoInitializers.Length} TutoSceneInitializer) - injecting first");
#endif
                    InjectAllOfType<TutoSceneInitializer>(container);
                }

                // Inject PlayerCards AFTER TutoSceneInitializer (order is critical for tutorials)
                InjectAllOfType<PlayerCards>(container);
                InjectAllOfType<PlayerStatus>(container);
                InjectAllOfType<CardLocation>(container);
                InjectAllOfType<GameLoop>(container);
                InjectAllOfType<PlayerManager>(container);
                InjectAllOfType<HealthUI>(container);
                InjectAllOfType<RoundDisplayManager>(container);
                InjectAllOfType<CardPoolManager>(container);
                InjectAllOfType<InputManager>(container);
                // Phase 127: UIManager removed - no longer needed
                InjectAllOfType<InvocationMenuManager>(container);
                InjectAllOfType<InvocationFunctions>(container);
                InjectAllOfType<FieldFunctions>(container);
                InjectAllOfType<EffectFunctions>(container);
                InjectAllOfType<EquipmentFunctions>(container);
                InjectAllOfType<ContreFunctions>(container);
                InjectAllOfType<ContreReactionPromptPresenter>(container);
                InjectAllOfType<ContreCardPickerPresenter>(container);
                InjectAllOfType<InGameMenuScript>(container);
                InjectAllOfType<HandCardDisplay>(container);
                InjectAllOfType<OnHover>(container);
                InjectAllOfType<MessageBox>(container);
                InjectAllOfType<CardSelector>(container);
                InjectAllOfType<DisplayCards>(container);
                InjectAllOfType<CardDisplay>(container);
                InjectAllOfType<UpdateDescription>(container);
                InjectAllOfType<TutoInvocationFunctions>(container);

                // Phase 133: Tutorial UI components with [Inject]
                InjectAllOfType<TutoHandCardDisplay>(container);
                InjectAllOfType<DialogueUI>(container);
                InjectAllOfType<VideoPlayerObserver>(container);
                InjectAllOfType<HighLightCard>(container);
                InjectAllOfType<HighLightButton>(container);
                InjectAllOfType<HighLightPlane>(container);
                InjectAllOfType<HighLightPhysicalCard>(container);
                InjectAllOfType<HightLightText>(container);
                InjectAllOfType<TutoInGameMenuScript>(container);

                // The other player may react before a card is put down
                var reactionGate = container.Resolve<JDG.Application.Abilities.Contre.IAttackReactionGate>();
                ForAllOfType<InvocationFunctions>(each => each.SetReactionGate(reactionGate));
                ForAllOfType<FieldFunctions>(each => each.SetReactionGate(reactionGate));
                ForAllOfType<EffectFunctions>(each => each.SetReactionGate(reactionGate));
                ForAllOfType<EquipmentFunctions>(each => each.SetReactionGate(reactionGate));
                var contreBoard = container.Resolve<JDG.Application.Abilities.Contre.IContreBoard>();
                ForAllOfType<InGameMenuScript>(each => each.SetContreBoard(contreBoard));
                ForAllOfType<InGameMenuScript>(menu => ForAllOfType<GameLoop>(loop => loop.SetCardMenu(menu)));

                // Phase 155: Log summary of any injection failures
                LogInjectionSummary();

#if UNITY_EDITOR
                Debug.Log("GameSceneScope: Injection complete");
#endif
            });
        }

        // Phase 155: Track injection failures for summary logging
        private int _injectionFailureCount = 0;
        private readonly System.Collections.Generic.List<string> _failedInjections = new System.Collections.Generic.List<string>();

        private static void ForAllOfType<T>(System.Action<T> action) where T : Component
        {
            foreach (var component in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)) action(component);
        }

        private void InjectAllOfType<T>(IObjectResolver container) where T : Component
        {
            // Include inactive GameObjects to ensure components on disabled parents get injected
            // This is critical for HandCardDisplay which is on an inactive handScreen parent
            var components = FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var c in components)
            {
                try
                {
                    container.Inject(c);
                }
                catch (System.Exception ex)
                {
                    _injectionFailureCount++;
                    _failedInjections.Add($"{typeof(T).Name}: {ex.Message}");
                    Debug.LogError($"GameSceneScope: Failed to inject {typeof(T).Name}: {ex.Message}");
                }
            }
            if (components.Length > 0)
            {
#if UNITY_EDITOR
                Debug.Log($"GameSceneScope: Injected {components.Length} {typeof(T).Name}");
#endif
            }
        }

        /// <summary>
        /// Phase 155: Logs a summary of any injection failures.
        /// Call at the end of RegisterBuildCallback.
        /// </summary>
        private void LogInjectionSummary()
        {
            if (_injectionFailureCount > 0)
            {
                Debug.LogError($"GameSceneScope: INJECTION FAILURES - {_injectionFailureCount} components failed to inject!\n" +
                    "Failed components:\n  - " + string.Join("\n  - ", _failedInjections) +
                    "\n\nSome game features may not work correctly.");
            }
            else
            {
#if UNITY_EDITOR
                Debug.Log("GameSceneScope: All component injections successful");
#endif
            }
        }

        /// <summary>
        /// Phase 155: Validates that all required scene components exist before DI registration.
        /// Fails fast with a clear error message if any critical components are missing.
        /// </summary>
        private void ValidateRequiredSceneComponents()
        {
            var missingComponents = new System.Collections.Generic.List<string>();

            // Critical MonoBehaviours that services depend on
            if (FindFirstObjectByType<CardPoolManager>() == null)
                missingComponents.Add("CardPoolManager (required by ICardPoolService)");

            if (FindFirstObjectByType<InvocationMenuManager>() == null)
                missingComponents.Add("InvocationMenuManager (required by IInvocationMenuService)");

            if (FindFirstObjectByType<RoundDisplayManager>() == null)
                missingComponents.Add("RoundDisplayManager (required by IRoundDisplayService)");

            if (FindFirstObjectByType<InputManager>() == null)
                missingComponents.Add("InputManager (required by IInputService)");

            if (FindFirstObjectByType<MessageBox>() == null)
                missingComponents.Add("MessageBox (required by IDialogService)");

            if (FindFirstObjectByType<CardSelector>() == null)
                missingComponents.Add("CardSelector (required by IDialogService)");

            if (FindFirstObjectByType<PlayerManager>() == null)
                missingComponents.Add("PlayerManager (required by IPlayerStatusProvider)");

            // Check for PlayerCardManagers (need exactly 2)
            // Phase 156: Fixed - was checking PlayerCards instead of PlayerCardManager
            // PlayerCardManager is what ITurnService and ICardDrawService depend on (see line 288)
            var playerCardManagers = FindObjectsByType<PlayerCardManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (playerCardManagers.Length < 2)
                missingComponents.Add($"PlayerCardManager (found {playerCardManagers.Length}, need 2 for ITurnService/ICardDrawService)");

            if (missingComponents.Count > 0)
            {
                var errorMessage = "GameSceneScope: CRITICAL - Missing required scene components!\n" +
                                   "The following components must exist in the game scene:\n  - " +
                                   string.Join("\n  - ", missingComponents) +
                                   "\n\nPlease verify that the scene is properly configured with all required prefabs.";

                Debug.LogError(errorMessage);

                // Phase 157: Always throw exception for missing critical components.
                // Previously only threw in Editor, which allowed builds to start with missing
                // components and crash later with confusing null reference errors.
                throw new System.InvalidOperationException(errorMessage);
            }
        }

        /// <summary>
        /// Phase 144: Clear canvas reference on scene unload to prevent stale references.
        /// </summary>
        protected override void OnDestroy()
        {
#if UNITY_EDITOR
            Debug.Log("GameSceneScope: OnDestroy called");
#endif

            // Clear canvas reference from singleton service
            try
            {
                var canvasProvider = Container?.Resolve<CanvasProviderService>();
                canvasProvider?.ClearCanvas();
            }
            catch (System.Exception)
            {
                // Container might already be disposed, which is fine
            }

            // F57: the mirror follows the PlayerCards of this scene; once they go, the repository must stop reading them.
            // Disposing twice (the container disposes it too) does nothing.
            try
            {
                Container?.Resolve<ScreenPlayerMirror>()?.Dispose();
            }
            catch (System.Exception)
            {
                // Container might already be disposed, which is fine
            }

            base.OnDestroy();
        }
    }
}
