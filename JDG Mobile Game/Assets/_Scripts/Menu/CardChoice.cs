using System.Collections.Generic;
using System.Linq;
using Cards;
using JDG.Application;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Cards;
using Sound;
using UnityEngine;
using UnityEngine.Events;
using VContainer;
using Random = UnityEngine.Random;

namespace Menu
{
    /// <summary>
    /// Manages the card choices and selections in the game menu.
    /// Phase 9: Removed CardSelectionManager singleton dependency via DI.
    /// Phase 17-18: Removed GameState singleton dependency via IDeckManagementService.
    /// Phase 23: Migrated static UnityEvent to EventBus (ChangeChoicePlayer).
    /// Phase 24-25: Added ICardCollectionService dependency for CardFactory.
    /// Phase 8: Uses IAudioService instead of AudioSystem.Instance.
    /// Phase 8: Uses CardChoiceUIManager DI instead of .Instance.
    /// Phase 41: Migrated to clean JDG.Application.Services.ICardSelectionService.
    /// Phase 7: Added IAbilityProvider for ability system migration.
    /// </summary>
    public class CardChoice : MonoBehaviour
    {
        [SerializeField] private GameObject container;

        /// <summary>
        /// Indicates if the player one has chosen their cards.
        /// </summary>
        public bool isPlayerOneCardChosen;

        // The game is being loaded: this screen stays as it is until the board appears, and answers no more
        private bool _gameStarts;

        // The cards player two had chosen before "Retour", kept for the next time
        private HashSet<Card> playerTwoChoice = new HashSet<Card>();

        // Phase 41: Migrated to clean ICardSelectionService
        private JDG.Application.Services.ICardSelectionService _cardSelectionService;

        // Phase 17-18: Injected dependencies
        private IDeckManagementService _deckManagementService;

        // Phase 23: EventBus for static UnityEvent migration
        private IEventBus _eventBus;

        // Phase 8: IAudioService instead of AudioSystem.Instance
        private JDG.Application.Services.IAudioService _audioService;

        // Phase 8: CardChoiceUIManager DI instead of .Instance
        private CardChoiceUIManager _cardChoiceUIManager;

        // Phase 62: ICardFactory for card creation (replaces individual providers)
        private JDG.Application.Services.ICardFactory _cardFactory;

        // Phase 55: ISceneLoaderService instead of SceneLoaderSystem static calls
        private JDG.Application.Services.ISceneLoaderService _sceneLoaderService;

        /// <summary>
        /// VContainer method injection for dependencies.
        /// Phase 9: Inject ICardSelectionService instead of using singleton.
        /// Phase 17-18: Inject IDeckManagementService instead of GameState.Instance.
        /// Phase 23: Inject IEventBus for static UnityEvent migration.
        /// Phase 8: Inject IAudioService instead of AudioSystem.Instance.
        /// Phase 8: Inject CardChoiceUIManager instead of using .Instance.
        /// Phase 41: Migrated to clean JDG.Application.Services.ICardSelectionService.
        /// Phase 55: Added ISceneLoaderService to replace SceneLoaderSystem static calls.
        /// Phase 62: Simplified - uses ICardFactory instead of individual ability providers.
        /// </summary>
        [Inject]
        public void Construct(
            JDG.Application.Services.ICardSelectionService cardSelectionService,
            IDeckManagementService deckManagementService,
            IEventBus eventBus,
            JDG.Application.Services.IAudioService audioService,
            CardChoiceUIManager cardChoiceUIManager,
            JDG.Application.Services.ISceneLoaderService sceneLoaderService,
            JDG.Application.Services.ICardFactory cardFactory)
        {
#if UNITY_EDITOR
            Debug.Log("CardChoice.Construct() called by VContainer!");
#endif
            _cardSelectionService = cardSelectionService;
            _deckManagementService = deckManagementService;
            _eventBus = eventBus;
            _audioService = audioService;
            _cardChoiceUIManager = cardChoiceUIManager;
            _sceneLoaderService = sceneLoaderService;
            _cardFactory = cardFactory;
#if UNITY_EDITOR
            Debug.Log($"CardChoice.Construct() complete. _deckManagementService = {(_deckManagementService != null ? "OK" : "NULL")}");
#endif
        }

        private void Start()
        {
            var list = container.GetComponentInParent<UnityEngine.UI.ScrollRect>(true);
            if (list == null)
                list = container.GetComponentInChildren<UnityEngine.UI.ScrollRect>(true);
            if (list != null && list.GetComponent<CardListSnap>() == null)
                list.gameObject.AddComponent<CardListSnap>();
        }

