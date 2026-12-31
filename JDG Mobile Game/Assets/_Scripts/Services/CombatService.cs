using System;
using System.Collections.Generic;
using System.Linq;
using Cards;
using JDG.Application;
using JDG.Application.Abilities;
using JDG.Application.Abilities.Implementations;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Cards;
using UnityEngine;
using DomainCard = JDG.Domain.Entities.Card;

/// <summary>
/// Implementation of ICombatService.
/// Manages combat operations including attack validation, execution, and targeting.
///
/// Note: This service is in the default assembly because it depends on legacy types
/// (InGameCard, InGameInvocationCard, PlayerCards, etc.). It will be moved to
/// JDG.Infrastructure once these types are fully refactored.
///
/// Part of Phase 4 migration - decomposes CardManager god class.
/// Phase 28: Uses IPlayerStatusProvider instead of PlayerManager.Instance.
/// Phase 115: Updated to use modern EnableDirectAttackEffectAbility type.
/// Phase 118: Moved combat logic from legacy Ability class. Uses only ModernAbilities.
/// Phase 166: Interface uses IInGameInvocationCard/IInGameCard; implementation casts
/// to concrete types internally for legacy operations.
/// </summary>
public class CombatService : ICombatService
{
    private readonly ICardCollectionService _cardCollectionService;
    private readonly IPlayerStatusProvider _playerStatusProvider;
    private readonly IAbilityExecutor _abilityExecutor;
    private readonly ICardSyncService _cardSyncService;

    /// <summary>
    /// Phase 148: EventBus is intentionally optional to support test scenarios
    /// and legacy code paths where event publishing isn't needed. When null,
    /// attack events are not published. In production, EventBus is always
    /// injected via VContainer. Null-conditional access (?.) is used on publish.
    /// </summary>
    private readonly IEventBus _eventBus;
    private readonly Transform _canvas;

    /// <summary>F60: the rules of the invocations whose ability acts on the screen. Null: every card as before.</summary>
    private readonly IInvocationCardScreen _invocationCardScreen;

    /// <summary>
    /// Phase 166: Interface properties with concrete backing fields.
    /// Internal methods still need InGameInvocationCard for legacy operations.
    /// </summary>
    private InGameInvocationCard _attacker;
    private InGameInvocationCard _opponent;

    public IInGameInvocationCard Attacker
    {
        get => _attacker;
        set => _attacker = (InGameInvocationCard)value;
    }

    public bool IsAttackPending { get; private set; }

    public IInGameInvocationCard Opponent
    {
        get => _opponent;
        set => _opponent = (InGameInvocationCard)value;
    }

    /// <summary>
    /// Phase 144: Added IEventBus for publishing AttackExecutedEvent.
    /// Phase 144: Added null validation for required parameters.
    /// Phase 151: Added ICardSyncService for SourceCard conversion in ability contexts.
    /// </summary>
    public CombatService(
        ICardCollectionService cardCollectionService,
        IPlayerStatusProvider playerStatusProvider,
        IAbilityExecutor abilityExecutor,
        ICardSyncService cardSyncService,
        IEventBus eventBus,
        Transform canvas,
        IInvocationCardScreen invocationCardScreen = null)
    {
        // Phase 144: Validate required parameters
        _cardCollectionService = cardCollectionService ?? throw new System.ArgumentNullException(nameof(cardCollectionService));
        _playerStatusProvider = playerStatusProvider ?? throw new System.ArgumentNullException(nameof(playerStatusProvider));
        _abilityExecutor = abilityExecutor ?? throw new System.ArgumentNullException(nameof(abilityExecutor));
        _cardSyncService = cardSyncService; // Optional - null check on use (for test compatibility)
        _eventBus = eventBus; // Optional - null check on use
        _canvas = canvas; // Optional - can be null in tests
        _invocationCardScreen = invocationCardScreen; // F60: optional - null check on use
    }

