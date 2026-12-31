using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Cards;
using Cards.InvocationCards;
using JDG.Application;
using JDG.Application.Abilities;
using JDG.Application.Abilities.Implementations;
using JDG.Application.Cards;
using JDG.Application.Repositories;
using JDG.Application.Services;
using JDG.Application.UseCases;
using JDG.Bridge;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using JDG.Infrastructure.Cards.Handlers;
using JDG.Infrastructure.Events;
using JDG.Infrastructure.Repositories;
using JDG.Infrastructure.Services;
using JDG.Presentation.Presenters;
using JDG.Presentation.Views;
using Newtonsoft.Json.Linq;
using Services;
using UnityEngine;
using VContainer;
using Object = UnityEngine.Object;

namespace JDG.CardRules
{
    /// <summary>
    /// F69: a game of JDG played in EditMode with no scene and no screen, through the services a game uses for placement,
    /// abilities, turns and combat (the same classes, built with the same arguments as <c>GameSceneScope</c> does). Only the
    /// dialogs, the views, the canvas, the card pool and the audio are replaced. Players are the ints 1 and 2.
    /// </summary>
    public sealed class CardRuleGame : IDisposable
    {
        private const int DeckSize = 30;
        private const int HandSize = 5;
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly string[] HandlerNames =
        {
            "InvocationCards_CollectionChanged", "YellowCards_CollectionChanged", "HandCards_CollectionChanged", "EffectCards_CollectionChanged"
        };

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<string> _errors = new List<string>();
        private readonly ScriptedDialogService _dialogs;
        private readonly List<Card> _pool;
        private readonly List<Card> _filler;
        private readonly Dictionary<string, Card> _byTitle = new Dictionary<string, Card>();
        private readonly Card _playerCard;
        private readonly IObjectResolver _container;
        private readonly GameStateService _state;
        private readonly IPlayerService _players;
        private readonly ICardFactory _factory;
        private readonly ICardPlacementService _placement;
        private readonly CombatService _combat;
        private readonly ITurnService _turns;
        private readonly ICardDrawService _draw;
        private readonly IPlayerStatusProvider _statuses;
        private readonly IEventBus _bus;
        private readonly ICardCollectionService _collections;
        private readonly Transform _canvas;
        private readonly PlayerCards[] _cards = new PlayerCards[2];
        private readonly PlayerStatus[] _status = new PlayerStatus[2];
        private readonly RecordingMenuView _menu = new RecordingMenuView();
        private readonly RecordingRoundView _roundView = new RecordingRoundView();
        private readonly RoundDisplayPresenter _roundPresenter;
        private readonly Dictionary<CardType, CardHandler> _handlers = new Dictionary<CardType, CardHandler>();
        private readonly List<InGameCard> _dealt = new List<InGameCard>();
        private readonly List<NotifyCollectionChangedEventHandler>[] _hooks = { new List<NotifyCollectionChangedEventHandler>(), new List<NotifyCollectionChangedEventHandler>() };
        private readonly ScreenPlayerMirror _mirror;
        private readonly UnityEngine.Application.LogCallback _logHook;
        private bool _disposed;
        private bool _gameOver;
        private readonly List<InGameInvocationCard> _acted = new List<InGameInvocationCard>();

