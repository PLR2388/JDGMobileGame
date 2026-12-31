using System;
using System.Collections.Generic;
using System.Linq;
using JDG.Application.Abilities.Implementations;
using JDG.Application.Services;
using JDG.Domain.Enums;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Cards;
using JDG.Infrastructure.Services;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Implementation of ICardDrawService.
/// Handles card drawing for the current player.
///
/// Note: This service is in the default assembly because it depends on legacy types
/// (PlayerCardManager). It will be moved to JDG.Infrastructure once
/// PlayerCardManager is fully refactored.
///
/// Part of Phase 4 migration - decomposes CardManager god class.
/// Phase 135: Added null checks for defensive programming.
/// F59: Fistiland asks before the draw whether to fetch an invocation of its family instead of drawing.
/// </summary>
public class CardDrawService : ICardDrawService
{
    private readonly GameStateService _gameStateService;
    private readonly PlayerCardManager _player1CardManager;
    private readonly PlayerCardManager _player2CardManager;

    // F59: all three are optional; without the dialog service (tests) the question is not asked.
    private readonly IDialogService _dialogService;
    private readonly ILocalizationService _localizationService;
    private readonly Transform _canvas;

    public CardDrawService(
        GameStateService gameStateService,
        PlayerCardManager player1CardManager,
        PlayerCardManager player2CardManager,
        IDialogService dialogService = null,
        ILocalizationService localizationService = null,
        Transform canvas = null)
    {
        _gameStateService = gameStateService;
        _player1CardManager = player1CardManager;
        _player2CardManager = player2CardManager;
        _dialogService = dialogService;
        _localizationService = localizationService;
        _canvas = canvas;
    }

    public void DrawCard(UnityAction onNoCard)
    {
        var currentCardManager = GetCurrentPlayerCardManager();
        // Phase 135: Add null check for defensive programming
        if (currentCardManager == null)
        {
            Debug.LogError("CardDrawService: CurrentPlayerCardManager is null! Cannot draw card.");
            onNoCard?.Invoke();
            return;
        }

        // F64: Filtre dégueulasse FMV cancels the field cards: no Fistiland offer, one card and no bonus draw
        if (EffectCardRules.FieldEffectsCancelled(_player1CardManager?.PlayerCards, _player2CardManager?.PlayerCards))
        {
            currentCardManager.DrawCard(onNoCard, withFieldBonus: false);
            return;
        }

        // F59: Fistiland: the player answers first; the usual draw runs when the answer is no
        var family = FistilandFamily(currentCardManager.PlayerCards);
        if (family != null)
        {
            AskFistiland(currentCardManager, family.Value, onNoCard);
            return;
        }

        currentCardManager.DrawCard(onNoCard);
    }

    /// <summary>
    /// The family of the Fistiland field card of the player when the question applies: the draw is not skipped,
    /// the dialog is there and the pile or the yellow bin holds an invocation of the family.
    /// </summary>
    private CardFamily? FistilandFamily(PlayerCards player)
    {
        if (TutorialScene.IsActive || _dialogService == null || _localizationService == null || _canvas == null || player == null)
            return null;
        if (player.SkipCurrentDraw)
            return null;

        var ability = player.FieldCard?.ModernFieldAbilities?.OfType<SkipDrawForFamilyCardFieldAbility>().FirstOrDefault();
        if (ability == null)
            return null;

        return FistilandCards(player, ability.TargetFamily).Count > 0 ? ability.TargetFamily : (CardFamily?)null;
    }

    private static List<InGameCard> FistilandCards(PlayerCards player, CardFamily family)
    {
        return player.Deck.Concat(player.YellowCards)
            .Where(card => card is InGameInvocationCard invocation && invocation.Families != null && invocation.Families.Contains(family))
            .ToList();
    }

    private async void AskFistiland(PlayerCardManager manager, CardFamily family, UnityAction onNoCard)
    {
        try
        {
            var message = _localizationService.GetLocalizedValue(LocalizationKeys.ACTION_SKIP_DRAW_FOR_FISTILAND_CARD_MESSAGE);
            var yes = await _dialogService.ShowConfirmAsync(message);
            var cards = FistilandCards(manager.PlayerCards, family);

            if (!yes || cards.Count == 0)
            {
                manager.DrawCard(onNoCard);
                return;
            }

            // ShowCardSelectorAsync cannot name the chosen card (DialogService returns no ids): the callback
            // version gives the card itself, as EffectCardScreen uses it.
            _dialogService.ShowCardSelector(_canvas, new CardSelectorOptions
            {
                Title = _localizationService.GetLocalizedValue(LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_CARD_FROM_DECK_YELLOW),
                Cards = cards.Cast<object>().ToList(),
                ShowOkButton = true,
                NumberCardSelection = 1,
                OnOkSingle = chosen => FetchToHand(manager.PlayerCards, chosen as InGameCard)
            });
        }
        catch (Exception error)
        {
            // never lose the draw of the turn
            Debug.LogException(error);
            manager.DrawCard(onNoCard);
        }
    }

    /// <summary>
    /// The chosen card goes from its zone to the hand: out of the zone first, or the bonuses that count the hand
    /// find it still in the yellow bin. No card is drawn.
    /// </summary>
    private static void FetchToHand(PlayerCards player, InGameCard card)
    {
        if (card == null)
            return;

        if (!player.Deck.Remove(card))
            player.YellowCards.Remove(card);
        player.HandCards.Add(card);
    }

    private PlayerCardManager GetCurrentPlayerCardManager()
    {
        var isP1Turn = _gameStateService.CurrentPlayer == PlayerId.Player1;
        return isP1Turn ? _player1CardManager : _player2CardManager;
    }
}