    /// <summary>F60: the card is carried out by the screen, so none of its modern abilities runs.</summary>
    private bool IsScreenCard(InGameInvocationCard card) =>
        _invocationCardScreen != null && card != null && _invocationCardScreen.IsScreenCard(card);

    /// <summary>F60: the card cannot be destroyed by the other one (Jean-Louis La Chaussette).</summary>
    private bool CannotBeDestroyed(InGameInvocationCard card, InGameInvocationCard other) =>
        _invocationCardScreen != null && !_invocationCardScreen.CanBeDestroyedBy(card, other);

    public bool CanAttackerAttack()
    {
        if (_attacker == null)
            return false;

        var currentPlayerCards = _cardCollectionService.GetCurrentPlayerCards();
        return _attacker.CanAttack() && currentPlayerCards.ContainsCardInInvocation(_attacker)
            && !IsStopped(_attacker, _playerStatusProvider.GetCurrentPlayerStatus());
    }

    public bool IsAttackPhaseSkipped =>
        _playerStatusProvider.GetCurrentPlayerStatus().BlockAttack
        && !_cardCollectionService.GetCurrentPlayerCards().InvocationCards.Any(card => card.IgnoresEffectCardsOfOpponent);

    /// <summary>Maniabilité pourrie stops the invocations of this player, not Mecha-Granolax (an author, in a video of 2017).</summary>
    private static bool IsStopped(InGameInvocationCard card, PlayerStatus status) =>
        status?.BlockAttack == true && !card.IgnoresEffectCardsOfOpponent;

    public bool HasAttackerAction()
    {
        // F60: with a screen, "Action spéciale" is for the cards the screen says have one (not for a plain card)
        if (_invocationCardScreen != null)
            return _attacker != null && _invocationCardScreen.HasAction(_attacker);

        return _attacker != null && _attacker.HasAction();
    }

    public float ComputeDamageAttack()
    {
        if (_opponent == null || _attacker == null)
            return 0f;

        return _opponent.GetCurrentDefense() - _attacker.GetCurrentAttack();
    }

    public void DeclareAttack()
    {
        if (_attacker == null || _opponent?.Title != CardNameMappings.CardNameMap[CardNames.Player]) return;
        if (_attacker.CanDirectAttack || !_cardCollectionService.GetOpponentPlayerCards().InvocationCards.Any()) return;

        var fatality = DirectAttackCardFor(_attacker, _cardCollectionService.GetCurrentPlayerCards());
        if (fatality != null) fatality.DirectAttacker = _attacker;
    }

    public void HandleAttack()
    {
        if (_attacker == null || _opponent == null)
            return;

        _attacker.AttackTurnDone();

        // The sides of this attack, taken now: its target may be chosen later
        var playerCards = _cardCollectionService.GetCurrentPlayerCards();
        var opponentCards = _cardCollectionService.GetOpponentPlayerCards();
        var playerStatus = _playerStatusProvider.GetCurrentPlayerStatus();
        var opponentStatus = _playerStatusProvider.GetOpponentPlayerStatus();

        if (_opponent.Title == CardNameMappings.CardNameMap[CardNames.Player])
        {
            _playerStatusProvider.HandleAttackIfOpponentIsPlayer();
        }
        else if (_invocationCardScreen == null)
        {
            HandleAttackOverInvocation(playerCards, opponentCards, playerStatus, opponentStatus);
        }
        else
        {
            // F66: the attack may be taken by another card of the defending side (Patate, Granolax); its player may be asked first
            // The board can be touched again while that player chooses, and a touch there sets another attacker
            var attacker = _attacker;
            IsAttackPending = true;
            _invocationCardScreen.ChooseDefender(attacker, _opponent, opponentCards, _canvas, defender =>
            {
                IsAttackPending = false;
                _attacker = attacker;
                _opponent = defender as InGameInvocationCard ?? _opponent;
                HandleAttackOverInvocation(playerCards, opponentCards, playerStatus, opponentStatus);
            });
        }
    }