        /// <summary>
        /// Builds the services and the GameObjects once (two PlayerCards, two PlayerStatus, a canvas transform) and loads the
        /// cards once. <c>TutorialScene.IsActive</c> is false: no scene is loaded. It hooks the log to record exceptions.
        /// </summary>
        public CardRuleGame()
        {
            _logHook = OnLog;
            UnityEngine.Application.logMessageReceived += _logHook;
            _dialogs = new ScriptedDialogService(_errors);

            _pool = Resources.LoadAll<Card>("Cards").ToList();
            var playerTitle = CardNameMappings.CardNameMap[CardNames.Player];
            _playerCard = _pool.First(card => card.Title == playerTitle);

            // The objects of the screen the services work on
            var canvasObject = Make("Canvas");
            _canvas = canvasObject.transform;
            var menuObject = Make("MiniMenu");
            var managers = new PlayerCardManager[2];
            for (var i = 0; i < 2; i++)
            {
                var holder = Make($"Player{i + 1}Cards");
                managers[i] = holder.AddComponent<PlayerCardManager>();
                _cards[i] = holder.AddComponent<PlayerCards>();
                managers[i].GetType().GetMethod("Awake", Any)?.Invoke(managers[i], null);
                SetField(_cards[i], "_isPlayerOne", i == 0);
                SetField(_cards[i], "playerInvocationCard", _playerCard as InvocationCard);
                SetField(_cards[i], "canvas", _canvas);
                var statusObject = Make($"Player{i + 1}Status");
                _status[i] = statusObject.AddComponent<PlayerStatus>();
                SetField(_status[i], "isP1", i == 0);
            }

            SetField(_cards[0], "opponentPlayerCards", _cards[1]);
            SetField(_cards[1], "opponentPlayerCards", _cards[0]);
            var playerManager = Make("PlayerManager").AddComponent<PlayerManager>();
            SetField(playerManager, "playerStatus1", _status[0]);
            SetField(playerManager, "playerStatus2", _status[1]);

            var builder = new ContainerBuilder();
            Register(builder, managers, playerManager);
            _container = builder.Build();

            _bus = _container.Resolve<IEventBus>();
            _state = _container.Resolve<GameStateService>();
            _players = _container.Resolve<IPlayerService>();
            _factory = _container.Resolve<ICardFactory>();
            _placement = _container.Resolve<ICardPlacementService>();
            _combat = _container.Resolve<CombatService>();
            _turns = _container.Resolve<ITurnService>();
            _draw = _container.Resolve<ICardDrawService>();
            _statuses = playerManager;
            _collections = _container.Resolve<ICardCollectionService>();

            // What SharedServicesScope does once the container is built
            var localization = _container.Resolve<ILocalizationService>();
            LegacySystemInitializer.Initialize(localization);
            LegacySystemInitializer.LoadCards(_container.Resolve<ICardRepository>());
            typeof(JDG.DI.SharedServicesScope).GetMethod("RegisterAllAbilities", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { _container });

            // What GameSceneScope does: the players follow the screen, then every scene object is injected
            _players.ResetPlayers();
            _state.ResetGame();
            var repository = (PlayerRepository)_container.Resolve<IPlayerRepository>();
            _mirror = new ScreenPlayerMirror(_cards[0], _cards[1], _players, repository);
            repository.Attach(_mirror);
            for (var i = 0; i < 2; i++)
            {
                _container.Inject(_cards[i]);
                _container.Inject(_status[i]);
                Invoke(_status[i], "Start");
            }

            _container.Inject(playerManager);
            Invoke(playerManager, "Start");

            var roundText = new RoundDisplayPresenter(_roundView, _bus, localization) { NamesPlayerWhoPlays = true };
            _roundPresenter = roundText;
            _bus.Subscribe<GameOverEvent>(_ => GameOver());

            // The components that carry out "Poser la carte": they listen to the event bus, as in the scene
            AddFunctions<_Scripts.Cards.InvocationCards.InvocationFunctions>("canvas", menuObject);
            AddFunctions<global::Cards.FieldCards.FieldFunctions>("canvas", menuObject);
            AddFunctions<global::Cards.EffectCards.EffectFunctions>("canvas", menuObject);
            AddFunctions<global::Cards.EquipmentCards.EquipmentFunctions>("canvas", menuObject);

            // The handlers of "Poser la carte", the same classes InGameMenuScript builds
            var provider = _container.Resolve<ICardCollectionProvider>();
            var effectScreen = _container.Resolve<IEffectCardScreen>();
            _menu.Bind(_state);
            _handlers[CardType.Invocation] = new InvocationCardHandler(_menu, provider, localization, _bus);
            _handlers[CardType.Effect] = new EffectCardHandler(_menu, provider, localization, _bus, effectScreen);
            _handlers[CardType.Contre] = new ContreCardHandler(_menu, provider, localization, _bus);
            _handlers[CardType.Field] = new FieldCardHandler(_menu, provider, localization, _bus);
            _handlers[CardType.Equipment] = new EquipmentCardHandler(_menu, provider, localization, _bus);

            // Which cards a game can be filled with: the pool without Player and without what CardChoice.FilterCards leaves out
            _filler = _pool.Where(card => card.Title != playerTitle && card.Type != CardType.Contre
                && card.Title != CardNameMappings.CardNameMap[CardNames.AttaqueDeLaTourEiffel]
                && card.Title != CardNameMappings.CardNameMap[CardNames.BlagueInterdite]
                && card.Title != CardNameMappings.CardNameMap[CardNames.UnBonTuyau]).ToList();
            foreach (var card in _pool)
            {
                Remember(card.Title, card);
                Remember(localization.GetCardTitle(CardIdGenerator.GenerateCardId(card.name)), card);
            }

            Hook(0);
            Hook(1);
        }

        // ---- construction ------------------------------------------------------------------------------------------

