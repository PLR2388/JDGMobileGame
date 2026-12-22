using System.Linq;
using Cards;
using JDG.Application.Abilities;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using DomainCard = JDG.Domain.Entities.Card;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Cards;
using UnityEngine;

namespace Services
{
    /// <summary>
    /// Adapter for IAbilityExecutor to execute modern IAbility implementations.
    /// Phase 74: Created as part of UseCase migration.
    /// Phase 106: Updated to also execute modern IAbility implementations.
    /// Phase 118: Removed all legacy Ability references, uses only ModernAbilities.
    /// Phase 141: Added ICardSyncService to sync domain Card changes to InGameInvocationCard.
    /// Phase 166: Uses domain enums directly (legacy enum aliases removed).
    /// </summary>
    public class AbilityExecutorAdapter : IAbilityExecutor
    {
        private readonly ICanvasProvider _canvasProvider;
        private readonly ICardSyncService _cardSyncService;

        /// <summary>F60: the rules of the invocations whose ability acts on the screen. Null: every card as before.</summary>
        private readonly IInvocationCardScreen _invocationCardScreen;

        /// <summary>F65: works the stars of an invocation out again, in one fixed order.</summary>
        private readonly StarOrder _starOrder;

        public AbilityExecutorAdapter(
            ICanvasProvider canvasProvider,
            ICardSyncService cardSyncService,
            StarOrder starOrder,
            IInvocationCardScreen invocationCardScreen = null)
        {
            _canvasProvider = canvasProvider ?? throw new System.ArgumentNullException(nameof(canvasProvider));
            _cardSyncService = cardSyncService ?? throw new System.ArgumentNullException(nameof(cardSyncService));
            _starOrder = starOrder ?? throw new System.ArgumentNullException(nameof(starOrder));
            _invocationCardScreen = invocationCardScreen;
        }

        /// <summary>F60: the card is carried out by the screen, so none of its modern abilities runs.</summary>
        private bool IsScreenCard(InGameInvocationCard card) =>
            _invocationCardScreen != null && _invocationCardScreen.IsScreenCard(card);

        #region Modern Ability Helpers

        /// <summary>
        /// Creates an AbilityContext for modern ability execution.
        /// Phase 166: Simplified - CardOwner is now domain type directly.
        /// </summary>
        private AbilityContext CreateAbilityContext(
            InGameCard sourceCard,
            CardOwner owner,
            AbilityName abilityName = AbilityName.Default)
        {
            var ownerId = PlayerId.FromCardOwner(owner);
            var opponentOwner = owner == CardOwner.Player1 ? CardOwner.Player2 : CardOwner.Player1;
            var opponentId = PlayerId.FromCardOwner(opponentOwner);

            var domainSourceCard = ConvertToDomainCard(sourceCard);

            return new AbilityContext(ownerId, opponentId, domainSourceCard, abilityName);
        }

        /// <summary>
        /// Converts an InGameCard to a domain Card for use in AbilityContext.SourceCard.
        /// Phase 166: Simplified - Families are already domain CardFamily[], no conversion needed.
        /// </summary>
        private DomainCard ConvertToDomainCard(InGameCard sourceCard)
        {
            if (sourceCard == null) return null;

            if (sourceCard is InGameInvocationCard invocation)
            {
                // Phase 166: Families are already domain CardFamily[]
                var domainFamilies = invocation.Families?
                    .ToList() ?? new System.Collections.Generic.List<CardFamily>();

                return DomainCard.CreateInvocation(
                    CardId.New(),
                    invocation.Title ?? "Unknown",
                    invocation.GetDescription() ?? "",
                    invocation.GetDetailedDescription() ?? "",
                    invocation.Attack,
                    invocation.Defense,
                    domainFamilies,
                    invocation.IsAffectedByEffectCard
                );
            }
            else if (sourceCard is InGameEquipmentCard equipment)
            {
                return DomainCard.CreateEquipment(
                    CardId.New(),
                    equipment.Title ?? "Unknown",
                    equipment.GetDescription() ?? "",
                    equipment.GetDetailedDescription() ?? "",
                    System.Linq.Enumerable.Empty<EquipmentAbilityName>()
                );
            }
            else if (sourceCard is InGameFieldCard fieldCard)
            {
                // Phase 166: Family is already domain CardFamily
                return DomainCard.CreateField(
                    CardId.New(),
                    fieldCard.Title ?? "Unknown",
                    fieldCard.GetDescription() ?? "",
                    fieldCard.GetDetailedDescription() ?? "",
                    fieldCard.Family,
                    System.Linq.Enumerable.Empty<FieldAbilityName>()
                );
            }
            else if (sourceCard is InGameEffectCard effectCard)
            {
                return DomainCard.CreateEffect(
                    CardId.New(),
                    effectCard.Title ?? "Unknown",
                    effectCard.GetDescription() ?? "",
                    effectCard.GetDetailedDescription() ?? "",
                    System.Linq.Enumerable.Empty<EffectAbilityName>()
                );
            }

            Debug.LogWarning($"[AbilityExecutorAdapter] ConvertToDomainCard: Unknown card type {sourceCard.GetType().Name}");
            return null;
        }