        /// <summary>
        /// Checks and counts the selected cards in the deck.
        /// </summary>
        /// <param name="deck">The collection of cards to check.</param>
        /// <returns>The number of selected cards.</returns>
        private int CheckCard(ICollection<Card> deck)
        {
            var numberSelected = 0;
            var hoverComponents = container.GetComponentsInChildren<OnHover>();
            foreach (var hoverComponent in hoverComponents)
            {
                var isSelected = hoverComponent.IsSelected;
                if (!isSelected) continue;
                numberSelected++;
                deck.Add(hoverComponent.gameObject.GetComponent<CardDisplay>().Card);
            }

            return numberSelected;
        }

        /// <summary>
        /// Deselects all the cards.
        /// </summary>
        private void DeselectAllCards()
        {
            // Phase 9: Use injected service instead of CardSelectionManager.Instance
            _cardSelectionService?.ClearSelection();
        }

        private void AnswerNoMore()
        {
            _gameStarts = true;
            foreach (var card in container.GetComponentsInChildren<OnHover>(true)) card.enabled = false;
        }

        /// <summary>
        /// Verifies and manages the cards chosen by the player.
        /// </summary>
        public void CheckPlayerCards()
        {
            if (_gameStarts || OpenDialogWindow.AnyOpen) return; // the button stays behind the warning, which needs its answer first

            var deck = new List<Card>();
            var numberSelected = CheckCard(deck);

            if (numberSelected == DeckConfiguration.MaxDeckCards)
            {
                DeselectAllCards(); // before the change of player, which sets the counters back to 0
                deck = deck.OrderBy(_ => Random.value).ToList(); // the list is in name order and a draw takes the last card
                if (isPlayerOneCardChosen)
                {
                    AnswerNoMore();
                    // Phase 8: Use IAudioService instead of AudioSystem.Instance
                    _audioService?.StopMusic();
                    // Phase 55: Use ISceneLoaderService instead of SceneLoaderSystem
                    _sceneLoaderService.LoadGameScreen();

                    // Phase 62: Use ICardFactory instead of static CardFactory.CreateInGameCard
                    _deckManagementService.Player2DeckCards = deck
                        .Select(card => _cardFactory.CreateCard(card, JDG.Domain.CardOwner.Player2) as InGameCard)
                        .Where(card => card != null)
                        .ToList();
                }
                else
                {
                    // Phase 8: Use injected CardChoiceUIManager instead of .Instance
                    _cardChoiceUIManager.UpdateTitleAndButtonTextForPlayer(false);
                    isPlayerOneCardChosen = true;
                    _eventBus.Publish(new ChoicePlayerChangedEvent { PlayerIndex = 2 });

                    // Phase 62: Use ICardFactory instead of static CardFactory.CreateInGameCard
                    _deckManagementService.Player1DeckCards = deck
                        .Select(card => _cardFactory.CreateCard(card, JDG.Domain.CardOwner.Player1) as InGameCard)
                        .Where(card => card != null)
                        .ToList();
                    ChooseAgain(playerTwoChoice);
                }
            }
            else
            {
                var remainedCards = DeckConfiguration.MaxDeckCards - numberSelected;
                // Phase 8: Use injected CardChoiceUIManager instead of .Instance
                _cardChoiceUIManager.DisplayMessageBox(remainedCards);
            }
        }

        /// <summary>
        /// Filters and retrieves the cards that meet specific criteria.
        /// </summary>
        /// <param name="sourceCards">The source cards to filter from.</param>
        /// <returns>A list of filtered cards.</returns>
        private static List<Card> FilterCards(List<Card> sourceCards)
        {
            return sourceCards.Where(card =>
                    card.Title != CardNameMappings.CardNameMap[CardNames.AttaqueDeLaTourEiffel] &&
                    card.Title != CardNameMappings.CardNameMap[CardNames.BlagueInterdite] &&
                    card.Title != CardNameMappings.CardNameMap[CardNames.UnBonTuyau])
                .ToList();
        }

        /// <summary>
        /// Generates a random deck of cards.
        /// </summary>
        /// <param name="numberOfCards">The number of cards required in the deck.</param>
        /// <param name="initialDeck">The initial collection of cards.</param>
        /// <param name="cards">The list of cards to choose from.</param>
        public static void GetRandomDeck(int numberOfCards, ref List<Card> initialDeck, List<Card> cards)
        {
            var deckAllCard = FilterCards(cards);

            while (initialDeck.Count != numberOfCards)
            {
                GetRandomCards(deckAllCard, initialDeck);
            }
        }