    /// <summary>
    /// The attack a Contre card makes before the declared one (Kenavo !), on one of the <see cref="AttackTargets"/> or on
    /// the one of its <see cref="Protectors"/> that takes its place. Same rules and same life lost as an attack; the two
    /// cards of the declared attack stay as they are, and no attack of the striker is spent.
    /// </summary>
    public void Strike(InGameInvocationCard striker, InGameInvocationCard target)
    {
        var (side, other, status, otherStatus) = SidesOf(striker);
        if (target.Title == CardNameMappings.CardNameMap[CardNames.Player])
        {
            if (otherStatus.NumberShield > 0) otherStatus.DecrementShield();
            else LoseDifference(other, otherStatus, striker.Attack);
            return;
        }

        var (attacker, opponent) = (_attacker, _opponent);
        _attacker = striker;
        _opponent = target;
        try
        {
            HandleAttackOverInvocation(side, other, status, otherStatus);
        }
        finally
        {
            _attacker = attacker;
            _opponent = opponent;
        }
    }

    /// <summary>
    /// Danse de la victoire: the invocation attacks all the others of its board at the same time. The fights are worked out
    /// on the board as it is, then carried out; the player of that board loses the life of each one, all at once.
    /// </summary>
    public void StrikeAllies(InGameInvocationCard striker)
    {
        var (side, other, status, _) = SidesOf(striker);
        var fights = side.InvocationCards.Where(ally => !ReferenceEquals(ally, striker))
            .Select(ally => (Ally: ally, Difference: striker.Attack - ally.Defense)).ToList();
        var shielded = side.InvocationCards.Where(IsShielded).ToList();
        var lifeLost = 0f;

        foreach (var (ally, difference) in fights.Where(fight => fight.Difference >= 0f))
        {
            if (Spare(ally, striker, side, other) == Spared.No && HandleCardDeath(ally, side, other)) lifeLost += difference;
        }

        var lost = fights.Where(fight => fight.Difference <= 0f).ToList();
        if (lost.Count > 0)
        {
            // Once for all the fights: they are simultaneous, Turbo Cradozaure saves from them together
            var spared = Spare(striker, lost[0].Ally, side, other);
            if (spared == Spared.Held || (spared == Spared.No && HandleCardDeath(striker, side, other)))
                lifeLost -= lost.Sum(fight => fight.Difference);
        }

        if (lifeLost > 0f) LoseDifference(side, status, lifeLost);

        // An ally that was beaten and spared has destroyed nobody: Sandrine does not take it with her
        // One that Turbo Cradozaure has just saved is saved from her too: the fights are one
        bool WasSaved(InGameInvocationCard card) => shielded.Contains(card) && !IsShielded(card);
        if (WasSaved(striker)) return;
        foreach (var (ally, _) in fights.Where(fight => fight.Difference <= 0f || !side.InvocationCards.Contains(fight.Ally)))
            if (!WasSaved(ally)) _invocationCardScreen?.AfterAttack(striker, ally, side, other);
    }

    /// <summary>The invocation wears Turbo Cradozaure, which leaves in its place when it would be destroyed.</summary>
    private static bool IsShielded(InGameInvocationCard card) =>
        HasEquipmentAbility<ProtectFromDestructionEquipmentAbility>(card.EquipmentCard);

    /// <summary>The life a Contre card takes: announced as the life lost in a fight, the shields do not stop it.</summary>
    public void LoseLife(JDG.Domain.CardOwner player, float amount)
    {
        var current = _cardCollectionService.GetCurrentPlayerCards();
        if (current.IsPlayerOne == (player == JDG.Domain.CardOwner.Player1))
            LoseDifference(current, _playerStatusProvider.GetCurrentPlayerStatus(), amount);
        else
            LoseDifference(_cardCollectionService.GetOpponentPlayerCards(), _playerStatusProvider.GetOpponentPlayerStatus(), amount);
    }