        /// <summary>
        /// Executes modern abilities that match the specified trigger.
        /// </summary>
        private void ExecuteModernAbilities(
            System.Collections.Generic.IEnumerable<IAbility> abilities,
            AbilityTrigger trigger,
            AbilityContext context)
        {
            foreach (var ability in abilities)
            {
                if (ability is IPassiveAbility passiveAbility && passiveAbility.Trigger == trigger)
                {
                    if (ability.CanActivate(context))
                    {
                        var result = ability.Execute(context);
                        if (!result.IsSuccess && !string.IsNullOrEmpty(result.Message))
                        {
                            Debug.LogWarning($"[AbilityExecutorAdapter] Modern ability failed: {result.Message}");
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Syncs the linked domain card back to its invocation and clears the mapping.
        /// CardSyncService.SyncCardState always writes AttackBlocked from the linked card, which never copies it:
        /// without this, every sync would unblock a card that Cicatrice maudite blocked.
        /// </summary>
        private void SyncAndClear(DomainCard linked, InGameInvocationCard card)
        {
            var blocked = card.IsAttackBlocked;
            _cardSyncService.SyncCardState(linked);
            _cardSyncService.ClearMapping(linked);
            if (blocked) card.BlockAttack();
        }

        #endregion

        #region Field Bonus (F59)

        /// <summary>
        /// The Continuous abilities of a field card that can be given to one invocation and taken back.
        /// </summary>
        private static System.Collections.Generic.List<IAbility> FieldBonusAbilities(InGameFieldCard field)
        {
            var bonus = new System.Collections.Generic.List<IAbility>();
            foreach (var ability in field?.ModernFieldAbilities ?? System.Linq.Enumerable.Empty<IAbility>())
            {
                if (ability is IRevertibleAbility &&
                    ability is IPassiveAbility passive && passive.Trigger == AbilityTrigger.Continuous)
                    bonus.Add(ability);
            }
            return bonus;
        }

        /// <summary>
        /// Gives the bonus of a field card to an invocation of its owner, once.
        /// </summary>
        private void GiveFieldBonus(InGameFieldCard field, InGameInvocationCard card, CardOwner owner)
        {
            if (field == null || card == null || card.FieldBonusFrom != null) return;

            var abilities = FieldBonusAbilities(field);
            if (abilities.Count == 0) return;

            var context = CreateAbilityContext(field, owner);
            context.TargetCard = _cardSyncService.CreateLinkedCard(card);
            if (context.TargetCard == null) return;

            var attackBefore = context.TargetCard.Stats?.Attack ?? 0f;
            var defenseBefore = context.TargetCard.Stats?.Defense ?? 0f;

            var given = 0;
            foreach (var ability in abilities)
            {
                if (ability.CanActivate(context) && ability.Execute(context).IsSuccess)
                    given++;
            }

            // F65: the bonus is kept as an amount; the stars are worked out again in the order
            var attackGiven = (context.TargetCard.Stats?.Attack ?? 0f) - attackBefore;
            var defenseGiven = (context.TargetCard.Stats?.Defense ?? 0f) - defenseBefore;

            SyncAndClear(context.TargetCard, card);
            if (given == 0) return;

            card.FieldAttack = attackGiven;
            card.FieldDefense = defenseGiven;
            card.FieldBonusFrom = field;
            _starOrder.Recompute(card);
        }

        /// <summary>
        /// Takes back from an invocation the bonus it holds, if any. Never skipped.
        /// F65: the amount is set to 0, the stars are worked out again (no Revert: the amount is what was given).
        /// </summary>
        private void TakeFieldBonusBack(InGameInvocationCard card)
        {
            if (card?.FieldBonusFrom == null) return;

            card.FieldAttack = 0f;
            card.FieldDefense = 0f;
            card.FieldBonusFrom = null;
            _starOrder.Recompute(card);
        }

        #endregion

        #region Death Triggers

        public void ExecuteOnCardDeath(
            IInGameInvocationCard deadCard,
            IPlayerCardCollection ownerCards,
            IPlayerCardCollection opponentCards)
        {
            if (deadCard is InGameInvocationCard concreteDeadCard)
            {
                // F60: the card is in the yellow bin of its owner (the YellowCards event, not the earlier call of the
                // combat): the death is counted here, on every path, and the screen carries out the rules of its text.
                if (_invocationCardScreen != null && ownerCards is PlayerCards owner && owner.YellowCards.Contains(concreteDeadCard))
                {
                    concreteDeadCard.IncrementNumberDeaths();
                    if (_invocationCardScreen.IsScreenCard(concreteDeadCard))
                    {
                        _invocationCardScreen.OnSentToYellowBin(concreteDeadCard, ownerCards, opponentCards, _canvasProvider.GetGameCanvas());
                    }
                }

                if (IsScreenCard(concreteDeadCard)) return;

                var context = CreateAbilityContext(concreteDeadCard, concreteDeadCard.CardOwner);
                ExecuteModernAbilities(concreteDeadCard.ModernAbilities, AbilityTrigger.OnDeath, context);
            }
        }

        #endregion

        #region Field Entry/Exit Triggers

        public void ExecuteOnCardAddedToField(
            IInGameInvocationCard addedCard,
            IPlayerCardCollection ownerCards,
            IPlayerCardCollection opponentCards)
        {
            if (addedCard is InGameInvocationCard concreteAdded &&
                ownerCards is PlayerCards concreteOwner &&
                opponentCards is PlayerCards concreteOpponent)
            {
                // 1. Trigger opponent's equipment abilities that react to new cards
                foreach (var opponentCard in concreteOpponent.InvocationCards ?? System.Linq.Enumerable.Empty<InGameInvocationCard>())
                {
                    var equipmentCard = opponentCard.EquipmentCard;
                    if (equipmentCard == null) continue;

                    var equipContext = CreateAbilityContext(equipmentCard, opponentCard.CardOwner);
                    equipContext.TargetCard = _cardSyncService.CreateLinkedCard(addedCard);
                    if (equipContext.TargetCard == null) continue;

                    ExecuteModernAbilities(equipmentCard.ModernEquipmentAbilities, AbilityTrigger.OnCardPlayed, equipContext);

                    _cardSyncService.SyncCardState(equipContext.TargetCard);
                    _cardSyncService.ClearMapping(equipContext.TargetCard);
                }

                // 2. Trigger existing invocation card abilities on same field
                foreach (var existingCard in concreteOwner.InvocationCards ?? System.Linq.Enumerable.Empty<InGameInvocationCard>())
                {
                    if (IsScreenCard(existingCard)) continue; // F60

                    var invocContext = CreateAbilityContext(existingCard, existingCard.CardOwner);
                    ExecuteModernAbilities(existingCard.ModernAbilities, AbilityTrigger.OnCardPlayed, invocContext);
                }

                // 3. Trigger effect card abilities
                foreach (var effectCard in concreteOwner.EffectCards ?? System.Linq.Enumerable.Empty<InGameEffectCard>())
                {
                    if (effectCard is InGameEffectCard concreteEffect)
                    {
                        var effectContext = CreateAbilityContext(concreteEffect, concreteEffect.CardOwner);
                        ExecuteModernAbilities(concreteEffect.ModernEffectAbilities, AbilityTrigger.OnCardPlayed, effectContext);
                    }
                }

                // 4. F59: the bonus of the owner's field card goes to the added card alone, once. This comes before the
                // sync of step 5, which matches the cards by title. The put-down is announced twice (the collection
                // event and CardPlacementService): FieldBonusFrom makes the second call harmless.
                // F64: Convocation au lycée gives the field family first; Filtre dégueulasse FMV gives no bonus at all.
                if (EffectCardRules.GivesFieldFamily(concreteOwner))
                    concreteAdded.Families = EffectCardRules.WithFieldFamily(concreteAdded, concreteOwner.FieldCard.Family);
                if (!EffectCardRules.FieldEffectsCancelled(concreteOwner, concreteOpponent))
                    GiveFieldBonus(concreteOwner.FieldCard, concreteAdded,
                        concreteOwner.IsPlayerOne ? CardOwner.Player1 : CardOwner.Player2);

                // 5. Trigger OnSummon for the added card's modern abilities (F60: not for a screen card)
                if (!IsScreenCard(concreteAdded))
                {
                    var summonContext = CreateAbilityContext(concreteAdded, concreteAdded.CardOwner);
                    ExecuteModernAbilities(concreteAdded.ModernAbilities, AbilityTrigger.OnSummon, summonContext);
                }

                // Phase 143: Sync all field cards after ability executions
                var ownerPlayerId = PlayerId.FromCardOwner(concreteAdded.CardOwner);
                _cardSyncService.SyncAllFieldCards(ownerPlayerId, concreteOwner);

                // 6. F60: the bonuses and flags that depend on the board are recomputed for the whole side. This comes
                // last, after the sync of step 5. The put-down is announced twice; the second call changes nothing.
                _invocationCardScreen?.OnInvocationAdded(concreteAdded, concreteOwner);
            }
        }

        public void ExecuteOnCardRemovedFromField(
            IInGameInvocationCard removedCard,
            IPlayerCardCollection ownerCards,
            IPlayerCardCollection opponentCards)
        {
            // Phase 118: Modern abilities don't have a specific OnCardRemoved trigger yet
            // F59: the card leaves with no bonus of a field card
            if (removedCard is InGameInvocationCard concreteRemoved)
            {
                TakeFieldBonusBack(concreteRemoved);

                // F65: no effect card acts on a card that is off the board
                concreteRemoved.EffectSteps.Clear();

                // F60: the card gives up its own bonus and the board is recomputed (the opponent is not needed)
                if (ownerCards != null) _invocationCardScreen?.OnInvocationRemoved(concreteRemoved, ownerCards);

                // F65: off the board, the card has its own stars again
                _starOrder.Recompute(concreteRemoved);
            }
        }

        public void ExecuteOnFieldCardChanged(
            IInGameFieldCard oldFieldCard,
            IInGameFieldCard newFieldCard,
            IPlayerCardCollection ownerCards,
            IPlayerCardCollection opponentCards)
        {
            if (ownerCards is not PlayerCards concreteOwner)
                return;

            var owner = concreteOwner.IsPlayerOne ? CardOwner.Player1 : CardOwner.Player2;
            var board = concreteOwner.InvocationCards.ToList();

            // 1. The bonus of the old field card goes back from every invocation of the owner that holds it
            if (oldFieldCard is InGameFieldCard concreteOld)
            {
                foreach (var invocation in board)
                {
                    if (ReferenceEquals(invocation.FieldBonusFrom, concreteOld))
                        TakeFieldBonusBack(invocation);
                }
            }

            // 1b. F64: Convocation au lycée: every invocation of the owner has the family of the field card
            // (its own families when there is none)
            if (EffectCardRules.GivesFieldFamily(concreteOwner))
            {
                foreach (var invocation in board)
                {
                    invocation.Families = newFieldCard is InGameFieldCard family
                        ? EffectCardRules.WithFieldFamily(invocation, family.Family)
                        : invocation.BaseInvocationCard.BaseInvocationCardStats.Families;
                }
            }

            // 2. The bonus of the new one goes to every invocation of the owner that holds none
            // (F64: none while Filtre dégueulasse FMV cancels the effects of the field cards)
            if (newFieldCard is InGameFieldCard concreteNew &&
                !EffectCardRules.FieldEffectsCancelled(concreteOwner, opponentCards))
            {
                foreach (var invocation in board)
                {
                    if (invocation.FieldBonusFrom == null)
                        GiveFieldBonus(concreteNew, invocation, owner);
                }
            }
        }

        #endregion

        #region Turn Triggers

        public void ExecuteOnTurnStart(
            IPlayerCardCollection currentPlayerCards,
            IPlayerCardCollection opponentCards)
        {
            if (currentPlayerCards is PlayerCards concretePlayer)
            {
                foreach (var invocation in concretePlayer.InvocationCards ?? System.Linq.Enumerable.Empty<InGameInvocationCard>())
                {
                    if (invocation is InGameInvocationCard invocationCard && !IsScreenCard(invocationCard))
                    {
                        var context = CreateAbilityContext(invocationCard, invocationCard.CardOwner);
                        ExecuteModernAbilities(invocationCard.ModernAbilities, AbilityTrigger.OnTurnStart, context);
                    }
                }

                if (concretePlayer.FieldCard != null && !EffectCardRules.FieldEffectsCancelled(concretePlayer, opponentCards))
                {
                    var fieldContext = CreateAbilityContext(concretePlayer.FieldCard, concretePlayer.FieldCard.CardOwner);
                    ExecuteModernAbilities(concretePlayer.FieldCard.ModernFieldAbilities, AbilityTrigger.OnTurnStart, fieldContext);
                }

                foreach (var effectCard in concretePlayer.EffectCards ?? System.Linq.Enumerable.Empty<InGameEffectCard>())
                {
                    if (effectCard is InGameEffectCard concreteEffect)
                    {
                        var effectContext = CreateAbilityContext(concreteEffect, concreteEffect.CardOwner);
                        ExecuteModernAbilities(concreteEffect.ModernEffectAbilities, AbilityTrigger.OnTurnStart, effectContext);
                    }
                }

                var playerId = concretePlayer.IsPlayerOne ? PlayerId.Player1 : PlayerId.Player2;
                _cardSyncService.SyncAllFieldCards(playerId, concretePlayer);
            }
        }

        public void ExecuteOnTurnEnd(
            IPlayerCardCollection currentPlayerCards,
            IPlayerCardCollection opponentCards)
        {
            if (currentPlayerCards is PlayerCards concretePlayer)
            {
                foreach (var invocation in concretePlayer.InvocationCards ?? System.Linq.Enumerable.Empty<InGameInvocationCard>())
                {
                    if (invocation is InGameInvocationCard invocationCard && !IsScreenCard(invocationCard))
                    {
                        var context = CreateAbilityContext(invocationCard, invocationCard.CardOwner);
                        ExecuteModernAbilities(invocationCard.ModernAbilities, AbilityTrigger.OnTurnEnd, context);
                    }
                }

                if (concretePlayer.FieldCard != null && !EffectCardRules.FieldEffectsCancelled(concretePlayer, opponentCards))
                {
                    var fieldContext = CreateAbilityContext(concretePlayer.FieldCard, concretePlayer.FieldCard.CardOwner);
                    ExecuteModernAbilities(concretePlayer.FieldCard.ModernFieldAbilities, AbilityTrigger.OnTurnEnd, fieldContext);
                }

                foreach (var effectCard in concretePlayer.EffectCards ?? System.Linq.Enumerable.Empty<InGameEffectCard>())
                {
                    if (effectCard is InGameEffectCard concreteEffect)
                    {
                        var effectContext = CreateAbilityContext(concreteEffect, concreteEffect.CardOwner);
                        ExecuteModernAbilities(concreteEffect.ModernEffectAbilities, AbilityTrigger.OnTurnEnd, effectContext);
                    }
                }

                var playerId = concretePlayer.IsPlayerOne ? PlayerId.Player1 : PlayerId.Player2;
                _cardSyncService.SyncAllFieldCards(playerId, concretePlayer);
            }
        }

        #endregion

        #region Hand Change Triggers

        public void ExecuteOnHandCardsChanged(
            IPlayerCardCollection playerCards,
            IPlayerCardCollection opponentCards,
            int oldCount,
            int newCount)
        {
            if (playerCards is PlayerCards concretePlayer)
            {
                // F59: the hand counted is the hand of the equipped invocation's owner, after the change.
                // F65: the stars are worked out again in the order, never added on top.
                foreach (var invocationCard in (concretePlayer.InvocationCards ?? System.Linq.Enumerable.Empty<InGameInvocationCard>()).ToList())
                {
                    var equipment = invocationCard?.EquipmentCard;
                    if (equipment == null || !HasAbilityOnTrigger(equipment, AbilityTrigger.OnHandChange)) continue;

                    _starOrder.Recompute(invocationCard);
                }
            }
        }

        #endregion

        #region Equipment Triggers

        public void ExecuteOnEquipmentAttached(
            IInGameEquipmentCard equipment,
            IInGameInvocationCard target,
            IPlayerCardCollection ownerCards,
            IPlayerCardCollection opponentCards)
        {
            if (equipment is InGameEquipmentCard concreteEquipment &&
                target is InGameInvocationCard concreteTarget)
            {
                // F59: the flags the invocation had before, to give back when the equipment leaves
                concreteEquipment.CanDirectAttackBefore = concreteTarget.CanDirectAttack;
                concreteEquipment.CantBeAttackBefore = concreteTarget.CantBeAttack;
                concreteEquipment.CancelEffectBefore = concreteTarget.CancelEffect;

                // F65: the callers set the equipment after this call; the stars are worked out with it on the card.
                // OnEquip, then OnHandChange (with the hand as it is now), are asked by StarOrder.
                concreteTarget.SetEquipmentCard(concreteEquipment);
                _starOrder.Recompute(concreteTarget);
            }
        }

        public void ExecuteOnEquipmentDetached(
            IInGameEquipmentCard equipment,
            IInGameInvocationCard previousTarget,
            IPlayerCardCollection ownerCards,
            IPlayerCardCollection opponentCards)
        {
            if (equipment is InGameEquipmentCard concreteEquipment &&
                previousTarget is InGameInvocationCard concreteTarget)
            {
                // F59: the flags go back
                concreteTarget.CanDirectAttack = concreteEquipment.CanDirectAttackBefore;
                concreteTarget.CantBeAttack = concreteEquipment.CantBeAttackBefore;
                if (concreteTarget.CancelEffect != concreteEquipment.CancelEffectBefore)
                    concreteTarget.CancelEffect = concreteEquipment.CancelEffectBefore;
                concreteEquipment.GivenAttack = 0f;
                concreteEquipment.GivenDefense = 0f;

                // F65: the invocation lets go of the equipment, then the stars are worked out again without it
                concreteTarget.SetEquipmentCard(null);

                var context = CreateAbilityContext(concreteEquipment, concreteTarget.CardOwner);
                context.TargetCard = _cardSyncService.CreateLinkedCard(previousTarget);
                if (context.TargetCard != null)
                {
                    ExecuteModernAbilities(concreteEquipment.ModernEquipmentAbilities, AbilityTrigger.OnUnequip, context);
                    SyncAndClear(context.TargetCard, concreteTarget);
                }

                _starOrder.Recompute(concreteTarget);
            }
        }

        private static bool HasAbilityOnTrigger(InGameEquipmentCard equipment, AbilityTrigger trigger)
        {
            foreach (var ability in equipment.ModernEquipmentAbilities ?? System.Linq.Enumerable.Empty<IAbility>())
            {
                if (ability is IPassiveAbility passive && passive.Trigger == trigger)
                    return true;
            }
            return false;
        }

        #endregion

        #region Effect Card Triggers

        public void ExecuteOnEffectCardPlayed(
            IInGameEffectCard effectCard,
            IPlayerCardCollection ownerCards,
            IPlayerCardCollection opponentCards)
        {
            if (effectCard is InGameEffectCard concreteEffect &&
                ownerCards is PlayerCards concreteOwner)
            {
                var context = CreateAbilityContext(concreteEffect, concreteEffect.CardOwner);

                foreach (var ability in concreteEffect.ModernEffectAbilities)
                {
                    if (ability.CanActivate(context))
                    {
                        var result = ability.Execute(context);
                        if (!result.IsSuccess && !string.IsNullOrEmpty(result.Message))
                        {
                            Debug.LogWarning($"[AbilityExecutorAdapter] Effect ability failed: {result.Message}");
                        }
                    }
                }

                var playerId = PlayerId.FromCardOwner(concreteEffect.CardOwner);
                _cardSyncService.SyncAllFieldCards(playerId, concreteOwner);
            }
        }

        #endregion
    }
}