        /// <summary>
        /// Sets random decks for players and starts the game.
        /// </summary>
        public void RandomDeck()
        {
            if (_gameStarts) return;

#if UNITY_EDITOR
            // Debug: Check all dependencies
            Debug.Log($"CardChoice.RandomDeck() called. Checking dependencies:");
            Debug.Log($"  _deckManagementService: {(_deckManagementService != null ? "OK" : "NULL")}");
            Debug.Log($"  _eventBus: {(_eventBus != null ? "OK" : "NULL")}");
            Debug.Log($"  _audioService: {(_audioService != null ? "OK" : "NULL")}");
            Debug.Log($"  _cardChoiceUIManager: {(_cardChoiceUIManager != null ? "OK" : "NULL")}");
            Debug.Log($"  _cardSelectionService: {(_cardSelectionService != null ? "OK" : "NULL")}");
            Debug.Log($"  _cardFactory: {(_cardFactory != null ? "OK" : "NULL")}");
#endif

            if (_deckManagementService == null)
            {
                Debug.LogError("CardChoice: _deckManagementService is NULL! VContainer injection failed. " +
                    "Check that SharedServicesScope is in _preload scene with Auto Run enabled.");
                return;
            }

            // Check if card pools are initialized
            if (_deckManagementService.Deck1AllCards == null || _deckManagementService.Deck1AllCards.Count == 0)
            {
                Debug.LogError("CardChoice: Deck1AllCards is empty! Cards not loaded. " +
                    "Check CardDataProvider and Resources/Cards folder.");
                // Try to reinitialize
                _deckManagementService.ResetDeckPools();
                if (_deckManagementService.Deck1AllCards == null || _deckManagementService.Deck1AllCards.Count == 0)
                {
                    Debug.LogError("CardChoice: Failed to initialize deck pools. Cannot start game.");
                    return;
                }
            }

#if UNITY_EDITOR
            Debug.Log($"CardChoice: Deck1AllCards count = {_deckManagementService.Deck1AllCards.Count}");
            Debug.Log($"CardChoice: Deck2AllCards count = {_deckManagementService.Deck2AllCards.Count}");
#endif

            var deck1 = new List<Card>();
            var deck2 = new List<Card>();

            var deck1AllCard = FilterCards(_deckManagementService.Deck1AllCards);
            var deck2AllCard = FilterCards(_deckManagementService.Deck2AllCards);

#if UNITY_EDITOR
            Debug.Log($"CardChoice: After filter - deck1AllCard count = {deck1AllCard.Count}");
            Debug.Log($"CardChoice: After filter - deck2AllCard count = {deck2AllCard.Count}");
#endif

            if (deck1AllCard.Count < DeckConfiguration.MaxDeckCards || deck2AllCard.Count < DeckConfiguration.MaxDeckCards)
            {
                Debug.LogError($"CardChoice: Not enough cards after filtering! Need {DeckConfiguration.MaxDeckCards}, " +
                    $"have deck1={deck1AllCard.Count}, deck2={deck2AllCard.Count}");
                return;
            }

            while (deck1.Count != DeckConfiguration.MaxDeckCards)
            {
                GetRandomCards(deck1AllCard, deck1);
            }

            while (deck2.Count != DeckConfiguration.MaxDeckCards)
            {
                GetRandomCards(deck2AllCard, deck2);
            }

            // Phase 62: Use ICardFactory instead of static CardFactory.CreateInGameCard
            _deckManagementService.Player1DeckCards = deck1
                .Select(card1 => _cardFactory.CreateCard(card1, JDG.Domain.CardOwner.Player1) as InGameCard)
                .Where(card => card != null)
                .ToList();
            _deckManagementService.Player2DeckCards = deck2
                .Select(card2 => _cardFactory.CreateCard(card2, JDG.Domain.CardOwner.Player2) as InGameCard)
                .Where(card => card != null)
                .ToList();
            AnswerNoMore();
            // Phase 8: Use IAudioService instead of AudioSystem.Instance
            _audioService?.StopMusic();
            // Phase 55: Use ISceneLoaderService instead of SceneLoaderSystem
            _sceneLoaderService.LoadGameScreen();
        }