        private void Register(ContainerBuilder builder, PlayerCardManager[] managers, PlayerManager playerManager)
        {
            builder.Register<IEventBus, EventBus>(Lifetime.Singleton);
            builder.Register<ICardRepository, CardRepository>(Lifetime.Singleton);
            builder.Register<IDeckRepository, DeckRepository>(Lifetime.Singleton);
            builder.Register<IPlayerRepository, PlayerRepository>(Lifetime.Singleton);
            builder.Register<IGameStateRepository, GameStateRepository>(Lifetime.Singleton);
            builder.Register<GameStateService>(Lifetime.Singleton);
            builder.RegisterInstance<IAudioService>(new SilentAudio());
            builder.Register<ILocalizationService, LocalizationService>(Lifetime.Singleton);
            builder.RegisterInstance<IDialogService>(_dialogs);
            builder.Register<IPlayerService, PlayerService>(Lifetime.Singleton);
            builder.Register<ICardSelectionService, CardSelectionService>(Lifetime.Singleton);
            builder.Register<ICombatLogic, CombatLogic>(Lifetime.Singleton);
            builder.Register<ICardPlacementLogic, CardPlacementLogic>(Lifetime.Singleton);
            builder.Register<IFieldAbilityProvider, FieldAbilityProviderService>(Lifetime.Singleton);
            builder.Register<IEquipmentAbilityProvider, EquipmentAbilityProviderService>(Lifetime.Singleton);
            builder.Register<IEffectAbilityProvider, EffectAbilityProviderService>(Lifetime.Singleton);
            builder.Register<IConditionProvider, ConditionProviderService>(Lifetime.Singleton);

            builder.Register(container => new CardCollectionService(container.Resolve<GameStateService>(), managers[0], managers[1]), Lifetime.Singleton)
                .As<ICardCollectionService>().As<ICardCollectionProvider>();
            // The factory of the menu (SharedServicesScope), which makes the cards of a real duel: it knows no collection of the scene
            builder.Register<ICardFactory>(container => new CardFactory(
                container.Resolve<IEventBus>(),
                null,
                container.Resolve<IAbilityProvider>(),
                container.Resolve<IFieldAbilityProvider>(),
                container.Resolve<IEquipmentAbilityProvider>(),
                container.Resolve<IEffectAbilityProvider>(),
                container.Resolve<IConditionProvider>()), Lifetime.Singleton);

            builder.Register<DrawCardUseCase>(Lifetime.Transient);
            builder.Register<ResetCardsForNewTurnUseCase>(Lifetime.Transient);
            builder.Register<HandleHandCardsChangeUseCase>(Lifetime.Transient);
            builder.Register<HandleFieldCardChangedUseCase>(Lifetime.Transient);
            builder.Register<HandleCardAddedToFieldUseCase>(Lifetime.Transient);
            builder.Register<HandleCardRemovedFromFieldUseCase>(Lifetime.Transient);
            builder.Register<HandleCardDeathUseCase>(Lifetime.Transient);
            builder.Register<SummonPlayerEntityUseCase>(Lifetime.Transient);

            builder.Register(container =>
            {
                var provider = new CanvasProviderService();
                provider.SetCanvas(_canvas);
                return provider;
            }, Lifetime.Singleton).As<ICanvasProvider>().AsSelf();
            builder.Register<ICardStateService, CardStateService>(Lifetime.Singleton);
            builder.Register<ICardSyncService, CardSyncService>(Lifetime.Singleton);
            builder.Register<StarOrder>(Lifetime.Singleton);
            builder.Register<IInvocationCardScreen, InvocationCardScreen>(Lifetime.Singleton);
            builder.Register<IAbilityExecutor, AbilityExecutorAdapter>(Lifetime.Singleton);

            builder.Register<AbilityRegistry>(Lifetime.Singleton);
            builder.Register<AbilityManager>(Lifetime.Singleton);
            builder.Register<IAbilityProvider, AbilityProviderService>(Lifetime.Singleton);
            builder.Register<DrawCardsAbilityFactory>(Lifetime.Singleton);
            builder.Register<DestroyCardAbilityFactory>(Lifetime.Singleton);
            builder.Register<DeckSearchAbilityFactory>(Lifetime.Singleton);
            builder.Register<SacrificeAbilityFactory>(Lifetime.Singleton);
            builder.Register<StatModifierAbilityFactory>(Lifetime.Singleton);
            builder.Register<ProtectionAbilityFactory>(Lifetime.Singleton);
            builder.Register<CombatAbilityFactory>(Lifetime.Singleton);
            builder.Register<SpecialAbilityFactory>(Lifetime.Singleton);

            // GameSceneScope: what the game scene adds
            builder.RegisterInstance<ICardPoolService>(new NoCardPool());
            builder.RegisterInstance<IDeckInitializationService>(new NoDeckInitialization());
            builder.RegisterInstance<IPlayerStatusProvider>(playerManager);
            builder.RegisterInstance(_canvas).As<Transform>();
            builder.Register<IEffectCardScreen, EffectCardScreen>(Lifetime.Singleton);
            builder.Register<ICardPlacementService, CardPlacementService>(Lifetime.Singleton);
            builder.Register<CombatService>(Lifetime.Singleton);
            builder.Register<ICombatService>(container => container.Resolve<CombatService>(), Lifetime.Singleton);
            builder.Register<ICombatQueryService>(container => container.Resolve<CombatService>(), Lifetime.Singleton);
            builder.Register<ITurnService>(container => new TurnService(
                container.Resolve<GameStateService>(),
                managers[0],
                managers[1],
                container.Resolve<IPlayerStatusProvider>(),
                container.Resolve<ICardSyncService>(),
                container.Resolve<Transform>(),
                container.Resolve<IEffectCardScreen>(),
                container.Resolve<IInvocationCardScreen>()), Lifetime.Singleton);
            builder.Register<ICardDrawService>(container => new CardDrawService(
                container.Resolve<GameStateService>(),
                managers[0],
                managers[1],
                container.Resolve<IDialogService>(),
                container.Resolve<ILocalizationService>(),
                container.Resolve<Transform>()), Lifetime.Singleton);
        }

        private void AddFunctions<T>(string canvasField, GameObject menu) where T : Component
        {
            var holder = Make(typeof(T).Name);
            var component = holder.AddComponent<T>();
            SetField(component, canvasField, _canvas, true);
            SetField(component, "miniCardMenu", menu, true);
            _container.Inject(component);
            Invoke(component, "Start");
        }

        private GameObject Make(string name)
        {
            var made = new GameObject(name);
            _objects.Add(made);
            return made;
        }

        private static void SetField(object target, string name, object value, bool optional = false)
        {
            var type = target.GetType();
            FieldInfo field = null;
            while (type != null && field == null)
            {
                field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                type = type.BaseType;
            }

            if (field == null)
            {
                if (optional) return;
                throw new MissingFieldException(target.GetType().Name, name);
            }

            field.SetValue(target, value);
        }

