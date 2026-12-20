using System.Linq;
using JDG.Application.Abilities.Implementations;
using UnityEngine;
using UnityEngine.Events;

public class PlayerCardManager : MonoBehaviour
{
    /// <summary>
    /// Gets the PlayerCards component associated with this manager.
    /// </summary>
    public PlayerCards PlayerCards { get; private set; }

    /// <summary>
    /// The managers of the loaded scenes, player one first. Which player a manager belongs to is what its
    /// PlayerCards says, never the order Unity returns objects in: that order changed with Unity 6000.7 and gave
    /// the cards of player two to player one.
    /// </summary>
    public static PlayerCardManager[] FindInPlayerOrder()
    {
        return FindObjectsByType<PlayerCardManager>(FindObjectsSortMode.None)
            .OrderByDescending(manager => manager.GetComponent<PlayerCards>() is { IsPlayerOne: true })
            .ToArray();
    }

    /// <summary>
    /// Initialize references.
    /// </summary>
    private void Awake()
    {
        PlayerCards = GetComponent<PlayerCards>();
    }

    /// <summary>
    /// Draws a card from the deck. If the deck is empty, invokes the provided callback.
    /// </summary>
    /// <param name="onEmptyDeckCallback">Action to perform if the deck is empty.</param>
    /// <param name="withFieldBonus">False while the effects of the field cards are cancelled (F64): one card, no bonus draw.</param>
    public void DrawCard(UnityAction onEmptyDeckCallback, bool withFieldBonus = true)
    {
        if (PlayerCards.SkipCurrentDraw)
        {
            PlayerCards.SkipCurrentDraw = false;
        }
        else
        {
            DrawFromDeck(onEmptyDeckCallback);

            // F59: Le grenier and the like: more cards from the top of the pile. A missing card is not drawn
            // and does not end the game.
            var bonusDraws = !withFieldBonus ? 0 : PlayerCards.FieldCard?.ModernFieldAbilities?
                .OfType<DrawBonusFieldAbility>().Sum(ability => ability.BonusDraws) ?? 0;
            for (var i = 0; i < bonusDraws && PlayerCards.Deck.Count > 0; i++)
            {
                DrawFromDeck(onEmptyDeckCallback);
            }
        }
    }
    
    /// <summary>
    /// Helper method to draw a card from the deck and invoke a callback if the deck is empty.
    /// </summary>
    /// <param name="onEmptyDeckCallback">Action to perform if the deck is empty.</param>
    private void DrawFromDeck(UnityAction onEmptyDeckCallback)
    {
        int size = PlayerCards.Deck.Count;
        if (size > 0)
        {
            var c = PlayerCards.Deck[size - 1];
            PlayerCards.HandCards.Add(c);
            PlayerCards.Deck.RemoveAt(size - 1);
        }
        else
        {
            onEmptyDeckCallback();
        }
    }

    /// <summary>
    /// Processes end-of-turn logic for each invocation card.
    /// </summary>
    public void ProcessEndOfTurn()
    {
        // Phase 148: Add null checks to prevent NullReferenceException
        if (PlayerCards == null)
        {
            Debug.LogWarning("PlayerCardManager.ProcessEndOfTurn: PlayerCards is null");
            return;
        }

        var invocationCards = PlayerCards.InvocationCards;
        if (invocationCards == null)
        {
            Debug.LogWarning("PlayerCardManager.ProcessEndOfTurn: InvocationCards is null");
            return;
        }

        foreach (var invocationCard in invocationCards)
        {
            invocationCard.UnblockAttack();
            invocationCard.IncrementNumberTurnOnField();
        }
    }
}