        /// <summary>
        /// Sets a deck for testing purposes and starts the game.
        /// The Contre (counter) cards are split between both players (half each, so every effect
        /// can be tested in one match); each opening hand holds 2 Contre cards so the reaction
        /// window can open on either side. Remaining slots are random.
        /// </summary>
        public void DeckToTest()
        {
            var deck1 = new List<Card>();
            var deck2 = new List<Card>();

            // Copies: the cards picked below leave their list, and the menu offers these
            var deck1AllCard = new List<Card>(_deckManagementService.Deck1AllCards);
            var deck2AllCard = new List<Card>(_deckManagementService.Deck2AllCards);

            var contreCards = deck1AllCard.Where(card => card.Type == CardType.Contre).ToList();
            deck1AllCard.RemoveAll(card => card.Type == CardType.Contre);
            deck2AllCard.RemoveAll(card => card.Type == CardType.Contre);

            var half = contreCards.Count / 2;
            deck1.AddRange(contreCards.Take(half));
            deck2.AddRange(contreCards.Skip(half));

            while (deck1.Count != DeckConfiguration.MaxDeckCards)
            {
                GetRandomCards(deck1AllCard, deck1);
            }

            while (deck2.Count != DeckConfiguration.MaxDeckCards)
            {
                GetRandomCards(deck2AllCard, deck2);
            }

            // GetRandomCards shuffles by picking at random; the last InitialNumberOfHandCards
            // cards become the opening hand, so move 2 Contre cards there.
            PutContreInOpeningHand(deck1);
            PutContreInOpeningHand(deck2);

            // Phase 62: Use ICardFactory instead of static CardFactory.CreateInGameCard
            _deckManagementService.Player1DeckCards = deck1
                .Select(card1 => _cardFactory.CreateCard(card1, JDG.Domain.CardOwner.Player1) as InGameCard)
                .Where(card => card != null)
                .ToList();
            _deckManagementService.Player2DeckCards = deck2
                .Select(card2 => _cardFactory.CreateCard(card2, JDG.Domain.CardOwner.Player2) as InGameCard)
                .Where(card => card != null)
                .ToList();
            // Phase 8: Use IAudioService instead of AudioSystem.Instance
            _audioService?.StopMusic();
            // Phase 55: Use ISceneLoaderService instead of SceneLoaderSystem
            _sceneLoaderService.LoadGameScreen();
        }

        /// <summary>
        /// Swaps Contre cards into the last two deck slots (part of the opening hand).
        /// </summary>
        private static void PutContreInOpeningHand(List<Card> deck)
        {
            var target = deck.Count - 1;
            for (var i = 0; i < deck.Count && target >= deck.Count - 2; i++)
            {
                if (deck[i].Type != CardType.Contre || i >= deck.Count - 2) continue;
                (deck[i], deck[target]) = (deck[target], deck[i]);
                target--;
            }
        }

        /// <summary>
        /// Retrieves a specific card based on its name.
        /// </summary>
        /// <param name="cardNames">The name identifier of the card.</param>
        /// <param name="cards">The list of cards to search from.</param>
        /// <returns>The specific card found; null otherwise.</returns>
        public static Card GetSpecificCard(CardNames cardNames, List<Card> cards)
        {
            var nameCard = CardNameMappings.CardNameMap[cardNames];
            var card = cards.Find(x => x.Title == nameCard);
            if (card != null)
            {
                cards.Remove(card);
            }

            return card;
        }

        /// <summary>
        /// Gets a random card from the list and adds it to the deck.
        /// </summary>
        /// <param name="allCards">The list of cards to choose from.</param>
        /// <param name="deck">The deck to which the card is added.</param>
        private static void GetRandomCards(IList<Card> allCards, ICollection<Card> deck)
        {
            // BUG FIX: Random.Range(int, int) upper bound is exclusive, so Count-1 would exclude the last card
            var randomIndex = Random.Range(0, allCards.Count);
            var card = allCards[randomIndex];
            if (card == null) return;
            deck.Add(card);
            allCards.Remove(card);
        }

        /// <summary>
        /// Selects cards of the list shown. After ChoicePlayerChangedEvent, which shows the list of the player and sets the counters back to 0.
        /// </summary>
        private void ChooseAgain(HashSet<Card> chosen)
        {
            foreach (var display in container.GetComponentsInChildren<CardDisplay>().Where(each => chosen.Contains(each.Card)))
            {
                _cardSelectionService?.SelectCard(display.InGameCard);
            }
        }

        /// <summary>
        /// Handles the back action in the game menu.
        /// Phase 8: Uses injected CardChoiceUIManager instead of .Instance.
        /// </summary>
        public void Back()
        {
            if (_gameStarts || OpenDialogWindow.AnyOpen) return;

            if (isPlayerOneCardChosen)
            {
                // Phase 8: Use injected CardChoiceUIManager instead of .Instance
                _cardChoiceUIManager.UpdateTitleAndButtonTextForPlayer(true);
                isPlayerOneCardChosen = false;
                var chosen = _deckManagementService.Player1DeckCards.Select(card => card.BaseCard).ToHashSet();
                // Phase 17-18: Use IDeckManagementService instead of GameState.Instance
                _deckManagementService.Player1DeckCards = new List<InGameCard>();
                playerTwoChoice = new HashSet<Card>();
                CheckCard(playerTwoChoice);
                DeselectAllCards();
                _eventBus.Publish(new ChoicePlayerChangedEvent { PlayerIndex = 1 });
                ChooseAgain(chosen);
            }
            else
            {
                DeselectAllCards();
                playerTwoChoice.Clear();
                // Phase 8: Use injected CardChoiceUIManager instead of .Instance
                _cardChoiceUIManager.ShowChoiceCardMenu(false);
                _cardChoiceUIManager.ShowTwoPlayerModeMenu(true);
            }
        }
    }
}