        private static void Invoke(object target, string name)
        {
            var method = target.GetType().GetMethod(name, Any);
            if (method == null) throw new MissingMethodException(target.GetType().Name, name);
            method.Invoke(target, null);
        }

        private void Remember(string title, Card card)
        {
            if (string.IsNullOrEmpty(title)) return;
            var key = title.Normalize(NormalizationForm.FormC);
            if (!_byTitle.ContainsKey(key)) _byTitle[key] = card;
        }

        // An exception logged with Debug.LogException, or one the event bus caught in a handler (it logs it as an error and goes on).
        private void OnLog(string condition, string stackTrace, LogType type)
        {
            var caught = type == LogType.Error && condition.StartsWith("EventBus: Error in handler", StringComparison.Ordinal);
            if (type == LogType.Exception || caught)
            {
                var end = condition.IndexOf('\n');
                _errors.Add($"log: {(end < 0 ? condition : condition.Substring(0, end))}");
            }
        }

        private void Hook(int index)
        {
            var cards = _cards[index];
            var collections = new INotifyCollectionChanged[] { cards.InvocationCards, cards.YellowCards, cards.HandCards, cards.EffectCards };
            for (var i = 0; i < collections.Length; i++)
            {
                var method = typeof(PlayerCards).GetMethod(HandlerNames[i], BindingFlags.Instance | BindingFlags.NonPublic);
                var handler = (NotifyCollectionChangedEventHandler)Delegate.CreateDelegate(typeof(NotifyCollectionChangedEventHandler), cards, method);
                collections[i].CollectionChanged += handler;
                _hooks[index].Add(handler);
            }
        }

        private void Unhook(int index)
        {
            if (_hooks[index].Count == 0) return;
            var cards = _cards[index];
            var collections = new INotifyCollectionChanged[] { cards.InvocationCards, cards.YellowCards, cards.HandCards, cards.EffectCards };
            for (var i = 0; i < collections.Length; i++) collections[i].CollectionChanged -= _hooks[index][i];
            _hooks[index].Clear();
        }

        // ---- cases and dealing -------------------------------------------------------------------------------------

        /// <summary>The ids of the group <c>cards</c> or <c>pairs</c> of the file, in file order.</summary>
        public static string[] CaseIds(string path, string group)
        {
            return ReadGroup(path, group).Select(entry => (string)entry["id"]).ToArray();
        }

        /// <summary>Starts the case of this id of the file: its <c>p1</c> and <c>p2</c> are dealt.</summary>
        public void StartCase(string path, string id)
        {
            foreach (var group in new[] { "cards", "pairs" })
            {
                foreach (var entry in ReadGroup(path, group))
                {
                    if ((string)entry["id"] != id) continue;
                    Start(Titles(entry["p1"]), Titles(entry["p2"]));
                    return;
                }
            }

            throw new ArgumentException($"{id}: no case in card-rule-cases.json");
        }

        private static string[] Titles(JToken token) => token == null ? new string[0] : token.Select(each => (string)each).ToArray();

        private static IEnumerable<JToken> ReadGroup(string path, string group)
        {
            var full = Path.GetFullPath(path);
            if (!File.Exists(full)) throw new FileNotFoundException("card-rule-cases.json not found", full);
            var root = JObject.Parse(File.ReadAllText(full));
            return root[group] ?? throw new ArgumentException($"{group}: no such group in card-rule-cases.json");
        }

        /// <summary>The title of every card asset except Player, in <c>Resources.LoadAll</c> order.</summary>
        public static string[] DeckCardTitles()
        {
            var playerTitle = CardNameMappings.CardNameMap[CardNames.Player];
            return Resources.LoadAll<Card>("Cards").Where(card => card.Title != playerTitle).Select(card => card.Title).ToArray();
        }

        /// <summary>
        /// Starts a game: the zones, the services' state, life, shields and blocks are reset in place, both decks are dealt
        /// (the named cards first, then filled to 30 from the pool in its order; the hand is the first 5, the 6th is the top
        /// of the pile and is drawn at once). It ends in turn 1 of player one, phase Choose.
        /// </summary>
        public void Start(string[] p1, string[] p2)
        {
            // An empty p2 has no named card: it gets the deck filled from the pool, and plays none of its cards
            // every card is made before anything is reset: an unknown title leaves the game as it was
            var decks = new[] { Resolve(p1 ?? new string[0]), Resolve(p2 ?? new string[0]) };
            var filled = new[] { FillUp(decks[0]), FillUp(decks[1]) };
            var made = new[] { Make(filled[0], JDG.Domain.CardOwner.Player1), Make(filled[1], JDG.Domain.CardOwner.Player2) };
            Reset();
            for (var i = 0; i < 2; i++) Deal(i, made[i], filled[i], decks[i].Count);
            _gameOver = false;
            Winner = null;

            // GameLoop.Draw: the turn starts, the card is drawn, the turn counts and the phase moves to Choose
            Run("Start", () =>
            {
                _turns.OnTurnStart();
                _draw.DrawCard();
                _state.StartNewTurn();
                _state.NextPhase();
                return true;
            });
        }

        private List<Card> Resolve(string[] titles)
        {
            var cards = new List<Card>();
            foreach (var title in titles)
            {
                if (title == null || !_byTitle.TryGetValue(title.Normalize(NormalizationForm.FormC), out var card))
                    throw new ArgumentException($"{title}: no card of that title");
                cards.Add(card);
            }

            return cards;
        }

