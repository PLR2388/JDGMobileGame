using System;
using System.Linq;
using JDG.Application.Abilities;
using JDG.Application.Abilities.Implementations;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Cards;
using DomainCard = JDG.Domain.Entities.Card;

namespace Services
{
    /// <summary>
    /// F65: the stars of an invocation, worked out again from scratch, in one fixed order:
    /// 1. its base stars (or the stars its own ability set), 2. what the field card gives, 3. what the other
    /// invocations give, 4. the equipment, 5. the effect cards, 6. the CONTRE cards (none of them changes stars).
    /// It keeps no state: everything it reads is stored on the card.
    /// </summary>
    public sealed class StarOrder
    {
        private readonly ICardSyncService _cardSyncService;

        /// <summary>Creates the service.</summary>
        /// <param name="cardSyncService">Syncs the domain card the equipment abilities work on back to the invocation.</param>
        public StarOrder(ICardSyncService cardSyncService)
        {
            _cardSyncService = cardSyncService ?? throw new ArgumentNullException(nameof(cardSyncService));
        }

        /// <summary>
        /// The stars of the card before its equipment: own (or base) stars, plus the field card, plus the other invocations.
        /// </summary>
        public (float Attack, float Defense) BeforeEquipment(InGameInvocationCard card) =>
            ((card.OwnStars ?? card.BaseAttack) / card.AttackDivisor + card.FieldAttack + card.AuraAttack,
             (card.OwnStars ?? card.BaseDefense) / card.DefenseDivisor + card.FieldDefense + card.AuraDefense);

        /// <summary>
        /// Works the Attack and Defense of the card out again, in the order. Changes no flag of the card except
        /// through the equipment abilities it asks, which set them the same way again.
        /// </summary>
        public void Recompute(InGameInvocationCard card)
        {
            if (card == null) return;

            var (a, d) = BeforeEquipment(card);

            var equipment = card.EquipmentCard;
            if (equipment != null)
            {
                card.Attack = a;
                card.Defense = d;

                // the linked card holds (a, d): the equipment works on the stars of the steps before it
                var linked = _cardSyncService.CreateLinkedCard(card);
                if (linked != null)
                {
                    // the hand counted is the one of the player who controls the invocation, not of its owner
                    var context = CreateEquipmentContext(equipment, card.IsControlled ? card.CardOwner.Opponent() : card.CardOwner);
                    context.TargetCard = linked;
                    Execute(equipment, AbilityTrigger.OnEquip, context);
                    // the abilities that follow the hand are asked at once, with the hand as it is now
                    Execute(equipment, AbilityTrigger.OnHandChange, context);

                    _cardSyncService.SyncCardState(linked);
                    _cardSyncService.ClearMapping(linked);
                }

                equipment.GivenAttack = card.Attack - a;
                equipment.GivenDefense = card.Defense - d;
                (a, d) = (card.Attack, card.Defense);
            }

            (a, d) = AfterEffectCards(card, a, d);

            // step 6, the CONTRE cards: none of them changes stars

            // F69: a card that takes more stars than an invocation has leaves it at 0, never below
            // (GivenAttack and GivenDefense above are worked out before this clamp)
            card.Attack = Math.Max(0f, a);
            card.Defense = Math.Max(0f, d);
        }

        /// <summary>
        /// The stars the card will have once one more card has left the hand its equipment counts (Cassette VHS, Parachute doré).
        /// </summary>
        public static (float Attack, float Defense) WithOneCardLessInHand(InGameInvocationCard card)
        {
            var perCard = card.EquipmentCard?.ModernEquipmentAbilities?.OfType<HandBasedStatsEquipmentAbility>().FirstOrDefault();
            if (perCard == null) return (card.Attack, card.Defense);

            var (attack, defense) = AfterEffectCards(card, perCard.AttackPerCard, perCard.DefensePerCard);
            return (card.Attack - attack, card.Defense - defense);
        }

        /// <summary>Step 5: what the effect cards make of these stars, in the order they were played.</summary>
        private static (float Attack, float Defense) AfterEffectCards(InGameInvocationCard card, float a, float d)
        {
            foreach (var (_, step) in card.EffectSteps)
            {
                switch (step)
                {
                    case EffectStarStep.SwapAttackAndDefense:
                        (a, d) = (d, a);
                        break;
                    case EffectStarStep.HalveDefense:
                        d -= d / 2f;
                        break;
                }
            }

            return (a, d);
        }

        /// <summary>The context the adapter builds for the abilities of an equipment card.</summary>
        private static AbilityContext CreateEquipmentContext(InGameEquipmentCard equipment, CardOwner owner)
        {
            var opponent = owner.Opponent();
            var source = DomainCard.CreateEquipment(
                CardId.New(),
                equipment.Title ?? "Unknown",
                equipment.GetDescription() ?? "",
                equipment.GetDetailedDescription() ?? "",
                System.Linq.Enumerable.Empty<EquipmentAbilityName>());

            return new AbilityContext(PlayerId.FromCardOwner(owner), PlayerId.FromCardOwner(opponent), source, AbilityName.Default);
        }

        private static void Execute(InGameEquipmentCard equipment, AbilityTrigger trigger, AbilityContext context)
        {
            foreach (var ability in equipment.ModernEquipmentAbilities ?? System.Linq.Enumerable.Empty<IAbility>())
            {
                if (ability is IPassiveAbility passive && passive.Trigger == trigger && ability.CanActivate(context))
                    ability.Execute(context);
            }
        }
    }
}