    /// <summary>The invocations of its board that may take the attack aimed at this one, or none.</summary>
    public IReadOnlyList<IInGameInvocationCard> Protectors(InGameInvocationCard target) =>
        _invocationCardScreen?.Protectors(target, SidesOf(target).Side) ?? new List<IInGameInvocationCard>();

    /// <summary>The board an invocation is on, the other one, and the players of the two.</summary>
    private (PlayerCards Side, PlayerCards Other, PlayerStatus Status, PlayerStatus OtherStatus) SidesOf(InGameInvocationCard card)
    {
        var current = _cardCollectionService.GetCurrentPlayerCards();
        var other = _cardCollectionService.GetOpponentPlayerCards();
        var currentStatus = _playerStatusProvider.GetCurrentPlayerStatus();
        var otherStatus = _playerStatusProvider.GetOpponentPlayerStatus();
        return current.InvocationCards.Contains(card)
            ? (current, other, currentStatus, otherStatus)
            : (other, current, otherStatus, currentStatus);
    }

    /// <summary>
    /// What the invocation, of either board, could aim at in an attack of its own turn, whatever the attacks it has made.
    /// Nothing when a card forbids it to attack.
    /// </summary>
    public IReadOnlyList<IInGameCard> AttackTargets(InGameInvocationCard striker)
    {
        var (side, other, status, _) = SidesOf(striker);
        return striker.IsForbiddenToAttack || IsStopped(striker, status) ? new List<IInGameCard>() : TargetsOf(striker, side, other);
    }

    public IReadOnlyList<IInGameCard> BuildValidTargets()
    {
        if (_attacker == null)
        {
            return new List<IInGameCard>();
        }

        return TargetsOf(_attacker, _cardCollectionService.GetCurrentPlayerCards(), _cardCollectionService.GetOpponentPlayerCards());
    }

    private IReadOnlyList<IInGameCard> TargetsOf(InGameInvocationCard attacker, PlayerCards attackerCards, PlayerCards opponentCards)
    {
        var validTargets = FilterValidOpponentCards(opponentCards.InvocationCards);

        if (HasAggroCard(validTargets))
        {
            validTargets = GetOnlyAggroCards(validTargets);
        }
        else
        {
            // F66: the player is open only when the opponent has no invocation at all; a card that cannot be attacked protects it
            var opponentHasNoInvocation = !validTargets.Any();
            RemoveCantBeAttackedCards(validTargets);

            // Phase 137: Add null check for Player entity
            if (opponentCards.Player == null)
            {
                Debug.LogWarning("CombatService.BuildValidTargets() - Opponent Player entity is NULL! " +
                    "Check that playerInvocationCard is assigned in Inspector for the opponent's PlayerCards.");
            }
            else
            {
                if (opponentHasNoInvocation)
                {
                    validTargets.Add(opponentCards.Player);
                }
            }
        }

        // Over a card that draws the attacks too: the player is not another card
        // Phase 137: Add null check for Player entity
        if (opponentCards.Player != null && !validTargets.Contains(opponentCards.Player)
            && (attacker.CanDirectAttack || DirectAttackCardFor(attacker, attackerCards) != null))
        {
            validTargets.Add(opponentCards.Player);
        }

        return validTargets;
    }