        private List<Card> FillUp(List<Card> named)
        {
            var deck = new List<Card>(named);
            if (deck.Count >= DeckSize) return deck;
            // a named card is taken out of the pool, as CardChoice.GetSpecificCard (l.352-356) and GetRandomCards (l.374) do:
            // the game never deals a card twice
            var taken = new HashSet<string>(named.Select(card => card.Title));
            foreach (var card in _filler)
            {
                if (deck.Count >= DeckSize) break;
                if (taken.Contains(card.Title)) continue;
                deck.Add(card);
            }

            return deck;
        }

        private void Reset()
        {
            for (var i = 0; i < 2; i++)
            {
                Unhook(i);
                var cards = _cards[i];
                cards.InvocationCards.Clear();
                cards.EffectCards.Clear();
                cards.YellowCards.Clear();
                cards.HandCards.Clear();
                cards.Deck = new List<InGameCard>();
                cards.SkipCurrentDraw = false;
                SetField(cards, "_fieldCard", null);

                // PlayerCards.BuildPlayer without its log line: the player entity of this side, made again
                var made = _container.Resolve<SummonPlayerEntityUseCase>().Execute(_playerCard as InvocationCard, i == 0);
                if (!made.IsSuccess) throw new InvalidOperationException($"player entity of player {i + 1}: {made.Message}");
                cards.Player = (InGameCard)made.EntityCard;
            }

            _dealt.Clear();
            _acted.Clear();
            _dialogs.Reset();
            _errors.Clear();
            _combat.Attacker = null;
            _combat.Opponent = null;
            ResetPrivate(_container.Resolve<IEffectCardScreen>(), "_undo");
            ResetPrivate(_container.Resolve<ICardSyncService>(), "_cardMappings");
            ResetPrivate(_mirror, "_cards");
            ResetPrivate(_mirror, "_screenCards");
            ResetPrivate(_mirror, "_pending");
            _players.ResetPlayers();
            _state.ResetGame();
            for (var i = 0; i < 2; i++)
            {
                _status[i].SetHealthDirect(PlayerStatus.MaxHealth);
            }

            _roundView.Label = "Joueur 1";
            _menu.Interactable = false;
        }

        private static void ResetPrivate(object target, string field)
        {
            var value = target.GetType().GetField(field, Any)?.GetValue(target);
            value?.GetType().GetMethod("Clear")?.Invoke(value, null);
        }

        // The card factory has no case for a CONTRE card (no deck of the game holds one): the fixture makes its own card.
        private List<InGameCard> Make(List<Card> assets, JDG.Domain.CardOwner owner) =>
            assets.Select(card => card.Type == CardType.Contre ? new CounterInGameCard(card, owner) : (InGameCard)_factory.CreateCard(card, owner)).ToList();

        // R2: the deck is the named cards then the filler, the hand holds its first five cards, the sixth is the top of the pile.
        // R2 leaves the order of the cards inside the hand open, and the default answer of a window is the first card of its
        // list, so the list is ordered for the locked cases (card_passage_secret_dans_le_mur_du_voisin_effect names no card, and
        // combo_count_after_discard must not lose a card it named): the filler first, in the pool's order, those that need
        // another card to stay (Alpha Man...) after the others, then the named cards, the last named one first.
        private static bool NeedsAnother(Card asset) =>
            asset is InvocationCard invocation && invocation.Conditions != null && invocation.Conditions.Count > 0;

        private void Deal(int index, List<InGameCard> made, List<Card> assets, int named)
        {
            var cards = _cards[index];
            _dealt.AddRange(made);
            var first = made.Take(HandSize).Select((card, at) => (card, asset: assets[at])).ToList();
            var held = Math.Min(named, first.Count);
            cards.HandCards.Clear();
            foreach (var entry in first.Skip(held).OrderBy(entry => NeedsAnother(entry.asset) ? 1 : 0)) cards.HandCards.Add(entry.card);
            foreach (var entry in first.Take(held).Reverse()) cards.HandCards.Add(entry.card);
            cards.Deck = made.Skip(HandSize).Reverse().ToList();
            Hook(index);
        }

        // ---- turns -------------------------------------------------------------------------------------------------

        /// <summary>The player whose turn it is: 1 or 2.</summary>
        public int CurrentPlayer => _state.CurrentPlayer == JDG.Domain.ValueObjects.PlayerId.Player1 ? 1 : 2;

        /// <summary>The number of the turn, from 1.</summary>
        public int Turn => _state.TurnNumber;

        /// <summary>The name of the <c>JDG.Domain.Phase</c> of the turn.</summary>
        public string Phase => _state.CurrentPhase.ToString();

        /// <summary>The last player text <c>RoundDisplayPresenter</c> gave its view; it starts at "Joueur 1".</summary>
        public string Label => _roundView.Label;

