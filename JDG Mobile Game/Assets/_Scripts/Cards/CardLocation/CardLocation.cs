using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using JDG.Application;
using JDG.Domain;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;
using UnityEngine;
using UnityEngine.Events;
using VContainer;

namespace Cards
{
    /// <summary>
    /// Phase 17-18: Removed UnitManager singleton dependency via ICardInstantiationService.
    /// Phase 23: Migrated from static UnityEvent to EventBus subscription.
    /// </summary>
    public class CardLocation : MonoBehaviour
    {
        [SerializeField] private GameObject player1;
        [SerializeField] private GameObject player2;

        private const float CardYOffset = 0.5f;
        private const float CardStep = 0.1f;
        private const int CardsAtFullStep = 20; // a higher yellow bin would leave the screen as it rises towards the camera
        private const float HiddenCardPosition = 1000f;
        private readonly Vector3 secretHide = new Vector3(HiddenCardPosition, HiddenCardPosition, HiddenCardPosition);

        private PlayerCards player1Cards;
        private PlayerCards player2Cards;

        // Phase 17-18: Injected dependencies
        private ICardInstantiationService _cardInstantiationService;

        // Phase 23: EventBus for static UnityEvent migration
        private IEventBus _eventBus;
        private IDisposable _cardLocationSubscription;

        /// <summary>
        /// VContainer method injection for dependencies.
        /// Phase 17-18: Inject ICardInstantiationService instead of UnitManager.Instance.
        /// Phase 23: Inject IEventBus for static UnityEvent migration.
        /// </summary>
        [Inject]
        public void Construct(ICardInstantiationService cardInstantiationService, IEventBus eventBus)
        {
            _cardInstantiationService = cardInstantiationService;
            _eventBus = eventBus;
#if UNITY_EDITOR
            Debug.Log($"CardLocation.Construct: Received ICardInstantiationService (HashCode={cardInstantiationService?.GetHashCode()})");
#endif
        }

        private static readonly PlayerCardLocations Player1Locations = new PlayerCardLocations
        {
            InvocationCards = new[]
            {
                new Vector3(-53.5f, CardYOffset, -21),
                new Vector3(-32, CardYOffset, -21),
                new Vector3(-11.5f, CardYOffset, -21),
                new Vector3(10, CardYOffset, -21),
            },
            // Towards the middle of the board: the strip the invocation leaves free is the top of the card, with its title
            EquipmentCards = new[]
            {
                new Vector3(-53.5f, CardYOffset, -12),
                new Vector3(-32, CardYOffset, -12),
                new Vector3(-11.5f, CardYOffset, -12),
                new Vector3(10, CardYOffset, -12),
            },
            EffectCards = new[]
            {
                new Vector3(-53.5f, CardYOffset, -46),
                new Vector3(-32, CardYOffset, -46),
                new Vector3(-11.5f, CardYOffset, -46),
                new Vector3(10, CardYOffset, -46),
            },
            FieldCard = new Vector3(31.5f, CardYOffset, -21),
            Deck = new Vector3(52, CardYOffset, -33),
            YellowTrash = new Vector3(31.5f, CardYOffset, -46),
        };

        private static readonly PlayerCardLocations Player2Locations = new PlayerCardLocations
        {
            InvocationCards = new[]
            {
                new Vector3(53.5f, CardYOffset, 21),
                new Vector3(32, CardYOffset, 21),
                new Vector3(10.5f, CardYOffset, 21),
                new Vector3(-11, CardYOffset, 21),
            },
            EquipmentCards = new[]
            {
                new Vector3(53.5f, CardYOffset, 12),
                new Vector3(32, CardYOffset, 12),
                new Vector3(10.5f, CardYOffset, 12),
                new Vector3(-11, CardYOffset, 12),
            },
            EffectCards = new[]
            {
                new Vector3(53.5f, CardYOffset, 46),
                new Vector3(32, CardYOffset, 46),
                new Vector3(10.5f, CardYOffset, 46),
                new Vector3(-11, CardYOffset, 46),
            },
            FieldCard = new Vector3(-32, CardYOffset, 21),
            Deck = new Vector3(-53, CardYOffset, 34),
            YellowTrash = new Vector3(-32, CardYOffset, 46),
        };