    /// <summary>
    /// Executes special action abilities on the attacker card.
    /// Phase 118: Uses ModernAbilities with OnAction trigger.
    /// Phase 151: Now uses linked domain Card for proper ability context.
    /// </summary>
    public void UseSpecialAction()
    {
        if (_attacker == null)
            return;

        var playerCards = _cardCollectionService.GetCurrentPlayerCards();
        var opponentCards = _cardCollectionService.GetOpponentPlayerCards();

        // F60: the screen carries out the action
        if (_invocationCardScreen != null)
        {
            _invocationCardScreen.UseAction(_attacker, playerCards, opponentCards, _canvas);
            return;
        }

        // Phase 118: Execute modern abilities that are actions
        // Phase 151: Create linked domain Card for proper ability context
        var (context, domainCard) = CreateAbilityContext(_attacker, playerCards);
        // Phase 148: Added null-coalescing to prevent NullReferenceException
        foreach (var ability in _attacker.ModernAbilities ?? System.Linq.Enumerable.Empty<IAbility>())
        {
            // Execute action-type abilities
            if (ability.CanActivate(context))
            {
                ability.Execute(context);
            }
        }

        // Phase 151: Sync state changes back to InGameInvocationCard
        SyncCardStateIfNeeded(domainCard);
    }

    /// <summary>
    /// Checks if the attacker has any actionable abilities.
    /// Phase 118: Uses ModernAbilities for action check.
    /// Phase 151: Now uses linked domain Card for proper ability context.
    /// </summary>
    public bool IsSpecialActionPossible()
    {
        if (_attacker == null)
            return false;

        if (!_attacker.HasBonusEffect)
            return false;

        // F60: the screen says whether the action can be used now
        var playerCards = _cardCollectionService.GetCurrentPlayerCards();
        if (_invocationCardScreen != null)
            return _invocationCardScreen.CanUseAction(_attacker, playerCards, _cardCollectionService.GetOpponentPlayerCards());

        // Phase 118: Check if any modern ability can activate
        // Phase 151: Create linked domain Card for proper ability context
        var (context, _) = CreateAbilityContext(_attacker, playerCards);

        // Phase 148: Added null-safe check to prevent NullReferenceException
        return _attacker.ModernAbilities?.Any(ability => ability.CanActivate(context)) ?? false;
    }

    // Private helper methods

    /// <summary>
    /// Handles combat between two invocation cards.
    /// Phase 118: Moved combat logic from legacy Ability class.
    /// Phase 144: Added AttackExecutedEvent publishing.
    /// Phase 151: Now uses linked domain Cards for proper ability context.
    /// </summary>
    private void HandleAttackOverInvocation(
        PlayerCards playerCards,
        PlayerCards opponentCards,
        PlayerStatus playerStatus,
        PlayerStatus opponentStatus)
    {
        // Phase 118: Execute modern abilities with OnDefend trigger for defender (F60: not for a screen card)
        // Phase 151: Create linked domain Cards for proper ability context
        var (defenderContext, defenderDomainCard) = CreateAbilityContext(_opponent, opponentCards);
        if (!IsScreenCard(_opponent))
        {
            ExecuteModernAbilities(_opponent.ModernAbilities, AbilityTrigger.OnDefend, defenderContext);
        }
        SyncCardStateIfNeeded(defenderDomainCard);

        // Phase 118: Execute modern abilities with OnAttack trigger for attacker (F60: not for a screen card)
        var (attackerContext, attackerDomainCard) = CreateAbilityContext(_attacker, playerCards);
        if (!IsScreenCard(_attacker))
        {
            ExecuteModernAbilities(_attacker.ModernAbilities, AbilityTrigger.OnAttack, attackerContext);
        }
        SyncCardStateIfNeeded(attackerDomainCard);

        // Phase 118: Calculate and apply combat damage (moved from Ability.OnCardAttacked)
        float resultAttack = _opponent.Defense - _attacker.Attack;

        bool attackerDestroyed = false;
        bool defenderDestroyed = false;
        var shielded = new[] { _attacker, _opponent }.Where(IsShielded).ToList();

        if (resultAttack > 0)
        {
            attackerDestroyed = HandlePositiveAttackResult(_attacker, playerCards, opponentCards, playerStatus, resultAttack);
        }
        else if (resultAttack == 0)
        {
            (attackerDestroyed, defenderDestroyed) = HandleNeutralAttackResult(_opponent, _attacker, playerCards, opponentCards);
        }
        else
        {
            defenderDestroyed = HandleNegativeAttackResult(_opponent, playerCards, opponentCards, opponentStatus, resultAttack);
        }

        // F60: what the text of a card says about its attack or its destruction (Sandrine). One that Turbo Cradozaure has just
        // saved from this fight is saved from her too
        if (shielded.All(IsShielded)) _invocationCardScreen?.AfterAttack(_attacker, _opponent, playerCards, opponentCards);

        // Phase 144: Publish AttackExecutedEvent for attack animations/UI feedback
        _eventBus?.Publish(new AttackExecutedEvent
        {
            AttackerId = Guid.NewGuid(), // Note: InGameInvocationCard doesn't have domain Id yet
            DefenderId = Guid.NewGuid(),
            Damage = (int)Mathf.Abs(resultAttack),
            DefenderDestroyed = defenderDestroyed,
            AttackerDestroyed = attackerDestroyed,
            AttackerOwner = playerCards.IsPlayerOne ? JDG.Domain.CardOwner.Player1 : JDG.Domain.CardOwner.Player2,
            Attacker = _attacker,
            Defender = _opponent
        });
    }