        /// <summary>One press of the next-phase button, as <c>GameLoop.NextRound</c>.</summary>
        public void NextPhase()
        {
            Run("NextPhase", () =>
            {
                _state.NextPhase();
                if (_state.CurrentPhase == JDG.Domain.Phase.Attack && _combat.IsAttackPhaseSkipped) _state.SetPhase(JDG.Domain.Phase.End);
                _roundPresenter.AdaptUIToNextRound(true);
                if (_state.CurrentPhase == JDG.Domain.Phase.End)
                {
                    // GameLoop.EndTheTurnOnceAnswered, then Draw
                    _turns.HandleEndTurn();
                    Winner = _turns.WinnerOnceThePileIsEmpty();
                    if (Winner != null)
                    {
                        GameOver();
                        return true;
                    }

                    _state.HandleEndTurn();
                    _turns.OnTurnStart();
                    _draw.DrawCard();
                    _state.StartNewTurn();
                    _state.NextPhase();
                }

                return true;
            });
        }

        /// <summary>Presses next phase until the turn of the other player has started, at most 6 times, or the duel is over.</summary>
        public void EndTurn()
        {
            var start = CurrentPlayer;
            for (var presses = 0; presses < 6; presses++)
            {
                NextPhase();
                if (_gameOver || (CurrentPlayer != start && Phase == "Choose")) return;
            }

            throw new InvalidOperationException($"turn of player {CurrentPlayer}: not reached after 6 presses");
        }

        /// <summary>Who won by the rule of the empty pile, NotDefined for a draw; null as long as that rule has not ended the duel.</summary>
        public JDG.Domain.CardOwner? Winner { get; private set; }

        private void GameOver()
        {
            if (_gameOver) return;
            _gameOver = true;
            _state.SetPhase(JDG.Domain.Phase.GameOver);
        }

        // ---- actions -----------------------------------------------------------------------------------------------

        private bool Run(string action, Func<bool> body)
        {
            try
            {
                return body();
            }
            catch (Exception error)
            {
                var inner = error is TargetInvocationException && error.InnerException != null ? error.InnerException : error;
                _errors.Add($"{action}: {inner.GetType().Name}: {inner.Message}");
                return false;
            }
        }

        private PlayerCards Current => _cards[CurrentPlayer - 1];

        private static bool Same(string a, string b) => a != null && b != null && a.Normalize(NormalizationForm.FormC) == b.Normalize(NormalizationForm.FormC);

        private InGameCard InHand(string title) => Current.HandCards.FirstOrDefault(card => Same(card.Title, title));

        private InGameInvocationCard OnBoard(int player, string title) => _cards[player - 1].InvocationCards.FirstOrDefault(card => Same(card.Title, title));

        /// <summary>The value the real handler of the card gives "Poser la carte" for this card of the hand; for an equipment, whether it has a target.</summary>
        public bool CanPutDown(string title)
        {
            var found = false;
            Run("CanPutDown", () =>
            {
                var card = InHand(title);
                if (card == null) return false;
                if (card is InGameEquipmentCard equipment)
                {
                    found = _placement.GetEquipmentTargets(equipment).Count > 0;
                    return true;
                }

                _menu.Interactable = false;
                _handlers[card.Type].HandleCard(card);
                found = _menu.Interactable;
                return true;
            });
            return found;
        }

        /// <summary>Puts an invocation, field or effect card down, or an equipment on the first target, through the path of <c>ClickPutCard</c>.</summary>
        public bool PutDown(string title)
        {
            if (_state.IsGameOver || _state.CurrentPhase != JDG.Domain.Phase.Choose || !CanPutDown(title)) return false;
            return Run("PutDown", () =>
            {
                var card = InHand(title);
                _handlers[card.Type].HandleCardPut(card);

                // an invocation whose put-down question was answered (the default is yes) and which left the board for it:
                // its action has been carried out
                if (card is InGameInvocationCard invocation && Current.YellowCards.Contains(invocation))
                {
                    _combat.Attacker = invocation;
                    if (_combat.HasAttackerAction()) _acted.Add(invocation);
                }

                return true;
            });
        }

        /// <summary>Equips an equipment card of the hand to an invocation of a player.</summary>
        public bool Equip(string equipment, int player, string invocation)
        {
            if (_state.IsGameOver || _state.CurrentPhase != JDG.Domain.Phase.Choose) return false;
            return Run("Equip", () =>
            {
                var card = InHand(equipment) as InGameEquipmentCard;
                var target = OnBoard(player, invocation);
                if (card == null || target == null) return false;
                if (!_placement.GetEquipmentTargets(card).Contains(target)) return false;
                if (!_placement.PlaceEquipmentCard(card, target, _canvas)) return false;
                _bus.Publish(new CardPlayedEvent
                {
                    CardId = Guid.NewGuid(),
                    Owner = card.CardOwner,
                    CardType = CardType.Equipment,
                    CardTitle = card.Title
                });
                return true;
            });
        }

        private InGameInvocationCard Attacking(string title)
        {
            var board = Current.InvocationCards.Where(card => Same(card.Title, title)).ToList();
            return board.FirstOrDefault(card => card.CanAttack()) ?? board.FirstOrDefault();
        }

        /// <summary>True in phase Attack when the combat service says this invocation of the current player can attack.</summary>
        public bool CanAttack(string invocation)
        {
            var can = false;
            Run("CanAttack", () =>
            {
                var card = Attacking(invocation);
                if (card == null || _state.CurrentPhase != JDG.Domain.Phase.Attack) return false;
                _combat.Attacker = card;
                can = _combat.CanAttackerAttack();
                return true;
            });
            return can;
        }