        /// <summary>
        /// Returns the location for the deck for either player one or two based on the passed boolean.
        /// </summary>
        /// <param name="isPlayerOne"></param>
        /// <returns></returns>
        public static Vector3 GetDeckLocation(bool isPlayerOne)
        {
            return isPlayerOne ? Player1Locations.Deck : Player2Locations.Deck;
        }

        /// <summary>
        /// Initializes the player1Cards and player2Cards by getting the PlayerCards component from the serialized GameObjects.
        /// </summary>
        void Awake()
        {
            player1Cards = player1.GetComponent<PlayerCards>();
            player2Cards = player2.GetComponent<PlayerCards>();
        }

        /// <summary>
        /// Subscribes to EventBus events.
        /// Phase 46: Moved from Awake to Start to ensure VContainer injection is complete.
        /// Phase 23: Subscribes to EventBus instead of static UnityEvent.
        /// </summary>
        void Start()
        {
            _cardLocationSubscription = _eventBus.Subscribe<CardLocationChangedEvent>(OnCardLocationChanged);
        }

        /// <summary>
        /// Removes the listener when the object is destroyed.
        /// Phase 23: Disposes EventBus subscription.
        /// </summary>
        void OnDestroy()
        {
            _cardLocationSubscription?.Dispose();
        }

        /// <summary>
        /// Event handler for CardLocationChangedEvent.
        /// Phase 23: Replaces static UnityEvent listener.
        /// </summary>
        private void OnCardLocationChanged(CardLocationChangedEvent evt)
        {
            UpdateCardLocation();
        }

        /// <summary>
        /// Updates the position of the cards for both players.
        /// </summary>
        private void UpdateCardLocation()
        {
            DisplayCardsInPosition(player1Cards, true);
            DisplayCardsInPosition(player2Cards, false);
        }

        /// <summary>
        /// Sets the position of each card in the list to a hidden position.
        /// </summary>
        /// <param name="cards"></param>
        public void HideCards(List<InGameCard> cards)
        {
            if (_cardInstantiationService == null)
            {
                Debug.LogError("CardLocation.HideCards: _cardInstantiationService is null! VContainer injection may have failed.");
                return;
            }

            foreach (var card in cards)
            {
                bool isPlayerOne = card.CardOwner == CardOwner.Player1;
                var cardGameObject = GetPhysicalCard(card, isPlayerOne);
                if (cardGameObject == null)
                {
                    Debug.LogWarning($"CardLocation.HideCards: Could not find physical card for '{card.Title}' " +
                        $"(CardOwner={card.CardOwner}, isPlayerOne={isPlayerOne}). " +
                        $"Dictionary has {_cardInstantiationService.GetDictionaryCount()} entries.");
                    continue;
                }
                cardGameObject.transform.position = secretHide;
            }
        }

        /// <summary>
        /// Fetches the physical game object of the card from the CardInstantiationService.
        /// Phase 17-18: Now uses ICardInstantiationService instead of UnitManager.Instance.
        /// </summary>
        /// <param name="card"></param>
        /// <param name="isPlayerOne"></param>
        /// <returns></returns>
        private GameObject GetPhysicalCard(InGameCard card, bool isPlayerOne)
        {
            var cardName = card.Title + (isPlayerOne ? "P1" : "P2");
            _cardInstantiationService.TryGetCardGameObject(cardName, out var cardGameObject);
            return cardGameObject;
        }