    /// <summary>
    /// Creates an AbilityContext for modern ability execution.
    /// Phase 118: Added for modern ability migration.
    /// Phase 151: Now creates linked domain Card via CardSyncService for proper ability execution.
    /// </summary>
    private (AbilityContext context, DomainCard domainCard) CreateAbilityContext(InGameInvocationCard card, PlayerCards playerCards)
    {
        var owner = playerCards.IsPlayerOne ? JDG.Domain.CardOwner.Player1 : JDG.Domain.CardOwner.Player2;
        var ownerId = PlayerId.FromCardOwner(owner);
        var opponentOwner = playerCards.IsPlayerOne ? JDG.Domain.CardOwner.Player2 : JDG.Domain.CardOwner.Player1;
        var opponentId = PlayerId.FromCardOwner(opponentOwner);

        // Phase 151: Create linked domain Card for proper ability context
        DomainCard domainCard = null;
        if (_cardSyncService != null && card != null)
        {
            domainCard = _cardSyncService.CreateLinkedCard(card);
        }

        return (new AbilityContext(ownerId, opponentId, domainCard, JDG.Domain.AbilityName.Default), domainCard);
    }

    /// <summary>
    /// Syncs domain card state back to the InGame card after ability execution.
    /// Phase 151: Added to ensure ability modifications are reflected in game state.
    /// </summary>
    private void SyncCardStateIfNeeded(DomainCard domainCard)
    {
        if (_cardSyncService != null && domainCard != null)
        {
            _cardSyncService.SyncCardState(domainCard);
        }
    }

    /// <summary>
    /// Executes modern abilities with the specified trigger.
    /// Phase 118: Added for modern ability migration.
    /// Phase 152: Added null-coalescing to prevent NullReferenceException.
    /// </summary>
    private void ExecuteModernAbilities(List<IAbility> abilities, AbilityTrigger trigger, AbilityContext context)
    {
        // Phase 152: Added null-coalescing to prevent NullReferenceException
        foreach (var ability in abilities ?? System.Linq.Enumerable.Empty<IAbility>())
        {
            if (ability is IPassiveAbility passiveAbility && passiveAbility.Trigger == trigger)
            {
                if (ability.CanActivate(context))
                {
                    ability.Execute(context);
                }
            }
        }
    }