        /// <summary>The valid targets of this attacker as titles, the player entity written <c>Player</c>.</summary>
        public string[] Targets(string attacker)
        {
            var targets = new string[0];
            Run("Targets", () =>
            {
                var card = Attacking(attacker);
                if (card == null) return false;
                _combat.Attacker = card;
                targets = _combat.BuildValidTargets().Select(TargetTitle).ToArray();
                return true;
            });
            return targets;
        }

        private static string TargetTitle(IInGameCard card) =>
            card.Title == CardNameMappings.CardNameMap[CardNames.Player] ? "Player" : card.Title;

        /// <summary>Attacks with an invocation of the current player; it needs <see cref="CanAttack"/> and a target of <see cref="Targets"/>.</summary>
        public bool Attack(string attacker, string target)
        {
            if (!CanAttack(attacker)) return false;
            return Run("Attack", () =>
            {
                var card = Attacking(attacker);
                _combat.Attacker = card;
                var wanted = _combat.BuildValidTargets().FirstOrDefault(each => Same(TargetTitle(each), target));
                if (wanted == null) return false;
                _combat.Attacker = card;
                _combat.Opponent = wanted as IInGameInvocationCard;

                // GameLoop.DeclareAttack, then ComputeAttack
                _combat.DeclareAttack();
                _combat.HandleAttack();
                var self = _statuses.GetCurrentPlayerStatus();
                var other = _statuses.GetOpponentPlayerStatus();
                if (self.GetCurrentHealth() <= 0 || other.GetCurrentHealth() <= 0) GameOver();
                return true;
            });
        }

        /// <summary>True when the screen shows "Action spéciale" for this invocation of the current player (not in the attack phase).</summary>
        public bool HasAction(string invocation)
        {
            var has = false;
            Run("HasAction", () =>
            {
                var card = OnBoard(CurrentPlayer, invocation);
                if (card == null || _state.CurrentPhase == JDG.Domain.Phase.Attack) return false;
                _combat.Attacker = card;
                has = _combat.HasAttackerAction();
                return true;
            });
            return has;
        }

        /// <summary>
        /// Uses "Action spéciale" of this invocation when the screen offers it: shown and not greyed. A card whose action the
        /// screen already carried out when it was put down (Sheik Point asks at once and the default answer is yes) has used it:
        /// that counts as used, and nothing more is done.
        /// </summary>
        public bool UseAction(string invocation)
        {
            if (!HasAction(invocation))
                return _acted.Any(card => Same(card.Title, invocation) && Current.YellowCards.Contains(card));
            return Run("UseAction", () =>
            {
                if (!_combat.IsSpecialActionPossible()) return false;
                _combat.UseSpecialAction();
                return true;
            });
        }

        /// <summary>A service of the game.</summary>
        public T Resolve<T>() => _container.Resolve<T>();

        // ---- dialogs -----------------------------------------------------------------------------------------------

        /// <summary>Queues the answer of the next card window: the titles to pick.</summary>
        public void Choose(params string[] titles)
        {
            _dialogs.Choose(titles);
        }

        /// <summary>Queues the answer of the next question.</summary>
        public void Say(bool yes)
        {
            _dialogs.Say(yes);
        }

        /// <summary>Queues the buttons to press in the next questions whose buttons have names of their own, one each.</summary>
        public void Press(params string[] buttons)
        {
            foreach (var button in buttons) _dialogs.Press(button);
        }

        /// <summary>One line per dialog shown, in order.</summary>
        public string[] Shown => _dialogs.Shown.ToArray();

        /// <summary>The exceptions the actions threw and the exceptions the game logged, one line each.</summary>
        public string[] Errors => _errors.ToArray();

        // ---- reads -------------------------------------------------------------------------------------------------

        private static string[] Titles(IEnumerable<InGameCard> cards) => cards.Select(card => card.Title).ToArray();

        /// <summary>The pile of a player, in list order, the top last.</summary>
        public string[] Pile(int p) => Titles(_cards[p - 1].Deck);

        /// <summary>The hand of a player.</summary>
        public string[] Hand(int p) => Titles(_cards[p - 1].HandCards);

        /// <summary>The invocations on the board of a player.</summary>
        public string[] Invocations(int p) => Titles(_cards[p - 1].InvocationCards);

        /// <summary>The yellow bin of a player.</summary>
        public string[] YellowBin(int p) => Titles(_cards[p - 1].YellowCards);

        /// <summary>The effect cards on the board of a player.</summary>
        public string[] EffectCards(int p) => Titles(_cards[p - 1].EffectCards);

        /// <summary>The field card on the side of a player; null when there is none.</summary>
        public string FieldCard(int p) => _cards[p - 1].FieldCard?.Title;

        /// <summary>The equipment of an invocation of a player; null when there is none.</summary>
        public string EquipmentOf(int p, string invocation) => OnBoard(p, invocation)?.EquipmentCard?.Title;

        /// <summary>The attack the game reads on an invocation (<c>GetCurrentAttack</c>); NaN when it is not on the board.</summary>
        public float AttackOf(int p, string invocation) => OnBoard(p, invocation)?.GetCurrentAttack() ?? float.NaN;

        /// <summary>The defence the game reads on an invocation (<c>GetCurrentDefense</c>); NaN when it is not on the board.</summary>
        public float DefenseOf(int p, string invocation) => OnBoard(p, invocation)?.GetCurrentDefense() ?? float.NaN;

        /// <summary>The families of an invocation, in order.</summary>
        public string[] FamiliesOf(int p, string invocation) =>
            OnBoard(p, invocation)?.Families?.Select(family => family.ToString()).ToArray() ?? new string[0];