        /// <summary>
        /// Updates the display properties and position of a card game object, turned towards the player of the side it lies on.
        /// </summary>
        /// <param name="cardGameObject"></param>
        /// <param name="position"></param>
        /// <param name="shouldDisplay"></param>
        /// <param name="cardTag"></param>
        private void UpdateCardDisplay(GameObject cardGameObject, Vector3 position, bool shouldDisplay, string cardTag)
        {
            if (cardGameObject == null)
            {
                Debug.LogWarning("CardLocation.UpdateCardDisplay: cardGameObject is null");
                return;
            }

            cardGameObject.transform.SetPositionAndRotation(position, Quaternion.Euler(0, cardTag == "card1" ? 180 : 0, 0));
            var displayComponent = cardGameObject.GetComponent<PhysicalCardDisplay>();
            if (displayComponent == null)
            {
                Debug.LogWarning($"CardLocation.UpdateCardDisplay: PhysicalCardDisplay component not found on '{cardGameObject.name}'");
                return;
            }

            if (displayComponent.IsFaceHidden == shouldDisplay)
            {
                if (shouldDisplay)
                    displayComponent.Display();
                else
                    displayComponent.Hide();
            }
            cardGameObject.tag = cardTag;
        }


        // isPlayerOne is used to know if playerCard is from PlayerOne or PlayerTwo
        // CardOwner is used to know if physicalCard ends with P1 or P2
        /// <summary>
        /// Sets the position of different types of cards based on the player's ID.
        /// </summary>
        /// <param name="playerCards"></param>
        /// <param name="isPlayerOne"></param>
        private void DisplayCardsInPosition(PlayerCards playerCards, bool isPlayerOne)
        {
            var cardTag = isPlayerOne ? "card1" : "card2";
            DisplayInvocationCards(isPlayerOne, playerCards.InvocationCards, cardTag);
            DisplayEffectCards(isPlayerOne, playerCards.EffectCards, cardTag);
            DisplayDeckCards(isPlayerOne, playerCards.Deck, cardTag);
            DisplayYellowTrashCards(isPlayerOne, playerCards.YellowCards, cardTag);
            DisplayFieldCard(isPlayerOne, playerCards.FieldCard, cardTag);
            DisplayHandCard(playerCards, cardTag);
        }

        /// <summary>
        /// Updates the display properties for hand cards.
        /// </summary>
        /// <param name="playerCards"></param>
        /// <param name="cardTag"></param>
        private void DisplayHandCard(PlayerCards playerCards, string cardTag)
        {

            foreach (var handCard in playerCards.HandCards)
            {
                var cardGameObject = GetPhysicalCard(handCard, handCard.CardOwner == CardOwner.Player1);
                if (cardGameObject == null)
                {
                    print("Cannot find Card " + handCard.Title + " in handCard");
                }
                else
                {
                    UpdateCardDisplay(cardGameObject, secretHide, false, cardTag);
                }
            }
        }

        /// <summary>
        /// Updates the display properties for the field card.
        /// </summary>
        /// <param name="isPlayerOne"></param>
        /// <param name="field"></param>
        /// <param name="cardTag"></param>
        private void DisplayFieldCard(bool isPlayerOne, InGameFieldCard field, string cardTag)
        {
            if (field == null) return;

            var cardGameObject = GetPhysicalCard(field, field.CardOwner == CardOwner.Player1);
            if (cardGameObject == null)
            {
                Debug.LogWarning($"CardLocation.DisplayFieldCard: Could not find physical card for field '{field.Title}'");
                return;
            }

            var fieldCardLocation = isPlayerOne ? Player1Locations.FieldCard : Player2Locations.FieldCard;
            UpdateCardDisplay(cardGameObject, fieldCardLocation, true, cardTag);
        }

        /// <summary>
        /// Calculates a new card position based on a base position and an index.
        /// </summary>
        /// <param name="baseLocation"></param>
        /// <param name="index"></param>
        /// <param name="step">The height between two cards.</param>
        /// <returns></returns>
        private Vector3 ComputeNewCardPosition(Vector3 baseLocation, int index, float step = CardStep)
        {
            return new Vector3(baseLocation.x, baseLocation.y + step * index, baseLocation.z);
        }