    /// <summary>
    /// Handles positive attack result (defender's DEF > attacker's ATK).
    /// Phase 118: Moved from legacy Ability class.
    /// Phase 144: Returns true if attacker was destroyed.
    /// </summary>
    private bool HandlePositiveAttackResult(
        InGameInvocationCard attacker,
        PlayerCards playerCards,
        PlayerCards opponentCards,
        PlayerStatus currentPlayerStatus,
        float resultAttack)
    {
        switch (Spare(attacker, _opponent, playerCards, opponentCards))
        {
            case Spared.Held:
                // F66: the attacker that cannot be destroyed stays, and its player loses the difference
                LoseDifference(playerCards, currentPlayerStatus, resultAttack);
                return false;
            case Spared.No when HandleCardDeath(attacker, playerCards, opponentCards):
                LoseDifference(playerCards, currentPlayerStatus, resultAttack);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Handles neutral attack result (defender's DEF == attacker's ATK).
    /// Phase 118: Moved from legacy Ability class.
    /// Phase 144: Returns tuple (attackerDestroyed, defenderDestroyed).
    /// </summary>
    private (bool attackerDestroyed, bool defenderDestroyed) HandleNeutralAttackResult(
        InGameInvocationCard attackedCard,
        InGameInvocationCard attacker,
        PlayerCards playerCards,
        PlayerCards opponentCards)
    {
        bool isProtectedAttacker = Spare(attacker, attackedCard, playerCards, opponentCards) != Spared.No;
        bool isProtectedAttacked = Spare(attackedCard, attacker, opponentCards, playerCards) != Spared.No;
        bool defenderDestroyed = false;
        bool attackerDestroyed = false;

        if (!isProtectedAttacked)
        {
            defenderDestroyed = HandleCardDeath(attackedCard, opponentCards, playerCards);
        }

        if (!isProtectedAttacker)
        {
            attackerDestroyed = HandleCardDeath(attacker, playerCards, opponentCards);
        }

        return (attackerDestroyed, defenderDestroyed);
    }

    /// <summary>
    /// Handles negative attack result (defender's DEF < attacker's ATK).
    /// Phase 118: Moved from legacy Ability class.
    /// Phase 144: Returns true if defender was destroyed.
    /// </summary>
    private bool HandleNegativeAttackResult(
        InGameInvocationCard attackedCard,
        PlayerCards playerCards,
        PlayerCards opponentCards,
        PlayerStatus opponentPlayerStatus,
        float resultAttack)
    {
        if (Spare(attackedCard, _attacker, opponentCards, playerCards) == Spared.No &&
            HandleCardDeath(attackedCard, opponentCards, playerCards))
        {
            LoseDifference(opponentCards, opponentPlayerStatus, -resultAttack);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The player loses the difference of the fight, announced as the damage of a direct hit is.
    /// </summary>
    private void LoseDifference(PlayerCards side, PlayerStatus status, float amount)
    {
        var before = status.GetCurrentHealth();
        status.ChangePv(-amount);
        var health = status.GetCurrentHealth();
        _eventBus?.Publish(new PlayerDamagedEvent
        {
            PlayerId = side.IsPlayerOne ? JDG.Domain.CardOwner.Player1 : JDG.Domain.CardOwner.Player2,
            Damage = amount,
            HealthDamage = before - health, // the life stops at 0
            CurrentHealth = health,
            IsDefeated = health <= 0f
        });
    }

    private enum Spared { No, ByEquipment, Held }

    /// <summary>
    /// F66: what a card that would be destroyed does. Turbo Cradozaure saves it and leaves alone (ByEquipment);
    /// Hypno-boobs or the card's own text keep it on the board (Held); otherwise it is destroyed (No).
    /// </summary>
    private Spared Spare(InGameInvocationCard card, InGameInvocationCard other, PlayerCards ownerCards, PlayerCards otherCards)
    {
        var equipment = card.EquipmentCard;
        if (HasEquipmentAbility<ProtectFromDestructionEquipmentAbility>(equipment))
        {
            _abilityExecutor.ExecuteOnEquipmentDetached(equipment, card, ownerCards, otherCards);
            card.SetEquipmentCard(null);
            HomeOf(equipment, ownerCards, otherCards).YellowCards.Add(equipment);
            return Spared.ByEquipment;
        }

        return HasEquipmentAbility<CantBeAttackedEquipmentAbility>(equipment) || CannotBeDestroyed(card, other)
            ? Spared.Held
            : Spared.No;
    }

    /// <summary>
    /// The side of the player the card belongs to: the other player may have laid the equipment, or taken the invocation.
    /// </summary>
    private static PlayerCards HomeOf(InGameCard card, PlayerCards ownerCards, PlayerCards otherCards) =>
        ownerCards.IsPlayerOne == (card.CardOwner == JDG.Domain.CardOwner.Player1) ? ownerCards : otherCards;

    private static bool HasEquipmentAbility<T>(InGameEquipmentCard equipment) =>
        equipment?.ModernEquipmentAbilities != null && equipment.ModernEquipmentAbilities.OfType<T>().Any();

    /// <summary>
    /// Handles card death logic including equipment removal and graveyard placement.
    /// Phase 118: Moved from legacy Ability class.
    /// Phase 151: Now uses linked domain Card for proper ability context.
    /// </summary>
    /// <returns>True if the card actually died, false if it was protected.</returns>
    private bool HandleCardDeath(
        InGameInvocationCard deadCard,
        PlayerCards ownerCards,
        PlayerCards opponentCards)
    {
        // Check if card is in yellow cards (already dead)
        var home = HomeOf(deadCard, ownerCards, opponentCards);
        if (home.YellowCards.Contains(deadCard))
            return false;

        deadCard.DiedWithoutBonusEffect = !deadCard.HasBonusEffect; // before the equipment that cancelled it leaves

        // Handle equipment removal
        var equipmentCard = deadCard.EquipmentCard;
        if (equipmentCard != null)
        {
            // The dead card gets back what the equipment had changed
            _abilityExecutor.ExecuteOnEquipmentDetached(equipmentCard, deadCard, ownerCards, opponentCards);
            deadCard.SetEquipmentCard(null);
            HomeOf(equipmentCard, ownerCards, opponentCards).YellowCards.Add(equipmentCard);
        }

        // Increment death counter (F60: with a screen, the yellow bin event counts the death, on every path)
        if (_invocationCardScreen == null)
        {
            deadCard.IncrementNumberDeaths();
        }

        // Execute death abilities via IAbilityExecutor
        _abilityExecutor.ExecuteOnCardDeath(deadCard, ownerCards, opponentCards);

        // Move card to the graveyard of the player it belongs to
        ownerCards.InvocationCards.Remove(deadCard);
        home.YellowCards.Add(deadCard);

        return true;
    }

    private List<InGameCard> FilterValidOpponentCards(System.Collections.Generic.IEnumerable<InGameCard> cards)
    {
        return cards.Where(card => card != null && card.Title != null).ToList();
    }

    private bool HasAggroCard(List<InGameCard> cards)
    {
        return cards.Any(card => card is InGameInvocationCard invocationCard && invocationCard.Aggro);
    }

    private List<InGameCard> GetOnlyAggroCards(List<InGameCard> cards)
    {
        return cards.Where(card => card is InGameInvocationCard invocationCard && invocationCard.Aggro).ToList();
    }

    private void RemoveCantBeAttackedCards(List<InGameCard> cards)
    {
        cards.RemoveAll(card => card is InGameInvocationCard invocationCard && invocationCard.CantBeAttack);
    }

    /// <summary>
    /// The card that lets this invocation attack the player over the invocations of the other board, or null: Fatalité
    /// does it for « une de vos cartes INVOCATION », the first that uses it.
    /// </summary>
    private static InGameEffectCard DirectAttackCardFor(InGameInvocationCard attacker, PlayerCards side) =>
        side.EffectCards.FirstOrDefault(card => (card.DirectAttacker == null || ReferenceEquals(card.DirectAttacker, attacker))
            && card.ModernEffectAbilities.OfType<EnableDirectAttackEffectAbility>().Any());
}