        /// <summary>The life stars of a player.</summary>
        public float Life(int p) => _players.GetPlayerState(p == 1 ? JDG.Domain.CardOwner.Player1 : JDG.Domain.CardOwner.Player2).CurrentHealth;

        // ---- checks of the pair test -------------------------------------------------------------------------------

        private static string Number(float value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>The invocations whose attack or defence is below 0, one line each.</summary>
        public string[] NegativeStars()
        {
            var lines = new List<string>();
            for (var p = 1; p <= 2; p++)
            {
                foreach (var card in _cards[p - 1].InvocationCards)
                {
                    var attack = card.GetCurrentAttack();
                    var defence = card.GetCurrentDefense();
                    if (attack < 0f) lines.Add($"{card.Title} of player {p}: attack {Number(attack)}");
                    if (defence < 0f) lines.Add($"{card.Title} of player {p}: defence {Number(defence)}");
                }
            }

            return lines.ToArray();
        }

        /// <summary>The dealt cards that are in two places or in none, one line each.</summary>
        public string[] Misplaced()
        {
            var places = new Dictionary<InGameCard, List<string>>();
            void Put(InGameCard card, string zone)
            {
                if (card == null) return;
                if (!places.TryGetValue(card, out var list)) places[card] = list = new List<string>();
                list.Add(zone);
            }

            for (var p = 0; p < 2; p++)
            {
                var cards = _cards[p];
                foreach (var card in cards.Deck) Put(card, "pile");
                foreach (var card in cards.HandCards) Put(card, "hand");
                foreach (var card in cards.InvocationCards)
                {
                    Put(card, "invocations");
                    Put(card.EquipmentCard, "equipment");
                }

                foreach (var card in cards.EffectCards) Put(card, "effect cards");
                Put(cards.FieldCard, "field card");
                foreach (var card in cards.YellowCards) Put(card, "yellow bin");
            }

            var lines = new List<string>();
            foreach (var card in _dealt)
            {
                var owner = card.CardOwner == JDG.Domain.CardOwner.Player1 ? 1 : 2;
                if (!places.TryGetValue(card, out var zones)) lines.Add($"{card.Title} of player {owner}: in no place");
                else if (zones.Count > 1) lines.Add($"{card.Title} of player {owner}: in {string.Join(" and ", zones)}");
            }

            return lines.ToArray();
        }

        /// <summary>Unhooks the log and destroys the objects of the fixture.</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UnityEngine.Application.logMessageReceived -= _logHook;
            _roundPresenter?.Dispose();
            _mirror?.Dispose();
            _container?.Dispose();
            foreach (var made in _objects)
            {
                if (made != null) Object.DestroyImmediate(made);
            }

            _objects.Clear();
        }

        // ---- the parts of the screen the fixture replaces ----------------------------------------------------------

        private sealed class CounterInGameCard : InGameCard
        {
            public CounterInGameCard(Card card, JDG.Domain.CardOwner owner)
            {
                BaseCard = card;
                title = card.Title;
                Description = card.Description;
                DetailedDescription = card.DetailedDescription;
                type = card.Type;
                materialCard = card.MaterialCard;
                collector = card.Collector;
                CardOwner = owner;
            }
        }

        private sealed class RecordingMenuView : ICardMenuView
        {
            private GameStateService _state;

            public bool Interactable;

            public void Bind(GameStateService state) => _state = state;

            public void SetPutCardButtonText(string text) { }

            public void SetPutCardButtonInteractable(bool interactable) => Interactable = interactable;

            public bool CanInteractWithCards() => !_state.IsGameOver;

            public bool CanPlaceCards() => !_state.IsGameOver && _state.CurrentPhase == JDG.Domain.Phase.Choose;

            public bool CanInteractWithCards(CardType cardType) => CanInteractWithCards();

            public bool CanPlaceCards(CardType cardType) => CanPlaceCards();
        }

        private sealed class RecordingRoundView : IRoundDisplayView
        {
            public string Label = "Joueur 1";

            public void SetRoundText(string text) { }

            public void SetPlayerTurnText(string playerName) => Label = playerName;

            public void SetInHandButtonVisible(bool visible) { }

            public void RotateCamera() { }
        }

        private sealed class SilentAudio : IAudioService
        {
            public void PlayMusic(string musicName) { }

            public void StopMusic() { }

            public void PlaySoundEffect(string sfxName) { }

            public void SetMasterVolume(float volume) { }

            public void SetMusicVolume(float volume) { }

            public void SetSfxVolume(float volume) { }

            public float GetMusicVolume() => 0f;

            public float GetSfxVolume() => 0f;

            public void PlayFamilyMusic(object family) { }

            public void PlayTransitionSound() { }

            public void PlayBackSound() { }
        }

        private sealed class NoCardPool : ICardPoolService
        {
            public Transform CardPoolHolder => null;

            public GameObject GetPooledObject(InGameCard inGameCard) => null;

            public void AddCardToPool(InGameCard inGameCard) { }
        }

        private sealed class NoDeckInitialization : IDeckInitializationService
        {
            public List<InGameCard> GetPlayerDeck(bool isPlayerOne) => new List<InGameCard>();

            public void InitializePhysicalCards(List<InGameCard> deck, Vector3 deckLocation, bool isPlayerOne) { }
        }
    }
}