        /// <summary>
        /// Updates the display properties for the yellow trash cards.
        /// </summary>
        /// <param name="isPlayerOne"></param>
        /// <param name="yellowTrash"></param>
        /// <param name="cardTag"></param>
        private void DisplayYellowTrashCards(bool isPlayerOne, ObservableCollection<InGameCard> yellowTrash, string cardTag)
        {
            var step = CardStep * Mathf.Min(1f, (CardsAtFullStep - 1f) / Mathf.Max(1, yellowTrash.Count - 1));
            for (var i = 0; i < yellowTrash.Count; i++)
            {
                if (yellowTrash[i] == null) continue;
                var cardGameObject = GetPhysicalCard(yellowTrash[i], yellowTrash[i].CardOwner == CardOwner.Player1);
                var yellowTrashLocation = isPlayerOne ? Player1Locations.YellowTrash : Player2Locations.YellowTrash;
                var newCardYellowPosition = ComputeNewCardPosition(yellowTrashLocation, i, step);
                UpdateCardDisplay(cardGameObject, newCardYellowPosition, false, cardTag);
            }
        }
        
        /// <summary>
        /// Updates the display properties for deck cards.
        /// </summary>
        /// <param name="isPlayerOne"></param>
        /// <param name="deck"></param>
        /// <param name="cardTag"></param>
        private void DisplayDeckCards(bool isPlayerOne, List<InGameCard> deck, string cardTag)
        {

            for (var i = 0; i < deck.Count; i++)
            {
                if (deck[i] == null) continue;
                var cardGameObject = GetPhysicalCard(deck[i], deck[i].CardOwner == CardOwner.Player1);
                if (cardGameObject == null)
                {
                    print("Cannot find card " + deck[i].Title);
                }
                else
                {
                    var deckLocation = isPlayerOne ? Player1Locations.Deck : Player2Locations.Deck;
                    var newCardDeckPosition = ComputeNewCardPosition(deckLocation, i);
                    UpdateCardDisplay(cardGameObject, newCardDeckPosition, false, cardTag);
                }
            }
        }
        
        /// <summary>
        /// Updates the display properties for invocation cards and their associated equipment cards.
        /// </summary>
        /// <param name="isPlayerOne"></param>
        /// <param name="invocationCards"></param>
        /// <param name="cardTag"></param>
        private void DisplayInvocationCards(bool isPlayerOne, ObservableCollection<InGameInvocationCard> invocationCards, string cardTag)
        {
            var invocationCardsLocation = isPlayerOne ? Player1Locations.InvocationCards : Player2Locations.InvocationCards;
            for (var i = 0; i < invocationCards.Count; i++)
            {
                if (invocationCards[i] == null) continue;
                var invocationCard = invocationCards[i];
                var cardGameObject = GetPhysicalCard(invocationCard, invocationCard.CardOwner == CardOwner.Player1);

                UpdateCardDisplay(cardGameObject, invocationCardsLocation[i], true, cardTag);

                if (invocationCard.EquipmentCard == null) continue;
                var equipmentCard = invocationCard.EquipmentCard;
                cardGameObject = GetPhysicalCard(equipmentCard, equipmentCard.CardOwner == CardOwner.Player1);
                var equipmentCardsLocation = isPlayerOne ? Player1Locations.EquipmentCards[i] : Player2Locations.EquipmentCards[i];
                UpdateCardDisplay(cardGameObject, equipmentCardsLocation, true, cardTag);
            }
        }

        /// <summary>
        /// Updates the display properties for effect cards.
        /// </summary>
        /// <param name="isPlayerOne"></param>
        /// <param name="cards"></param>
        /// <param name="cardTag"></param>
        private void DisplayEffectCards(bool isPlayerOne, ObservableCollection<InGameEffectCard> cards, string cardTag)
        {
            var positions = isPlayerOne ? Player1Locations.EffectCards : Player2Locations.EffectCards;
            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                if (card == null) continue;

                var cardGameObject = GetPhysicalCard(card, card.CardOwner == CardOwner.Player1);
                UpdateCardDisplay(cardGameObject, positions[i], true, cardTag);
            }
        }
    }
}